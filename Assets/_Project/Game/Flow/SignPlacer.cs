using System.Collections.Generic;
using DebtDungeon.Core;
using DebtDungeon.FloorGen;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DebtDungeon.Game
{
    /// <summary>
    /// Puts tutorial signs on the spawn chunk's Sign markers when a floor is generated, clearing the last floor's
    /// signs first. Messages go onto the markers in reading order. Lives on the Floor prefab next to FloorGenerator.
    /// </summary>
    [DisallowMultipleComponent]
    public class SignPlacer : MonoBehaviour
    {
        [SerializeField] private FloorGenerator _floorGenerator;
        [SerializeField] private TutorialSign _signPrefab;
        [Tooltip("Only show the tutorial on floor 1; deeper floors keep the starting room clean.")]
        [SerializeField] private bool _firstFloorOnly = true;
        [Tooltip("One message per Sign marker, in reading order. {Map/Action} becomes that action's current key.")]
        [SerializeField, TextArea]
        private string[] _messages =
        {
            "Move with {Player/Move}.\nAim with the mouse.",
            "Attack with {Player/Attack}.\nAbilities {Player/Ability 1} - {Player/Ability 5}, defend with {Player/Defensive Ability}.",
            "Dodge or blink with {Player/Sprint}.\nOpen chests with {Player/Interact}.",
            "Destroy a faction's hut and an exit opens where it fell.\nReach it to go deeper."
        };

        private readonly List<TutorialSign> _signs = new List<TutorialSign>();

        /// <summary>The sign messages as written, before keys are filled in. Tests check every {action} is real.</summary>
        public IReadOnlyList<string> Messages => _messages;

        private void OnEnable()
        {
            GameEvents.FloorGenerated += OnFloorGenerated;
        }

        private void OnDisable()
        {
            GameEvents.FloorGenerated -= OnFloorGenerated;
        }

        private void OnFloorGenerated(IFloorQuery floor)
        {
            ClearSigns();
            if (floor == null || _floorGenerator == null || _signPrefab == null)
            {
                return;
            }

            if (_firstFloorOnly && floor.Depth > 1)
            {
                return;
            }

            IReadOnlyList<Vector3> positions = _floorGenerator.SignPositions;
            int count = Mathf.Min(positions.Count, _messages.Length);
            for (int i = 0; i < count; i++)
            {
                TutorialSign sign = Instantiate(_signPrefab, positions[i], Quaternion.identity);
                sign.Initialize(SignText.Fill(_messages[i], InputSystem.actions));
                _signs.Add(sign);
            }
        }

        private void ClearSigns()
        {
            foreach (TutorialSign sign in _signs)
            {
                if (sign != null)
                {
                    Destroy(sign.gameObject);
                }
            }

            _signs.Clear();
        }
    }
}
