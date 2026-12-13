using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace DebtDungeon.Game
{
    /// <summary>
    /// Small helpers that build uGUI + TextMeshPro screens from code: canvas, panels, text, buttons and layout groups.
    /// Every screen uses these, so they all look the same and none needs hand-made scene UI.
    /// Beta look (Dec 10, matching the Spellbook HUD): parchment windows with an ink border and a soft drop shadow,
    /// ink text in the Pixelify pixel font, parchment buttons that turn violet when selected. Windows are made with
    /// CreatePanel(parent, name, PanelColor), so every existing screen picked up the new look without changes.
    /// Text placed straight on a dark backdrop (not inside a window) uses the *OnDark colours instead.
    /// </summary>
    public static class UIKit
    {
        public static readonly Color Backdrop = new Color(0.03f, 0.02f, 0.05f, 0.8f);
        public static readonly Color PanelColor = new Color(0.957f, 0.925f, 0.855f, 1f);   // HudArt.Page, parchment
        public static readonly Color ButtonColor = new Color(0.886f, 0.835f, 0.714f, 1f);  // darker parchment
        public static readonly Color Accent = new Color(0.42f, 0.247f, 0.627f, 1f);        // violet ink (titles)
        public static readonly Color TextColor = new Color(0.141f, 0.094f, 0.18f, 1f);     // HudArt.Ink
        public static readonly Color MutedText = new Color(0.43f, 0.37f, 0.28f, 1f);       // faded brown ink
        public static readonly Color WarningText = new Color(0.66f, 0.2f, 0.24f, 1f);      // red ink

        // For text that sits straight on a dark backdrop rather than inside a parchment window
        public static readonly Color TitleOnDark = new Color(0.94f, 0.81f, 0.35f, 1f);     // gold
        public static readonly Color TextOnDark = new Color(0.9f, 0.86f, 0.77f, 1f);       // vellum
        public static readonly Color WarningOnDark = new Color(1f, 0.55f, 0.5f, 1f);

        private static readonly Color InkBorder = new Color(0.07f, 0.05f, 0.09f, 1f);
        private static readonly Color SelectedTint = new Color(0.8f, 0.72f, 0.95f, 1f);
        private static readonly Color HighlightTint = new Color(0.87f, 0.81f, 0.96f, 1f);

        /// <summary>A screen-space canvas that scales from a 1920x1080 layout. Higher sortingOrder draws on top.</summary>
        public static Canvas CreateCanvas(Transform parent, string name, int sortingOrder)
        {
            GameObject canvasObject = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasObject.transform.SetParent(parent, false);

            Canvas canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = sortingOrder;

            CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            EnsureEventSystem();
            return canvas;
        }

        /// <summary>
        /// Buttons need one EventSystem in the scene. Makes one (with the new Input System's UI module) if missing.
        /// </summary>
        public static void EnsureEventSystem()
        {
            if (Object.FindFirstObjectByType<EventSystem>() != null)
            {
                return;
            }

            new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
        }

        /// <summary>A plain colored rectangle (an Image). Position it with Stretch, Center or a layout group.</summary>
        public static RectTransform CreatePanel(Transform parent, string name, Color color)
        {
            GameObject panelObject = new GameObject(name, typeof(RectTransform), typeof(Image));
            panelObject.transform.SetParent(parent, false);
            panelObject.GetComponent<Image>().color = color;

            // A window (parchment): give it the ink border and a drop shadow. Outline draws the image again offset
            // in four directions in the border colour, which reads as a 4 px frame; Shadow adds one offset copy below.
            if (color == PanelColor)
            {
                AddFrame(panelObject, 4f);
                Shadow shadow = panelObject.AddComponent<Shadow>();
                shadow.effectColor = new Color(0f, 0f, 0f, 0.45f);
                shadow.effectDistance = new Vector2(10f, -10f);
            }

            return (RectTransform)panelObject.transform;
        }

        /// <summary>An ink frame round any image (windows get 4 px, buttons 3 px).</summary>
        public static void AddFrame(GameObject target, float thickness)
        {
            Outline outline = target.AddComponent<Outline>();
            outline.effectColor = InkBorder;
            outline.effectDistance = new Vector2(thickness, thickness);
            outline.useGraphicAlpha = true;
        }

        /// <summary>An empty rectangle for grouping, with no image.</summary>
        public static RectTransform CreateGroup(Transform parent, string name)
        {
            GameObject groupObject = new GameObject(name, typeof(RectTransform));
            groupObject.transform.SetParent(parent, false);
            return (RectTransform)groupObject.transform;
        }

        /// <summary>Makes a rectangle fill its parent.</summary>
        public static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        /// <summary>Puts a rectangle of a fixed size in the middle of its parent.</summary>
        public static void Center(RectTransform rect, Vector2 size)
        {
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = size;
            rect.anchoredPosition = Vector2.zero;
        }

        /// <summary>Stacks children top to bottom, each as wide as the group.</summary>
        public static VerticalLayoutGroup AddVerticalLayout(RectTransform rect, float spacing, int padding)
        {
            VerticalLayoutGroup layout = rect.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = spacing;
            layout.padding = new RectOffset(padding, padding, padding, padding);
            layout.childAlignment = TextAnchor.UpperCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            return layout;
        }

        /// <summary>Lines children up left to right, sharing the width.</summary>
        public static HorizontalLayoutGroup AddHorizontalLayout(RectTransform rect, float spacing, int padding)
        {
            HorizontalLayoutGroup layout = rect.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = spacing;
            layout.padding = new RectOffset(padding, padding, padding, padding);
            layout.childAlignment = TextAnchor.UpperCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = true;
            return layout;
        }

        /// <summary>A TextMeshPro label. In a layout group it takes the height its text needs.</summary>
        public static TextMeshProUGUI CreateText(Transform parent, string text, float fontSize, TextAlignmentOptions alignment, Color color)
        {
            GameObject textObject = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
            textObject.transform.SetParent(parent, false);

            TextMeshProUGUI label = textObject.GetComponent<TextMeshProUGUI>();
            if (HudArt.Font != null)
            {
                label.font = HudArt.Font; // the Pixelify pixel font everywhere, like the HUD
            }

            label.text = text;
            label.fontSize = fontSize;
            label.alignment = alignment;
            label.color = color;
            label.raycastTarget = false;
            return label;
        }

        /// <summary>A button with a centered label. onClick runs when it's pressed. Every button plays the menu sounds.</summary>
        public static Button CreateButton(Transform parent, string label, UnityAction onClick, float height)
        {
            GameObject buttonObject = new GameObject(label + " Button", typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement), typeof(UISelectSound));
            buttonObject.transform.SetParent(parent, false);

            Image image = buttonObject.GetComponent<Image>();
            image.color = Color.white; // tinted by the button's ColorBlock below

            Button button = buttonObject.GetComponent<Button>();
            button.targetGraphic = image;
            ColorBlock colors = button.colors;
            colors.normalColor = ButtonColor;
            colors.highlightedColor = HighlightTint;
            colors.selectedColor = SelectedTint;
            colors.pressedColor = Color.Lerp(SelectedTint, Accent, 0.5f);
            colors.disabledColor = new Color(0.78f, 0.74f, 0.66f, 0.55f);
            colors.fadeDuration = 0.06f;
            button.colors = colors;
            AddFrame(buttonObject, 3f);
            if (onClick != null)
            {
                button.onClick.AddListener(onClick);
            }

            // Added after onClick, so a volume button's click already plays at the new volume (the preview).
            button.onClick.AddListener(UISounds.PlayClick);

            LayoutElement layout = buttonObject.GetComponent<LayoutElement>();
            layout.minHeight = height;
            layout.preferredHeight = height;

            TextMeshProUGUI text = CreateText(buttonObject.transform, label, 28f, TextAlignmentOptions.Center, TextColor);
            Stretch(text.rectTransform);
            FitText(text, 16f); // a long label shrinks to fit the button instead of spilling out
            return button;
        }

        /// <summary>
        /// Pins columns side by side inside their parent, each in a fixed slice of the parent's width set by its
        /// weight (weights 1, 2, 1 = a quarter, a half, a quarter; null = equal slices). It uses anchors, not a
        /// layout group, so a column's size never depends on its text: nothing the player clicks can move them.
        /// The parent must not have a layout group of its own. gap = pixels between neighbouring columns.
        /// </summary>
        public static void PlaceColumns(float gap, RectTransform[] columns, float[] weights = null)
        {
            float totalWeight = 0f;
            for (int i = 0; i < columns.Length; i++)
            {
                totalWeight += weights != null ? weights[i] : 1f;
            }

            float start = 0f;
            for (int i = 0; i < columns.Length; i++)
            {
                float end = start + (weights != null ? weights[i] : 1f) / totalWeight;
                RectTransform column = columns[i];

                // Anchors are fractions of the parent: this column spans [start, end] across, full height.
                column.anchorMin = new Vector2(start, 0f);
                column.anchorMax = new Vector2(end, 1f);
                column.pivot = new Vector2(0.5f, 0.5f);

                // Half the gap on each inner edge; the outer edges stay flush with the parent.
                column.offsetMin = new Vector2(i == 0 ? 0f : gap * 0.5f, 0f);
                column.offsetMax = new Vector2(i == columns.Length - 1 ? 0f : -gap * 0.5f, 0f);
                start = end;
            }
        }

        /// <summary>
        /// Lets a label shrink (down to minSize) when its text doesn't fit its box, e.g. in a fixed-height row.
        /// Uses TextMeshPro's auto-size between minSize and the label's current font size.
        /// </summary>
        public static void FitText(TextMeshProUGUI label, float minSize)
        {
            label.fontSizeMax = label.fontSize;
            label.fontSizeMin = Mathf.Min(minSize, label.fontSize);
            label.enableAutoSizing = true;
        }

        /// <summary>Changes a button's label.</summary>
        public static void SetButtonLabel(Button button, string label)
        {
            button.GetComponentInChildren<TextMeshProUGUI>().text = label;
        }

        /// <summary>Gives an element a fixed height (and optionally width) inside a layout group.</summary>
        public static LayoutElement SetSize(Component element, float height, float width = -1f)
        {
            LayoutElement layout = element.GetComponent<LayoutElement>();
            if (layout == null)
            {
                layout = element.gameObject.AddComponent<LayoutElement>();
            }

            layout.minHeight = height;
            layout.preferredHeight = height;
            if (width > 0f)
            {
                layout.minWidth = width;
                layout.preferredWidth = width;
            }

            return layout;
        }

        /// <summary>
        /// Highlights a button so the arrow keys and Enter work right away (keyboard menu navigation).
        /// Call it whenever a screen is shown.
        /// </summary>
        public static void Select(Selectable selectable)
        {
            EventSystem eventSystem = EventSystem.current;
            if (eventSystem != null && selectable != null)
            {
                eventSystem.SetSelectedGameObject(selectable.gameObject);
            }
        }

        /// <summary>Removes every child of a container, e.g. before rebuilding a list.</summary>
        public static void ClearChildren(Transform container)
        {
            for (int i = container.childCount - 1; i >= 0; i--)
            {
                Object.Destroy(container.GetChild(i).gameObject);
            }
        }
    }
}
