using System;
using NuclearOption.MissionEditorScripts;
using Rewired;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace HangarPresets
{
    /// <summary>A pop-up over the whole menu: a message, a question, or a request for a name.</summary>
    public class Dialog : MonoBehaviour
    {
        public const int MaxNameLength = 40;

        private static Dialog open;
        private static bool waitingForRelease;

        /// <summary>
        /// True while a dialog is open, and until the key that closed it is let go. The menu leaves for as
        /// long as the pause key is held, not just when it is first pressed.
        /// </summary>
        public static bool HoldsEscape
        {
            get
            {
                if (open != null)
                    return true;
                waitingForRelease &= Input.GetKey(KeyCode.Escape) || GameManager.playerInput.GetButton("Pause");
                return waitingForRelease;
            }
        }

        public TMP_InputField NameField { get; private set; }
        private RectTransform box;
        private RectTransform buttons;
        private TextMeshProUGUI error;
        private Action accept;
        private bool keyboardWasEnabled;

        public static Dialog Open(Transform menu, string title, string message)
        {
            if (open != null)
                open.Close();

            Image shade = Ui.Image("PresetDialog", menu, new Color(0, 0, 0, 0.5f));
            shade.sprite = null;
            Ui.Fill(shade.rectTransform);
            // The menu root may be laid out by the game; stay out of that.
            shade.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            Ui.OnTop(shade, 29500);
            shade.gameObject.AddComponent<GraphicRaycaster>();
            Dialog dialog = open = shade.gameObject.AddComponent<Dialog>();

            RectTransform inside;
            (dialog.box, inside) = Ui.Panel("Box", shade.transform, Ui.DialogColor);
            dialog.box.anchorMin = dialog.box.anchorMax = dialog.box.pivot = new Vector2(0.5f, 0.5f);
            dialog.box.sizeDelta = new Vector2(620, 0);
            inside.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            Ui.Stack<VerticalLayoutGroup>(dialog.box, 14, new RectOffset(24, 24, 20, 20));
            Ui.FitHeight(dialog.box);

            Ui.Text("Title", dialog.box, title, 24);
            if (!string.IsNullOrEmpty(message))
                Ui.Text("Message", dialog.box, message, 18, TextAlignmentOptions.TopLeft, true);
            dialog.buttons = Ui.Rect("Buttons", dialog.box);
            HorizontalLayoutGroup row = Ui.Stack<HorizontalLayoutGroup>(dialog.buttons, 12);
            row.childForceExpandWidth = true;
            Ui.Size(dialog.buttons, height: 44);
            return dialog;
        }

        public static void Message(Transform menu, string title, string message)
        {
            Open(menu, title, message).AddButton("OK", Ui.Green, () => true, true);
        }

        public static void Confirm(Transform menu, string title, string message, string confirm, Color color, Action onConfirm, Action onCancel = null)
        {
            Dialog dialog = Open(menu, title, message);
            dialog.AddButton("CANCEL", Ui.Grey, () => { dialog.Close(); onCancel?.Invoke(); return false; });
            dialog.AddButton(confirm, color, () => { dialog.Close(); onConfirm(); return false; }, true);
        }

        /// <summary>Asks for a name. The buttons to go with it are up to the caller.</summary>
        public static Dialog AskName(Transform menu, string title, string message, string initial)
        {
            Dialog dialog = Open(menu, title, message);
            dialog.AddNameField(initial);
            dialog.AddButton("CANCEL", Ui.Grey, () => true);
            return dialog;
        }

        /// <summary>Adds a button. It closes the dialog when the action returns true.</summary>
        public Button AddButton(string label, Color color, Func<bool> action, bool isDefault = false)
        {
            void Press()
            {
                if (action() && this == open)
                    Close();
            }

            Button button = Ui.Button(label, buttons, label, color, Press);
            Ui.Size(button, height: 44);
            if (isDefault)
                accept = Press;
            return button;
        }

        public string EnteredName => NameField.text.Trim();

        public void ShowError(string message)
        {
            error.text = message;
            Focus();
        }

        private void AddNameField(string initial)
        {
            Image field = Ui.Image("Name", box, new Color32(0, 0, 0, 0xB0));
            Ui.Size(field, height: 40);
            field.gameObject.SetActive(false); // the input field sets itself up when it wakes, so fill it in first
            RectTransform area = Ui.Fill(Ui.Rect("Text Area", field.transform), 10, 2, 10, 2);
            area.gameObject.AddComponent<RectMask2D>();
            TextMeshProUGUI text = Ui.Text("Text", area, "", 20, TextAlignmentOptions.Left);
            text.overflowMode = TextOverflowModes.Overflow;
            text.richText = false;
            Ui.Fill(text.rectTransform);

            NameField = field.gameObject.AddComponent<TMP_InputField>();
            NameField.textViewport = area;
            NameField.textComponent = text;
            NameField.fontAsset = text.font;
            NameField.pointSize = 20;
            NameField.characterLimit = MaxNameLength;
            NameField.lineType = TMP_InputField.LineType.SingleLine;
            NameField.richText = false;
            NameField.customCaretColor = true;
            NameField.caretColor = Color.white;
            NameField.caretWidth = 2;
            NameField.selectionColor = new Color32(0x40, 0x80, 0x40, 0xC0);
            NameField.restoreOriginalTextOnEscape = false;
            NameField.navigation = new Navigation { mode = Navigation.Mode.None };
            NameField.text = initial ?? "";
            field.gameObject.SetActive(true);

            error = Ui.Text("Error", box, "", 16, TextAlignmentOptions.Left, true);
            error.color = Ui.Amber;
            Ui.Size(error, height: 20);
            buttons.SetAsLastSibling();

            // Typing would otherwise trigger game controls such as slow motion or chat.
            keyboardWasEnabled = ReInput.isReady && ReInput.controllers.Keyboard.enabled;
            if (keyboardWasEnabled)
                ReInput.controllers.Keyboard.enabled = false;
            Focus();
        }

        private void Focus()
        {
            NameField.Select();
            NameField.ActivateInputField();
        }

        private void Update()
        {
            if (NameField != null)
                InputFieldChecker.InsideInputField = true;

            if (Input.GetKeyDown(KeyCode.Escape))
                buttons.GetChild(0).GetComponent<Button>().onClick.Invoke(); // cancel, or OK on a plain message
            else if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))
                accept?.Invoke();
        }

        public void Close()
        {
            if (open == this)
            {
                open = null;
                waitingForRelease = true;
            }
            gameObject.SetActive(false);
            Destroy(gameObject);
        }

        // Runs however the dialog goes away, including the whole menu closing underneath it.
        private void OnDisable()
        {
            if (open == this)
                open = null;
            if (NameField == null)
                return;
            InputFieldChecker.InsideInputField = false;
            if (keyboardWasEnabled && ReInput.isReady)
                ReInput.controllers.Keyboard.enabled = true;
            keyboardWasEnabled = false;
        }
    }
}