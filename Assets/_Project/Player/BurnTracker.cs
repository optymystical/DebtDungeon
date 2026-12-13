using System.Collections.Generic;
using UnityEngine;

namespace DebtDungeon.Player
{
    public class BurnTracker : MonoBehaviour
    {
        // Tracker of mob and the timestamp when the burning debuff wears off
        private Dictionary<GameObject, float> _burningMobs = new Dictionary<GameObject, float>();
        public Dictionary<GameObject, float> BurningMobs => _burningMobs;

        public void AddToTracker(GameObject target, float duration)
        {
            _burningMobs[target] = Time.time + duration;
        }
    }
}
