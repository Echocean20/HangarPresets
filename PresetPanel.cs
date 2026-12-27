using System.Collections.Generic;
using System.Linq;
using System.Text;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace HangarPresets
{
    /// <summary>The list of saved loadouts on the right of the aircraft selection menu.</summary>
    public class PresetPanel : MonoBehaviour
    {
        private const float Gap = 6f;
        private const float DoubleClickTime = 0.4f;
        private const float RefreshInterval = 1f;
        private const float Spacing = 3f;
        private const float Indent = 12f;
        private const int MaxIndents = 6;
        private const float SlideSpeed = 18f;
        private const int MaxCarried = 5;
        private const float HoldDistance = 9f;

        private LoadoutMenu loadouts;
        private Transform menu;
        private RectTransform above;
        private RectTransform below;

        private RectTransform panel;
        private ScrollRect scroll;
        private RectTransform content;
        private TextMeshProUGUI emptyText;
        private Button saveButton, saveAsButton, loadButton, deleteButton;
        private RectTransform tooltip;
        private TextMeshProUGUI tooltipText;
        private RectTransform ghost;
        private TextMeshProUGUI ghostText;
        private RectTransform carrier;
        private Image dropSlot;

        private Aircraft shownAircraft;
        private AircraftPresets data;
        private readonly List<PresetRow> rows = new List<PresetRow>();
        private readonly HashSet<object> selection = new HashSet<object>();
        private object anchor;
        private PresetRow hovered;
        private object lastClicked;
        private float lastClickTime;
        private float nextRefresh;

        private List<Preset> draggedPresets;
        private List<Category> draggedCategories;
        private Vector2 dragPosition;
        private Vector2 grabOffset;
        private float carriedHeight;
        private float grabbedLeft;
        private int uncarried;
        /// <summary>Rows still in the list, in order: not being dragged, nor inside a category that is.</summary>
        private List<PresetRow> shown = new List<PresetRow>();
        /// <summary>What letting go now would do.</summary>
        private Drop drop;
        /// <summary>The place in the list the gap stands for. Differs from the drop while over a closed or empty category.</summary>
        private Drop gap;
        private int gapRow;
        private int gapDepth;
        private bool leftHome;
        /// <summary>Pointer height when a gap last opened under it, for dragging categories.</summary>
        private float openedAt;
        private Category highlighted;

        private struct Drop
        {
            public Category category; // null is the top level, for categories
            public int index;
        }

        private bool Dragging => draggedPresets != null || draggedCategories != null;

        public static PresetPanel Create(AircraftSelectionMenu menu)
        {
            // Borrow the look, and the free space, from the panels already on this side of the screen.
            Button fly = AccessTools.FieldRefAccess<AircraftSelectionMenu, Button>("flyButton")(menu);
            Button donate = AccessTools.FieldRefAccess<AircraftSelectionMenu, Button>("contributeButton")(menu);
            TMP_Text value = AccessTools.FieldRefAccess<AircraftSelectionMenu, TMP_Text>("loadoutValue")(menu);
            RectTransform infoFrame = (RectTransform)fly.transform.parent;
            Ui.TakeStyleFrom(infoFrame.GetComponent<Image>(), fly.GetComponent<Image>(), value);

            PresetPanel result = menu.gameObject.AddComponent<PresetPanel>();
            result.menu = menu.transform;
            result.loadouts = new LoadoutMenu(menu);
            result.below = (RectTransform)infoFrame.parent;
            result.above = (RectTransform)donate.transform.parent;
            result.Build();
            result.Update();
            if (Plugin.Store.LoadProblem != null)
                Dialog.Message(menu.transform, "SAVED PRESETS", Plugin.Store.LoadProblem);
            return result;
        }

        public bool IsUncategorized(Category category) => category == data.uncategorized;

        // ---------------------------------------------------------------- layout

        private void Build()
        {
            RectTransform inside;
            (panel, inside) = Ui.Panel("PresetPanel", menu, Ui.PanelColor);
            panel.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            panel.anchorMin = panel.anchorMax = panel.pivot = Vector2.zero;
            // Above the rest of the screen, but behind the game's own pop-ups, which come after it.
            Transform lowRow = below;
            while (lowRow.parent != menu)
                lowRow = lowRow.parent;
            panel.SetSiblingIndex(lowRow.GetSiblingIndex() + 1);

            TextMeshProUGUI title = Ui.Text("Title", inside, "Presets", 22, TextAlignmentOptions.Left);
            Place(title.rectTransform, 0, 0.5f, 10, 0, 6, 32, true);
            Button newCategory = Ui.Button("NewCategory", inside, "+ Category", Ui.Grey, NewCategory, 16);
            Place((RectTransform)newCategory.transform, 0.5f, 1, 0, 8, 8, 28, true);

            scroll = Ui.ScrollArea("List", inside, out content);
            Ui.Fill((RectTransform)scroll.transform, 8, 88, 8, 44);
            scroll.viewport.gameObject.AddComponent<EmptySpace>().panel = this;
            emptyText = Ui.Text("Empty", scroll.viewport, "", 16, TextAlignmentOptions.Center, true);
            Ui.Fill(emptyText.rectTransform, 12, 12, 12, 12);
            emptyText.color = new Color(1, 1, 1, 0.6f);

            loadButton = Ui.Button("Load", inside, "LOAD", Ui.Green, Load, 18);
            deleteButton = Ui.Button("Delete", inside, "DELETE", Ui.Red, Delete, 18);
            saveButton = Ui.Button("Save", inside, "SAVE", Ui.Grey, Save, 18);
            saveAsButton = Ui.Button("SaveAs", inside, "SAVE AS", Ui.Grey, () => SaveAs(""), 18);
            Place((RectTransform)loadButton.transform, 0, 0.5f, 8, 3, 45, 34, false);
            Place((RectTransform)deleteButton.transform, 0.5f, 1, 3, 8, 45, 34, false);
            Place((RectTransform)saveButton.transform, 0, 0.5f, 8, 3, 7, 34, false);
            Place((RectTransform)saveAsButton.transform, 0.5f, 1, 3, 8, 7, 34, false);

            dropSlot = Ui.Image("DropSlot", content, new Color32(0x60, 0xFF, 0x60, 0x10));
            dropSlot.raycastTarget = false;
            dropSlot.gameObject.SetActive(false);

            (tooltip, tooltipText) = Floating("PresetTooltip", new RectOffset(16, 16, 14, 14), 17);
            tooltipText.alignment = TextAlignmentOptions.TopLeft;
            (ghost, ghostText) = Floating("PresetDrag", new RectOffset(12, 12, 9, 9), 15);

            carrier = Ui.Rect("PresetCarrier", menu);
            carrier.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            carrier.anchorMin = carrier.anchorMax = new Vector2(0.5f, 0.5f);
            carrier.pivot = new Vector2(0, 1);
            Ui.OnTop(carrier, 29001);
            CanvasGroup carrierGroup = carrier.gameObject.AddComponent<CanvasGroup>();
            carrierGroup.blocksRaycasts = false;
        }

        private static void Place(RectTransform rect, float fromX, float toX, float left, float right, float offset, float height, bool top)
        {
            float y = top ? 1 : 0;
            rect.anchorMin = new Vector2(fromX, y);
            rect.anchorMax = new Vector2(toX, y);
            rect.offsetMin = new Vector2(left, top ? -offset - height : offset);
            rect.offsetMax = new Vector2(-right, top ? -offset : offset + height);
        }

        private (RectTransform, TextMeshProUGUI) Floating(string name, RectOffset padding, float textSize)
        {
            (RectTransform box, RectTransform inside) = Ui.Panel(name, menu, Ui.DialogColor);
            box.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            inside.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            box.anchorMin = box.anchorMax = new Vector2(0.5f, 0.5f);
            Ui.Stack<VerticalLayoutGroup>(box, 0, padding);
            ContentSizeFitter fitter = box.gameObject.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            Ui.OnTop(box, 29000);
            CanvasGroup group = box.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = group.interactable = false;
            TextMeshProUGUI text = Ui.Text("Text", box, "", textSize, TextAlignmentOptions.Left, true);
            text.overflowMode = TextOverflowModes.Overflow;
            box.gameObject.SetActive(false);
            return (box, text);
        }

        private void FollowGameLayout()
        {
            RectTransform root = (RectTransform)menu;
            Vector2 topOfInfo = root.InverseTransformPoint(below.TransformPoint(new Vector2(below.rect.xMin, below.rect.yMax)));
            float bottomOfFaction = root.InverseTransformPoint(above.TransformPoint(above.rect.min)).y;
            Vector2 position = topOfInfo + new Vector2(-root.rect.xMin, Gap - root.rect.yMin);
            Vector2 size = new Vector2(below.rect.width, Mathf.Max(260, bottomOfFaction - topOfInfo.y - Gap * 2));
            if (panel.anchoredPosition != position)
                panel.anchoredPosition = position;
            if (panel.sizeDelta != size)
                panel.sizeDelta = size;
        }

        // ---------------------------------------------------------------- list

        private void Update()
        {
            Aircraft aircraft = loadouts.Aircraft;
            if (aircraft != shownAircraft || (aircraft != null) != panel.gameObject.activeSelf)
            {
                shownAircraft = aircraft;
                CancelDrag();
                selection.Clear();
                anchor = null;
                panel.gameObject.SetActive(aircraft != null);
                if (aircraft == null)
                {
                    data = null;
                    Hovered(hovered, false);
                    return;
                }
                data = Plugin.Store.For(aircraft.definition.jsonKey, aircraft.definition.unitName);
                Rebuild();
            }
            if (aircraft == null)
                return;

            FollowGameLayout();
            if (Dragging)
                ScrollWhileDragging();
            SlideRows();
            if (Time.unscaledTime >= nextRefresh)
                RefreshWarnings(); // escalation, rank and stock change while the menu is open
        }

        private void Rebuild()
        {
            Hovered(hovered, false);
            // Rows start from where they were, so the list rearranges itself instead of jumping.
            Dictionary<object, float> previous = new Dictionary<object, float>();
            foreach (PresetRow row in rows)
            {
                Vector3 top = row.Rect.TransformPoint(new Vector2(0, row.Rect.rect.yMax));
                if (row.gameObject.activeSelf)
                    previous[row.Item] = content.InverseTransformPoint(top).y;
                row.gameObject.SetActive(false);
                Destroy(row.gameObject);
            }
            rows.Clear();

            foreach (Category category in data.categories)
                AddRows(category, 0);
            if (data.uncategorized.presets.Count > 0)
                AddRows(data.uncategorized, 0);

            // Don't leave anything selected that can't be seen, or DELETE could remove it by surprise.
            selection.RemoveWhere(item => rows.All(r => r.Item != item));
            if (!selection.Contains(anchor))
                anchor = null;

            emptyText.text = rows.Count == 0
                ? $"No presets for the {Ui.Plain(data.aircraftName)} yet.\n\nSet up a loadout and press SAVE AS."
                : "";
            shown = rows.ToList();
            ArrangeRows();
            foreach (PresetRow row in rows)
                SetTop(row, previous.TryGetValue(row.Item, out float y) ? y : row.targetY);
            RefreshWarnings();
            Repaint();
        }

        private void AddRows(Category category, int depth)
        {
            rows.Add(MakeHeading(category, depth));
            if (category.collapsed)
                return;
            foreach (Preset preset in category.presets)
                rows.Add(MakePreset(category, preset, depth + 1));
            foreach (Category child in category.children)
                AddRows(child, depth + 1);
        }

        /// <summary>Works out where each row belongs, leaving a gap for whatever is being dragged.</summary>
        private void ArrangeRows()
        {
            float y = 0;
            for (int i = 0; i <= shown.Count; i++)
            {
                if (Dragging && i == gapRow)
                {
                    float left = Mathf.Min(gapDepth, MaxIndents) * Indent;
                    PlaceInList(dropSlot.rectTransform, left, carriedHeight);
                    dropSlot.rectTransform.anchoredPosition = new Vector2(left / 2, y);
                    y -= carriedHeight + Spacing;
                }
                if (i == shown.Count)
                    break;
                shown[i].targetY = y;
                y -= shown[i].height + Spacing;
            }
            content.sizeDelta = new Vector2(content.sizeDelta.x, Mathf.Max(0, -y - Spacing));
        }

        private void SlideRows()
        {
            float step = 1f - Mathf.Exp(-SlideSpeed * Time.unscaledDeltaTime);
            foreach (PresetRow row in shown)
            {
                float y = row.Rect.anchoredPosition.y;
                if (y != row.targetY)
                    SetTop(row, Mathf.Abs(y - row.targetY) < 0.5f ? row.targetY : Mathf.Lerp(y, row.targetY, step));
            }
        }

        private static void SetTop(PresetRow row, float y) =>
            row.Rect.anchoredPosition = new Vector2(row.Rect.anchoredPosition.x, y);

        private static void PlaceInList(RectTransform rect, float left, float height)
        {
            rect.anchorMin = new Vector2(0, 1);
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(0.5f, 1);
            rect.sizeDelta = new Vector2(-left, height);
            rect.anchoredPosition = new Vector2(left / 2, 0);
        }

        private PresetRow MakeRow(string name, Category category, Preset preset, int depth, float height)
        {
            Image background = Ui.Image(name, content, Color.white);
            PlaceInList(background.rectTransform, Mathf.Min(depth, MaxIndents) * Indent, height);
            PresetRow row = background.gameObject.AddComponent<PresetRow>();
            row.panel = this;
            row.category = category;
            row.preset = preset;
            row.background = background;
            row.depth = depth;
            row.height = height;

            // A line down the side for each open category this row is inside.
            for (int i = 0; i < Mathf.Min(depth, MaxIndents); i++)
            {
                Image guide = Ui.Image("Guide", row.transform, Ui.GuideColor);
                guide.sprite = null;
                guide.raycastTarget = false;
                RectTransform rect = guide.rectTransform;
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = new Vector2(0, 1);
                rect.pivot = new Vector2(0, 0);
                rect.sizeDelta = new Vector2(2, Spacing);
                rect.anchoredPosition = new Vector2(-(i + 1) * Indent + 4, 0);
            }
            return row;
        }

        private PresetRow MakeHeading(Category category, int depth)
        {
            PresetRow row = MakeRow("Category", category, null, depth, 30);
            row.label = Ui.Text("Label", row.transform, "", 17);
            row.label.richText = false;
            Ui.Fill(row.label.rectTransform, 30, 0, 30, 0);

            if (!category.IsEmpty)
            {
                Button toggle = Ui.Button("Collapse", row.transform, "", Color.clear, () => ToggleCollapsed(category));
                RectTransform area = (RectTransform)toggle.transform;
                area.anchorMin = new Vector2(1, 0);
                area.anchorMax = Vector2.one;
                area.pivot = new Vector2(1, 0.5f);
                area.sizeDelta = new Vector2(30, 0);
                Image arrow = Ui.Triangle("Arrow", area, Color.white);
                arrow.rectTransform.sizeDelta = new Vector2(14, 11);
                row.arrow = arrow.gameObject;
            }
            row.StyleHeading(category.collapsed);
            return row;
        }

        private PresetRow MakePreset(Category category, Preset preset, int depth)
        {
            PresetRow row = MakeRow("Preset", category, preset, depth, 34);
            TextMeshProUGUI label = row.label = Ui.Text("Label", row.transform, "", 18, TextAlignmentOptions.Left);
            label.richText = false;
            label.enableAutoSizing = true;
            label.fontSizeMin = 13;
            label.fontSizeMax = 18;
            label.text = preset.name;
            Ui.Fill(label.rectTransform, 12, 0, 34, 0);

            row.warning = Ui.Triangle("Warning", row.transform, Ui.Amber);
            RectTransform icon = row.warning.rectTransform;
            icon.anchorMin = icon.anchorMax = icon.pivot = new Vector2(1, 0.5f);
            icon.anchoredPosition = new Vector2(-8, 0);
            icon.sizeDelta = new Vector2(22, 20);
            TextMeshProUGUI mark = Ui.Text("Mark", icon, "!", 15);
            mark.color = Color.black;
            mark.fontStyle = FontStyles.Bold;
            mark.overflowMode = TextOverflowModes.Overflow;
            Ui.Fill(mark.rectTransform, 0, -1, 0, 3);
            return row;
        }
        private void RefreshWarnings()
        {
            nextRefresh = Time.unscaledTime + RefreshInterval;
            foreach (PresetRow row in rows)
            {
                if (!row.IsHeading)
                    row.warning.gameObject.SetActive(loadouts.Resolve(row.preset).issues.Count > 0);
            }
            if (hovered != null)
                ShowTooltip(hovered);
        }

        private void Repaint()
        {
            foreach (PresetRow row in rows)
                row.Paint(selection.Contains(row.Item), Dragging && row.IsHeading && row.category == highlighted);
            bool onePreset = selection.Count == 1 && selection.First() is Preset;
            SetEnabled(loadButton, onePreset);
            SetEnabled(saveButton, onePreset);
            SetEnabled(deleteButton, selection.Count > 0);
        }

        private static void SetEnabled(Button button, bool enabled)
        {
            button.interactable = enabled;
            button.GetComponentInChildren<TMP_Text>().alpha = enabled ? 1f : 0.2f;
        }

        private void SaveChanges()
        {
            Rebuild();
            string problem = Plugin.Store.Save();
            if (problem != null)
                Dialog.Message(menu, "COULD NOT SAVE", problem);
        }

        private void ToggleCollapsed(Category category)
        {
            category.collapsed = !category.collapsed;
            SaveChanges();
        }

        // ---------------------------------------------------------------- selection

        public void Clicked(PresetRow row)
        {
            bool control = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
            bool shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            Click(row, control, shift);
        }

        public void Click(PresetRow row, bool control, bool shift)
        {
            if (row.IsFixed)
            {
                if (!control && !shift)
                    ClearSelection();
                return;
            }

            bool again = lastClicked == row.Item && Time.unscaledTime - lastClickTime < DoubleClickTime;
            lastClicked = row.Item;
            lastClickTime = Time.unscaledTime;

            int from = rows.FindIndex(r => r.Item == anchor);
            if (shift && from >= 0)
            {
                if (!control)
                    selection.Clear();
                int to = rows.IndexOf(row);
                for (int i = Mathf.Min(from, to); i <= Mathf.Max(from, to); i++)
                {
                    if (!rows[i].IsFixed)
                        selection.Add(rows[i].Item);
                }
            }
            else if (control)
            {
                if (!selection.Remove(row.Item))
                    selection.Add(row.Item);
                anchor = row.Item;
            }
            else
            {
                Select(row.Item);
                if (again)
                {
                    lastClicked = null;
                    Rename(row);
                }
            }
            Repaint();
        }

        public void ClearSelection()
        {
            selection.Clear();
            anchor = null;
            Repaint();
        }

        private void Select(object item)
        {
            selection.Clear();
            selection.Add(item);
            anchor = item;
        }

        // In list order, whatever order they were clicked in.
        private List<Preset> SelectedPresets => data.AllPresets.Where(selection.Contains).ToList();
        private List<Category> SelectedCategories => data.AllCategories.Where(selection.Contains).ToList();

        // ---------------------------------------------------------------- buttons

        private void SaveAs(string initialName)
        {
            Dialog dialog = Dialog.AskName(menu, "SAVE LOADOUT AS", "Name this preset:", initialName);
            dialog.AddButton("SAVE", Ui.Green, () =>
            {
                string name = dialog.EnteredName;
                if (name.Length == 0)
                {
                    dialog.ShowError("Enter a name.");
                    return false;
                }
                Preset existing = data.FindPreset(name);
                if (existing == null)
                {
                    Preset preset = loadouts.Capture(name);
                    Category category = CategoryForNewPreset();
                    data.Reveal(category);
                    category.presets.Add(preset);
                    Select(preset);
                    SaveChanges();
                    ScrollTo(preset);
                    return true;
                }
                Dialog.Confirm(menu, "NAME ALREADY IN USE",
                    $"There is already a preset called \"{Ui.Plain(existing.name)}\". Overwrite it with your current loadout?",
                    "OVERWRITE", Ui.Red, () => Overwrite(existing), () => SaveAs(name));
                return false;
            }, true);
        }

        private Category CategoryForNewPreset()
        {
            switch (selection.Count == 1 ? selection.First() : null)
            {
                case Category category:
                    return category;
                case Preset preset:
                    return data.CategoryOf(preset);
                default:
                    return data.uncategorized;
            }
        }

        private void Save()
        {
            Preset preset = SelectedPresets.Single();
            string message = $"Overwrite \"{Ui.Plain(preset.name)}\" with your current loadout?";
            // Easy to do by accident: load a preset without its missing items, then save over the original.
            if (loadouts.Resolve(preset).issues.Count > 0)
                message += "\n\n" + Ui.Colored("It includes equipment that isn't available right now. Saving over it will remove that equipment from the preset for good.", Ui.Amber);
            Dialog.Confirm(menu, "OVERWRITE PRESET", message, "OVERWRITE", Ui.Red, () => Overwrite(preset));
        }

        private void Overwrite(Preset preset)
        {
            Preset current = loadouts.Capture(preset.name);
            preset.items = current.items;
            preset.fuel = current.fuel;
            preset.value = current.value;
            preset.livery = current.livery;
            data.Reveal(data.CategoryOf(preset));
            Select(preset);
            SaveChanges();
            ScrollTo(preset);
        }

        private void Load()
        {
            Preset preset = SelectedPresets.Single();
            ResolvedPreset result = loadouts.Apply(preset);
            if (result.issues.Count > 0)
                Dialog.Message(menu, "LOADED WITH CHANGES", DescribeIssues(preset, result.issues));
        }

        public static string DescribeIssues(Preset preset, List<Issue> issues)
        {
            const int maxLines = 14;
            StringBuilder text = new StringBuilder();
            text.Append($"Part of \"{Ui.Plain(preset.name)}\" couldn't be loaded. Everything else was equipped.\n");
            int lines = 0;
            foreach ((Problem problem, string heading) in new[]
                     {
                         (Problem.Missing, "MISSING - usually from a mod that is disabled or removed"),
                         (Problem.Restricted, "RESTRICTED BY THIS MISSION"),
                         (Problem.Unavailable, "NOT AVAILABLE RIGHT NOW")
                     })
            {
                List<Issue> matching = issues.Where(i => i.problem == problem).ToList();
                if (matching.Count == 0 || lines >= maxLines)
                    continue;
                text.Append('\n').Append(Ui.Colored(heading, Ui.Amber)).Append('\n');
                foreach (Issue issue in matching.Take(maxLines - lines))
                    text.Append($"  {Ui.Plain(issue.item)}: {Ui.Plain(issue.reason)}\n");
                lines += matching.Count;
            }
            if (lines < issues.Count || lines > maxLines)
                text.Append($"\n...and {issues.Count - Mathf.Min(maxLines, issues.Count)} more.\n");
            text.Append("\nThe preset itself hasn't been changed.");
            return text.ToString();
        }

        private void Delete()
        {
            List<Preset> presets = SelectedPresets;
            List<Category> categories = SelectedCategories;
            StringBuilder message = new StringBuilder();
            if (presets.Count > 0)
                message.Append($"Delete {Names(presets.Select(p => p.name), "preset", "presets")}? This can't be undone.\n");
            if (categories.Count > 0)
            {
                message.Append($"Delete {Names(categories.Select(c => c.name), "category", "categories")}?\n");
                int kept = categories.SelectMany(c => c.presets).Except(presets).Count();
                if (kept > 0)
                    message.Append($"\nThe {(kept == 1 ? "preset" : $"{kept} presets")} directly inside will be moved to Uncategorized.");
                int promoted = categories.SelectMany(c => c.children).Except(categories).Count();
                if (promoted > 0)
                    message.Append($"\nThe {(promoted == 1 ? "category" : $"{promoted} categories")} inside will move up a level, with contents.");
            }
            Dialog.Confirm(menu, "DELETE", message.ToString().TrimEnd('\n'), "DELETE", Ui.Red, () =>
            {
                data.Delete(presets, categories);
                SaveChanges();
            });
        }

        private static string Names(IEnumerable<string> names, string singular, string plural)
        {
            const int maxNames = 6;
            List<string> all = names.ToList();
            string list = string.Join(", ", all.Take(maxNames).Select(n => $"\"{Ui.Plain(n)}\""));
            if (all.Count > maxNames)
                list += $" and {all.Count - maxNames} more";
            return all.Count == 1 ? $"the {singular} {list}" : $"{all.Count} {plural} ({list})";
        }

        private void NewCategory()
        {
            List<Preset> moving = SelectedPresets;
            List<Category> selected = SelectedCategories;
            Category parent = moving.Count == 0 && selected.Count == 1 ? selected[0] : null;
            Dialog dialog = Dialog.AskName(menu, "NEW CATEGORY",
                parent == null ? "Name this category:" : $"Name this category. It can go inside \"{Ui.Plain(parent.name)}\" or at the top level:", "");

            bool Make(Category inside, bool move)
            {
                string name = dialog.EnteredName;
                string problem = CategoryNameProblem(name, inside, null);
                if (problem != null)
                {
                    dialog.ShowError(problem);
                    return false;
                }
                Category category = new Category { name = name };
                data.ChildrenOf(inside).Add(category);
                data.Reveal(inside);
                if (move)
                    data.MovePresets(moving, category, 0);
                else
                    Select(category);
                SaveChanges();
                ScrollTo(category);
                return true;
            }

            if (moving.Count > 0)
                dialog.AddButton(moving.Count == 1 ? "CREATE + MOVE 1" : $"CREATE + MOVE {moving.Count}", Ui.Grey, () => Make(null, true));
            if (parent != null)
                dialog.AddButton("CREATE INSIDE", Ui.Grey, () => Make(parent, false));
            dialog.AddButton("CREATE", Ui.Green, () => Make(null, false), true);
        }

        private string CategoryNameProblem(string name, Category parent, Category renaming)
        {
            if (name.Length == 0)
                return "Enter a name.";
            if (name.Equals("Uncategorized", System.StringComparison.OrdinalIgnoreCase))
                return "That name is reserved.";
            Category existing = data.FindCategory(name, parent);
            return existing != null && existing != renaming ? "There is already a category with that name there." : null;
        }

        private void Rename(PresetRow row)
        {
            Category category = row.category;
            Preset preset = row.preset;
            Dialog dialog = Dialog.AskName(menu, row.IsHeading ? "RENAME CATEGORY" : "RENAME PRESET", "New name:",
                row.IsHeading ? category.name : preset.name);
            dialog.AddButton("RENAME", Ui.Green, () =>
            {
                string name = dialog.EnteredName;
                string problem;
                if (preset == null)
                    problem = CategoryNameProblem(name, data.ParentOf(category), category);
                else if (name.Length == 0)
                    problem = "Enter a name.";
                else
                    problem = data.FindPreset(name) is Preset other && other != preset ? "There is already a preset with that name." : null;
                if (problem != null)
                {
                    dialog.ShowError(problem);
                    return false;
                }
                if (preset == null)
                    category.name = name;
                else
                    preset.name = name;
                SaveChanges();
                return true;
            }, true);
        }

        private void ScrollTo(object item)
        {
            PresetRow row = rows.Find(r => r.Item == item);
            if (row == null)
                return;
            float top = -row.targetY;
            float bottom = top + row.height;
            float view = scroll.viewport.rect.height;
            float current = content.anchoredPosition.y;
            if (top < current)
                current = top;
            else if (bottom > current + view)
                current = bottom - view;
            content.anchoredPosition = new Vector2(content.anchoredPosition.x, current);
        }

        // ---------------------------------------------------------------- tooltip

        public void Hovered(PresetRow row, bool entered)
        {
            if (entered)
                hovered = row;
            else if (hovered == row)
                hovered = null;

            if (row != null && rows.Contains(row))
                row.Paint(selection.Contains(row.Item), false);
            if (hovered == null || hovered.IsHeading || Dragging)
                tooltip.gameObject.SetActive(false);
            else
                ShowTooltip(hovered);
        }

        private void ShowTooltip(PresetRow row)
        {
            if (row.IsHeading || Dragging)
                return;
            tooltipText.text = Describe(row.preset, loadouts.Resolve(row.preset));
            Ui.Size(tooltipText, width: Mathf.Min(440, tooltipText.GetPreferredValues(tooltipText.text, 10000, 10000).x + 1));
            tooltip.gameObject.SetActive(true);
            tooltip.SetAsLastSibling();
            LayoutRebuilder.ForceRebuildLayoutImmediate(tooltip);

            // To the left of the panel, level with the preset, and never off the screen.
            RectTransform root = (RectTransform)menu;
            Vector2 left = root.InverseTransformPoint(panel.TransformPoint(panel.rect.min));
            float top = root.InverseTransformPoint(row.Rect.TransformPoint(row.Rect.rect.max)).y;
            float height = tooltip.rect.height;
            tooltip.pivot = Vector2.one;
            tooltip.localPosition = new Vector2(left.x - Gap, Mathf.Clamp(top, root.rect.yMin + height, root.rect.yMax));
        }

        public static string Describe(Preset preset, ResolvedPreset resolved)
        {
            StringBuilder text = new StringBuilder();
            text.Append($"<size=20>{Ui.Plain(preset.name)}</size>\n\n");
            foreach ((string name, int quantity, Problem? problem) in resolved.summary)
            {
                string line = Ui.Plain(LoadoutMenu.Quantity(name, quantity));
                switch (problem)
                {
                    case Problem.Missing:
                        line = Ui.Colored(line + " - missing", new Color32(0xFF, 0x40, 0x40, 0xFF));
                        break;
                    case Problem.Restricted:
                        line = Ui.Colored(line + " - restricted by mission", Ui.Amber);
                        break;
                    case Problem.Unavailable:
                        line = Ui.Colored(line + " - unavailable", Ui.Amber);
                        break;
                }
                text.Append(line).Append('\n');
            }
            if (resolved.summary.Count == 0)
                text.Append("No weapons\n");

            text.Append($"\nValue: {UnitConverter.ValueReading(preset.value)}");
            if (resolved.summary.Any(s => s.problem != null))
                text.Append(" with everything fitted");
            text.Append($"\nFuel: {preset.fuel * 100f:F0}%");
            if (preset.livery != null)
            {
                string livery = $"\nLivery: {Ui.Plain(preset.livery.label)}";
                if (resolved.liveryNote != null)
                    livery += $" ({resolved.liveryNote})";
                else if (resolved.livery < 0)
                    livery = Ui.Colored(livery + " - missing", new Color32(0xFF, 0x40, 0x40, 0xFF));
                text.Append(livery);
            }
            return text.ToString();
        }

        // ---------------------------------------------------------------- dragging

        // The dragged boxes themselves are lifted out of the list and carried by the pointer, while the rest
        // of the list opens a gap where they would land.

        public void BeginDrag(PresetRow grabbed, PointerEventData eventData)
        {
            if (!selection.Contains(grabbed.Item))
                Select(grabbed.Item);
            // A mixed selection moves only the kind that was grabbed.
            List<PresetRow> lifted;
            if (grabbed.IsHeading)
            {
                // A category brings its contents along, so anything selected inside another selected one is already coming.
                List<Category> all = SelectedCategories;
                draggedCategories = all.Where(c => !all.Any(o => o != c && IsInside(c, o))).ToList();
                if (!draggedCategories.Contains(grabbed.category))
                    grabbed = rows.Find(r => r.IsHeading && draggedCategories.Contains(r.category) && IsInside(grabbed.category, r.category));
                lifted = rows.Where(r => r.IsHeading && draggedCategories.Contains(r.category)).ToList();
                shown = rows.Where(r => !draggedCategories.Any(c => IsInside(r.category, c))).ToList();
            }
            else
            {
                draggedPresets = SelectedPresets;
                lifted = rows.Where(r => !r.IsHeading && draggedPresets.Contains(r.preset)).ToList();
                shown = rows.Except(lifted).ToList();
            }
            tooltip.gameObject.SetActive(false);

            // Until the pointer goes somewhere else, dropping puts things back where they came from.
            gapRow = rows.TakeWhile(r => r != grabbed).Count(shown.Contains);
            gapDepth = grabbed.depth;
            gap = grabbed.IsHeading
                ? new Drop { category = data.ParentOf(grabbed.category), index = data.ChildrenOf(data.ParentOf(grabbed.category)).IndexOf(grabbed.category) }
                : new Drop { category = grabbed.category, index = grabbed.category.presets.IndexOf(grabbed.preset) };
            drop = gap;
            highlighted = null;
            leftHome = false;

            Lift(lifted, grabbed, eventData);
            ArrangeRows();
            dropSlot.gameObject.SetActive(true);
            ghost.gameObject.SetActive(true);
            Drag(eventData);
        }

        private void Lift(List<PresetRow> lifted, PresetRow grabbed, PointerEventData eventData)
        {
            Vector3 grabbedCorner = menu.InverseTransformPoint(grabbed.Rect.TransformPoint(new Vector2(grabbed.Rect.rect.xMin, grabbed.Rect.rect.yMax)));
            RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)menu, eventData.pressPosition, eventData.pressEventCamera, out Vector2 pointer);

            List<PresetRow> carried = lifted.Take(MaxCarried).ToList();
            if (!carried.Contains(grabbed))
                carried[carried.Count - 1] = grabbed;
            uncarried = lifted.Count - carried.Count;
            float width = grabbed.Rect.rect.width;
            float y = 0, grabbedY = 0;
            foreach (PresetRow row in rows)
            {
                if (!carried.Contains(row))
                {
                    if (!shown.Contains(row))
                        row.gameObject.SetActive(false); // inside a dragged category, or one box too many
                    continue;
                }
                if (row == grabbed)
                    grabbedY = y;
                if (row.IsHeading)
                    row.StyleHeading(true);
                foreach (Transform child in row.transform)
                {
                    if (child.name == "Guide")
                        child.gameObject.SetActive(false);
                }
                // Moved rather than copied: the event system keeps sending the drag to the object that was grabbed.
                row.transform.SetParent(carrier, false);
                row.Rect.anchorMin = row.Rect.anchorMax = row.Rect.pivot = new Vector2(0, 1);
                row.Rect.sizeDelta = new Vector2(width, row.height);
                row.Rect.anchoredPosition = new Vector2(0, y);
                y -= row.height + Spacing;
            }
            carriedHeight = -y - Spacing;
            grabbedLeft = Mathf.Min(grabbed.depth, MaxIndents) * Indent;
            carrier.sizeDelta = new Vector2(width, carriedHeight);
            grabOffset = (Vector2)grabbedCorner - pointer - new Vector2(0, grabbedY);
        }

        public void Drag(PointerEventData eventData)
        {
            if (!Dragging)
                return;
            dragPosition = eventData.position;
            UpdateDrop(eventData.pressEventCamera);
        }

        private static readonly Color InsideColor = new Color32(0x30, 0x90, 0x40, 0xFF);
        private static readonly Color TopLevelColor = new Color32(0x30, 0x68, 0xB0, 0xFF);

        /// <summary>
        /// Makes the carried boxes look the way they will once dropped: indented to the right level, and green
        /// inside a category or blue at the top level.
        /// </summary>
        private void ShapeCarried()
        {
            float left = Mathf.Min(gapDepth, MaxIndents) * Indent;
            Color color = drop.category == null ? TopLevelColor : InsideColor;
            foreach (PresetRow row in rows)
            {
                if (row.transform.parent != carrier)
                    continue;
                row.Rect.sizeDelta = new Vector2(content.rect.width - left, row.height);
                row.Rect.anchoredPosition = new Vector2(left - grabbedLeft, row.Rect.anchoredPosition.y);
                row.carriedColor = color;
            }
            dropSlot.color = new Color(color.r, color.g, color.b, 0.35f);
        }

        public void EndDrag(PointerEventData eventData)
        {
            if (!Dragging)
                return;
            Drag(eventData);
            List<Preset> presets = draggedPresets;
            List<Category> categories = draggedCategories;
            CancelDrag();
            if (presets != null)
                data.MovePresets(presets, drop.category, drop.index);
            else
                data.MoveCategories(categories, drop.category, drop.index);
            SaveChanges();
        }

        /// <summary>Stops dragging. The list needs rebuilding afterwards, to take back the carried rows.</summary>
        private void CancelDrag()
        {
            draggedPresets = null;
            draggedCategories = null;
            highlighted = null;
            ghost.gameObject.SetActive(false);
            dropSlot.gameObject.SetActive(false);
        }

        private bool IsInside(Category category, Category ancestor)
        {
            for (; category != null; category = data.ParentOf(category))
            {
                if (category == ancestor)
                    return true;
            }
            return false;
        }

        private void UpdateDrop(Camera camera)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(content, dragPosition, camera, out Vector2 point);
            bool overPanel = RectTransformUtility.RectangleContainsScreenPoint(panel, dragPosition, camera);
            // Opening the gap somewhere else moves rows under the pointer, so look again until it settles.
            for (int i = 0; i < 4; i++)
            {
                (int, Drop) before = (gapRow, drop);
                FindDrop(point.y, overPanel);
                ArrangeRows();
                if (before.Equals((gapRow, drop)))
                    break;
            }
            if (draggedCategories != null)
                ShapeCarried();
            Repaint();

            RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)menu, dragPosition, camera, out Vector2 pointer);
            carrier.localPosition = pointer + grabOffset;
            carrier.SetAsLastSibling();

            string where = drop.category == null ? "Top level"
                : IsUncategorized(drop.category) ? "Uncategorized"
                : "Inside " + string.Join(" / ", PathTo(drop.category));
            ghostText.text = (uncarried > 0 ? $"and {uncarried} more\n" : "")
                + Ui.Colored(Ui.Plain(where), drop.category == null ? new Color32(0x90, 0xC8, 0xFF, 0xFF) : new Color32(0x80, 0xFF, 0x80, 0xFF));
            Ui.Size(ghostText, width: Mathf.Min(320, ghostText.GetPreferredValues(ghostText.text, 10000, 10000).x + 1));
            ghost.pivot = Vector2.one;
            // Left of the boxes, so it doesn't cover the list.
            ghost.localPosition = carrier.localPosition + new Vector3(-Gap, 0);
        }

        private IEnumerable<string> PathTo(Category category)
        {
            List<string> path = new List<string>();
            for (; category != null; category = data.ParentOf(category))
                path.Insert(0, category.name);
            return path;
        }

        /// <summary>
        /// Decides what dropping at this height would do. Works from where rows belong, not where they have slid to
        /// so far, and changes nothing while the pointer is in the gap, so the list never flickers between two answers.
        /// </summary>
        private void FindDrop(float y, bool overPanel)
        {
            highlighted = null;
            int hit = shown.FindIndex(r => y > r.targetY - r.height - Spacing);
            if (!overPanel || hit < 0 && (gapRow < shown.Count || y < -content.sizeDelta.y))
            {
                DropAtEnd();
                return;
            }
            // The first row whose bottom is below the pointer: if its top is too, the pointer is in the gap above it.
            if (hit < 0 || y > shown[hit].targetY && hit == gapRow)
            {
                if (draggedCategories != null && leftHome)
                {
                    // The gap has just opened under the pointer: hold on to the choice that opened it for a moment,
                    // or it would change before it could be seen.
                    if (Mathf.Abs(y - openedAt) < HoldDistance)
                    {
                        highlighted = drop.category;
                        return;
                    }
                    float gapTop = gapRow == 0 ? 0 : shown[gapRow - 1].targetY - shown[gapRow - 1].height - Spacing;
                    ChooseLevel(gapRow, Mathf.Clamp01((gapTop - y) / carriedHeight));
                    return;
                }
                drop = gap;
                return;
            }

            leftHome = true;
            PresetRow row = shown[hit];
            float into = Mathf.Clamp01((row.targetY - y) / row.height);
            if (draggedPresets != null)
                DropPresetOn(hit, row, into);
            else
            {
                openedAt = y;
                DropCategoryOn(hit, row, into);
            }
        }

        // Presets dragged away from every category lose theirs; categories go to the top level.
        private void DropAtEnd()
        {
            leftHome = true;
            if (draggedPresets != null)
            {
                OpenGap(shown.Count, 1, data.uncategorized, data.uncategorized.presets.Count);
                highlighted = data.uncategorized;
                return;
            }
            int end = shown.FindIndex(r => IsUncategorized(r.category));
            OpenGap(end < 0 ? shown.Count : end, 0, null, data.categories.Count);
        }
        private void DropPresetOn(int hit, PresetRow row, float into)
        {
            if (!row.IsHeading)
            {
                int after = into > 0.5f ? 1 : 0;
                OpenGap(hit + after, row.depth, row.category, row.category.presets.IndexOf(row.preset) + after);
                return;
            }
            PresetRow above = hit > 0 ? shown[hit - 1] : null;
            if (into < 0.35f && above != null && !above.IsHeading)
                OpenGap(hit, above.depth, above.category, above.category.presets.IndexOf(above.preset) + 1);
            else if (row.category.collapsed || row.category.IsEmpty)
                DropInto(row.category, row.category.presets.Count);
            else
                OpenGap(hit + 1, row.depth + 1, row.category, 0);
        }

        /// <summary>
        /// Going down over a heading gives: above it, inside it, then (from the gap that opens underneath) after it.
        /// </summary>
        private void DropCategoryOn(int hit, PresetRow row, float into)
        {
            if (IsUncategorized(row.category))
            {
                DropAtEnd();
                return;
            }
            if (row.IsHeading && into < 1f / 3f)
            {
                ChooseLevel(hit, 1f);
                return;
            }
            // Categories are listed after the presets beside them, so the first place inside is below those.
            int last = shown.FindLastIndex(r => r.category == row.category);
            ChooseLevel(last + 1, 0f);
        }

        /// <summary>
        /// The space below a category can belong to it, to the category around it, and so on out to whatever comes
        /// next. The top of the gap means the innermost of those and the bottom means the outermost.
        /// </summary>
        private void ChooseLevel(int boundary, float into)
        {
            PresetRow above = boundary > 0 ? shown[boundary - 1] : null;
            PresetRow below = boundary < shown.Count && !IsUncategorized(shown[boundary].category) ? shown[boundary] : null;
            Category outermost = below == null ? null : data.ParentOf(below.category);

            List<(Category parent, int index, int depth)> levels = new List<(Category, int, int)>();
            Category inner = above?.category;
            Category previous = null; // the child of `inner` that this place comes after
            int depth = above == null ? 0 : above.IsHeading ? above.depth + 1 : above.depth;
            while (true)
            {
                List<Category> siblings = data.ChildrenOf(inner);
                int index = previous != null ? siblings.IndexOf(previous) + 1
                    : below != null && inner == outermost ? siblings.IndexOf(below.category)
                    : siblings.Count;
                levels.Add((inner, index, depth));
                if (inner == outermost)
                    break;
                previous = inner;
                inner = data.ParentOf(inner);
                depth--;
            }

            (Category parent, int at, int level) = levels[Mathf.Min((int)(into * levels.Count), levels.Count - 1)];
            OpenGap(boundary, level, parent, at);
            highlighted = parent;
        }
        private void OpenGap(int row, int depth, Category category, int index)
        {
            gapRow = row;
            gapDepth = depth;
            gap = drop = new Drop { category = category, index = index };
        }

        /// <summary>For a category with nothing showing: light it up, and leave the gap where it is so nothing shifts.</summary>
        private void DropInto(Category category, int index)
        {
            drop = new Drop { category = category, index = index };
            highlighted = category;
        }
        private void ScrollWhileDragging()
        {
            const float edge = 40f, speed = 500f;
            Canvas canvas = panel.GetComponentInParent<Canvas>().rootCanvas;
            Camera camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            if (!RectTransformUtility.RectangleContainsScreenPoint(panel, dragPosition, camera))
                return;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(scroll.viewport, dragPosition, camera, out Vector2 point);
            float direction = point.y > scroll.viewport.rect.yMax - edge ? -1 : point.y < scroll.viewport.rect.yMin + edge ? 1 : 0;
            float furthest = Mathf.Max(0, content.rect.height - scroll.viewport.rect.height);
            float current = content.anchoredPosition.y;
            float moved = Mathf.Clamp(current + direction * speed * Time.unscaledDeltaTime, 0, furthest);
            if (Mathf.Approximately(moved, current))
                return;
            content.anchoredPosition = new Vector2(content.anchoredPosition.x, moved);
            UpdateDrop(camera);
        }
    }
}