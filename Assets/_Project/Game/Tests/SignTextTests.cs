using NUnit.Framework;
using UnityEditor;
using UnityEngine.InputSystem;

namespace DebtDungeon.Game.Tests
{
    /// <summary>Edit Mode tests for tutorial sign text (Trello: "Tutorial signs in the start chunk").</summary>
    public class SignTextTests
    {
        private const string ActionsPath = "Assets/_Project/Settings/InputSystem_Actions.inputactions";
        private const string FloorPrefabPath = "Assets/_Project/Prefabs/FloorGen/Floor.prefab";

        [Test]
        public void FindActionNames_ReadsEveryPlaceholderInOrder()
        {
            CollectionAssert.AreEqual(new[] { "Player/Move", "Player/Interact" },
                                      SignText.FindActionNames("Move {Player/Move}, open {Player/Interact}."));
        }

        // Acceptance test: does each sign match the current controls? Every {action} must exist in the input actions,
        // so a renamed or removed action fails here instead of showing a broken sign in game
        [Test]
        public void EverySignMessage_NamesRealInputActions()
        {
            InputActionAsset actions = AssetDatabase.LoadAssetAtPath<InputActionAsset>(ActionsPath);
            Assert.IsNotNull(actions, "Missing " + ActionsPath);

            SignPlacer placer = AssetDatabase.LoadAssetAtPath<SignPlacer>(FloorPrefabPath);
            Assert.IsNotNull(placer, "The Floor prefab has no SignPlacer.");
            Assert.GreaterOrEqual(placer.Messages.Count, 3);

            foreach (string message in placer.Messages)
            {
                foreach (string name in SignText.FindActionNames(message))
                {
                    Assert.IsNotNull(actions.FindAction(name), "Sign names a missing action: " + name);
                }
            }
        }
    }
}
