using System;
using System.Collections.Generic;
using DebtDungeon.Core;
using UnityEngine;

namespace DebtDungeon.Game
{
    /// <summary>
    /// Every option in the Options menu, saved in PlayerPrefs so they survive a restart. Static because settings
    /// belong to the whole game, not to one scene or one screen.
    /// Dec 10: five volume channels (master, music, ambience, sound effects, interface), video options (fullscreen,
    /// resolution, VSync) and general options (ability names on the HUD, damage numbers). Key bindings have their own
    /// class, KeyBindings, because the Input System stores them differently.
    /// Volumes are linear 0-1 in steps of 0.1: AudioSource.volume is linear, so 50% really is half the signal.
    /// </summary>
    public static class GameSettings
    {
        private const string VolumeKey = "DebtDungeon.MasterVolume";
        private const string MusicKey = "DebtDungeon.MusicVolume";
        private const string AmbienceKey = "DebtDungeon.AmbienceVolume";
        private const string SfxKey = "DebtDungeon.SfxVolume";
        private const string UiKey = "DebtDungeon.UiVolume";
        private const string FullscreenKey = "DebtDungeon.Fullscreen";
        private const string ResolutionKey = "DebtDungeon.Resolution";
        private const string VSyncKey = "DebtDungeon.VSync";
        private const string AbilityNamesKey = "DebtDungeon.ShowAbilityNames";
        private const string DamageNumbersKey = "DebtDungeon.ShowDamageNumbers";

        private const float DefaultMusic = 0.6f;
        private const float DefaultAmbience = 0.7f;

        /// <summary>Raised when any volume changes, so music and ambience players can update right away (the "preview").</summary>
        public static event Action VolumeChanged;

        /// <summary>Raised when a non-volume option changes (ability names, damage numbers, video), so screens can redraw.</summary>
        public static event Action SettingsChanged;

        /// <summary>Everything, through AudioListener.volume.</summary>
        public static float MasterVolume { get; private set; } = 1f;

        /// <summary>Music sources multiply by this.</summary>
        public static float MusicVolume { get; private set; } = DefaultMusic;

        /// <summary>The dungeon's background sound (drips, wind) multiplies by this.</summary>
        public static float AmbienceVolume { get; private set; } = DefaultAmbience;

        /// <summary>Sound effects multiply by this. Mirrored into Core's SoundSettings for the other modules.</summary>
        public static float SfxVolume { get; private set; } = 1f;

        /// <summary>Menu sounds (move, click) multiply by this.</summary>
        public static float UiVolume { get; private set; } = 1f;

        /// <summary>What we asked for. Screen.fullScreen only changes on the next frame, so the menu reads this instead.</summary>
        public static bool Fullscreen { get; private set; } = true;

        /// <summary>The chosen resolution as "1920x1080", or empty for "whatever the screen is now".</summary>
        public static string ChosenResolution { get; private set; } = string.Empty;

        /// <summary>Wait for the monitor's refresh before showing a frame (no tearing, capped frame rate).</summary>
        public static bool VSync { get; private set; } = true;

        /// <summary>Show each ability's name under its slot on the HUD.</summary>
        public static bool ShowAbilityNames { get; private set; } = true;

        /// <summary>Show the numbers that pop up when something takes damage.</summary>
        public static bool ShowDamageNumbers { get; private set; } = true;

        // Domain reload is off (Enter Play Mode Options), so clear the static events each time Play starts.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            VolumeChanged = null;
            SettingsChanged = null;
        }

        // Runs before the first scene's Awake, so music players read the saved volumes when they start.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void ApplySaved()
        {
            MasterVolume = PlayerPrefs.GetFloat(VolumeKey, 1f);
            MusicVolume = PlayerPrefs.GetFloat(MusicKey, DefaultMusic);
            AmbienceVolume = PlayerPrefs.GetFloat(AmbienceKey, DefaultAmbience);
            SfxVolume = PlayerPrefs.GetFloat(SfxKey, 1f);
            UiVolume = PlayerPrefs.GetFloat(UiKey, 1f);
            AudioListener.volume = MasterVolume;
            SoundSettings.SetSfxVolume(SfxVolume); // Core copy, so Player/AI/FloorGen sounds use the saved option

            ShowAbilityNames = PlayerPrefs.GetInt(AbilityNamesKey, 1) == 1;
            ShowDamageNumbers = PlayerPrefs.GetInt(DamageNumbersKey, 1) == 1;

            VSync = PlayerPrefs.GetInt(VSyncKey, 1) == 1;
            QualitySettings.vSyncCount = VSync ? 1 : 0;

            Fullscreen = PlayerPrefs.GetInt(FullscreenKey, Screen.fullScreen ? 1 : 0) == 1;
            ChosenResolution = PlayerPrefs.GetString(ResolutionKey, string.Empty);
#if UNITY_WEBGL && !UNITY_EDITOR
            // In a browser, going fullscreen at load would make the page jump to fullscreen on the player's first
            // click (browsers only allow it during a click). The web build starts in the page; the Display option
            // still switches it, because that happens on a click.
            Fullscreen = false;
#else
            ApplyScreen();
#endif
        }

        public static void SetMasterVolume(float volume)
        {
            MasterVolume = RoundToStep(volume);
            AudioListener.volume = MasterVolume;
            SaveVolume(VolumeKey, MasterVolume);
        }

        public static void SetMusicVolume(float volume)
        {
            MusicVolume = RoundToStep(volume);
            SaveVolume(MusicKey, MusicVolume);
        }

        public static void SetAmbienceVolume(float volume)
        {
            AmbienceVolume = RoundToStep(volume);
            SaveVolume(AmbienceKey, AmbienceVolume);
        }

        public static void SetSfxVolume(float volume)
        {
            SfxVolume = RoundToStep(volume);
            SoundSettings.SetSfxVolume(SfxVolume); // Core copy for the other modules
            SaveVolume(SfxKey, SfxVolume);
        }

        public static void SetUiVolume(float volume)
        {
            UiVolume = RoundToStep(volume);
            SaveVolume(UiKey, UiVolume);
        }

        /// <summary>Switches fullscreen on or off and saves it. Does nothing visible in the Editor's Game view.</summary>
        public static void SetFullscreen(bool fullscreen)
        {
            Fullscreen = fullscreen;
            PlayerPrefs.SetInt(FullscreenKey, fullscreen ? 1 : 0);
            ApplyScreen();
            SaveSetting();
        }

        /// <summary>
        /// Moves to the next (step 1) or previous (step -1) resolution the monitor supports, wrapping round.
        /// Only distinct sizes are listed (the same size at two refresh rates counts once).
        /// </summary>
        public static void StepResolution(int step)
        {
            List<string> sizes = GetResolutionSizes();
            if (sizes.Count == 0)
            {
                return;
            }

            int current = sizes.IndexOf(CurrentResolutionLabel());
            int next = current < 0 ? sizes.Count - 1 : (current + step + sizes.Count) % sizes.Count;
            ChosenResolution = sizes[next];
            PlayerPrefs.SetString(ResolutionKey, ChosenResolution);
            ApplyScreen();
            SaveSetting();
        }

        /// <summary>The resolution to show in the menu: the chosen one, or the screen's current size.</summary>
        public static string CurrentResolutionLabel()
        {
            return string.IsNullOrEmpty(ChosenResolution) ? Screen.width + "x" + Screen.height : ChosenResolution;
        }

        public static void SetVSync(bool on)
        {
            VSync = on;
            QualitySettings.vSyncCount = on ? 1 : 0;
            PlayerPrefs.SetInt(VSyncKey, on ? 1 : 0);
            SaveSetting();
        }

        public static void SetShowAbilityNames(bool show)
        {
            ShowAbilityNames = show;
            PlayerPrefs.SetInt(AbilityNamesKey, show ? 1 : 0);
            SaveSetting();
        }

        public static void SetShowDamageNumbers(bool show)
        {
            ShowDamageNumbers = show;
            PlayerPrefs.SetInt(DamageNumbersKey, show ? 1 : 0);
            SaveSetting();
        }

        /// <summary>Puts the sound and general options back to their defaults (not the key bindings or the screen).</summary>
        public static void ResetToDefaults()
        {
            SetMasterVolume(1f);
            SetMusicVolume(DefaultMusic);
            SetAmbienceVolume(DefaultAmbience);
            SetSfxVolume(1f);
            SetUiVolume(1f);
            SetShowAbilityNames(true);
            SetShowDamageNumbers(true);
        }

        // Distinct "WxH" sizes in the order Unity lists them (smallest first)
        private static List<string> GetResolutionSizes()
        {
            List<string> sizes = new List<string>();
            foreach (Resolution resolution in Screen.resolutions)
            {
                string size = resolution.width + "x" + resolution.height;
                if (!sizes.Contains(size))
                {
                    sizes.Add(size);
                }
            }

            return sizes;
        }

        // Applies fullscreen and the chosen resolution together, since Screen.SetResolution sets both.
        // FullScreenWindow is borderless fullscreen: alt-tabbing out doesn't flicker or change the desktop's mode.
        private static void ApplyScreen()
        {
            FullScreenMode mode = Fullscreen ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed;
            if (TryParseResolution(ChosenResolution, out int width, out int height))
            {
                Screen.SetResolution(width, height, mode);
            }
            else
            {
                Screen.fullScreenMode = mode;
            }
        }

        private static bool TryParseResolution(string text, out int width, out int height)
        {
            width = 0;
            height = 0;
            if (string.IsNullOrEmpty(text))
            {
                return false;
            }

            string[] parts = text.Split('x');
            return parts.Length == 2 && int.TryParse(parts[0], out width) && int.TryParse(parts[1], out height)
                   && width > 0 && height > 0;
        }

        // Round to the nearest 10% so repeated +/- steps don't drift (0.1 isn't exact in a float).
        private static float RoundToStep(float volume)
        {
            return Mathf.Clamp01(Mathf.Round(volume * 10f) / 10f);
        }

        private static void SaveVolume(string key, float value)
        {
            PlayerPrefs.SetFloat(key, value);
            PlayerPrefs.Save();
            VolumeChanged?.Invoke();
        }

        private static void SaveSetting()
        {
            PlayerPrefs.Save();
            SettingsChanged?.Invoke();
        }
    }
}
