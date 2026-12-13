using System.Collections;
using DebtDungeon.AI;
using DebtDungeon.Core;
using UnityEngine;

namespace DebtDungeon.Game
{
    /// <summary>
    /// Death animations for every enemy and structure (Chris/Claude, Dec 6). One listener for Core's
    /// GameEvents.ActorKilled, so no enemy or structure script needed changing.
    ///
    /// How: when something dies, its GameObject still exists for this frame. We copy what's on screen (the sprite
    /// the SpriteRig2D is showing, with its position, size and sorting) onto a new, separate "ghost" object, hide the
    /// real one's sprites straight away, and animate the ghost. The real object is destroyed by its own script as
    /// before (CombatAgent2D, FactionSpawner2D...), so nothing about death or loot changes.
    ///
    /// Units: a quick pop, then they tip over away from whoever killed them, sink and fade, with a burst of
    /// pixel bits in their faction colour.
    /// Structures (huts and nests, brood sacs, bone piles): a shake, then they collapse into the ground with a
    /// bigger burst of debris and dust.
    /// A death the player can't see (hidden by the fog of war) plays nothing, so it doesn't give anything away.
    /// The player's own death is left to PlayerDeath. Lives on the GameManager in Main.
    /// </summary>
    [DisallowMultipleComponent]
    public class DeathEffects : MonoBehaviour
    {
        [Header("Units")]
        [SerializeField, Min(0.1f)] private float _unitDuration = 0.45f;
        [SerializeField, Min(0)] private int _unitBits = 9;

        [Header("Structures")]
        [SerializeField, Min(0.1f)] private float _structureShakeSeconds = 0.3f;
        [SerializeField, Min(0.1f)] private float _structureCollapseSeconds = 0.5f;
        [SerializeField, Min(0)] private int _structureBits = 18;

        [Header("Bits")]
        [Tooltip("Size of one bit in world units (1 unit = 32 art pixels, so 0.09 is about 3 pixels).")]
        [SerializeField, Min(0.01f)] private float _bitSize = 0.09f;
        [SerializeField, Min(0.1f)] private float _bitLifetime = 0.5f;

        // Faction colours (the bright rims from the art pass), used for the bits
        private static readonly Color GoblinBits = new Color(0.83f, 0.88f, 0.29f, 1f);
        private static readonly Color SpiderBits = new Color(0.78f, 0.61f, 1f, 1f);
        private static readonly Color UndeadBits = new Color(0.62f, 0.91f, 0.77f, 1f);
        private static readonly Color OtherBits = new Color(0.95f, 0.4f, 0.4f, 1f);
        private static readonly Color Debris = new Color(0.42f, 0.29f, 0.19f, 1f);
        private static readonly Color Dust = new Color(0.55f, 0.53f, 0.5f, 0.7f);

        // One white 1 x 1 pixel sprite, tinted and scaled for every bit (made once, in code)
        private static Sprite s_pixel;

        private void OnEnable()
        {
            GameEvents.ActorKilled += OnActorKilled;
        }

        private void OnDisable()
        {
            GameEvents.ActorKilled -= OnActorKilled;
        }

        private void OnActorKilled(KillInfo kill)
        {
            GameObject victim = kill.Victim;
            if (victim == null || kill.VictimFaction == Faction.Player)
            {
                return;
            }

            SpriteRenderer shown = FindShownRenderer(victim, out SpriteRig2D rig);
            bool inSight = rig == null || !rig.HiddenByFog;
            bool isStructure = IsStructure(victim, rig);

            // Copy before hiding: the ghost needs the sprite as it looks right now
            GameObject ghost = shown != null && inSight ? CreateGhost(shown) : null;
            HideSprites(victim);

            if (ghost == null)
            {
                return;
            }

            Color bitColor = FactionBits(kill.VictimFaction);
            if (isStructure)
            {
                StartCoroutine(PlayStructureDeath(ghost, bitColor));
            }
            else
            {
                Vector2 away = AwayFromKiller(kill, ghost.transform.position);
                StartCoroutine(PlayUnitDeath(ghost, away, bitColor));
            }
        }

        // ---------- Units ----------

        private IEnumerator PlayUnitDeath(GameObject ghost, Vector2 away, Color bitColor)
        {
            Transform t = ghost.transform;
            SpriteRenderer sr = ghost.GetComponent<SpriteRenderer>();
            Vector3 startScale = t.localScale;
            Quaternion startRotation = t.rotation;
            Vector3 startPosition = t.position;
            Color startColor = sr.color;

            // Tip over to the side the killer isn't on: +90 degrees if pushed left, -90 if pushed right
            float tipAngle = away.x < 0f ? 90f : -90f;
            SpawnBits(startPosition, _unitBits, bitColor, 2.6f, sr.sortingLayerID, sr.sortingOrder + 1);

            const float PopSeconds = 0.08f;
            float elapsed = 0f;
            while (elapsed < _unitDuration)
            {
                elapsed += Time.deltaTime;

                if (elapsed < PopSeconds)
                {
                    // Pop: swell to 120% for a moment
                    float pop = elapsed / PopSeconds;
                    t.localScale = startScale * Mathf.Lerp(1f, 1.2f, pop);
                }
                else
                {
                    // Then tip, squash, slide a little away, darken and fade out together
                    float p = Mathf.Clamp01((elapsed - PopSeconds) / (_unitDuration - PopSeconds));
                    float eased = 1f - (1f - p) * (1f - p); // ease-out: fast start, gentle finish
                    t.localScale = new Vector3(startScale.x * Mathf.Lerp(1.2f, 0.9f, eased), startScale.y * Mathf.Lerp(1.2f, 0.55f, eased), startScale.z);
                    t.rotation = startRotation * Quaternion.Euler(0f, 0f, tipAngle * eased);
                    t.position = startPosition + (Vector3)(away * 0.25f * eased);

                    Color c = Color.Lerp(startColor, new Color(0.3f, 0.3f, 0.32f, startColor.a), eased);
                    c.a = startColor.a * (1f - p);
                    sr.color = c;
                }

                yield return null;
            }

            Destroy(ghost);
        }

        // ---------- Structures ----------

        private IEnumerator PlayStructureDeath(GameObject ghost, Color bitColor)
        {
            Transform t = ghost.transform;
            SpriteRenderer sr = ghost.GetComponent<SpriteRenderer>();
            Vector3 startScale = t.localScale;
            Vector3 startPosition = t.position;
            Color startColor = sr.color;
            float height = sr.bounds.size.y;

            // Shake: jump to a random nearby spot every frame, getting stronger as it goes
            float elapsed = 0f;
            while (elapsed < _structureShakeSeconds)
            {
                elapsed += Time.deltaTime;
                float strength = 0.03f + 0.05f * (elapsed / _structureShakeSeconds);
                t.position = startPosition + (Vector3)(Random.insideUnitCircle * strength);
                yield return null;
            }

            t.position = startPosition;
            int bitsEach = Mathf.Max(1, _structureBits / 3);
            SpawnBits(startPosition, bitsEach, bitColor, 3.2f, sr.sortingLayerID, sr.sortingOrder + 1);
            SpawnBits(startPosition, bitsEach, Debris, 2.4f, sr.sortingLayerID, sr.sortingOrder + 1);
            SpawnBits(startPosition + Vector3.down * (height * 0.35f), bitsEach, Dust, 1.2f, sr.sortingLayerID, sr.sortingOrder + 2, 2.5f);

            // Collapse: squash flat toward its base (moving down by the height it loses) while fading
            elapsed = 0f;
            while (elapsed < _structureCollapseSeconds)
            {
                elapsed += Time.deltaTime;
                float p = Mathf.Clamp01(elapsed / _structureCollapseSeconds);
                float eased = p * p; // ease-in: slow start, then it gives way
                float squash = Mathf.Lerp(1f, 0.1f, eased);

                t.localScale = new Vector3(startScale.x * Mathf.Lerp(1f, 1.15f, eased), startScale.y * squash, startScale.z);
                t.position = startPosition + Vector3.down * (height * (1f - squash) * 0.5f);

                Color c = Color.Lerp(startColor, new Color(0.25f, 0.22f, 0.2f, startColor.a), eased);
                c.a = startColor.a * (1f - eased);
                sr.color = c;
                yield return null;
            }

            Destroy(ghost);
        }

        // ---------- Bits ----------

        // A burst of small squares flying out from 'origin' in random directions, slowing down and fading.
        // sizeMultiplier makes bigger, slower pieces (dust).
        private void SpawnBits(Vector3 origin, int count, Color color, float speed, int sortingLayerID, int sortingOrder, float sizeMultiplier = 1f)
        {
            for (int i = 0; i < count; i++)
            {
                GameObject bit = new GameObject("Death Bit");
                bit.transform.position = origin;
                bit.transform.localScale = Vector3.one * (_bitSize * sizeMultiplier * Random.Range(0.8f, 1.3f));

                SpriteRenderer sr = bit.AddComponent<SpriteRenderer>();
                sr.sprite = GetPixelSprite();
                sr.color = color;
                sr.sortingLayerID = sortingLayerID;
                sr.sortingOrder = sortingOrder;

                Vector2 velocity = Random.insideUnitCircle.normalized * (speed * Random.Range(0.5f, 1.1f));
                StartCoroutine(MoveBit(bit, velocity, _bitLifetime * Random.Range(0.7f, 1.2f)));
            }
        }

        private IEnumerator MoveBit(GameObject bit, Vector2 velocity, float lifetime)
        {
            SpriteRenderer sr = bit.GetComponent<SpriteRenderer>();
            Color startColor = sr.color;
            float elapsed = 0f;

            while (elapsed < lifetime && bit != null)
            {
                float dt = Time.deltaTime;
                elapsed += dt;
                bit.transform.position += (Vector3)(velocity * dt);
                velocity *= Mathf.Exp(-5f * dt); // drag: loses most of its speed in about half a second

                Color c = startColor;
                c.a = startColor.a * (1f - elapsed / lifetime);
                sr.color = c;
                yield return null;
            }

            if (bit != null)
            {
                Destroy(bit);
            }
        }

        // ---------- Helpers ----------

        // The renderer the player actually sees: the rig's TopDownArt child if there is a rig, otherwise the first
        // enabled SpriteRenderer with a sprite (objects without top-down art)
        private static SpriteRenderer FindShownRenderer(GameObject victim, out SpriteRig2D rig)
        {
            rig = victim.GetComponentInChildren<SpriteRig2D>();
            if (rig != null && rig.VisualTransform != null)
            {
                SpriteRenderer visual = rig.VisualTransform.GetComponent<SpriteRenderer>();
                if (visual != null && visual.sprite != null)
                {
                    return visual;
                }
            }

            foreach (SpriteRenderer sr in victim.GetComponentsInChildren<SpriteRenderer>())
            {
                if (sr.enabled && !sr.forceRenderingOff && sr.sprite != null)
                {
                    return sr;
                }
            }

            return null;
        }

        // Structures don't walk (a rig that doesn't face its movement), or are one of the AI's structure types
        private static bool IsStructure(GameObject victim, SpriteRig2D rig)
        {
            if (victim.GetComponent<FactionSpawner2D>() != null
                || victim.GetComponent<BroodSac2D>() != null
                || victim.GetComponent<BonePile2D>() != null)
            {
                return true;
            }

            return rig != null && !rig.IsMobile;
        }

        // A separate object showing the same sprite in the same place, size and draw order, owned by nobody
        private static GameObject CreateGhost(SpriteRenderer source)
        {
            GameObject ghost = new GameObject("Death Ghost");
            Transform from = source.transform;
            ghost.transform.SetPositionAndRotation(from.position, from.rotation);
            ghost.transform.localScale = from.lossyScale; // world size, since the ghost has no parent

            SpriteRenderer sr = ghost.AddComponent<SpriteRenderer>();
            sr.sprite = source.sprite;
            sr.color = source.color;
            sr.flipX = source.flipX;
            sr.flipY = source.flipY;
            sr.sortingLayerID = source.sortingLayerID;
            sr.sortingOrder = source.sortingOrder;
            sr.sharedMaterial = source.sharedMaterial;
            return ghost;
        }

        // Turn off every sprite on the dead object, so only the ghost is seen while the object waits to be destroyed.
        // Dec 13: dead units can now be pooled and reused, so the restorer turns the same sprites back on when the
        // pool reactivates the unit (see DeathSpriteRestorer).
        private static void HideSprites(GameObject victim)
        {
            if (!victim.TryGetComponent(out DeathSpriteRestorer restorer))
            {
                restorer = victim.AddComponent<DeathSpriteRestorer>();
            }

            restorer.Hide(victim.GetComponentsInChildren<SpriteRenderer>());
        }

        private static Vector2 AwayFromKiller(KillInfo kill, Vector3 victimPosition)
        {
            if (kill.Killer != null)
            {
                Vector2 away = (Vector2)(victimPosition - kill.Killer.transform.position);
                if (away.sqrMagnitude > 0.0001f)
                {
                    return away.normalized;
                }
            }

            return Random.value < 0.5f ? Vector2.left : Vector2.right;
        }

        private static Color FactionBits(Faction faction)
        {
            switch (faction)
            {
                case Faction.Goblin: return GoblinBits;
                case Faction.Spider: return SpiderBits;
                case Faction.Undead: return UndeadBits;
                default: return OtherBits;
            }
        }

        private static Sprite GetPixelSprite()
        {
            if (s_pixel == null)
            {
                Texture2D texture = new Texture2D(1, 1, TextureFormat.RGBA32, false);
                texture.filterMode = FilterMode.Point;
                texture.SetPixel(0, 0, Color.white);
                texture.Apply();

                // 1 pixel per unit, so the sprite is 1 x 1 world unit and localScale sets its size directly
                s_pixel = Sprite.Create(texture, new Rect(0f, 0f, 1f, 1f), new Vector2(0.5f, 0.5f), 1f);
            }

            return s_pixel;
        }
    }
}
