using UnityEngine.InputSystem;

namespace DebtDungeon.Game
{
    /// <summary>The keyboard key bound to an input action, for "[F] Open"-style prompts. Follows rebinds.</summary>
    public static class InteractKey
    {
        private const string Fallback = "F";

        public static string NameOf(InputAction action)
        {
            if (action == null)
            {
                return Fallback;
            }

            foreach (InputBinding binding in action.bindings)
            {
                // effectivePath includes any rebind override, so a rebound key shows up here
                if (binding.effectivePath.StartsWith("<Keyboard>"))
                {
                    return InputControlPath.ToHumanReadableString(binding.effectivePath,
                        InputControlPath.HumanReadableStringOptions.OmitDevice);
                }
            }

            return Fallback;
        }
    }
}
