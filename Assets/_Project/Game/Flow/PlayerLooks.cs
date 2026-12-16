using System;
using DebtDungeon.Core;
using DebtDungeon.Progression;
using UnityEngine;

namespace DebtDungeon.Game
{
    /// <summary>
    /// QA sweep (Dec 16, Chris/Claude; cards "Bow animation fix" and "Using magic scroll still shows wand"): which
    /// top-down art the player uses for each combination of held and worn gear. Martial: weapon x armor (Sword,
    /// Greatsword, Shortbow x Leather Jerkin, Leather Coat, Plate Mail = 9 looks). Magic: focus x shroud (Wand or
    /// Scroll with the Bastion shroud = 2 looks).
    /// Lives in Game because it links Progression's items to Core's frame sets, and only Game may see both.
    /// PlayerBootstrap reads it when the player spawns and again whenever the loadout changes.
    /// </summary>
    [CreateAssetMenu(fileName = "PlayerLooks", menuName = "Debt Dungeon/Player Looks")]
    public class PlayerLooks : ScriptableObject
    {
        /// <summary>One look: the frames to show while this held item and this worn item are equipped.</summary>
        [Serializable]
        public class Look
        {
            [Tooltip("Weapon (Martial) or focus (Magic).")]
            public EquipmentDefinition Held;

            [Tooltip("Armor (Martial) or shroud (Magic).")]
            public EquipmentDefinition Worn;

            public SpriteFrameSet Frames;
        }

        [SerializeField] private Look[] _looks = new Look[0];

        /// <summary>
        /// The frames for this held + worn pair. If there's no exact pair, the first look with the same held item
        /// (the weapon matters most for reading an attack). Null if nothing matches; the archetype's default stays.
        /// </summary>
        public SpriteFrameSet Find(EquipmentDefinition held, EquipmentDefinition worn)
        {
            Look heldOnly = null;
            foreach (Look look in _looks)
            {
                if (look == null || look.Frames == null || look.Held != held)
                {
                    continue;
                }

                if (look.Worn == worn)
                {
                    return look.Frames;
                }

                if (heldOnly == null)
                {
                    heldOnly = look;
                }
            }

            return heldOnly != null ? heldOnly.Frames : null;
        }
    }
}
