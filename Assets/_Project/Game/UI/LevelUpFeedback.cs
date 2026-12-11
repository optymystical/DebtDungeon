using System.Collections;
using System.Collections.Generic;
using DebtDungeon.Core;
using DebtDungeon.Progression;
using TMPro;
using UnityEngine;

namespace DebtDungeon.Game
{
    /// <summary>
    /// Level-up feedback (Trello: "Level-up feedback", Dec 9). When the player levels up:
    /// - a banner fades in at the top-centre of the HUD: "LEVEL 4", the stats that just grew ("+2 Constitution
    ///   +1 Strength +1 Dexterity", read from the character's preset), and "Skill point ready: press TAB" (the key shown is whatever Open Skills is bound to);
    /// - a gold ring bursts outward from the player and sparks rise off them;
    /// - the level-up chime plays (GameplaySounds, clip set on GameAudio).
    /// HudScreen adds this component in its Awake, so the Main scene needs no extra setup.
    /// Replaces the old top-right "points waiting" tag, which the progression rework made mostly empty.
    /// </summary>
    [DisallowMultipleComponent]
    public class LevelUpFeedback : MonoBehaviour
    {
        private static readonly Color BannerGold = new Color(1f, 0.86f, 0.42f, 1f);
        private static readonly Color BurstColor = new Color(1f, 0.85f, 0.35f, 0.9f);

        // Banner timing, in real seconds (unscaled, so it still finishes if something pauses the game)
        private const float FadeInSeconds = 0.2f;
        private const float HoldSeconds = 2.4f;
        private const float FadeOutSeconds = 0.6f;
        private const float BannerTop = 130f;   // below the floor banner ObjectiveTracker shows at the top

        // Burst around the player, in world units and game seconds
        private const float RingStartSize = 0.6f;
        private const float RingEndSize = 3.2f;
        private const float RingSeconds = 0.6f;
        private const int SparkCount = 14;
        private const float SparkSeconds = 1.1f;
        private const string FxSortingLayer = "FX";

        private static Sprite s_ring;
        private static Sprite s_pixel;

        private PlayerBootstrap _bootstrap;
        private CanvasGroup _banner;
        private TextMeshProUGUI _titleText;
        private TextMeshProUGUI _detailText;
        private Coroutine _bannerRoutine;

        private void Awake()
        {
            _bootstrap = GetComponent<PlayerBootstrap>();
        }

        private void Start()
        {
            // HudScreen built its canvas in its own Awake, which has run by now
            HudScreen hud = GetComponent<HudScreen>();
            Transform parent = hud != null ? hud.BannerParent : null;
            if (parent == null)
            {
                Debug.LogWarning("LevelUpFeedback found no HUD canvas; the level-up banner is off.", this);
                return;
            }

            BuildBanner(parent);
        }

        private void OnEnable()
        {
            GameEvents.PlayerLeveledUp += OnPlayerLeveledUp;
        }

        private void OnDisable()
        {
            GameEvents.PlayerLeveledUp -= OnPlayerLeveledUp;
        }

        // Raised once per level gained (a big XP reward can raise it twice in one frame; the banner then just shows
        // the newest level, and each level still gets its own burst).
        private void OnPlayerLeveledUp(int newLevel)
        {
            GameplaySounds.PlayLevelUp();
            ShowBanner(newLevel);

            if (_bootstrap != null && _bootstrap.PlayerObject != null)
            {
                SpawnBurst(_bootstrap.PlayerObject.transform);
            }
        }

        // ---------- Banner ----------

        private void ShowBanner(int newLevel)
        {
            if (_banner == null)
            {
                return;
            }

            _titleText.text = $"LEVEL {newLevel}";
            _detailText.text = DescribeGrowth() + "\nSkill point ready: press " + KeyBindings.GetLabel("Player/Open Skills");

            if (_bannerRoutine != null)
            {
                StopCoroutine(_bannerRoutine);
            }

            _bannerRoutine = StartCoroutine(PlayBanner());
        }

        // "+2 Constitution   +1 Strength   +1 Dexterity": the preset's growth, biggest first
        private string DescribeGrowth()
        {
            CharacterData character = _bootstrap != null ? _bootstrap.Character : null;
            if (character == null || character.Preset == null)
            {
                return string.Empty;
            }

            List<StatType> stats = ArchetypeStats.GetStats(character.Archetype);
            stats.Sort((a, b) => character.Preset.GetGrowthPerLevel(b).CompareTo(character.Preset.GetGrowthPerLevel(a)));

            string text = string.Empty;
            foreach (StatType stat in stats)
            {
                int growth = character.Preset.GetGrowthPerLevel(stat);
                if (growth > 0)
                {
                    text += (text.Length > 0 ? "   " : string.Empty) + $"+{growth} {stat}";
                }
            }

            return text;
        }

        private IEnumerator PlayBanner()
        {
            _banner.gameObject.SetActive(true);
            yield return Fade(0f, 1f, FadeInSeconds);
            yield return new WaitForSecondsRealtime(HoldSeconds);
            yield return Fade(1f, 0f, FadeOutSeconds);
            _banner.gameObject.SetActive(false);
            _bannerRoutine = null;
        }

        private IEnumerator Fade(float from, float to, float seconds)
        {
            float elapsed = 0f;
            while (elapsed < seconds)
            {
                elapsed += Time.unscaledDeltaTime;
                _banner.alpha = Mathf.Lerp(from, to, elapsed / seconds);
                yield return null;
            }

            _banner.alpha = to;
        }

        private void BuildBanner(Transform parent)
        {
            RectTransform fill = HudArt.Frame(parent, "Level Up Banner", BannerGold, HudArt.DarkPanel, 3f);
            RectTransform box = (RectTransform)fill.parent;
            box.anchorMin = new Vector2(0.5f, 1f);
            box.anchorMax = new Vector2(0.5f, 1f);
            box.pivot = new Vector2(0.5f, 1f);
            box.anchoredPosition = new Vector2(0f, -BannerTop);
            box.sizeDelta = new Vector2(620f, 128f);

            _titleText = HudArt.Text(fill, string.Empty, 44f, TextAlignmentOptions.Top, BannerGold, true);
            UIKit.Stretch(_titleText.rectTransform);
            _titleText.rectTransform.offsetMax = new Vector2(0f, -8f);

            _detailText = HudArt.Text(fill, string.Empty, 20f, TextAlignmentOptions.Bottom, HudArt.LightText, true);
            UIKit.Stretch(_detailText.rectTransform);
            _detailText.rectTransform.offsetMin = new Vector2(0f, 12f);

            // A CanvasGroup fades the frame and both texts together
            _banner = box.gameObject.AddComponent<CanvasGroup>();
            _banner.blocksRaycasts = false;
            _banner.interactable = false;
            _banner.alpha = 0f;
            box.gameObject.SetActive(false);
        }

        // ---------- Burst around the player ----------

        // Both pieces are children of the player, so they follow it if it keeps moving
        private void SpawnBurst(Transform player)
        {
            StartCoroutine(PlayRing(player));

            for (int i = 0; i < SparkCount; i++)
            {
                StartCoroutine(PlaySpark(player));
            }
        }

        private IEnumerator PlayRing(Transform player)
        {
            SpriteRenderer ring = CreateFxSprite(player, "Level Up Ring", GetRingSprite(), BurstColor, 10);
            float elapsed = 0f;

            while (elapsed < RingSeconds && ring != null)
            {
                elapsed += Time.deltaTime;
                float t = elapsed / RingSeconds;
                float eased = 1f - (1f - t) * (1f - t); // fast at first, slowing toward the end
                ring.transform.localScale = Vector3.one * Mathf.Lerp(RingStartSize, RingEndSize, eased);

                Color c = BurstColor;
                c.a = BurstColor.a * (1f - t);
                ring.color = c;
                yield return null;
            }

            if (ring != null)
            {
                Destroy(ring.gameObject);
            }
        }

        private IEnumerator PlaySpark(Transform player)
        {
            SpriteRenderer spark = CreateFxSprite(player, "Level Up Spark", GetPixelSprite(), BurstColor, 11);
            spark.transform.localPosition = Random.insideUnitCircle * 0.45f;
            spark.transform.localScale = Vector3.one * Random.Range(0.07f, 0.13f);

            float lifetime = SparkSeconds * Random.Range(0.7f, 1.2f);
            float riseSpeed = Random.Range(0.8f, 1.6f);
            float drift = Random.Range(-0.3f, 0.3f);
            float elapsed = 0f;

            while (elapsed < lifetime && spark != null)
            {
                float dt = Time.deltaTime;
                elapsed += dt;
                spark.transform.localPosition += new Vector3(drift * dt, riseSpeed * dt, 0f);

                Color c = BurstColor;
                c.a = 1f - elapsed / lifetime;
                spark.color = c;
                yield return null;
            }

            if (spark != null)
            {
                Destroy(spark.gameObject);
            }
        }

        private static SpriteRenderer CreateFxSprite(Transform parent, string name, Sprite sprite, Color color, int order)
        {
            GameObject piece = new GameObject(name);
            piece.transform.SetParent(parent, false);

            SpriteRenderer renderer = piece.AddComponent<SpriteRenderer>();
            renderer.sprite = sprite;
            renderer.color = color;
            renderer.sortingLayerName = FxSortingLayer;
            renderer.sortingOrder = order;
            return renderer;
        }

        // A 64 x 64 white ring at 64 pixels per unit, so localScale 1 is one tile across
        private static Sprite GetRingSprite()
        {
            if (s_ring != null)
            {
                return s_ring;
            }

            const int size = 64;
            Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            texture.filterMode = FilterMode.Point;
            float centre = (size - 1) * 0.5f;
            float outer = size * 0.5f;
            float inner = outer - 5f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float distance = Vector2.Distance(new Vector2(x, y), new Vector2(centre, centre));
                    bool onRing = distance <= outer && distance >= inner;
                    texture.SetPixel(x, y, onRing ? Color.white : Color.clear);
                }
            }

            texture.Apply();
            s_ring = Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), size);
            return s_ring;
        }

        private static Sprite GetPixelSprite()
        {
            if (s_pixel == null)
            {
                Texture2D texture = new Texture2D(1, 1, TextureFormat.RGBA32, false);
                texture.filterMode = FilterMode.Point;
                texture.SetPixel(0, 0, Color.white);
                texture.Apply();
                s_pixel = Sprite.Create(texture, new Rect(0f, 0f, 1f, 1f), new Vector2(0.5f, 0.5f), 1f);
            }

            return s_pixel;
        }
    }
}
