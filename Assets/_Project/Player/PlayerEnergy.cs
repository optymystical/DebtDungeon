using DebtDungeon.Core;
using System;
using UnityEngine;

namespace DebtDungeon.Player
{
    public class PlayerEnergy : MonoBehaviour
    {
        [SerializeField] private int _maxEnergy = 100;
        [SerializeField] private int _currentEnergy = 100;
        [SerializeField] private int _rechargeRate = 10; // per second

        private float _timer = 0f;
        public int MaxEnergy => _maxEnergy;
        public int CurrentEnergy => _currentEnergy;

        // Update is called once per frame
        private void Update()
        {
            _timer += Time.unscaledDeltaTime;
            if (_timer >= 1f)
            {
                RechargeEnergy(_rechargeRate);
                _timer = 0f; 
            }
        }

        // Adds energy to _energyCurrent
        public void RechargeEnergy(int rechargeRate)
        {
            _currentEnergy += rechargeRate;
            if (_currentEnergy >= _maxEnergy)
            {
                _currentEnergy = _maxEnergy;
            }
        }

        // Called by abilities that are trying to use energy
        public bool UseEnergy(int energy)
        {
            if (_currentEnergy - energy < 0)
            {
                return false;
            }
            _currentEnergy -= energy;
            return true;
        }
    }
}
