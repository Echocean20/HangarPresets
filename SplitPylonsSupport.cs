using System;
using HarmonyLib;
using NuclearOption.SavedMission;

namespace HangarPresets
{
    /// <summary>Talks to the Split Pylons mod when it is installed. Without it, everything here does nothing.</summary>
    internal static class SplitPylonsSupport
    {
        private delegate HardpointSet[] SplitSetsCall(Aircraft aircraft);
        private delegate string OriginalNameCall(Aircraft aircraft, int index);
        private delegate void PrepareLoadoutCall(LoadoutSelector selector, Loadout loadout);
        private delegate void RefreshCall(LoadoutSelector selector);

        private static SplitSetsCall splitSets;
        private static OriginalNameCall originalName;
        private static PrepareLoadoutCall prepareLoadout;
        private static RefreshCall refresh;
        private static bool looked;

        /// <summary>Hardpoint sets with left and right separated, or null if they can't be here.</summary>
        public static HardpointSet[] SplitSets(Aircraft aircraft) => Find() ? splitSets(aircraft) : null;

        public static string OriginalName(Aircraft aircraft, int index) => Find() ? originalName(aircraft, index) : null;

        public static void PrepareLoadout(LoadoutSelector selector, Loadout loadout)
        {
            if (Find())
                prepareLoadout(selector, loadout);
        }

        public static void Refresh(LoadoutSelector selector)
        {
            if (Find())
                refresh(selector);
        }

        private static bool Find()
        {
            if (looked)
                return splitSets != null;
            looked = true;
            Type api = AccessTools.TypeByName("SplitPylons.Api");
            if (api == null)
                return false;
            try
            {
                T Get<T>(string name) where T : Delegate => (T)Delegate.CreateDelegate(typeof(T), AccessTools.Method(api, name));
                originalName = Get<OriginalNameCall>("OriginalName");
                prepareLoadout = Get<PrepareLoadoutCall>("PrepareLoadout");
                refresh = Get<RefreshCall>("Refresh");
                splitSets = Get<SplitSetsCall>("SplitSets");
                Plugin.Log.LogInfo("Working with Split Pylons");
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"This version of Split Pylons isn't supported, so presets will ignore split pylons: {e.Message}");
            }
            return splitSets != null;
        }
    }
}