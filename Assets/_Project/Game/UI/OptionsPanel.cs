using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace DebtDungeon.Game
{
    /// <summary>
    /// The Options window (Dec 10), shared by the main menu and the pause menu (like HowToPlayPanel, a plain C#
    /// class the menu builds inside its own canvas). Four pages picked by tabs along the top:
    ///   General  - ability names on the HUD, damage numbers, reset options.
    ///   Audio    - master, music, ambience, sound effects and interface volume, 10% steps.
    ///   Video    - fullscreen or windowed, resolution, VSync. (Resolution is hidden in a web build.)
    ///   Controls - every rebindable key in two columns. Click one, press the new key (Esc cancels); a key another
    ///              action used swaps over. Reset Keys puts them all back.
    /// All values live in GameSettings and KeyBindings; this class only shows them and passes clicks along, so the
    /// HUD and every prompt update through those classes' events, not through this window.
    /// </summary>
    public class OptionsPanel
    {
        private enum Page { General, Audio, Video, Controls }

        private const float RowHeight = 56f;
        private const float PageHeight = 560f;

        private readonly GameObject _root;
        private readonly GameObject[] _pages = new GameObject[4];
        private readonly Button[] _tabButtons = new Button[4];
        private readonly List<System.Action> _refreshers = new List<System.Action>();
        private readonly TextMeshProUGUI _hintText;
        private Page _page = Page.General;

        /// <summary>
        /// Builds the window as a hidden child of parent (a menu's canvas or background).
        /// onBack runs when Back is pressed; the owning menu hides the panel and puts the selection back.
        /// </summary>
        public OptionsPanel(Transform parent, UnityAction onBack)
        {
            RectTransform backdrop = UIKit.CreatePanel(parent, "Options", UIKit.Backdrop);
            UIKit.Stretch(backdrop);
            _root = backdrop.gameObject;

            RectTransform window = UIKit.CreatePanel(backdrop, "Window", UIKit.PanelColor);
            UIKit.Center(window, new Vector2(1200f, 880f));
            UIKit.AddVerticalLayout(window, 14f, 36);

            UIKit.CreateText(window, "Options", 56f, TextAlignmentOptions.Center, UIKit.Accent);

            // Tabs: one button per page; the open page's button is greyed out, which also marks it
            RectTransform tabs = UIKit.CreateGroup(window, "Tabs");
            UIKit.AddHorizontalLayout(tabs, 12f, 0);
            UIKit.SetSize(tabs, 60f);
            string[] names = { "General", "Audio", "Video", "Controls" };
            for (int i = 0; i < names.Length; i++)
            {
                Page page = (Page)i; // copy for the click handler
                _tabButtons[i] = UIKit.CreateButton(tabs, names[i], () => ShowPage(page), 60f);
            }

            RectTransform pageArea = UIKit.CreateGroup(window, "Pages");
            UIKit.SetSize(pageArea, PageHeight);
            _pages[(int)Page.General] = BuildGeneral(pageArea);
            _pages[(int)Page.Audio] = BuildAudio(pageArea);
            _pages[(int)Page.Video] = BuildVideo(pageArea);
            _pages[(int)Page.Controls] = BuildControls(pageArea);

            _hintText = UIKit.CreateText(window, string.Empty, 20f, TextAlignmentOptions.Center, UIKit.MutedText);
            UIKit.SetSize(_hintText, 28f);
            BackButton = UIKit.CreateButton(window, "Back", onBack, 60f);

            _root.SetActive(false);
        }

        /// <summary>The Back button, so the owning menu can select it for keyboard navigation.</summary>
        public Button BackButton { get; }

        public bool IsOpen => _root.activeSelf;

        /// <summary>Shows the window on top of the rest of the menu.</summary>
        public void Show()
        {
            _root.transform.SetAsLastSibling();
            _root.SetActive(true);
            ShowPage(_page);
            UIKit.Select(_tabButtons[(int)_page == 0 ? 1 : 0]);
        }

        public void Hide()
        {
            _root.SetActive(false);
        }

        private void ShowPage(Page page)
        {
            _page = page;
            for (int i = 0; i < _pages.Length; i++)
            {
                _pages[i].SetActive(i == (int)page);
                _tabButtons[i].interactable = i != (int)page;
            }

            _hintText.text = page == Page.Controls
                ? "Click a key, then press the new one. Esc cancels. Keys that clash swap places."
                : string.Empty;
            Refresh();
        }

        // Every row registers a small "redraw me" action; this runs them all (cheap: a few labels).
        private void Refresh()
        {
            foreach (System.Action refresh in _refreshers)
            {
                refresh();
            }
        }

        // ---------- Pages ----------

        private GameObject BuildGeneral(Transform parent)
        {
            RectTransform page = CreatePage(parent, "General");
            AddToggleRow(page, "Ability names on the HUD", () => GameSettings.ShowAbilityNames,
                () => GameSettings.SetShowAbilityNames(!GameSettings.ShowAbilityNames));
            AddToggleRow(page, "Damage numbers", () => GameSettings.ShowDamageNumbers,
                () => GameSettings.SetShowDamageNumbers(!GameSettings.ShowDamageNumbers));
            AddNote(page, "Keys can be changed on the Controls page.");
            AddActionRow(page, "Reset sound and general options", "Reset", () =>
            {
                GameSettings.ResetToDefaults();
                Refresh();
            });
            return page.gameObject;
        }

        private GameObject BuildAudio(Transform parent)
        {
            RectTransform page = CreatePage(parent, "Audio");
            AddVolumeRow(page, "Master", () => GameSettings.MasterVolume, v => GameSettings.SetMasterVolume(v));
            AddVolumeRow(page, "Music", () => GameSettings.MusicVolume, v => GameSettings.SetMusicVolume(v));
            AddVolumeRow(page, "Ambience", () => GameSettings.AmbienceVolume, v => GameSettings.SetAmbienceVolume(v));
            AddVolumeRow(page, "Sound effects", () => GameSettings.SfxVolume, v => GameSettings.SetSfxVolume(v));
            AddVolumeRow(page, "Interface", () => GameSettings.UiVolume, v => GameSettings.SetUiVolume(v));
            AddNote(page, "Ambience is the dungeon's background sound. Interface is the menu clicks.");
            return page.gameObject;
        }

        private GameObject BuildVideo(Transform parent)
        {
            RectTransform page = CreatePage(parent, "Video");
#if !UNITY_WEBGL
            // A browser decides the canvas size itself, so the web build has no resolution choice. QA sweep (Dec 16,
            // professor's P1 and card "Pressing ESC twice if in full screen"): no Display (Fullscreen/Windowed) row
            // there either. The page's own fullscreen button does that job, and the browser takes the page out of
            // fullscreen on Esc whatever the game says, so the in-game setting only got out of step with it.
            AddChoiceRow(page, "Display", () => GameSettings.Fullscreen ? "Fullscreen" : "Windowed",
                step => GameSettings.SetFullscreen(!GameSettings.Fullscreen));
            AddChoiceRow(page, "Resolution", GameSettings.CurrentResolutionLabel, step => GameSettings.StepResolution(step));
#else
            AddNote(page, "Use the page's fullscreen button to play fullscreen. Esc leaves fullscreen and pauses the game.");
#endif
            AddToggleRow(page, "VSync", () => GameSettings.VSync, () => GameSettings.SetVSync(!GameSettings.VSync));
            AddNote(page, "VSync stops screen tearing and caps the frame rate at your monitor's refresh rate.");
            return page.gameObject;
        }

        // Two columns of key rows (8 each) and a Reset Keys button under them.
        private GameObject BuildControls(Transform parent)
        {
            RectTransform page = UIKit.CreateGroup(parent, "Controls");
            UIKit.Stretch(page);

            RectTransform columns = UIKit.CreateGroup(page, "Columns");
            columns.anchorMin = new Vector2(0f, 0f);
            columns.anchorMax = new Vector2(1f, 1f);
            columns.offsetMin = new Vector2(0f, 70f);
            columns.offsetMax = Vector2.zero;

            RectTransform left = UIKit.CreateGroup(columns, "Left");
            RectTransform right = UIKit.CreateGroup(columns, "Right");
            UIKit.AddVerticalLayout(left, 6f, 0);
            UIKit.AddVerticalLayout(right, 6f, 0);
            UIKit.PlaceColumns(40f, new[] { left, right });

            IReadOnlyList<KeyBindings.Entry> entries = KeyBindings.Entries;
            int half = (entries.Count + 1) / 2;
            for (int i = 0; i < entries.Count; i++)
            {
                AddKeyRow(i < half ? left : right, entries[i]);
            }

            RectTransform resetRow = UIKit.CreateGroup(page, "Reset Row");
            resetRow.anchorMin = new Vector2(0.3f, 0f);
            resetRow.anchorMax = new Vector2(0.7f, 0f);
            resetRow.pivot = new Vector2(0.5f, 0f);
            resetRow.sizeDelta = new Vector2(0f, 56f);
            resetRow.anchoredPosition = Vector2.zero;
            UIKit.AddVerticalLayout(resetRow, 0f, 0);
            UIKit.CreateButton(resetRow, "Reset keys to defaults", () =>
            {
                KeyBindings.ResetAll();
                Refresh();
            }, 56f);

            return page.gameObject;
        }

        // ---------- Rows ----------

        private static RectTransform CreatePage(Transform parent, string name)
        {
            RectTransform page = UIKit.CreateGroup(parent, name);
            UIKit.Stretch(page);
            VerticalLayoutGroup layout = UIKit.AddVerticalLayout(page, 10f, 0);
            layout.padding = new RectOffset(120, 120, 10, 0);
            return page;
        }

        // A row: the name on the left (45% of the width), the controls on the right.
        private static RectTransform CreateRow(Transform parent, string label, out RectTransform controls)
        {
            RectTransform row = UIKit.CreateGroup(parent, label + " Row");
            UIKit.SetSize(row, RowHeight);

            TextMeshProUGUI text = UIKit.CreateText(row, label, 28f, TextAlignmentOptions.MidlineLeft, UIKit.TextColor);
            RectTransform textRect = text.rectTransform;
            textRect.anchorMin = new Vector2(0f, 0f);
            textRect.anchorMax = new Vector2(0.45f, 1f);
            textRect.offsetMin = Vector2.zero;
            textRect.offsetMax = Vector2.zero;
            UIKit.FitText(text, 18f);

            controls = UIKit.CreateGroup(row, "Controls");
            controls.anchorMin = new Vector2(0.45f, 0f);
            controls.anchorMax = new Vector2(1f, 1f);
            controls.offsetMin = Vector2.zero;
            controls.offsetMax = Vector2.zero;
            HorizontalLayoutGroup layout = UIKit.AddHorizontalLayout(controls, 10f, 0);
            layout.childForceExpandWidth = false;
            layout.childAlignment = TextAnchor.MiddleCenter;
            return row;
        }

        // "-  60%  +": changes by 10%. The value is redrawn after each press.
        private void AddVolumeRow(Transform parent, string label, System.Func<float> get, System.Action<float> set)
        {
            CreateRow(parent, label, out RectTransform controls);
            TextMeshProUGUI value = null;
            System.Action refresh = () => value.text = Mathf.RoundToInt(get() * 100f) + "%";

            Button minus = UIKit.CreateButton(controls, "-", () => { set(get() - 0.1f); refresh(); }, RowHeight);
            UIKit.SetSize(minus, RowHeight, 72f);
            value = UIKit.CreateText(controls, string.Empty, 30f, TextAlignmentOptions.Center, UIKit.TextColor);
            UIKit.SetSize(value, RowHeight, 160f);
            Button plus = UIKit.CreateButton(controls, "+", () => { set(get() + 0.1f); refresh(); }, RowHeight);
            UIKit.SetSize(plus, RowHeight, 72f);
            _refreshers.Add(refresh);
        }

        // One wide button showing "On" / "Off"; pressing it flips the option.
        private void AddToggleRow(Transform parent, string label, System.Func<bool> get, System.Action flip)
        {
            CreateRow(parent, label, out RectTransform controls);
            Button button = null;
            System.Action refresh = () => UIKit.SetButtonLabel(button, get() ? "On" : "Off");
            button = UIKit.CreateButton(controls, string.Empty, () => { flip(); refresh(); }, RowHeight);
            UIKit.SetSize(button, RowHeight, 304f);
            _refreshers.Add(refresh);
        }

        // "<  value  >": step(-1) or step(+1).
        private void AddChoiceRow(Transform parent, string label, System.Func<string> get, System.Action<int> step)
        {
            CreateRow(parent, label, out RectTransform controls);
            TextMeshProUGUI value = null;
            System.Action refresh = () => value.text = get();

            Button previous = UIKit.CreateButton(controls, "<", () => { step(-1); refresh(); }, RowHeight);
            UIKit.SetSize(previous, RowHeight, 72f);
            value = UIKit.CreateText(controls, string.Empty, 26f, TextAlignmentOptions.Center, UIKit.TextColor);
            UIKit.SetSize(value, RowHeight, 160f);
            UIKit.FitText(value, 16f);
            Button next = UIKit.CreateButton(controls, ">", () => { step(1); refresh(); }, RowHeight);
            UIKit.SetSize(next, RowHeight, 72f);
            _refreshers.Add(refresh);
        }

        private static void AddActionRow(Transform parent, string label, string buttonLabel, UnityAction onClick)
        {
            CreateRow(parent, label, out RectTransform controls);
            UIKit.SetSize(UIKit.CreateButton(controls, buttonLabel, onClick, RowHeight), RowHeight, 304f);
        }

        private static void AddNote(Transform parent, string text)
        {
            TextMeshProUGUI note = UIKit.CreateText(parent, text, 20f, TextAlignmentOptions.Left, UIKit.MutedText);
            UIKit.SetSize(note, 40f);
        }

        // One key: the action's name and a button showing its key. Clicking waits for a new key.
        private void AddKeyRow(Transform parent, KeyBindings.Entry entry)
        {
            RectTransform row = UIKit.CreateGroup(parent, entry.Label + " Row");
            UIKit.SetSize(row, 52f);
            TextMeshProUGUI text = UIKit.CreateText(row, entry.Label, 22f, TextAlignmentOptions.MidlineLeft, UIKit.TextColor);
            RectTransform textRect = text.rectTransform;
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = new Vector2(0.62f, 1f);
            textRect.offsetMin = Vector2.zero;
            textRect.offsetMax = Vector2.zero;
            UIKit.FitText(text, 15f);

            Button button = UIKit.CreateButton(row, string.Empty, null, 52f);
            RectTransform buttonRect = (RectTransform)button.transform;
            buttonRect.anchorMin = new Vector2(0.64f, 0f);
            buttonRect.anchorMax = new Vector2(1f, 1f);
            buttonRect.offsetMin = Vector2.zero;
            buttonRect.offsetMax = Vector2.zero;

            System.Action refresh = () => UIKit.SetButtonLabel(button, KeyBindings.GetLabel(entry));
            button.onClick.AddListener(() =>
            {
                if (KeyBindings.IsRebinding)
                {
                    return;
                }

                UIKit.SetButtonLabel(button, "Press a key...");
                // When it finishes (new key, swap or cancel), redraw every key: a swap changes two rows.
                KeyBindings.StartRebind(entry, Refresh);
            });
            _refreshers.Add(refresh);
        }
    }
}
