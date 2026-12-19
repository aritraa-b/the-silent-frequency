using TSF.Audio;
using TSF.Player;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace TSF.Gameplay
{
    /// <summary>Player settings, saved in PlayerPrefs and applied to the running game.</summary>
    public static class TSF_GameSettings
    {
        private const string K = "TSF.Settings.";
        public static float Sensitivity = 0.15f;     // TSF_PlayerLook units
        public static bool InvertY;
        public static float MasterVolume = 1f;
        public static float Brightness;              // -1 .. +1 (exposure stops, added to the night grade)
        public static bool Subtitles = true;
        public static bool Fullscreen = true;

        private static bool _loaded;
        private static Volume _brightnessVolume;
        private static ColorAdjustments _brightnessAdjust;

        public static void Load()
        {
            if (_loaded) return;
            _loaded = true;
            Sensitivity = PlayerPrefs.GetFloat(K + "Sensitivity", Sensitivity);
            InvertY = PlayerPrefs.GetInt(K + "InvertY", 0) == 1;
            MasterVolume = PlayerPrefs.GetFloat(K + "Volume", 1f);
            Brightness = PlayerPrefs.GetFloat(K + "Brightness", 0f);
            Subtitles = PlayerPrefs.GetInt(K + "Subtitles", 1) == 1;
            Fullscreen = PlayerPrefs.GetInt(K + "Fullscreen", Screen.fullScreen ? 1 : 0) == 1;
        }

        public static void Save()
        {
            PlayerPrefs.SetFloat(K + "Sensitivity", Sensitivity);
            PlayerPrefs.SetInt(K + "InvertY", InvertY ? 1 : 0);
            PlayerPrefs.SetFloat(K + "Volume", MasterVolume);
            PlayerPrefs.SetFloat(K + "Brightness", Brightness);
            PlayerPrefs.SetInt(K + "Subtitles", Subtitles ? 1 : 0);
            PlayerPrefs.SetInt(K + "Fullscreen", Fullscreen ? 1 : 0);
            PlayerPrefs.Save();
        }

        public static void Apply()
        {
            Load();
            AudioListener.volume = Mathf.Clamp01(MasterVolume);
            TSF_ScreenGate.SubtitlesEnabled = Subtitles;
            foreach (TSF_PlayerLook look in Object.FindObjectsByType<TSF_PlayerLook>(FindObjectsInactive.Include))
            {
                look.Sensitivity = Sensitivity;
                look.InvertY = InvertY;
            }
#if !UNITY_EDITOR
            if (Screen.fullScreen != Fullscreen)
                Screen.fullScreenMode = Fullscreen ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed;
#endif
            ApplyBrightness();
        }

        private static void ApplyBrightness()
        {
            if (_brightnessVolume == null)
            {
                var go = new GameObject("TSF_BrightnessVolume");
                _brightnessVolume = go.AddComponent<Volume>();
                _brightnessVolume.isGlobal = true;
                _brightnessVolume.priority = 50f;
                var profile = ScriptableObject.CreateInstance<VolumeProfile>();
                _brightnessAdjust = profile.Add<ColorAdjustments>(true);
                _brightnessVolume.sharedProfile = profile;
            }
            // the night grade lifts exposure by 0.2: this volume overrides that one value
            _brightnessAdjust.postExposure.Override(0.2f + _exposureBias + Brightness);
        }

        private static float _exposureBias;

        /// <summary>Extra exposure a chapter's look needs (TSF_CinematicLook), added under the player's brightness.</summary>
        public static void SetExposureBias(float bias)
        {
            _exposureBias = bias;
            ApplyBrightness();
        }
    }

    /// <summary>Which chapter the player has reached, and where each chapter lives.</summary>
    public static class TSF_Progress
    {
        private const string Key = "TSF.ChapterReached";
        public static readonly string[] ChapterScenes = { "TSF_U3a_RadioTest", "TSF_Ch2_Relay", "TSF_Ch3_Source" };
        public static readonly string[] ChapterNames = { "THE STATION", "THE RELAY", "THE SOURCE" };
        public static readonly string[] ChapterNumbers = { "CHAPTER ONE", "CHAPTER TWO", "CHAPTER THREE" };

        // Saves made before v1.2.0 (development and test builds) have no format stamp. They are dropped once, so the
        // released game always starts a first-time player at Chapter One. Settings are kept.
        private const string FormatKey = "TSF.SaveFormat";
        private const int Format = 2;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void CheckFormat()
        {
            if (PlayerPrefs.GetInt(FormatKey, 0) >= Format) return;
            PlayerPrefs.DeleteKey(Key);
            PlayerPrefs.DeleteKey("TSF.GameComplete");
            PlayerPrefs.SetInt(FormatKey, Format);
            PlayerPrefs.Save();
        }

        public static int ChapterReached => Mathf.Clamp(PlayerPrefs.GetInt(Key, 0), 0, ChapterScenes.Length);

        /// <summary>NEW GAME: forget every later chapter and start again at Chapter One.</summary>
        public static void StartOver()
        {
            PlayerPrefs.SetInt(Key, 1);
            PlayerPrefs.Save();
        }

        public static void MarkReached(int chapter)
        {
            if (chapter <= ChapterReached) return;
            PlayerPrefs.SetInt(Key, chapter);
            PlayerPrefs.Save();
        }

        public static bool CanLoad(int chapter) =>
            chapter >= 1 && chapter <= ChapterScenes.Length && Application.CanStreamedLevelBeLoaded(ChapterScenes[chapter - 1]);

        /// <summary>The chapter "Continue" would start (the highest reached that exists in the build), or 0.</summary>
        public static int ContinueChapter()
        {
            for (int c = ChapterReached; c >= 2; c--) if (CanLoad(c)) return c;
            return 0;
        }
    }
}
