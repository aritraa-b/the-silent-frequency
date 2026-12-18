using System;
using System.Collections.Generic;
using TSF.Audio;
using TSF.Interaction;
using TSF.Player;
using TSF.Radio;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace TSF.Gameplay
{
    /// <summary>
    /// Esc pauses: time stops, sound pauses, the HUD hides. RESUME, SETTINGS, RESTART CHAPTER, MAIN MENU, QUIT.
    /// Not available on the title screen, at the code keypad, during the ending, on the game-over card, or while a
    /// note or the journal is open (those own the screen).
    /// </summary>
    public sealed class TSF_PauseMenu : MonoBehaviour
    {
        public static bool IsPaused { get; private set; }

        /// <summary>Other systems (e.g. the game-over card) can block pausing while they own the screen.</summary>
        public static readonly List<Func<bool>> Blockers = new List<Func<bool>>();

        [SerializeField] private TSF_EndingSequence ending;
        [SerializeField] private int chapter = 1;

        private readonly TSF_PlayerFreezer _freezer = new TSF_PlayerFreezer();
        private bool _settings;

        public void Configure(TSF_EndingSequence endingSequence, int chapterNumber) { ending = endingSequence; chapter = chapterNumber; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { IsPaused = false; Blockers.Clear(); }

        private void Start() { TSF_GameSettings.Apply(); }

        private bool Blocked()
        {
            if (TSF_MainMenu.IsOpen || TSF_IntroNotes.AnyShowing) return true;
            if (ending != null && (ending.State == TSF_EndingSequence.EndingState.Keypad || ending.State == TSF_EndingSequence.EndingState.Escaped)) return true;
            foreach (Func<bool> b in Blockers) if (b != null && b()) return true;
            foreach (TSF_ReadableNote n in FindObjectsByType<TSF_ReadableNote>()) if (n.IsOpen) return true;
            foreach (TSF_FuseBoxNote n in FindObjectsByType<TSF_FuseBoxNote>()) if (n.IsOpen) return true;
            foreach (TSF_ClueLog log in FindObjectsByType<TSF_ClueLog>()) if (log.Visible) return true;
            return false;
        }

        private void Update()
        {
            Keyboard kb = Keyboard.current;
            if (kb == null || !kb.escapeKey.wasPressedThisFrame) return;
            if (IsPaused) { if (!_settings) Resume(); }
            else if (!Blocked()) Pause();
        }

        public void Pause()
        {
            if (IsPaused) return;
            IsPaused = true; _settings = false;
            Time.timeScale = 0f;
            AudioListener.pause = true;
            TSF_ScreenGate.HideGameUi = true;
            _freezer.Freeze();
        }

        public void Resume()
        {
            if (!IsPaused) return;
            IsPaused = false;
            Time.timeScale = 1f;
            AudioListener.pause = false;
            TSF_ScreenGate.HideGameUi = false;
            _freezer.Unfreeze();
            TSF_CursorLock cursor = FindAnyObjectByType<TSF_CursorLock>();
            if (cursor != null) cursor.SetLocked(true);
        }

        private void Leave(Action load)
        {
            IsPaused = false;
            Time.timeScale = 1f;
            AudioListener.pause = false;
            TSF_ScreenGate.HideGameUi = false;
            load();
        }

        private void OnDisable()
        {
            if (IsPaused) { Time.timeScale = 1f; AudioListener.pause = false; TSF_ScreenGate.HideGameUi = false; IsPaused = false; }
        }

        private void OnGUI()
        {
            if (!IsPaused) return;
            GUI.depth = -8500;
            float w = Screen.width, h = Screen.height, x = w * 0.075f;
            TSF_UIStyle.Fill(new Rect(0, 0, w, h), new Color(0.01f, 0.015f, 0.03f, 0.55f));
            TSF_UIStyle.SideShade(w * 0.5f, 0.8f);

            if (_settings)
            {
                if (TSF_MenuKit.Settings(new Rect(x, h * 0.2f, Mathf.Min(w * 0.42f, 760f), h * 0.7f))) _settings = false;
                return;
            }
            int c = Mathf.Clamp(chapter, 1, TSF_Progress.ChapterNames.Length) - 1;
            var head = TSF_UIStyle.Make(TSF_UIStyle.Title, TSF_UIStyle.Px(72), TSF_UIStyle.Ink);
            var sub = TSF_UIStyle.Make(TSF_UIStyle.Mono, TSF_UIStyle.Px(20), TSF_UIStyle.Dim);
            float y = h * 0.22f;
            GUI.Label(new Rect(x, y, 1200f, TSF_UIStyle.Px(90)), "PAUSED", head);
            GUI.Label(new Rect(x + 3f, y + TSF_UIStyle.Px(90), 1200f, TSF_UIStyle.Px(30)), TSF_Progress.ChapterNumbers[c] + "   //   " + TSF_Progress.ChapterNames[c], sub);
            TSF_UIStyle.Fill(new Rect(x + 3f, y + TSF_UIStyle.Px(128), TSF_UIStyle.Px(200), 2f), TSF_UIStyle.Accent);

            float iy = h * 0.46f, ih = TSF_UIStyle.Px(54), iw = TSF_UIStyle.Px(520);
            if (TSF_MenuKit.Item(new Rect(x, iy, iw, ih), "RESUME")) Resume(); iy += ih;
            if (TSF_MenuKit.Item(new Rect(x, iy, iw, ih), "SETTINGS")) _settings = true; iy += ih;
            if (TSF_MenuKit.Item(new Rect(x, iy, iw, ih), "RESTART CHAPTER"))
                Leave(() => { TSF_MainMenu.SkipMenuOnce = true; SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex); });
            iy += ih;
            if (TSF_MenuKit.Item(new Rect(x, iy, iw, ih), "MAIN MENU")) Leave(() => { TSF_MainMenu.ForceOpenOnce = true; SceneManager.LoadScene(0); }); iy += ih;
            if (TSF_MenuKit.Item(new Rect(x, iy, iw, ih), "QUIT")) TSF_MainMenu.Quit();
        }
    }
}
