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
            "Goblins and spiders are at war with each other, and with you.\n" +
            "Destroy a faction's hut (or let a raid do it for you) and an exit opens where it fell. " +
            "Reach the exit to escape the floor.\n" +
            "If you die, the run is over.";

        // <pos=35%> is TextMeshPro rich text: it starts the description at 35% of the width, so the keys and
        // their descriptions line up in two columns without needing a table or a layout group.
        // Keep each description short enough for one line: a wrapped line restarts at the left edge, not at 35%.
        private const string ControlsText =
            "<b>WASD / Arrow keys</b><pos=35%>Move\n" +
            "<b>Mouse</b><pos=35%>Aim\n" +
            "<b>Right-click / Space</b><pos=35%>Basic attack\n" +
            "<b>1 - 5</b><pos=35%>Abilities\n" +
            "<b>Q</b><pos=35%>Defensive ability\n" +
            "<b>Tab</b><pos=35%>Character and skills\n" +
            "<b>E</b><pos=35%>Equipment station (in your starting room)\n" +
            "<b>Esc</b><pos=35%>Pause";

        private const string ControlsNote = "Spending points and using the station only work out of combat.";

        private readonly GameObject _root;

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
            UIKit.Center(window, new Vector2(960f, 860f));
            UIKit.AddVerticalLayout(window, 14f, 40);

            UIKit.CreateText(window, "How to Play", 56f, TextAlignmentOptions.Center, UIKit.Accent);
            UIKit.CreateText(window, "Goal", 32f, TextAlignmentOptions.Left, UIKit.TextColor);
            UIKit.CreateText(window, GoalText, 24f, TextAlignmentOptions.Left, UIKit.MutedText);
            UIKit.CreateText(window, "Controls", 32f, TextAlignmentOptions.Left, UIKit.TextColor);
            UIKit.CreateText(window, ControlsText, 24f, TextAlignmentOptions.Left, UIKit.TextColor);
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
