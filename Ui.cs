using System;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace HangarPresets
{
    /// <summary>Builds UI out of the sprites, font and colours the aircraft selection menu already uses.</summary>
    public static class Ui
    {
        public static readonly Color PanelColor = new Color32(0x0C, 0x15, 0x1F, 0xCC);
        public static readonly Color DialogColor = new Color32(0x0C, 0x15, 0x1F, 0xF5);
        public static readonly Color FrameColor = new Color32(0x80, 0x80, 0x80, 0x80);
        public static readonly Color Green = new Color32(0x40, 0x80, 0x40, 0xFF);
        public static readonly Color Red = new Color32(0x80, 0x18, 0x18, 0xFF);
        public static readonly Color Grey = new Color32(0x4C, 0x60, 0x74, 0xFF);
        public static readonly Color RowColor = new Color32(0x00, 0x00, 0x00, 0x94);
        public static readonly Color OpenHeadingColor = new Color32(0xA0, 0xC0, 0xE0, 0x48);
        public static readonly Color ClosedHeadingColor = new Color32(0xA0, 0xC0, 0xE0, 0x12);
        public static readonly Color GuideColor = new Color32(0xA0, 0xC0, 0xE0, 0x90);
        public static readonly Color Amber = new Color32(0xFF, 0xB8, 0x30, 0xFF);

        private static Sprite frameSprite;
        private static Sprite buttonSprite;
        private static TMP_FontAsset font;
        private static Material fontMaterial;
        private static Sprite triangle;

        public static void TakeStyleFrom(Image frame, Image button, TMP_Text text)
        {
            frameSprite = frame.sprite;
            buttonSprite = button.sprite;
            font = text.font;
            fontMaterial = text.fontSharedMaterial;
        }

        public static RectTransform Rect(string name, Transform parent)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.layer = parent.gameObject.layer;
            RectTransform rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            return rect;
        }

        public static RectTransform Fill(RectTransform rect, float left = 0, float bottom = 0, float right = 0, float top = 0)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(left, bottom);
            rect.offsetMax = new Vector2(-right, -top);
            return rect;
        }

        public static Image Image(string name, Transform parent, Color color, bool frame = false, float pixels = 2f)
        {
            Image image = Rect(name, parent).gameObject.AddComponent<Image>();
            image.sprite = frame ? frameSprite : buttonSprite;
            image.type = UnityEngine.UI.Image.Type.Sliced;
            image.pixelsPerUnitMultiplier = pixels;
            image.color = color;
            return image;
        }

        /// <summary>The game's usual panel: a dark sheet with a thin frame just inside it.</summary>
        public static (RectTransform panel, RectTransform inside) Panel(string name, Transform parent, Color color)
        {
            Image sheet = Image(name, parent, color, true, 1f);
            Image inner = Image("Frame", sheet.transform, FrameColor, true);
            inner.fillCenter = false;
            Fill(inner.rectTransform, 5, 5, 5, 5);
            return (sheet.rectTransform, inner.rectTransform);
        }

        public static TextMeshProUGUI Text(string name, Transform parent, string content, float size,
            TextAlignmentOptions alignment = TextAlignmentOptions.Center, bool wrap = false)
        {
            TextMeshProUGUI text = Rect(name, parent).gameObject.AddComponent<TextMeshProUGUI>();
            text.font = font;
            text.fontSharedMaterial = fontMaterial;
            text.fontSize = size;
            text.alignment = alignment;
            text.textWrappingMode = wrap ? TextWrappingModes.Normal : TextWrappingModes.NoWrap;
            text.overflowMode = wrap ? TextOverflowModes.Overflow : TextOverflowModes.Ellipsis;
            text.raycastTarget = false;
            text.color = Color.white;
            text.text = content;
            return text;
        }

        public static Button Button(string name, Transform parent, string label, Color color, UnityAction onClick, float size = 20f)
        {
            Image image = Image(name, parent, Color.white);
            Button button = image.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            Color.RGBToHSV(color, out float h, out float s, out float v);
            Color bright = Color.HSVToRGB(h, s, Mathf.Min(1f, v * 1.5f));
            bright.a = color.a;
            button.colors = new ColorBlock
            {
                normalColor = color,
                highlightedColor = bright,
                pressedColor = Color.Lerp(color, bright, 0.6f),
                selectedColor = color,
                disabledColor = new Color32(0x00, 0x00, 0x00, 0x50),
                colorMultiplier = 1f,
                fadeDuration = 0.1f
            };
            image.canvasRenderer.SetColor(color); // otherwise it fades in from white
            // Keep the keyboard out of it, so Enter can't press whatever was clicked last.
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            button.onClick.AddListener(onClick);
            TextMeshProUGUI text = Text("Label", button.transform, label, size);
            text.enableAutoSizing = true;
            text.fontSizeMin = 11;
            text.fontSizeMax = size;
            Fill(text.rectTransform, 4, 0, 4, 0);
            return button;
        }

        public static LayoutElement Size(Component item, float width = -1, float height = -1, float flexibleWidth = -1)
        {
            if (!item.TryGetComponent(out LayoutElement layout))
                layout = item.gameObject.AddComponent<LayoutElement>();
            layout.minWidth = layout.preferredWidth = width;
            layout.minHeight = layout.preferredHeight = height;
            layout.flexibleWidth = flexibleWidth;
            return layout;
        }

        public static T Stack<T>(Component item, float spacing, RectOffset padding = null) where T : HorizontalOrVerticalLayoutGroup
        {
            T group = item.gameObject.AddComponent<T>();
            group.spacing = spacing;
            group.padding = padding ?? new RectOffset();
            group.childControlWidth = group.childControlHeight = true;
            group.childForceExpandWidth = typeof(T) == typeof(VerticalLayoutGroup);
            group.childForceExpandHeight = false;
            return group;
        }

        /// <summary>
        /// Draws something over the rest of the menu. Being last in the hierarchy isn't enough, because the
        /// game's glowing text is drawn after ordinary images on the same canvas.
        /// </summary>
        public static void OnTop(Component item, int order)
        {
            Canvas root = item.GetComponentInParent<Canvas>().rootCanvas;
            Canvas canvas = item.gameObject.AddComponent<Canvas>();
            canvas.overrideSorting = true;
            canvas.sortingLayerID = root.sortingLayerID;
            canvas.sortingOrder = order;
            canvas.additionalShaderChannels = root.additionalShaderChannels;
        }

        public static void FitHeight(Component item)
        {
            item.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        }

        public static ScrollRect ScrollArea(string name, Transform parent, out RectTransform content)
        {
            RectTransform root = Rect(name, parent);
            ScrollRect scroll = root.gameObject.AddComponent<ScrollRect>();

            // Invisible, but gives the mouse wheel and clicks something to land on between items.
            Image viewport = Image("Viewport", root, Color.clear);
            Fill(viewport.rectTransform);
            viewport.rectTransform.pivot = new Vector2(0, 1);
            viewport.gameObject.AddComponent<RectMask2D>();

            content = Rect("Content", viewport.transform);
            content.anchorMin = new Vector2(0, 1);
            content.anchorMax = Vector2.one;
            content.pivot = new Vector2(0.5f, 1);
            content.sizeDelta = Vector2.zero;

            Image track = Image("Scrollbar", root, new Color(0, 0, 0, 0.6f));
            RectTransform bar = track.rectTransform;
            bar.anchorMin = new Vector2(1, 0);
            bar.anchorMax = Vector2.one;
            bar.pivot = Vector2.one;
            bar.sizeDelta = new Vector2(12, 0);
            Image handle = Image("Handle", Fill(Rect("Sliding Area", bar)), new Color32(0x80, 0x80, 0x80, 0xFF));
            handle.rectTransform.sizeDelta = Vector2.zero;
            Scrollbar scrollbar = track.gameObject.AddComponent<Scrollbar>();
            scrollbar.handleRect = handle.rectTransform;
            scrollbar.targetGraphic = handle;
            scrollbar.direction = Scrollbar.Direction.BottomToTop;
            scrollbar.navigation = new Navigation { mode = Navigation.Mode.None };

            scroll.viewport = viewport.rectTransform;
            scroll.content = content;
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 30f;
            scroll.verticalScrollbar = scrollbar;
            scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHideAndExpandViewport;
            scroll.verticalScrollbarSpacing = 4f;
            return scroll;
        }

        /// <summary>A triangle that points up; rotate it by 180 degrees to point down.</summary>
        public static Image Triangle(string name, Transform parent, Color color)
        {
            Image image = Rect(name, parent).gameObject.AddComponent<Image>();
            image.sprite = triangle != null ? triangle : triangle = DrawTriangle();
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        private static Sprite DrawTriangle()
        {
            const int size = 64;
            Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < size; y++)
            {
                float halfWidth = (size - 2 - y) * 0.5f;
                for (int x = 0; x < size; x++)
                {
                    float inside = halfWidth - Mathf.Abs(x + 0.5f - size * 0.5f) + 0.5f;
                    texture.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp01(inside)));
                }
            }
            texture.Apply(true, true);
            return Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
        }

        /// <summary>Stops names from being read as formatting tags.</summary>
        public static string Plain(string text) => $"<noparse>{text?.Replace("<", "\u2039")}</noparse>";

        public static string Colored(string text, Color color) => $"<color=#{ColorUtility.ToHtmlStringRGB(color)}>{text}</color>";
    }
}