using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DebtDungeon.Game
{
    /// <summary>
    /// Fills a sign's message with the player's current keys: "{Player/Interact}" becomes "F". Signs never go stale
    /// when a binding changes, because the key comes from the input actions, not from the text.
    /// </summary>
    public static class SignText
    {
        private const string Open = "{";
        private const string Close = "}";

        /// <summary>The action names written as {Map/Action} in a message, in order.</summary>
        public static List<string> FindActionNames(string message)
        {
            List<string> names = new List<string>();
            int start = message.IndexOf(Open);
            while (start >= 0)
            {
                int end = message.IndexOf(Close, start + 1);
                if (end < 0)
                {
                    break;
                }

                names.Add(message.Substring(start + 1, end - start - 1));
                start = message.IndexOf(Open, end + 1);
            }

            return names;
        }

        /// <summary>Replaces each {Map/Action} with that action's current binding, as Unity displays it.</summary>
        public static string Fill(string message, InputActionAsset actions)
        {
            string result = message;
            foreach (string name in FindActionNames(message))
            {
                InputAction action = actions.FindAction(name);
                if (action == null)
                {
                    Debug.LogWarning("Sign text names an input action that doesn't exist: " + name);
                    continue;
                }

                result = result.Replace(Open + name + Close, action.GetBindingDisplayString());
            }

            return result;
        }
    }
}
