using DebtDungeon.Core;
using System.Collections.Generic;
using UnityEngine;
using static PlasticGui.WorkspaceWindow.Merge.MergeInProgress;

namespace DebtDungeon.Player
{
    public class MeltTracker : MonoBehaviour
    {
        [SerializeField] private PassiveDefinition _meltDefinition;
        [SerializeField] private GameObject _player;
        [SerializeField] private AbilityRunner _runner;

        // Tracker of mob and the timestamp when the melt debuff wears off
        private Dictionary<GameObject, float> _meltedMobs = new Dictionary<GameObject, float>();

        // Debuff Tracker
        //private Dictionary<Health, (float, int)> _frostBitenMobs = new Dictionary<Health, (float, int)>();
        //public Dictionary<Health, (float, int)> FrostBitenMobs => _frostBitenMobs;

        private void OnEnable()
        {
            GameEvents.ActorDamaged += OnActorDamaged;
        }

        private void OnDisable()
        {
            GameEvents.ActorDamaged -= OnActorDamaged;
        }

        public void AddToTracker(GameObject target, float duration)
        {
            _meltedMobs[target] = Time.time + duration;
        }

        private void OnActorDamaged(Health targetHealth, DamageInfo info, int damageTaken)
        {
            // Only mobs can be melted
            if (info.SourceFaction != Faction.Player)
            {
                // If mob is currently Melting, hurt it
                if (_meltedMobs.TryGetValue(info.Source, out float timeStamp) && Time.time <= timeStamp)
                {
                    DamageInfo newInfo = new DamageInfo(_meltDefinition.MeltDamage, DamageType.Magic,
                        _player, Faction.Player);
                    info.Source.GetComponent<Health>().TakeDamage(newInfo);
                }
            }
        }
    }
}
