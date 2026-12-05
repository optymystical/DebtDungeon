using DebtDungeon.Core;
using System.Collections.Generic;
using UnityEngine;

namespace DebtDungeon.Player
{
    public class TestAbilities : MonoBehaviour
    {
        [SerializeField] private AbilityRunner _abilityRunner;
        [SerializeField] private List<AbilityDefinition> _testAbilities;

        private void Start()
        {
            Debug.Log("TestAbilities");
            foreach (AbilityDefinition ability in _testAbilities)
            {
                _abilityRunner.GrantAbility(ability);
            }
        }
    }
}
