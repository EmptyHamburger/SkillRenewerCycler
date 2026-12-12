using BepInEx;
using BepInEx.Unity.IL2CPP;
using BepInEx.Logging;
using System.Collections.Generic;
using System.IO;
using System;
using Il2CppInterop.Runtime.Injection;
using System.Text.RegularExpressions;
using HarmonyLib;
using Lethe.Patches;
using System.Reflection;
using Motions;
using UnityEngine;
using UnityEngine.UI;
using Unity.Collections;
using SkillRenewerCycler;
using BattleUI;
using TMPro;
using BattleUI.Abnormality;
using ModularSkillScripts.Patches;
using BattleUI.Operation;
using UnityEngine.EventSystems;
using BepInEx.Configuration;

namespace SkillRenewerCycler;

[BepInPlugin(GUID, NAME, VERSION)]
[BepInDependency("Lethe")]
public class SkillRenewerCycler : BasePlugin
{
    public const string GUID = $"{AUTHOR}.{NAME}";
    public const string NAME = "SkillRenewerCycler";
    public const string VERSION = "1.1.0";
    public const string AUTHOR = "MT";

    public static SkillRenewerCycler Instance;
    public static ManualLogSource Logger;

    public static ConfigEntry<int> SkillAmount;
    public static ConfigEntry<KeyCode> KeyInput;

    public override void Load()
    {
        Instance = this;
        Logger = Log;

        Harmony harmony = new Harmony(NAME);
        harmony.PatchAll(typeof(SkillCyclerPatches));

        SkillAmount = Config.Bind("Settings", "SkillAmount", 0, "Valid values: any integer >= 3 (if <= 3, this value will be set to 0). Maximum skill amount you can cycle in a skill slot. If this value is <= 3 then the skill slot will delete the bottom skill and keep getting the next skill in queue (NO CYCLING AT ALL)");
        KeyInput = Config.Bind("Settings", "CycleUpHoldKey", KeyCode.LeftShift, "Hold this key then middle click to cycle the other way (cycle up)");

        Logger.LogMessage("Skill Renewer/Cycler Loaded!");
    }

    public static void SkillCyclerPush(NewOperationPortraitSlot opSlot, bool isDown)
    {
        SinActionModel sam = opSlot?._sinActionSlot?._sinAction;
        if (sam == null) return;
        Il2CppSystem.Collections.Generic.List<UnitSinModel> currentSinList = sam.currentSinList;
        Il2CppSystem.Collections.Generic.List<UnitSinModel> readySinList = sam.readySinList;
        if (currentSinList == null) return;
        if (currentSinList[0].SinOption == SIN_OPTION.Defense || currentSinList[0].SinOption == SIN_OPTION.Ego)
        {
            Logger.LogFatal("Cannot cycle skill if bottom skill is a defense/ego skill");
            return;
        }

        int maxAmount = SkillAmount.Value < 3 ? 0 : SkillAmount.Value - 3;
        if (readySinList._size < maxAmount)
        {
            for (int i = 0; i < maxAmount; i++)
            {
                readySinList.Add(sam.DequeueSin());
            }
        }

        if (isDown)
        {
            UnitSinModel firstSin = currentSinList[0];
            currentSinList.RemoveAt(0);
            currentSinList.Add(sam.readySin);
            if (maxAmount != 0) readySinList.Add(firstSin);
            if (readySinList._size == 0) readySinList.Add(sam.DequeueSin());
            UnitSinModel firstReadySin = readySinList[0];
            readySinList.RemoveAt(0);
            sam.readySin = firstReadySin;
        }
        else
        {
            if (readySinList._size == 0) readySinList.Add(sam.DequeueSin());
            UnitSinModel lastReadySin = readySinList[readySinList._size - 1];
            UnitSinModel topSin = currentSinList[1];
            currentSinList.RemoveAt(1);
            readySinList.RemoveAt(readySinList._size - 1);
            currentSinList.Insert(0, lastReadySin);
            readySinList.Insert(0, sam.readySin);
            sam.readySin = topSin;
        }

        var controller = SingletonBehavior<BattleUIRoot>.Instance.NewOperationController;

        if (controller != null)
        {
            NewOperationSinActionSlot newOperationSinActionSlot = null;

            foreach (NewOperationSinActionSlot slot in controller._sinActionSlotList)
            {
                if (slot?.SinAction?.Pointer == sam.Pointer && slot.SinAction != null)
                {
                    newOperationSinActionSlot = slot;
                    break;
                }
            }

            if (newOperationSinActionSlot != null)
            {
                if (currentSinList.Count > 2) newOperationSinActionSlot._readySinSlot.SetData(currentSinList[2]); else newOperationSinActionSlot._readySinSlot.SetData(sam.readySin);
                if (currentSinList.Count > 1) newOperationSinActionSlot._secondSinSlot.SetData(currentSinList[1]);
                newOperationSinActionSlot._firstSinSlot.SetData(currentSinList[0]);
            }
            controller.UpdateAllSlotForNormal();
        }
    }


    internal static class SkillCyclerPatches
    {
        [HarmonyPatch(typeof(NewOperationPortraitSlot), nameof(NewOperationPortraitSlot.OnPointerDown))]
        [HarmonyPrefix]
        public static void Joyful_Portrait_PointerDown(NewOperationPortraitSlot __instance, PointerEventData eventData)
        {
            if (eventData.button == PointerEventData.InputButton.Middle)
            {
                try
                {
                    if (Input.GetKeyInt(KeyInput.Value)) SkillCyclerPush(__instance, false); else SkillCyclerPush(__instance, true);
                }
                catch (Exception ex)
                {
                    Logger.LogError($"Failed to cycle skill: {ex}");
                }
            }
        }
    }
}
