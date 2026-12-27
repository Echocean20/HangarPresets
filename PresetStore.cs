using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;

namespace HangarPresets
{
    public class PresetFile
    {
        public int version = 1;
        public Dictionary<string, AircraftPresets> aircraft = new Dictionary<string, AircraftPresets>();
    }

    /// <summary>Everything saved for one aircraft type. Loadouts only make sense on the aircraft they were made for.</summary>
    public class AircraftPresets
    {
        public string aircraftName;
        public List<Category> categories = new List<Category>();
        /// <summary>The soft category: always exists, always last, hidden while empty.</summary>
        public Category uncategorized = new Category();

        /// <summary>Every category at any depth, in the order they are listed, ending with the uncategorized one.</summary>
        [JsonIgnore]
        public IEnumerable<Category> AllCategories => categories.SelectMany(c => c.WithDescendants()).Append(uncategorized);

        [JsonIgnore]
        public IEnumerable<Preset> AllPresets => AllCategories.SelectMany(c => c.presets);

        public Preset FindPreset(string name) => AllPresets.FirstOrDefault(p => SameName(p.name, name));

        public Category CategoryOf(Preset preset) => AllCategories.FirstOrDefault(c => c.presets.Contains(preset));

        /// <summary>The category this one is inside, or null at the top level.</summary>
        public Category ParentOf(Category category) => AllCategories.FirstOrDefault(c => c.children.Contains(category));

        /// <summary>The categories directly inside a parent, or at the top level for null.</summary>
        public List<Category> ChildrenOf(Category parent) => parent == null ? categories : parent.children;

        /// <summary>Names only have to be unique side by side: "Air to air / Light" and "Strike / Light" can coexist.</summary>
        public Category FindCategory(string name, Category parent) =>
            ChildrenOf(parent).FirstOrDefault(c => SameName(c.name, name));

        /// <summary>Opens every category on the way to this one, and the category itself.</summary>
        public void Reveal(Category category)
        {
            for (; category != null; category = ParentOf(category))
                category.collapsed = false;
        }

        /// <summary>Moves presets, in the order given, to a position in a category.</summary>
        public void MovePresets(IReadOnlyList<Preset> moving, Category target, int index)
        {
            Preset before = target.presets.Skip(index).FirstOrDefault(p => !moving.Contains(p));
            foreach (Category category in AllCategories)
                category.presets.RemoveAll(moving.Contains);
            int at = before == null ? target.presets.Count : target.presets.IndexOf(before);
            target.presets.InsertRange(at, moving);
        }

        /// <summary>Moves categories, with everything in them, to a position inside a parent (null for the top level).</summary>
        public void MoveCategories(IReadOnlyList<Category> moving, Category parent, int index)
        {
            if (parent != null && moving.Any(m => m.WithDescendants().Contains(parent)))
                return; // can't go inside itself
            List<Category> target = ChildrenOf(parent);
            Category before = target.Skip(index).FirstOrDefault(c => !moving.Contains(c));
            foreach (Category category in AllCategories.ToList())
                category.children.RemoveAll(moving.Contains);
            categories.RemoveAll(moving.Contains);
            int at = before == null ? target.Count : target.IndexOf(before);
            target.InsertRange(at, moving);
        }

        /// <summary>
        /// Deletes presets and categories. Presets left inside a deleted category become uncategorized,
        /// and categories left inside it move up to take its place.
        /// </summary>
        public void Delete(IReadOnlyCollection<Preset> presets, IReadOnlyCollection<Category> deleted)
        {
            foreach (Category category in AllCategories)
                category.presets.RemoveAll(presets.Contains);
            categories = Without(categories, deleted);
        }

        private List<Category> Without(List<Category> list, IReadOnlyCollection<Category> deleted)
        {
            List<Category> result = new List<Category>();
            foreach (Category category in list)
            {
                bool delete = deleted.Contains(category);
                if (delete)
                    uncategorized.presets.AddRange(category.presets);
                category.children = Without(category.children, deleted);
                if (delete)
                    result.AddRange(category.children);
                else
                    result.Add(category);
            }
            return result;
        }
        private static bool SameName(string a, string b) =>
            string.Equals(a?.Trim(), b?.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    public class Category
    {
        public string name;
        public bool collapsed;
        public List<Preset> presets = new List<Preset>();
        public List<Category> children = new List<Category>();

        [JsonIgnore]
        public bool IsEmpty => presets.Count == 0 && children.Count == 0;

        public IEnumerable<Category> WithDescendants() => children.SelectMany(c => c.WithDescendants()).Prepend(this);
    }

    public class Preset
    {
        public string name;
        public float fuel;
        /// <summary>The menu's "Value" figure at the time of saving, in millions.</summary>
        public float value;
        public SavedLivery livery;
        public List<SavedItem> items = new List<SavedItem>();
    }

    public class SavedLivery
    {
        public LiveryKey.KeyType type;
        public int index;
        public string id;
        public string label;
    }

    /// <summary>
    /// One filled hardpoint. Names and quantities are stored alongside the keys so that the item
    /// can still be described when the mod that added it is gone.
    /// </summary>
    public class SavedItem
    {
        public int hardpointIndex;
        public string hardpointName;
        /// <summary>Only on one side of a pair separated by Split Pylons: the name both sides share in the plain game.</summary>
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string splitFrom;
        public string key;
        public string assetName;
        public string displayName;
        public int quantity;
        public List<SavedCargo> cargo;
    }

    public class SavedCargo
    {
        public string key;
        public string displayName;
    }

    public class PresetStore
    {
        private readonly string path;
        private PresetFile file = new PresetFile();

        /// <summary>Set when the file on disk could not be read and was put aside.</summary>
        public string LoadProblem { get; private set; }

        public PresetStore(string path)
        {
            this.path = path;
            Load();
        }

        public AircraftPresets For(string key, string displayName)
        {
            if (!file.aircraft.TryGetValue(key, out AircraftPresets presets))
                file.aircraft[key] = presets = new AircraftPresets();
            presets.aircraftName = displayName;
            return presets;
        }

        private void Load()
        {
            if (!File.Exists(path))
                return;
            try
            {
                file = JsonConvert.DeserializeObject<PresetFile>(File.ReadAllText(path))
                       ?? throw new InvalidDataException("The file is empty.");
                Tidy();
            }
            catch (Exception e)
            {
                // Never overwrite something we could not read: keep it so it can be repaired by hand.
                file = new PresetFile();
                string backup = $"{path}.unreadable-{DateTime.Now:yyyyMMdd-HHmmss}";
                File.Copy(path, backup, true);
                LoadProblem = $"Your saved presets could not be read, so the list is starting empty.\n\nThe old file was kept as {Path.GetFileName(backup)}.";
                Plugin.Log.LogError($"Could not read {path}, kept a copy at {backup}: {e}");
            }
        }

        // The file can be edited by hand, so fill in anything left out.
        private void Tidy()
        {
            file.aircraft ??= new Dictionary<string, AircraftPresets>();
            foreach (string key in file.aircraft.Where(p => p.Value == null).Select(p => p.Key).ToList())
                file.aircraft.Remove(key);
            foreach (AircraftPresets aircraft in file.aircraft.Values)
            {
                aircraft.categories = TidyCategories(aircraft.categories);
                aircraft.uncategorized ??= new Category();
                aircraft.uncategorized.children = new List<Category>();
                foreach (Category category in aircraft.AllCategories)
                {
                    category.presets ??= new List<Preset>();
                    category.presets.RemoveAll(p => p == null);
                    foreach (Preset preset in category.presets)
                    {
                        preset.name ??= "Unnamed";
                        preset.items ??= new List<SavedItem>();
                        preset.items.RemoveAll(i => i == null);
                    }
                }
            }
        }

        private static List<Category> TidyCategories(List<Category> categories)
        {
            categories ??= new List<Category>();
            categories.RemoveAll(c => c == null);
            foreach (Category category in categories)
            {
                category.name ??= "Unnamed";
                category.children = TidyCategories(category.children);
            }
            return categories;
        }

        /// <summary>Returns null on success, or a message for the player.</summary>
        public string Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                // Write beside the real file and swap, so a crash can't leave a half-written one.
                string temp = path + ".tmp";
                File.WriteAllText(temp, JsonConvert.SerializeObject(file, Formatting.Indented));
                if (File.Exists(path))
                    File.Replace(temp, path, null);
                else
                    File.Move(temp, path);
                return null;
            }
            catch (Exception e)
            {
                Plugin.Log.LogError($"Could not save {path}: {e}");
                return "The change could not be saved to disk, so it will be lost when you close the game.\n\n" + e.Message;
            }
        }
    }
}