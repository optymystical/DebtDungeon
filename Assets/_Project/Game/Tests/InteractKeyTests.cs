using NUnit.Framework;
using UnityEngine.InputSystem;

namespace DebtDungeon.Game.Tests
{
    /// <summary>Edit Mode tests for the key shown in "[F] Open" / "[F] Descend" prompts (QA card "Next Floor").</summary>
    public class InteractKeyTests
    {
        [Test]
        public void ShowsTheBoundKeyboardKey()
        {
            InputAction action = new InputAction("Interact", binding: "<Keyboard>/f");
            Assert.AreEqual("F", InteractKey.NameOf(action));
        }

        [Test]
        public void FollowsARebind()
        {
            InputAction action = new InputAction("Interact", binding: "<Keyboard>/f");
            action.ApplyBindingOverride("<Keyboard>/e");
            Assert.AreEqual("E", InteractKey.NameOf(action));
        }

        [Test]
        public void FallsBackToF_WithNoAction()
        {
            Assert.AreEqual("F", InteractKey.NameOf(null));
        }
    }
}
