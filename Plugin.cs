using System.IO;
using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using NuclearOption.Networking;
using UnityEngine;

namespace HangarPresets
{
    [BepInPlugin(Guid, "Hangar Presets", "1.2.1")]
    public class Plugin : BaseUnityPlugin
    {
        public const string Guid = "HangarPresets";

        public static ManualLogSource Log { get; private set; }
        public static PresetStore Store { get; set; }

        private void Awake()
        {
            Log = Logger;
            Store = new PresetStore(Path.Combine(Paths.ConfigPath, Guid, "presets.json"));
            new Harmony(Guid).PatchAll(typeof(Plugin).Assembly);
            Log.LogInfo("Patches applied");
        }
    }

    [HarmonyPatch(typeof(AircraftSelectionMenu), nameof(AircraftSelectionMenu.Initialize))]
    internal static class MenuOpenedPatch
    {
        private static void Postfix(AircraftSelectionMenu __instance)
        {
            try
            {
                PresetPanel.Create(__instance);
            }
            catch (System.Exception e)
            {
                // A game update could move things around. The rest of the menu should still work.
                Plugin.Log.LogError($"Could not add the preset panel: {e}");
            }
        }
    }

    // Escape and the pause key leave this menu. While a dialog is open they should only close the dialog.
    [HarmonyPatch(typeof(AircraftSelectionMenu), nameof(AircraftSelectionMenu.ReturnToMap))]
    internal static class ReturnToMapPatch
    {
        private static bool Prefix(Airbase ___airbase, Player ___localPlayer)
        {
            bool mustLeave = ___airbase == null || ___airbase.UnitDestroyed() || ___localPlayer.HQ != ___airbase.CurrentHQ;
            return mustLeave || !Dialog.HoldsEscape;
        }
    }
}