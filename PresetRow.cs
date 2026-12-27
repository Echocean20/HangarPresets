using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace HangarPresets
{
    /// <summary>One line in the list: a category heading or a preset.</summary>
    public class PresetRow : MonoBehaviour, IPointerClickHandler, IPointerEnterHandler, IPointerExitHandler,
        IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        public PresetPanel panel;
        public Category category;
        /// <summary>Null on a category heading.</summary>
        public Preset preset;
        public Image background;
        public Image warning;
        public TextMeshProUGUI label;
        public GameObject arrow;
        /// <summary>How many categories this is inside.</summary>
        public int depth;
        public float height;
        /// <summary>While being carried: the colour that says where it would land.</summary>
        public Color? carriedColor;
        /// <summary>Where the top of the row belongs in the list. The row slides there.</summary>
        public float targetY;

        public bool IsHeading => preset == null;
        /// <summary>The "Uncategorized" heading is only a label: it can't be selected, renamed, moved or deleted.</summary>
        public bool IsFixed => IsHeading && panel.IsUncategorized(category);
        public object Item => IsHeading ? (object)category : preset;
        public RectTransform Rect => (RectTransform)transform;

        private bool hovered;
        private bool closed;

        /// <summary>Closed and empty headings are dark and dim; open ones are bright, with their contents indented below.</summary>
        public void StyleHeading(bool close)
        {
            closed = close || category.IsEmpty;
            label.text = IsFixed ? "Uncategorized" : category.name;
            if (close && !category.IsEmpty)
                label.text += $" ({category.WithDescendants().Sum(c => c.presets.Count)})";
            label.alpha = closed ? 0.55f : 1f;
            label.fontStyle = closed ? FontStyles.Normal : FontStyles.Bold;
            if (arrow == null)
                return;
            arrow.transform.localEulerAngles = new Vector3(0, 0, closed ? 180 : 0);
            arrow.GetComponent<Image>().color = new Color(1, 1, 1, closed ? 0.55f : 1f);
        }

        public void Paint(bool selected, bool dropTarget)
        {
            Color color = !IsHeading ? Ui.RowColor : closed ? Ui.ClosedHeadingColor : Ui.OpenHeadingColor;
            if (selected)
                color = carriedColor ?? Ui.Green;
            else if (dropTarget)
                color = new Color32(0x40, 0xBF, 0x40, 0x70);
            if (hovered && !IsFixed)
                color = Color.Lerp(color, new Color(1, 1, 1, Mathf.Max(color.a, 0.4f)), 0.2f);
            background.color = color;
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (eventData.button == PointerEventData.InputButton.Left && !eventData.dragging)
                panel.Clicked(this);
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            hovered = true;
            panel.Hovered(this, true);
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            hovered = false;
            panel.Hovered(this, false);
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            if (eventData.button == PointerEventData.InputButton.Left && !IsFixed)
                panel.BeginDrag(this, eventData);
        }

        public void OnDrag(PointerEventData eventData) => panel.Drag(eventData);

        public void OnEndDrag(PointerEventData eventData) => panel.EndDrag(eventData);
    }

    /// <summary>Clicking the empty part of the list clears the selection.</summary>
    public class EmptySpace : MonoBehaviour, IPointerClickHandler
    {
        public PresetPanel panel;

        public void OnPointerClick(PointerEventData eventData) => panel.ClearSelection();
    }
}