using UnityEngine;

namespace DebtDungeon.Progression
{
    public abstract class ConsumableDefinition : ScriptableObject
    {
        [Header("Identity")]
        [Tooltip("Unique id, e.g. \"health_potion\". Used for lookups and logs; never shown to the player.")]
        [SerializeField] private string _id;

        [SerializeField] private string _displayName;

        [SerializeField, TextArea] private string _description;

        [SerializeField] private Sprite _icon;

        // How much gold it can be sold for in town
        [SerializeField] private int _cost;

        // How strong its effect, ie how many hit points a healing potion restores
        [SerializeField] private int _magnitude;

        /// <summary>Unique id, e.g. "health_potion".</summary>
        public string Id => _id;

        /// <summary>Name shown in the UI, e.g. "Health Potion".</summary>
        public string DisplayName => _displayName;

        /// <summary>Tooltip text.</summary>
        public string Description => _description;

        /// <summary>Icon for the loadout screen.</summary>
        public Sprite Icon => _icon;

        // To show on the player's UI
        public int Cost => _cost;
        public int Magnitude => _magnitude;

        public abstract void Use(GameObject user, int magnitude);
    }
}
