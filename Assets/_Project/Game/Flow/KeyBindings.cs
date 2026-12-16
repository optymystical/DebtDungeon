using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DebtDungeon.Game
{
    /// <summary>
    /// The player's key bindings (Dec 10). Every gameplay key lives in the project-wide input actions
    /// (Settings/InputSystem_Actions, reached through InputSystem.actions), and PlayerController, Chest, the mimic,
    /// the HUD, the Tab screen and the station all read that same asset. So changing a binding here changes it
    /// everywhere at once: the key that does the thing and every label that names it.
    ///
    /// Changes are stored as Input System "binding overrides" (the asset itself is never edited), saved as JSON in
    /// PlayerPrefs and loaded before the first scene. Reset puts every key back to the asset's defaults.
    /// Only keyboard and mouse bindings are listed; gamepad bindings stay as they are.
    /// </summary>
    public static class KeyBindings
    {
        private const string SaveKey = "DebtDungeon.KeyBindings";
        private const string KeyboardMouseGroup = "Keyboard&Mouse";

        /// <summary>One rebindable key: what the menu calls it, which action it belongs to, and which binding.</summary>
        public class Entry
        {
            public Entry(string label, string actionPath, string compositePart = null)
            {
                Label = label;
                ActionPath = actionPath;
                CompositePart = compositePart;
            }

            /// <summary>Shown in the Controls list, e.g. "Ability 1".</summary>
            public string Label { get; }

            /// <summary>"Map/Action", e.g. "Player/Ability 1".</summary>
            public string ActionPath { get; }

            /// <summary>For Move only: "up", "down", "left" or "right" (a part of the WASD composite). Null otherwise.</summary>
            public string CompositePart { get; }
        }

        /// <summary>Every key the Controls page lists, in the order it lists them. Pause (Esc) stays fixed on purpose.</summary>
        public static readonly IReadOnlyList<Entry> Entries = new List<Entry>
        {
            new Entry("Move up", "Player/Move", "up"),
            new Entry("Move down", "Player/Move", "down"),
            new Entry("Move left", "Player/Move", "left"),
            new Entry("Move right", "Player/Move", "right"),
            new Entry("Basic attack", "Player/Attack"),
            new Entry("Movement ability", "Player/Sprint"),
            new Entry("Defensive ability", "Player/Defensive Ability"),
            new Entry("Ability 1", "Player/Ability 1"),
            new Entry("Ability 2", "Player/Ability 2"),
            new Entry("Ability 3", "Player/Ability 3"),
            new Entry("Ability 4", "Player/Ability 4"),
            new Entry("Ability 5", "Player/Ability 5"),
            new Entry("Health potion", "Player/Health Potion"),
            new Entry("Energy potion", "Player/Energy Potion"),
            new Entry("Interact (chests, station)", "Player/Interact"),
            new Entry("Character and skills", "Player/Open Skills"),
        };

        // Short names for keys whose Unity names are long. Everything else is shown upper-case as Unity names it.
        private static readonly Dictionary<string, string> ShortNames = new Dictionary<string, string>
        {
            { "Left Shift", "SHIFT" }, { "Right Shift", "R SHIFT" }, { "Left Control", "CTRL" }, { "Left Ctrl", "CTRL" },
            { "Right Control", "R CTRL" }, { "Right Ctrl", "R CTRL" }, { "Left Alt", "ALT" }, { "Right Alt", "R ALT" },
            { "Right Button", "RMB" }, { "Left Button", "LMB" }, { "Middle Button", "MMB" },
            { "Forward", "MB5" }, { "Back", "MB4" }, { "Escape", "ESC" }, { "Space", "SPACE" },
            { "Up Arrow", "UP" }, { "Down Arrow", "DOWN" }, { "Left Arrow", "LEFT" }, { "Right Arrow", "RIGHT" },
            { "Backquote", "`" }, { "Caps Lock", "CAPS" }, { "Enter", "ENTER" }, { "Backspace", "BKSP" },
        };

        /// <summary>Raised after any binding changes (one key, a swap, or Reset), so labels can redraw.</summary>
        public static event Action Changed;

        private static InputActionRebindingExtensions.RebindingOperation _operation;

        // The frame the last rebind ended, so the Esc that cancelled it doesn't also pause or close a menu.
        private static int _lastRebindEndFrame = -10;

        /// <summary>True while the Controls page is waiting for the player to press a key.</summary>
        public static bool IsRebinding => _operation != null;

        /// <summary>
        /// True while rebinding and for the frame right after. GameManager checks it before treating Esc as "pause",
        /// because the Esc that cancels a rebind is also seen by the pause action in that same frame.
        /// </summary>
        public static bool IsUsingEscape => IsRebinding || Time.frameCount - _lastRebindEndFrame <= 1;

        // Domain reload is off, so clear the event and any half-finished rebind each time Play starts.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Changed = null;
            _operation = null;
            _lastRebindEndFrame = -10;
        }

        // Before the first scene, so PlayerController (which finds its actions in Awake) already gets the saved keys.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void LoadSaved()
        {
            InputActionAsset actions = InputSystem.actions;
            string json = PlayerPrefs.GetString(SaveKey, string.Empty);
            if (actions == null || string.IsNullOrEmpty(json))
            {
                return;
            }

            // A save from an older version can name a binding that no longer exists; ignore it rather than crash.
            try
            {
                actions.LoadBindingOverridesFromJson(json);
            }
            catch (Exception exception)
            {
                Debug.LogWarning("Couldn't load the saved key bindings, so the defaults are used: " + exception.Message);
            }
        }

        /// <summary>The short label of an action's keyboard/mouse key, e.g. "Player/Sprint" -> "SHIFT". "-" if unbound.</summary>
        public static string GetLabel(string actionPath)
        {
            return GetLabel(actionPath, null);
        }

        /// <summary>The label for one entry (Move's composite parts included).</summary>
        public static string GetLabel(Entry entry)
        {
            return GetLabel(entry.ActionPath, entry.CompositePart);
        }

        private static string GetLabel(string actionPath, string compositePart)
        {
            InputAction action = FindAction(actionPath);
            if (action == null)
            {
                return "-";
            }

            int index = FindBindingIndex(action, compositePart);
            if (index < 0)
            {
                return "-";
            }

            return ShortLabel(action.bindings[index].effectivePath);
        }

        /// <summary>
        /// "&lt;Keyboard&gt;/leftShift" -> "SHIFT". Uses Unity's readable name for the control, then shortens it.
        /// </summary>
        public static string ShortLabel(string controlPath)
        {
            if (string.IsNullOrEmpty(controlPath))
            {
                return "-";
            }

            string readable = InputControlPath.ToHumanReadableString(controlPath,
                InputControlPath.HumanReadableStringOptions.OmitDevice);
            return ShortNames.TryGetValue(readable, out string shortName) ? shortName : readable.ToUpperInvariant();
        }

        /// <summary>
        /// Waits for the next key or mouse button and binds it to this entry. Esc cancels. If another listed key
        /// already used it, the two swap, so no key ever does two things. onFinished runs either way.
        /// </summary>
        public static void StartRebind(Entry entry, Action onFinished)
        {
            InputAction action = FindAction(entry.ActionPath);
            int index = action != null ? FindBindingIndex(action, entry.CompositePart) : -1;
            if (index < 0 || _operation != null)
            {
                onFinished?.Invoke();
                return;
            }

            string oldPath = action.bindings[index].effectivePath;

            // An enabled action can't be rebound, so switch it off while we listen, and back on afterwards.
            bool wasEnabled = action.enabled;
            action.Disable();

            // QA sweep (Dec 16): left click is allowed now (it used to be excluded so it stayed menu-only). The button
            // that starts listening fires on mouse release, so that click can't be captured by mistake, and menus
            // over play block gameplay input (GameEvents.IsGameplayInputBlocked), so a left-click attack doesn't
            // swing while you click menu buttons.
            _operation = action.PerformInteractiveRebinding(index)
                .WithControlsHavingToMatchPath("<Keyboard>")
                .WithControlsHavingToMatchPath("<Mouse>")
                .WithControlsExcluding("<Mouse>/position")
                .WithControlsExcluding("<Mouse>/delta")
                .WithControlsExcluding("<Mouse>/scroll")
                .WithControlsExcluding("<Keyboard>/enter")   // Enter may still be held from pressing the button
                .WithControlsExcluding("<Keyboard>/numpadEnter")
                .WithCancelingThrough("<Keyboard>/escape")
                .OnMatchWaitForAnother(0.05f)
                .OnComplete(operation =>
                {
                    SwapWithAnyOtherUser(entry, action.bindings[index].effectivePath, oldPath);
                    Finish(action, wasEnabled, onFinished, true);
                })
                .OnCancel(operation => Finish(action, wasEnabled, onFinished, false))
                .Start();
        }

        /// <summary>Puts every key back to the defaults in the input actions asset.</summary>
        public static void ResetAll()
        {
            InputActionAsset actions = InputSystem.actions;
            if (actions == null)
            {
                return;
            }

            actions.RemoveAllBindingOverrides();
            Save();
        }

        private static void Finish(InputAction action, bool wasEnabled, Action onFinished, bool changed)
        {
            _operation?.Dispose();
            _operation = null;
            _lastRebindEndFrame = Time.frameCount;
            if (wasEnabled)
            {
                action.Enable();
            }

            if (changed)
            {
                Save();
            }

            onFinished?.Invoke();
        }

        // If another listed entry already used the new key, give it this entry's old key instead.
        private static void SwapWithAnyOtherUser(Entry changed, string newPath, string oldPath)
        {
            foreach (Entry other in Entries)
            {
                if (other == changed)
                {
                    continue;
                }

                InputAction otherAction = FindAction(other.ActionPath);
                int otherIndex = otherAction != null ? FindBindingIndex(otherAction, other.CompositePart) : -1;
                if (otherIndex >= 0 && otherAction.bindings[otherIndex].effectivePath == newPath)
                {
                    otherAction.ApplyBindingOverride(otherIndex, oldPath);
                }
            }
        }

        private static void Save()
        {
            InputActionAsset actions = InputSystem.actions;
            if (actions != null)
            {
                PlayerPrefs.SetString(SaveKey, actions.SaveBindingOverridesAsJson());
                PlayerPrefs.Save();
            }

            Changed?.Invoke();
        }

        private static InputAction FindAction(string actionPath)
        {
            InputActionAsset actions = InputSystem.actions;
            return actions != null ? actions.FindAction(actionPath) : null;
        }

        /// <summary>
        /// The binding the menu edits: for a normal action, its first keyboard/mouse binding; for a Move part, the
        /// first binding with that part's name (W for "up"; the arrow keys after it stay as a second choice).
        /// </summary>
        private static int FindBindingIndex(InputAction action, string compositePart)
        {
            for (int i = 0; i < action.bindings.Count; i++)
            {
                InputBinding binding = action.bindings[i];
                if (compositePart != null)
                {
                    if (binding.isPartOfComposite && binding.name == compositePart)
                    {
                        return i;
                    }

                    continue;
                }

                if (!binding.isComposite && !binding.isPartOfComposite && IsKeyboardOrMouse(binding))
                {
                    return i;
                }
            }

            return -1;
        }

        private static bool IsKeyboardOrMouse(InputBinding binding)
        {
            if (binding.groups != null && binding.groups.Contains(KeyboardMouseGroup))
            {
                return true;
            }

            string path = binding.effectivePath ?? string.Empty;
            return path.StartsWith("<Keyboard>") || path.StartsWith("<Mouse>");
        }
    }
}
