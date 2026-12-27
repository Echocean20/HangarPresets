using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using NuclearOption.Networking;
using NuclearOption.SavedMission;
using TMPro;
using UnityEngine.UI;

namespace HangarPresets
{
    public enum Problem
    {
        /// <summary>Not in the game at all: the mod that added it is missing or has changed.</summary>
        Missing,
        /// <summary>The mission forbids it.</summary>
        Restricted,
        /// <summary>Allowed, but not here or not yet (warheads, rank, stock).</summary>
        Unavailable
    }

    public class Issue
    {
        public Problem problem;
        public string item;
        public string reason;
    }

    /// <summary>What a preset amounts to in the current mission, at the current airbase.</summary>
    public class ResolvedPreset
    {
        public Loadout.Mount[] mounts;
        public List<Issue> issues = new List<Issue>();
        /// <summary>Position in the livery dropdown, or -1 to leave the livery alone.</summary>
        public int livery = -1;
        public string liveryNote;
        /// <summary>Items with quantities, in hardpoint order, with the problem if they can't be used.</summary>
        public List<(string name, int quantity, Problem? problem)> summary = new List<(string, int, Problem?)>();
    }

    /// <summary>Reads from and writes to the game's aircraft selection screen.</summary>
    public class LoadoutMenu
    {
        private static readonly AccessTools.FieldRef<AircraftSelectionMenu, Aircraft> PreviewAircraft =
            AccessTools.FieldRefAccess<AircraftSelectionMenu, Aircraft>("previewAircraft");
        private static readonly AccessTools.FieldRef<AircraftSelectionMenu, Airbase> MenuAirbase =
            AccessTools.FieldRefAccess<AircraftSelectionMenu, Airbase>("airbase");
        private static readonly AccessTools.FieldRef<AircraftSelectionMenu, LoadoutSelector> Selector =
            AccessTools.FieldRefAccess<AircraftSelectionMenu, LoadoutSelector>("loadoutSelector");
        private static readonly AccessTools.FieldRef<LoadoutSelector, List<WeaponSelector>> WeaponSelectors =
            AccessTools.FieldRefAccess<LoadoutSelector, List<WeaponSelector>>("weaponSelectors");
        private static readonly AccessTools.FieldRef<LoadoutSelector, List<(LiveryKey key, string label)>> LiveryOptions =
            AccessTools.FieldRefAccess<LoadoutSelector, List<(LiveryKey key, string label)>>("liveryOptions");
        private static readonly AccessTools.FieldRef<LoadoutSelector, TMP_Dropdown> LiveryDropdown =
            AccessTools.FieldRefAccess<LoadoutSelector, TMP_Dropdown>("liveryDropdown");
        private static readonly AccessTools.FieldRef<LoadoutSelector, Slider> FuelLevel =
            AccessTools.FieldRefAccess<LoadoutSelector, Slider>("fuelLevel");

        private readonly AircraftSelectionMenu menu;

        public LoadoutMenu(AircraftSelectionMenu menu)
        {
            this.menu = menu;
        }

        /// <summary>The aircraft on display, or null when there is none.</summary>
        public Aircraft Aircraft
        {
            get
            {
                Aircraft aircraft = PreviewAircraft(menu);
                return aircraft != null && aircraft.weaponManager != null ? aircraft : null;
            }
        }

        private Airbase Airbase => MenuAirbase(menu);

        /// <summary>Records what is currently equipped.</summary>
        public Preset Capture(string name)
        {
            LoadoutSelector selector = Selector(menu);
            Preset preset = new Preset
            {
                name = name,
                fuel = FuelLevel(selector).value,
                value = Aircraft.weaponManager.GetCurrentValue(true)
            };

            Loadout loadout = selector.GenerateLoadoutFromDropdowns();
            HardpointSet[] sets = SplitPylonsSupport.SplitSets(Aircraft);
            bool split = sets != null && sets.Length == loadout.mounts.Count;
            if (!split)
                sets = Aircraft.weaponManager.hardpointSets;
            for (int i = 0; i < loadout.mounts.Count && i < sets.Length; i++)
            {
                Loadout.Mount mount = loadout.mounts[i];
                if (mount.MountType == MountType.Empty)
                    continue;
                (string displayName, int quantity) = Describe(mount.WeaponMount, sets[i]);
                preset.items.Add(new SavedItem
                {
                    hardpointIndex = i,
                    hardpointName = sets[i].name,
                    splitFrom = split ? SplitPylonsSupport.OriginalName(Aircraft, i) : null,
                    key = mount.WeaponMount.jsonKey,
                    assetName = mount.WeaponMount.name,
                    displayName = displayName,
                    quantity = quantity,
                    cargo = mount.CargoLoad?.CarriedUnits.Select(key => new SavedCargo
                    {
                        key = key,
                        displayName = Encyclopedia.Lookup.TryGetValue(key, out UnitDefinition unit) ? unit.unitName : key
                    }).ToList()
                });
            }

            List<(LiveryKey key, string label)> liveries = LiveryOptions(selector);
            int selected = LiveryDropdown(selector).value;
            if (selected >= 0 && selected < liveries.Count)
            {
                liveries[selected].key.Save(out LiveryKey.KeyType type, out int index, out string id);
                preset.livery = new SavedLivery { type = type, index = index, id = id, label = liveries[selected].label };
            }
            return preset;
        }

        /// <summary>Works out which parts of a preset can be used right now, without changing anything.</summary>
        public ResolvedPreset Resolve(Preset preset)
        {
            HardpointSet[] splitSets = SplitPylonsSupport.SplitSets(Aircraft);
            HardpointSet[] sets = splitSets ?? Aircraft.weaponManager.hardpointSets;
            ResolvedPreset result = new ResolvedPreset { mounts = new Loadout.Mount[sets.Length] };
            Dictionary<VehicleDefinition, int> vehicles = new Dictionary<VehicleDefinition, int>();

            foreach (SavedItem item in preset.items)
            {
                List<int> places = FindHardpoints(sets, item, splitSets != null);
                int index = places.Count > 0 ? places[0] : -1;
                WeaponMount mount = null;
                Issue issue = null;
                bool togetherHere = index >= 0 && splitSets == null && item.splitFrom != null;
                if (togetherHere && !preset.items.Any(i => i != item && i.splitFrom == item.splitFrom))
                {
                    issue = new Issue { problem = Problem.Unavailable, reason = "only on one side in this preset, but left and right can't be armed separately here" };
                }
                else if (togetherHere && result.mounts[index].MountType != MountType.Empty)
                {
                    // The other side is already in, and here that means it is on both.
                    WeaponMount both = result.mounts[index].WeaponMount;
                    if (Matches(both, item))
                        continue;
                    issue = new Issue { problem = Problem.Unavailable, reason = $"left and right can't be armed separately here, so both have the {both.mountName}" };
                }
                else if (index < 0 || result.mounts[index].MountType != MountType.Empty)
                    issue = new Issue { problem = Problem.Missing, reason = $"this aircraft no longer has the hardpoint \"{item.hardpointName}\"" };
                else
                    issue = FindMount(sets[index], item, out mount) ?? CheckAllowed(mount, sets[index]);

                if (issue != null)
                {
                    issue.item = Quantity(item.displayName ?? item.key, item.quantity);
                    result.issues.Add(issue);
                    AddSummary(result, item.displayName ?? item.key, item.quantity, issue.problem);
                    continue;
                }

                (string name, int quantity) = Describe(mount, sets[index]);
                quantity *= places.Count;

                if (!mount.Cargo)
                {
                    foreach (int place in places)
                        result.mounts[place] = new Loadout.Mount(mount);
                    AddSummary(result, name, quantity, null);
                    continue;
                }

                List<string> units = new List<string>();
                AddSummary(result, name, quantity, null);
                foreach (SavedCargo cargo in item.cargo ?? new List<SavedCargo>())
                {
                    Issue cargoIssue = CheckCargo(cargo, vehicles);
                    AddSummary(result, cargo.displayName ?? cargo.key, 1, cargoIssue?.problem);
                    if (cargoIssue != null)
                    {
                        cargoIssue.item = cargo.displayName ?? cargo.key;
                        result.issues.Add(cargoIssue);
                        continue;
                    }
                    units.Add(cargo.key);
                }
                foreach (int place in places)
                    result.mounts[place] = new Loadout.Mount(mount, new CargoLoad(units.ToList()));
            }

            ResolveLivery(preset.livery, result);
            return result;
        }

        /// <summary>Equips a preset, minus anything that can't be used, and returns what happened.</summary>
        public ResolvedPreset Apply(Preset preset)
        {
            ResolvedPreset resolved = Resolve(preset);
            Aircraft aircraft = Aircraft;
            LoadoutSelector selector = Selector(menu);
            List<WeaponSelector> weapons = WeaponSelectors(selector);

            for (int i = 0; i < weapons.Count; i++)
            {
                WeaponMount mount = resolved.mounts[i].WeaponMount;
                weapons[i].SetValue(mount);
                if (mount == null || weapons[i].GetValue() == mount)
                    continue;
                // The dropdowns are filled when the aircraft is picked, so they can lag behind the mission.
                weapons[i].SetValue(null);
                resolved.mounts[i] = Loadout.Mount.Empty;
                resolved.issues.Add(new Issue
                {
                    problem = Problem.Unavailable,
                    item = mount.mountName,
                    reason = "not in the list for this hardpoint, try reselecting the aircraft"
                });
            }

            LiveryDropdown(selector).SetValueWithoutNotify(
                resolved.livery >= 0 ? resolved.livery : LiveryDropdown(selector).value);
            FuelLevel(selector).SetValueWithoutNotify(preset.fuel);

            // The same steps as LoadoutSelector.UpdateWeapons, except that it rebuilds the loadout from the
            // dropdowns, which would carry over cargo from whatever was equipped before.
            Loadout loadout = new Loadout(resolved.mounts.ToList());
            SplitPylonsSupport.PrepareLoadout(selector, loadout);
            aircraft.Networkloadout = loadout;
            aircraft.weaponManager.SpawnWeapons();
            foreach (WeaponSelector weapon in weapons)
                weapon.SetInteractable(loadout);
            SplitPylonsSupport.Refresh(selector);

            if (resolved.livery >= 0)
                selector.SelectLivery();
            selector.ChangeFuelLevel(); // also refreshes the readouts
            selector.SaveDefaults(); // so the game remembers it like any other change of loadout
            return resolved;
        }

        private List<int> FindHardpoints(HardpointSet[] sets, SavedItem item, bool split)
        {
            List<int> places = new List<int>();
            int exact = FindHardpoint(sets, item.hardpointIndex, item.hardpointName);
            if (exact >= 0)
            {
                places.Add(exact);
            }
            else if (split)
            {
                // Saved with both sides together: put it on each of them.
                for (int i = 0; i < sets.Length; i++)
                {
                    if (SplitPylonsSupport.OriginalName(Aircraft, i) == item.hardpointName)
                        places.Add(i);
                }
            }
            else if (item.splitFrom != null)
            {
                int together = FindHardpoint(sets, item.hardpointIndex, item.splitFrom);
                if (together >= 0)
                    places.Add(together);
            }
            return places;
        }

        private static int FindHardpoint(HardpointSet[] sets, int index, string name)
        {
            // Aircraft mods can add or reorder hardpoints, so trust the name over the position.
            if (index >= 0 && index < sets.Length && sets[index].name == name)
                return index;
            return Array.FindIndex(sets, s => s.name == name);
        }

        private static Issue FindMount(HardpointSet set, SavedItem item, out WeaponMount mount)
        {
            mount = set.weaponOptions.FirstOrDefault(m => Matches(m, item));
            if (mount != null)
                return null;
            return Encyclopedia.i.weaponMounts.Any(m => Matches(m, item))
                ? new Issue { problem = Problem.Missing, reason = $"no longer fits \"{set.name}\"" }
                : new Issue { problem = Problem.Missing, reason = "not installed" };
        }

        private static bool Matches(WeaponMount mount, SavedItem item) => mount != null &&
            (string.IsNullOrEmpty(item.key) ? mount.name == item.assetName : mount.jsonKey == item.key);

        private Issue CheckAllowed(WeaponMount mount, HardpointSet set)
        {
            FactionHQ hq = Airbase.CurrentHQ;
            if (hq != null && hq.restrictedWeapons.Contains(mount.name))
                return new Issue { problem = Problem.Restricted, reason = "restricted by the mission" };
            if (!WeaponChecker.MountAllowedHQ(mount, hq))
                return new Issue { problem = Problem.Unavailable, reason = "currently disabled in the game" };
            if (!WeaponChecker.MountAllowedAirbase(mount, Airbase))
                return new Issue { problem = Problem.Unavailable, reason = "can't be loaded at this airbase" };

            GameManager.GetLocalPlayer(out Player player);
            if (WeaponChecker.MountAllowedNuclear(mount, set, Airbase, player, hq))
                return null;
            bool authorized = MissionManager.AllowTactical() && (!mount.info.strategic || MissionManager.AllowStrategic());
            if (!authorized)
                return new Issue { problem = Problem.Restricted, reason = "nuclear weapons aren't authorized at this escalation level" };
            return set.hardpoints.Count * mount.ammo > Airbase.GetWarheads()
                ? new Issue { problem = Problem.Unavailable, reason = "not enough warheads at this airbase" }
                : new Issue { problem = Problem.Unavailable, reason = "your rank is too low" };
        }

        private Issue CheckCargo(SavedCargo cargo, Dictionary<VehicleDefinition, int> vehicles)
        {
            if (string.IsNullOrEmpty(cargo.key) || !Encyclopedia.Lookup.TryGetValue(cargo.key, out UnitDefinition unit))
                return new Issue { problem = Problem.Missing, reason = "not installed" };
            if (!unit.IsAllowed(MissionManager.AllowEventContent))
                return new Issue { problem = Problem.Unavailable, reason = "currently disabled in the game" };
            if (!(unit is VehicleDefinition vehicle))
                return null;
            if (!Airbase.HasVehicleDepot())
                return new Issue { problem = Problem.Unavailable, reason = "this airbase has no vehicle depot" };
            vehicles.TryGetValue(vehicle, out int taken);
            FactionHQ hq = Airbase.CurrentHQ;
            if (!hq.ignoreCargoSupply && !hq.CanWithdrawVehicles(vehicle, taken + 1))
                return new Issue { problem = Problem.Unavailable, reason = "none left in stock" };
            vehicles[vehicle] = taken + 1;
            return null;
        }

        private void ResolveLivery(SavedLivery saved, ResolvedPreset result)
        {
            if (saved == null)
                return;
            result.livery = FindLivery(LiveryOptions(Selector(menu)), saved);
            if (result.livery >= 0)
                return;

            List<(LiveryKey key, string label)> everyFaction = new List<(LiveryKey, string)>();
            LoadoutSelector.GetLiveryOptions(everyFaction, Aircraft.definition, null, true);
            if (FindLivery(everyFaction, saved) >= 0)
                result.liveryNote = "belongs to another faction"; // normal when switching sides, not worth a warning
            else
                result.issues.Add(new Issue { problem = Problem.Missing, item = $"Livery \"{saved.label}\"", reason = "not installed" });
        }

        private static int FindLivery(List<(LiveryKey key, string label)> options, SavedLivery saved)
        {
            bool SameKey((LiveryKey key, string label) option)
            {
                option.key.Save(out LiveryKey.KeyType type, out int index, out string id);
                return type == saved.type && index == saved.index && (id ?? "") == (saved.id ?? "");
            }

            // Built-in liveries are only numbered, and updates can renumber them, so prefer the name.
            int found = saved.type == LiveryKey.KeyType.Builtin
                ? options.FindIndex(o => o.key.Type == saved.type && o.label == saved.label)
                : -1;
            return found >= 0 ? found : options.FindIndex(SameKey);
        }

        /// <summary>"AGM-48 x3" on two pylons is six AGM-48.</summary>
        private static (string name, int quantity) Describe(WeaponMount mount, HardpointSet set)
        {
            int hardpoints = Math.Max(1, set.hardpoints.Count);
            if (!mount.Cargo && mount.info != null && mount.info.weaponPrefab != null && mount.ammo > 0)
                return (mount.info.weaponName, mount.ammo * hardpoints);
            return (mount.mountName, hardpoints);
        }

        private static void AddSummary(ResolvedPreset result, string name, int quantity, Problem? problem)
        {
            int existing = result.summary.FindIndex(s => s.name == name && s.problem == problem);
            if (existing >= 0)
                result.summary[existing] = (name, result.summary[existing].quantity + quantity, problem);
            else
                result.summary.Add((name, quantity, problem));
        }

        public static string Quantity(string name, int quantity) => quantity > 1 ? $"{quantity}x {name}" : name;
    }
}