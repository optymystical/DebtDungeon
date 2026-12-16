using DebtDungeon.Core;
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using static DebtDungeon.Player.SprintSkillDefinition;

namespace DebtDungeon.Player
{
    public class AbilityRunner : MonoBehaviour, IAbilityUser, IDefenseModifier
    {
        [Header("References")]
        [SerializeField] private GameObject _player;
        [SerializeField] private PlayerCombatState _playerCombatState;
        [SerializeField] private PlayerEnergy _playerEnergy;
        [SerializeField] private StatusEffects _statusEffects;
        [SerializeField] private PlayerController _playerController;
        [SerializeField] private SpriteRenderer _playerSprite;
        // Dec 6 (Chris/Claude): any Collider2D. The player's body is now a circle (it was the old triangle, which
        // turned with the player and jammed in one-tile-wide hallways). Only .enabled is used.
        [SerializeField] private Collider2D _playerCollider;
        [SerializeField] private Health _health;

        // Burden rework (Chris's card): Martial burden shortens the dodge and its i-frames; Magic burden makes
        // blink recharge slower. Values are per burden step (0, 1 or 2), so they scale with any distance or cooldown.
        [Header("Burden (per step)")]
        [Tooltip("Blink cooldown added per burden step, as a fraction of its base cooldown (0.2 = +20%).")]
        [SerializeField, Min(0f)] private float _blinkCooldownPerBurdenStep = 0.2f;

        [Tooltip("Dodge distance lost per burden step, as a fraction (0.15 = 15% shorter).")]
        [SerializeField, Range(0f, 0.5f)] private float _dodgeDistanceLossPerBurdenStep = 0.15f;

        [Tooltip("Seconds of dodge i-frames lost per burden step.")]
        [SerializeField, Min(0f)] private float _dodgeIFrameLossPerBurdenStep = 0.05f;

        private List<AbilityDefinition> _abilities = new List<AbilityDefinition>();
        private Dictionary<AbilityDefinition, float> _readyTime = new Dictionary<AbilityDefinition, float>();
        private IStatProvider _stats;
        private float _quickLoadMultiplier = 1f;

        [Header("Sound Effects")]
        private AudioSource _audioSource;
        [SerializeField] private AudioClip _errorClip;
        [SerializeField] private AudioClip _boltClip;
        [SerializeField] private AudioClip _arrowClip;
        [SerializeField] private AudioClip _swordClip;
        [SerializeField] private AudioClip _blinkClip;
        [SerializeField] private AudioClip _dodgeClip; 
        [Tooltip("Plays when Body Slam connects with something that has Health (Dec 13).")]
        [SerializeField] private AudioClip _bodySlamHitClip;

        // Ability Slots
        private AbilityDefinition _ability1 = null;
        private AbilityDefinition _ability2 = null;
        private AbilityDefinition _ability3 = null;
        private AbilityDefinition _ability4 = null;
        private AbilityDefinition _ability5 = null;
        private AbilityDefinition _defensiveAbility = null;
        private AbilityDefinition _sprintAbility = null;

        // Timer Coroutines
        private Coroutine _windingUpCoroutine = null;
        private Coroutine _active1Coroutine = null;
        private Coroutine _active2Coroutine = null;
        private Coroutine _active3Coroutine = null;
        private Coroutine _active4Coroutine = null;
        private Coroutine _active5Coroutine = null;
        private Coroutine _defensiveCoroutine = null;
        private Coroutine _sprintCoroutine = null;
        private Coroutine _sprintingTimer = null;
        private Coroutine _iFrameCoroutine = null;

        // Wrap-up additions (Chris/Claude): passives and timed barriers
        private int _pendingAccuracyBonus;   // Limber: waiting for the next attack
        private float _pendingBonusUntil;

        // Events
        public event Action<bool> PlayerAttacking;
        /// <summary>Art pass (Chris/Claude): a basic attack or skill started winding up; the float is its windup time.</summary>
        public event Action<float> PlayerWindingUp;
        /// <summary>Art pass: a skill's windup ended and it fired (basic attacks use PlayerAttacking).</summary>
        public event Action PlayerSkillReleased;
        public event Action PlayerBlinking;
        public event Action PlayerDodging;
        public event Action<int> AbilityReady;
        public event Action<int> InsufficientEnergy;

        private void Awake()
        {
            GameObject owner = _player != null ? _player : gameObject;
            _audioSource = owner.GetComponent<AudioSource>();
        }

        private void OnEnable()
        {
            GameEvents.ActorDamaged += HandleActorDamaged;
        }

        private void OnDisable()
        {
            GameEvents.ActorDamaged -= HandleActorDamaged;
            _windingUpCoroutine = null;
            _active1Coroutine = null;
            _active2Coroutine = null;
            _active3Coroutine = null;
            _active4Coroutine = null;
            _active5Coroutine = null;
            _defensiveCoroutine = null;
            _sprintCoroutine = null;
            _sprintingTimer = null;
            _iFrameCoroutine = null;
        }

        // ---- Passives (wrap-up additions) ----

        // Limber: when one of the player's attacks lands on someone else, the next attack gets the bonus.
        private void HandleActorDamaged(Health target, DamageInfo damage, int damageTaken)
        {
            if (damage.Source == null || damage.Source != _player || target == _health)
            {
                return;
            }

            int bonus = 0;
            float window = 0f;
            foreach (AbilityDefinition ability in _abilities)
            {
                if (ability is PassiveDefinition passive && passive.AccuracyBonusAfterHit != 0)
                {
                    bonus += passive.AccuracyBonusAfterHit;
                    window = Mathf.Max(window, passive.BonusWindow);
                }
            }

            if (bonus != 0)
            {
                // Doesn't stack: a new hit just refreshes the same bonus.
                _pendingAccuracyBonus = bonus;
                _pendingBonusUntil = Time.time + window;
            }
        }

        // QA sweep (Dec 16): Accuracy from levels (+2 per level). Progression owns the rule; Game's PlayerBootstrap
        // hands the number over at spawn and on every level-up.
        private int _levelAccuracyBonus;

        /// <summary>The character's Accuracy before one-off bonuses like Limber: 100 plus the level bonus.</summary>
        public int AttackAccuracy => CombatRules.BaseAccuracy + _levelAccuracyBonus;

        /// <summary>QA sweep (Dec 16): set by Game whenever the level changes (0 or more).</summary>
        public void SetLevelAccuracyBonus(int bonus)
        {
            _levelAccuracyBonus = Mathf.Max(0, bonus);
        }

        /// <summary>
        /// Accuracy for the attack starting now: 100 plus the level bonus, plus Limber's bonus if it's waiting (then
        /// it's used up).
        /// </summary>
        private int ConsumeAttackAccuracy()
        {
            int accuracy = AttackAccuracy;
            if (_pendingAccuracyBonus != 0 && Time.time <= _pendingBonusUntil)
            {
                accuracy += _pendingAccuracyBonus;
            }

            _pendingAccuracyBonus = 0;
            return accuracy;
        }

        /// <summary>Core v1.7: Close Quarters makes enemy melee attacks less accurate against the player.</summary>
        public int GetDefenderAccuracyModifier(bool isMeleeAttack)
        {
            if (!isMeleeAttack)
            {
                return 0;
            }

            int modifier = 0;
            foreach (AbilityDefinition ability in _abilities)
            {
                if (ability is PassiveDefinition passive)
                {
                    modifier += passive.MeleeAccuracyAgainstYou;
                }
            }
            return modifier;
        }

        // ---- Dec 13 (Chris/Claude): Chill, Degrade and Mark, the third node of the Cold, Acid and Rapid Weapons
        // trees. Same pattern as Close Quarters above: look through the granted passives and use whichever sets
        // the value. A passive from an equipment tree is only granted while that gear is worn (AbilityGranter),
        // so Mark only works with the bow on.

        /// <summary>Chill: how much longer Frost-slowed enemies take to attack (1 = no Chill).</summary>
        public float GetChillAttackTimeMultiplier()
        {
            float multiplier = 1f;
            foreach (AbilityDefinition ability in _abilities)
            {
                if (ability is PassiveDefinition passive && passive.ChillAttackTimeMultiplier > multiplier)
                {
                    multiplier = passive.ChillAttackTimeMultiplier;
                }
            }
            return multiplier;
        }

        /// <summary>Degrade: Accuracy added to attacks against enemies stained by Glob (0 = no Degrade).</summary>
        public int GetDegradeAccuracy()
        {
            int accuracy = 0;
            foreach (AbilityDefinition ability in _abilities)
            {
                if (ability is PassiveDefinition passive)
                {
                    accuracy += passive.DegradeAccuracy;
                }
            }
            return accuracy;
        }

        /// <summary>Mark: the granted Mark passive, or null if the player doesn't have one.</summary>
        public PassiveDefinition GetMarkPassive()
        {
            foreach (AbilityDefinition ability in _abilities)
            {
                if (ability is PassiveDefinition passive && passive.MarkMaxStacks > 0)
                {
                    return passive;
                }
            }
            return null;
        }

        /// <summary>Careful Steps: burden steps taken off by granted passives. Game applies it to movement.</summary>
        public int GetBurdenRelief()
        {
            int relief = 0;
            foreach (AbilityDefinition ability in _abilities)
            {
                if (ability is PassiveDefinition passive)
                {
                    relief += passive.BurdenRelief;
                }
            }
            return relief;
        }

        // ---- Timed barriers (Shield, Brace) ----

        /// <summary>
        /// Puts an absorber in front of armor and the Shroud for duration seconds, then removes it and its visual.
        /// </summary>
        public void AddTimedAbsorber(IDamageAbsorber absorber, float duration, GameObject visual)
        {
            if (_health == null || absorber == null)
            {
                return;
            }

            _health.AddAbsorber(absorber, true);
            StartCoroutine(RemoveAbsorberLater(absorber, duration, visual));
        }

        private IEnumerator RemoveAbsorberLater(IDamageAbsorber absorber, float duration, GameObject visual)
        {
            yield return new WaitForSeconds(duration);

            if (_health != null)
            {
                _health.RemoveAbsorber(absorber);
            }

            if (visual != null)
            {
                Destroy(visual);
            }
        }

        /// <summary>Adds an ability and slots it by its Kind. Granting one it already has does nothing.</summary>
        public void GrantAbility(AbilityDefinition ability)
        {
            if (!_abilities.Contains(ability))
            {
                _abilities.Add(ability);

                if (ability.Kind == AbilityKind.Active)
                {
                    TryAddActiveToSlot(ability);
                }
                else if (ability.Kind == AbilityKind.Defensive)
                {
                    // Dodge and blink are Defensive-kind too, but they have their own key (Shift), so they go by
                    // type, not by which one was granted first. A tree defensive (Shield) always gets Q.
                    if (ability is SprintSkillDefinition)
                    {
                        _sprintAbility = ability;
                    }
                    else
                    {
                        _defensiveAbility = ability;
                    }
                }
            }
        }

        /// <summary>
        /// Removes an ability and frees its slot. Used when an upgrade node replaces it (Crackle becomes Crackle II)
        /// or when the loadout changes. Revoking one it doesn't have does nothing.
        /// </summary>
        public void RevokeAbility(AbilityDefinition ability)
        {
            _abilities.Remove(ability);

            if (ability.Kind == AbilityKind.Active || ability.Kind == AbilityKind.Defensive)
            {
                RemoveFromSlot(ability);
            }
        }

        /// <summary>True if this ability is currently granted.</summary>
        public bool HasAbility(AbilityDefinition ability)
        {
            if (_abilities.Contains(ability))
            {
                return true;
            }
            return false;
        }

        private bool TryAddActiveToSlot(AbilityDefinition ability)
        {
            if (!_ability1)
            {
                _ability1 = ability;
            }
            else if (!_ability2)
            {
                _ability2 = ability;
            }
            else if (!_ability3)
            {
                _ability3 = ability;
            }
            else if (!_ability4)
            {
                _ability4 = ability;
            }
            else if (!_ability5)
            {
                _ability5 = ability;
            }
            else
            {
                return false;
            }
            return true;
        }

        private void RemoveFromSlot(AbilityDefinition ability)
        {
            if (_ability1 == ability)
            {
                _ability1 = null;
            }
            else if (_ability2 == ability)
            {
                _ability2 = null;
            }
            else if (_ability3 == ability)
            {
                _ability3 = null;
            }
            else if (_ability4 == ability)
            {
                _ability4 = null;
            }
            else if (_ability5 == ability)
            {
                _ability5 = null;
            }
            else if (_defensiveAbility == ability)
            {
                _defensiveAbility = null;
            }
            else if (_sprintAbility == ability)
            {
                _sprintAbility = null;
            }
        }

        public void SetStats(IStatProvider stats)
        {
            _stats = stats;
        }

        // ---- Wrap-up additions (Chris/Claude): read-only info for skills and the HUD ability bar ----

        /// <summary>The granted basic attack (from the weapon or Foci), or null if none.</summary>
        public BasicAttackDefinition CurrentBasicAttack
        {
            get
            {
                foreach (AbilityDefinition ability in _abilities)
                {
                    if (ability.Kind == AbilityKind.BasicAttack)
                    {
                        return ability as BasicAttackDefinition;
                    }
                }
                return null;
            }
        }

        /// <summary>
        /// Power for a stat (stat / 10, or 1 before stats are set), after Strengthened / Weakened.
        /// The same rule the basic attack uses, so skills scale the same way.
        /// </summary>
        public float GetModifiedPower(StatType stat)
        {
            float power = _stats != null ? StatRules.GetPower(_stats.GetStat(stat)) : 1f;

            if (_statusEffects != null && _statusEffects.StrengthenedStacks > 0)
            {
                // Str1 +50%   Str2 +100%   Str3 +150%
                power += (power * _statusEffects.StrengthenedStacks) / 2;
            }
            else if (_statusEffects != null && _statusEffects.WeakenedStacks > 0)
            {
                // Weak1 -20%   Weak2 -40%   Weak3 -60%
                power -= power * (0.2f * _statusEffects.WeakenedStacks);
            }
            return power;
        }

        /// <summary>Power for a stat (stat / 10, or 1 before stats are set), without status effects. For shields.</summary>
        public float GetPower(StatType stat)
        {
            return _stats != null ? StatRules.GetPower(_stats.GetStat(stat)) : 1f;
        }

        /// <summary>What one basic attack hit would deal right now (0 with no basic attack).</summary>
        public int GetBasicAttackDamage()
        {
            BasicAttackDefinition basicAttack = CurrentBasicAttack;
            if (basicAttack == null)
            {
                return 0;
            }
            return Mathf.RoundToInt(basicAttack.BaseDamage * GetModifiedPower(basicAttack.ScalingStat));
        }

        /// <summary>The ability in a key slot: 1–5 for actives, 6 for the defensive (Q), 7 for sprint. Null if empty.</summary>
        public AbilityDefinition GetSlot(int num)
        {
            switch (num)
            {
                case 1: return _ability1;
                case 2: return _ability2;
                case 3: return _ability3;
                case 4: return _ability4;
                case 5: return _ability5;
                case 6: return _defensiveAbility;
                case 7: return _sprintAbility;
                default: return null;
            }
        }

        /// <summary>Seconds until this ability can be used again (0 when ready).</summary>
        public float GetCooldownRemaining(AbilityDefinition ability)
        {
            if (ability == null || !_readyTime.TryGetValue(ability, out float readyAt))
            {
                return 0f;
            }
            return Mathf.Max(0f, readyAt - Time.time);
        }

        // Tests if an ability is off cooldown
        private bool IsReady(AbilityDefinition ability)
        {
            // Never used yet means it isn't in the dictionary, so it's ready
            if (!_readyTime.TryGetValue(ability, out float readyAt))
            {
                return true;
            }
            return Time.time >= readyAt;
        }

        public bool TryUseBasicAttack(Vector2 direction)
        {
            BasicAttackDefinition basicAttack = null;

            // Since player should only have one, find first basic attack
            foreach (AbilityDefinition ability in _abilities)
            {
                if (ability.Kind == AbilityKind.BasicAttack)
                {
                    basicAttack = ability as BasicAttackDefinition; // Wrap-up fix: 'as' returns null instead of throwing
                    break;
                }
            }

            // Cancel if can't attack now
            if (!basicAttack || !IsReady(basicAttack) || _windingUpCoroutine != null)
            {
                return false;
            }

            // Player is able to make a basic attack, so starting attack
            _windingUpCoroutine = StartCoroutine(WindingUp(basicAttack, direction, basicAttack.IsHeavy));
            return true;
        }

        // From PlayerController input. Assumes player can only have one defensive ability at a time
        public bool TryUseAbility(int num)
        {
            return TryUseAbility(num, Vector2.right);
        }

        /// <summary>Uses the ability in a key slot, aimed in direction (player to mouse).</summary>
        public bool TryUseAbility(int num, Vector2 direction)
        {
            // Identify which ability is being used
            AbilityDefinition activeAbility = GetSlot(num);

            // Cancel if can't use it now
            if (!activeAbility || !IsReady(activeAbility) || _windingUpCoroutine != null)
            {
                return false;
            }

            // Abort if ability is Quick Step and Sprint isn't on CD
            if (activeAbility is QuickStepDefinition && _sprintCoroutine == null)
            {
                return false;
            }

            // Use energy, canceling if can't
            if (_playerEnergy.UseEnergy(activeAbility.EnergyCost))
            {
                _readyTime[activeAbility] = Time.time + activeAbility.Cooldown;

                // Magic burden: each step adds a share of blink's base cooldown (0.2 per step = +20% / +40%).
                float burdenCooldown = 0f;
                if (activeAbility is SprintSkillDefinition sprintSkill && sprintSkill.Type == SprintType.Blink)
                {
                    burdenCooldown = activeAbility.Cooldown * _blinkCooldownPerBurdenStep * GetBurdenStep();
                    _readyTime[activeAbility] += burdenCooldown;
                }

                if (activeAbility == _ability1)
                {
                    _active1Coroutine = StartCoroutine(Active1Timer(activeAbility.Cooldown));
                }
                else if (activeAbility == _ability2)
                {
                    _active2Coroutine = StartCoroutine(Active2Timer(activeAbility.Cooldown));
                }
                else if (activeAbility == _ability3)
                {
                    _active3Coroutine = StartCoroutine(Active3Timer(activeAbility.Cooldown));
                }
                else if (activeAbility == _ability4)
                {
                    _active4Coroutine = StartCoroutine(Active4Timer(activeAbility.Cooldown));
                }
                else if (activeAbility == _ability5)
                {
                    _active5Coroutine = StartCoroutine(Active5Timer(activeAbility.Cooldown));
                }
                else if (activeAbility == _defensiveAbility)
                {
                    _defensiveCoroutine = StartCoroutine(DefensiveTimer(activeAbility.Cooldown));
                }
                else if (activeAbility == _sprintAbility)
                {
                    _sprintCoroutine = StartCoroutine(SprintTimer(activeAbility.Cooldown + burdenCooldown));
                }

                // Wrap-up addition: real skills run after their windup. Placeholder assets still do nothing.
                if (activeAbility is SkillDefinition skill)
                {
                    _windingUpCoroutine = StartCoroutine(SkillWindup(skill, direction));
                }
                return true;
            }
            InsufficientEnergy?.Invoke(num);
            SoundSettings.PlaySfx(_audioSource, _errorClip);
            return false;
        }

        public void Sprint(SprintType type, Vector2 direction, float distance, float duration)
        {
            // Block player input and make invulnerable
            _playerController.BeginSprint();
            _health.SetInvulnerable(true);

            // Start timer which will revert the player
            _sprintingTimer = StartCoroutine(SprintingTimer(duration));

            if (type == SprintType.Blink)
            {
                _playerSprite.enabled = false;
                _playerCollider.enabled = false;
                PlayerBlinking?.Invoke();
                SoundSettings.PlaySfx(_audioSource, _blinkClip);
                _playerController.Blink(direction, distance);
            }
            else
            {
                // Martial burden: each step shortens the roll (15% per step) and its i-frames (0.05 s per step).
                // As a fraction of the distance it can never go negative, however short the roll is.
                int burdenStep = GetBurdenStep();
                float distanceMultiplier = Mathf.Max(0f, 1f - _dodgeDistanceLossPerBurdenStep * burdenStep);

                // Increase distanceMultiplier if Nimble passive is present
                foreach (AbilityDefinition ability in _abilities)
                {
                    if (ability is PassiveDefinition passive && passive.DodgeDistanceMultiplier != 0)
                    {
                        distanceMultiplier *= passive.DodgeDistanceMultiplier;
                    }
                }

                Vector2 start = _playerController.transform.position;
                PlayerDodging?.Invoke();
                SoundSettings.PlaySfx(_audioSource, _dodgeClip);
                _playerController.BeginDodge(start + direction * (distance * distanceMultiplier));

                float iFrames = Mathf.Max(0f, duration - _dodgeIFrameLossPerBurdenStep * burdenStep);
                if (iFrames < duration)
                {
                    _iFrameCoroutine = StartCoroutine(EndInvulnerabilityAfter(iFrames));
                }
            }
        }

        // 0, 1 or 2 (PlayerController clamps it). Burden comes from the loadout through Game's PlayerBootstrap.
        private int GetBurdenStep()
        {
            return _playerController != null ? _playerController.CurrentBurdenStep : 0;
        }

        // Dodge only: ends the i-frames before the roll itself ends, so a heavier character is exposed for
        // the last part of the roll. SprintingTimer still ends the roll (and sets vulnerable again) as before.
        private IEnumerator EndInvulnerabilityAfter(float seconds)
        {
            yield return new WaitForSeconds(seconds);
            _iFrameCoroutine = null;
            _health.SetInvulnerable(false);
        }

        // Once sprinting is done, tell player to return to normal 
        private IEnumerator SprintingTimer(float duration)
        {
            yield return new WaitForSeconds(duration);
            _sprintingTimer = null;

            // reenable player sprite, input, make targetable, and vulnerable
            _playerSprite.enabled = true;
            _playerCollider.enabled = true;
            _playerController.EndSprint();
            _health.SetInvulnerable(false);
        }

        private IEnumerator WindingUp(BasicAttackDefinition basicAttack, Vector2 direction, bool isHeavy)
        {
            PlayerWindingUp?.Invoke(basicAttack.Windup);
            yield return new WaitForSeconds(basicAttack.Windup);

            // Set cooldown, possibly altering it if Quick Load is used
            _readyTime[basicAttack] = Time.time + (basicAttack.Cooldown * _quickLoadMultiplier);

            // Power after Strengthened / Weakened (moved into GetModifiedPower so skills share it)
            float power = GetModifiedPower(basicAttack.ScalingStat);

            // Play appropriate attack sound
            if (basicAttack.Id == "wand_bolt" || basicAttack.Id == "scroll_bolt")
            {
                SoundSettings.PlaySfx(_audioSource, _boltClip);
            }
            else if (basicAttack.Id == "shortbow")
            {
                SoundSettings.PlaySfx(_audioSource, _arrowClip);
            }
            else // Assumes only other basicAttacks are the two swords
            {
                SoundSettings.PlaySfx(_audioSource, _swordClip);
            }

            PlayerAttacking?.Invoke(isHeavy);
            basicAttack.Execute(_player, Faction.Player, direction, Mathf.RoundToInt(basicAttack.BaseDamage * power),
                ConsumeAttackAccuracy());
            _windingUpCoroutine = null;
        }

        private IEnumerator SkillWindup(SkillDefinition skill, Vector2 direction)
        {
            // QA sweep (Dec 16, card "Dash animation"): a skill that doesn't strike (Dash, Quick Step, Trudge;
            // see SkillDefinition.PlaysAttackAnimation) doesn't raise the windup/release events.
            // PlayerAnimationController turns those into the weapon's attack frames, so Dash looked like a sword
            // swing that did no damage.
            bool skipsAttackFrames = !skill.PlaysAttackAnimation;
            if (!skipsAttackFrames)
            {
                PlayerWindingUp?.Invoke(skill.Windup);
            }

            yield return new WaitForSeconds(skill.Windup);
            skill.Execute(new SkillContext(_player, Faction.Player, direction, ConsumeAttackAccuracy(), this));
            if (!skipsAttackFrames)
            {
                PlayerSkillReleased?.Invoke();
            }

            _windingUpCoroutine = null;
        }

        private IEnumerator Active1Timer(float cooldown)
        {
            yield return new WaitForSeconds(cooldown);
            _active1Coroutine = null;
            AbilityReady?.Invoke(1);
        }

        private IEnumerator Active2Timer(float cooldown)
        {
            yield return new WaitForSeconds(cooldown);
            _active2Coroutine = null;
            AbilityReady?.Invoke(2);
        }

        private IEnumerator Active3Timer(float cooldown)
        {
            yield return new WaitForSeconds(cooldown);
            _active3Coroutine = null;
            AbilityReady?.Invoke(3);
        }

        private IEnumerator Active4Timer(float cooldown)
        {
            yield return new WaitForSeconds(cooldown);
            _active4Coroutine = null;
            AbilityReady?.Invoke(4);
        }

        private IEnumerator Active5Timer(float cooldown)
        {
            yield return new WaitForSeconds(cooldown);
            _active5Coroutine = null;
            AbilityReady?.Invoke(5);
        }

        private IEnumerator DefensiveTimer(float cooldown)
        {
            yield return new WaitForSeconds(cooldown);
            _defensiveCoroutine = null;
            AbilityReady?.Invoke(6);
        }

        // Timer for sprint ability CD (to activate)
        private IEnumerator SprintTimer(float cooldown)
        {
            yield return new WaitForSeconds(cooldown);
            _sprintCoroutine = null;
            AbilityReady?.Invoke(7);
        }

        public void ResetDodge()
        {
            // Dec 13: Quick Step used before the dodge was ever used (or with no dodge granted) threw here.
            if (_sprintCoroutine != null)
            {
                StopCoroutine(_sprintCoroutine);
            }
            _sprintCoroutine = null;
            if (_sprintAbility != null)
            {
                _readyTime[_sprintAbility] = 0;
            }
            AbilityReady?.Invoke(7);
        }

        public void BodySlam(Health target, int damage)
        {
            SoundSettings.PlaySfx(_audioSource, _bodySlamHitClip);
            HitResult result = CombatRules.RollHitAgainst(ConsumeAttackAccuracy(), target, true);
            if (result != HitResult.Miss)
            {
                target.TakeDamage(new DamageInfo(CombatRules.GetDamage(damage, result), DamageType.Physical, gameObject,
                    Faction.Player, result == HitResult.Critical));
            }
        }

        // Called by BlindFire execute. Rapid weapon ability that fires the shortbow thrice w/ wide spread.
        public void BlindFire(BasicAttackDefinition basicAttack, SkillContext context)
        {
            StartCoroutine(FireThrice(basicAttack, context));
        }

        // Timer that allows the bow to fire thrice
        private IEnumerator FireThrice(BasicAttackDefinition basicAttack, SkillContext context)
        {
            BlindFireFire(basicAttack, context);
            yield return new WaitForSeconds(0.2f);
            BlindFireFire(basicAttack, context);
            yield return new WaitForSeconds(0.2f);
            BlindFireFire(basicAttack, context);
        }

        // Fire the bow
        private void BlindFireFire(BasicAttackDefinition basicAttack, SkillContext context)
        {
            SoundSettings.PlaySfx(_audioSource, _arrowClip);
            // Dec 13: GetModifiedPower like every other attack, so Strengthened/Weakened count for Blind Fire too.
            float power = Mathf.Max(1f, GetModifiedPower(basicAttack.ScalingStat));
            Vector2 randomDirection = Quaternion.Euler(0, 0, UnityEngine.Random.Range(-15f, 15f)) * context.Direction;
            basicAttack.Execute(_player, Faction.Player, randomDirection, Mathf.RoundToInt(basicAttack.BaseDamage * power),
                ConsumeAttackAccuracy());
        }

        // Fire rate multiplier from Quick Load ability. 1 = normal. Set by Quick Load's execute.
        public void SetQuickLoadMultiplier(float multiplier)
        {
            _quickLoadMultiplier = Mathf.Max(0f, multiplier);
        }

        // To detect if a passive ability is present on the player
        public bool HasPassive(PassiveDefinition passiveToCheck)
        {
            foreach (AbilityDefinition ability in _abilities)
            {
                if (ability is PassiveDefinition passive && passive == passiveToCheck)
                {
                    return true;
                }
            }
            return false;
        }
    }
}
