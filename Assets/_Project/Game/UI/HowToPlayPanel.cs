using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace DebtDungeon.Game
{
    /// <summary>
    /// The "How to Play" window: the goal and the controls. One shared class used by both the main menu and the
    /// pause menu, so the text only lives in one place. It's a plain C# class (like LoadoutEditor), not a
    /// component: the menu that owns it builds it inside its own canvas and calls Show/Hide.
    /// </summary>
    public class HowToPlayPanel
    {
        private const string GoalText =
            "Goblins, spiders and the undead are at war with each other, and with you.\n" +
            "Destroy a faction's hut (or let a raid do it for you) and an exit opens where it fell. " +
            "Reach the exit to escape the floor.\n" +
            "If you die, the run is over.";

        // <pos=35%> is TextMeshPro rich text: it starts the description at 35% of the width, so the keys and
        // their descriptions line up in two columns without needing a table or a layout group.
        // Keep each description short enough for one line: a wrapped line restarts at the left edge, not at 35%.
        // Dec 10: built from KeyBindings each time the window opens, so rebound keys show their new names.
        private static string BuildControlsText()
        {
            string move = KeyBindings.GetLabel(KeyBindings.Entries[0]) + KeyBindings.GetLabel(KeyBindings.Entries[2])
                          + KeyBindings.GetLabel(KeyBindings.Entries[1]) + KeyBindings.GetLabel(KeyBindings.Entries[3]);
            string abilities = KeyBindings.GetLabel("Player/Ability 1") + " - " + KeyBindings.GetLabel("Player/Ability 5");
            return
                $"<b>{move} / Arrow keys</b><pos=35%>Move\n" +
                "<b>Mouse</b><pos=35%>Aim\n" +
                $"<b>{KeyBindings.GetLabel("Player/Attack")}</b><pos=35%>Basic attack\n" +
                $"<b>{abilities}</b><pos=35%>Abilities\n" +
                $"<b>{KeyBindings.GetLabel("Player/Defensive Ability")}</b><pos=35%>Defensive ability\n" +
                $"<b>{KeyBindings.GetLabel("Player/Sprint")}</b><pos=35%>Movement ability\n" +
                $"<b>{KeyBindings.GetLabel("Player/Health Potion")} / {KeyBindings.GetLabel("Player/Energy Potion")}</b><pos=35%>Health / energy potion\n" +
                $"<b>{KeyBindings.GetLabel("Player/Interact")}</b><pos=35%>Open chests, use the station\n" +
                $"<b>{KeyBindings.GetLabel("Player/Open Skills")}</b><pos=35%>Character and skills\n" +
                "<b>Esc / P</b><pos=35%>Pause\n" +
                "Change any key in Options > Controls.";
        }

        // QA sweep (Dec 16): the damage-number colors and the Tab slow motion are explained here too.
        private const string ControlsNote = "Spending points and using the station only work out of combat. " +
                                            "The game slows down while the character screen is open.\n" +
                                            "Damage numbers: white/red = physical, violet = magic, green = poison, " +
                                            "\"!\" = critical hit.";

        private readonly GameObject _root;
        private readonly TMPro.TextMeshProUGUI _controlsText;

        /// <summary>
        /// Builds the window as a hidden child of parent (a menu's canvas or background).
        /// onBack runs when Back is pressed; the owning menu hides the panel and puts the selection back.
        /// </summary>
        public HowToPlayPanel(Transform parent, UnityAction onBack)
        {
            // A dark full-screen backdrop, so the menu behind it is dimmed and can't be clicked.
            RectTransform backdrop = UIKit.CreatePanel(parent, "How To Play", UIKit.Backdrop);
            UIKit.Stretch(backdrop);
            _root = backdrop.gameObject;

            RectTransform window = UIKit.CreatePanel(backdrop, "Window", UIKit.PanelColor);
            UIKit.Center(window, new Vector2(1000f, 1010f)); // QA sweep: 960 -> 1010 for the two new note lines
            UIKit.AddVerticalLayout(window, 14f, 40);

            UIKit.CreateText(window, "How to Play", 56f, TextAlignmentOptions.Center, UIKit.Accent);
            UIKit.CreateText(window, "Goal", 32f, TextAlignmentOptions.Left, UIKit.TextColor);
            UIKit.CreateText(window, GoalText, 24f, TextAlignmentOptions.Left, UIKit.MutedText);
            UIKit.CreateText(window, "Controls", 32f, TextAlignmentOptions.Left, UIKit.TextColor);
            _controlsText = UIKit.CreateText(window, BuildControlsText(), 22f, TextAlignmentOptions.Left, UIKit.TextColor);
            UIKit.CreateText(window, ControlsNote, 22f, TextAlignmentOptions.Left, UIKit.MutedText);
            BackButton = UIKit.CreateButton(window, "Back", onBack, 64f);

            _root.SetActive(false);
        }

        /// <summary>The Back button, so the owning menu can select it for keyboard navigation.</summary>
        public Button BackButton { get; }

        /// <summary>Shows the window on top of the rest of the menu and selects Back.</summary>
        public void Show()
        {
            // Last sibling = drawn last = on top of everything else in the same canvas.
            _root.transform.SetAsLastSibling();
            _controlsText.text = BuildControlsText();
            _root.SetActive(true);
            UIKit.Select(BackButton);
        }

        /// <summary>Hides the window. The owning menu decides what gets selected next.</summary>
        public void Hide()
        {
            _root.SetActive(false);
        }
    }
}
