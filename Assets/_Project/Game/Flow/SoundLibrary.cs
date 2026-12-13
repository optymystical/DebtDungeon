using UnityEngine;

namespace DebtDungeon.Game
{
    /// <summary>
    /// Dec 10 (Chris/Claude): the world sounds Game plays itself, in one asset (Data/Audio/SoundLibrary.asset)
    /// referenced from GameAudio in Main. Arrays hold variations: one is picked at random each time, with a small
    /// random pitch change, so repeated sounds (footsteps, skittering) don't sound like a machine gun.
    /// Player, ability and pickup sounds stay where they already are (Player.prefab, ability assets, GameAudio).
    /// </summary>
    [CreateAssetMenu(fileName = "SoundLibrary", menuName = "Debt Dungeon/Audio/Sound Library")]
    public class SoundLibrary : ScriptableObject
    {
        [Header("Player")]
        [SerializeField] private AudioClip[] _footstepsStone = new AudioClip[0];
        [SerializeField] private AudioClip[] _footstepsWater = new AudioClip[0];
        [Tooltip("Plays when the player becomes slowed (webs, spider attacks).")]
        [SerializeField] private AudioClip _slowed;
        [SerializeField] private AudioClip _playerDeath;

        [Header("Creatures (heard before they're seen)")]
        [SerializeField] private AudioClip[] _spiderSkitter = new AudioClip[0];
        [SerializeField] private AudioClip[] _goblinPatter = new AudioClip[0];
        [SerializeField] private AudioClip[] _undeadRattle = new AudioClip[0];
        [Tooltip("An enemy hurt by something other than the player (raids, traps). The player's own hits already have weapon sounds.")]
        [SerializeField] private AudioClip _enemyHurt;
        [SerializeField] private AudioClip _goblinDeath;
        [SerializeField] private AudioClip _spiderDeath;
        [SerializeField] private AudioClip _undeadDeath;

        [Header("World")]
        [SerializeField] private AudioClip _trapArm;
        [SerializeField] private AudioClip _trapStrike;
        [SerializeField] private AudioClip _structureDestroyed;
        [SerializeField] private AudioClip _raidHorn;
        [SerializeField] private AudioClip _exitAppear;

        [Header("Enemy cues (Dec 13, from AI's AISoundCues)")]
        [SerializeField] private AudioClip _undeadRaised;
        [SerializeField] private AudioClip _spiderSummon;
        [SerializeField] private AudioClip _spiderHatch;

        [Header("Positional audio")]
        [Tooltip("Within this many tiles a world sound plays at full volume.")]
        [SerializeField, Min(0.1f)] private float _fullVolumeDistance = 3f;
        [Tooltip("Beyond this many tiles a world sound is silent. About a screen and a half.")]
        [SerializeField, Min(1f)] private float _silentDistance = 16f;

        public AudioClip[] FootstepsStone => _footstepsStone;
        public AudioClip[] FootstepsWater => _footstepsWater;
        public AudioClip Slowed => _slowed;
        public AudioClip PlayerDeath => _playerDeath;
        public AudioClip[] SpiderSkitter => _spiderSkitter;
        public AudioClip[] GoblinPatter => _goblinPatter;
        public AudioClip[] UndeadRattle => _undeadRattle;
        public AudioClip EnemyHurt => _enemyHurt;
        public AudioClip GoblinDeath => _goblinDeath;
        public AudioClip SpiderDeath => _spiderDeath;
        public AudioClip UndeadDeath => _undeadDeath;
        public AudioClip TrapArm => _trapArm;
        public AudioClip TrapStrike => _trapStrike;
        public AudioClip StructureDestroyed => _structureDestroyed;
        public AudioClip RaidHorn => _raidHorn;
        public AudioClip ExitAppear => _exitAppear;
        public AudioClip UndeadRaised => _undeadRaised;
        public AudioClip SpiderSummon => _spiderSummon;
        public AudioClip SpiderHatch => _spiderHatch;
        public float FullVolumeDistance => _fullVolumeDistance;
        public float SilentDistance => _silentDistance;

        /// <summary>A random clip from a set, or null if the set is empty.</summary>
        public static AudioClip Pick(AudioClip[] set)
        {
            if (set == null || set.Length == 0)
            {
                return null;
            }
            return set[Random.Range(0, set.Length)];
        }
    }
}
