using TSF.Audio;
using TSF.Player;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace TSF.Gameplay
{
    /// <summary>
    /// The main menu, shown over the live Chapter 1 scene: a menu camera drifts slowly in front of the station under the
    /// moon while the game waits. NEW GAME fades into the walk-in; CONTINUE (once a later chapter is reached and
    /// exists) loads it; SETTINGS; CREDITS; QUIT. Restarts and "play again" skip the menu (SkipMenuOnce).
    ///
    /// Two cinematics live on this same camera and freeze, as pages either side of the menu: an INTRO (the station's
    /// backstory, archive-voiced) that plays once before the menu ever opens, and an OUTRO (a teaser for what comes
    /// next) that plays once, after "M main menu" from the end card, before the menu reappears.
    /// </summary>
    public sealed class TSF_MainMenu : MonoBehaviour
    {
        public static bool IsOpen { get; private set; }
        /// <summary>Set before reloading the scene to go straight into the chapter (restart, play again).</summary>
        public static bool SkipMenuOnce;
        /// <summary>Set before loading the title (pause menu / end card "Main menu").</summary>
        public static bool ForceOpenOnce;
        /// <summary>Set (with ForceOpenOnce) before loading the title after the ending, so the outro plays first.</summary>
        public static bool PlayOutroNext;

        private static bool _introSeen;

        [SerializeField] private Camera menuCamera;
        [SerializeField] private Camera playerCamera;
        [SerializeField] private Font titleFont, monoFont, monoBoldFont, bodyFont;
        [SerializeField] private Vector3 dollyA = new Vector3(-4.5f, 0f, 17f);
        [SerializeField] private Vector3 dollyB = new Vector3(5.5f, 0f, 14f);
        [SerializeField] private Vector3 lookAt = new Vector3(0.5f, 5.2f, -7f);
        [SerializeField] private float dollySeconds = 46f;

        private enum Page { Intro, Main, Settings, Credits, Outro, ConfirmNew }
        private Page _page = Page.Main;
        private readonly TSF_PlayerFreezer _freezer = new TSF_PlayerFreezer();
        private AudioListener _menuEar, _playerEar;
        private float _t, _fadeIn = 1f, _leave = -1f;
        private float _groundA, _groundB;
        private System.Action _afterFade;

        // --- cinematic state (Intro / Outro pages) ---
        private static readonly string[] IntroLines = { "intro_1", "intro_2", "intro_3", "intro_4", "intro_5", "intro_6", "intro_7", "intro_8" };
        private static readonly string[] OutroLines = { "outro_1", "outro_2", "outro_3", "outro_4" };
        private const float CineFadeSeconds = 1.4f;
        private float _cineT;
        private bool _cineLinesQueued;
        private float _cineHoldAt = -1f;
        private float _cineFadeOut = -1f;
        private Transform _towerT;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { IsOpen = false; SkipMenuOnce = false; ForceOpenOnce = false; PlayOutroNext = false; _introSeen = false; }

        /// <summary>The menu camera (also borrowed by the Chapter 1 outro) and the station point it frames.</summary>
        public Camera MenuCamera => menuCamera;
        public Vector3 StationFocus => lookAt;

        public void Configure(Camera menuCam, Camera playerCam, Font title, Font mono, Font monoBold, Font body)
        {
            menuCamera = menuCam; playerCamera = playerCam; titleFont = title; monoFont = mono; monoBoldFont = monoBold; bodyFont = body;
        }

        private void Awake()
        {
            TSF_UIStyle.SetFonts(titleFont, monoFont, monoBoldFont, bodyFont);
            TSF_GameSettings.Load();
            // The menu opens when the game starts (first scene of the session) or when asked for; scenes loaded any
            // other way (restarts, automated tests) go straight into play.
            bool wanted = (Time.frameCount <= 3 || ForceOpenOnce) && !SkipMenuOnce;
            ForceOpenOnce = false;
            if (!wanted || menuCamera == null)
            {
                SkipMenuOnce = false;
                IsOpen = false;
                if (menuCamera != null) menuCamera.gameObject.SetActive(false);
                enabled = false;
                return;
            }
            IsOpen = true;
            TSF_ScreenGate.HideGameUi = true;
            if (Time.frameCount <= 3 && !_introSeen) _page = Page.Intro;
            else if (PlayOutroNext) { _page = Page.Outro; PlayOutroNext = false; }
            else _page = Page.Main;
        }

        private void Start()
        {
            TSF_GameSettings.Apply();
            if (!IsOpen) return;
            _freezer.Freeze();
            _menuEar = menuCamera.GetComponent<AudioListener>();
            if (playerCamera != null)
            {
                _playerEar = playerCamera.GetComponent<AudioListener>();
                playerCamera.enabled = false;
                if (_playerEar != null) _playerEar.enabled = false;
            }
            menuCamera.gameObject.SetActive(true);
            menuCamera.enabled = true;
            if (_menuEar != null) _menuEar.enabled = true;
            _groundA = Ground(dollyA); _groundB = Ground(dollyB);
            PlaceCamera(0f);
        }

        private static float Ground(Vector3 p)
        {
            return Physics.Raycast(new Vector3(p.x, 80f, p.z), Vector3.down, out RaycastHit hit, 200f, ~0, QueryTriggerInteraction.Ignore) ? hit.point.y : 0f;
        }

        private void PlaceCamera(float t)
        {
            float k = 0.5f - 0.5f * Mathf.Cos(t / dollySeconds * Mathf.PI * 2f);      // slow back-and-forth
            Vector3 p = Vector3.Lerp(dollyA, dollyB, k);
            p.y = Mathf.Lerp(_groundA, _groundB, k) + 2.3f + 0.35f * Mathf.Sin(t * 0.21f);
            menuCamera.transform.position = p;
            Vector3 target = lookAt + new Vector3(Mathf.Sin(t * 0.13f) * 0.6f, Mathf.Sin(t * 0.17f) * 0.25f, 0f);
            menuCamera.transform.rotation = Quaternion.LookRotation(target - p);
        }

        private void CacheCineTargets()
        {
            if (_towerT == null) { GameObject t = GameObject.Find("TSF_Tower"); if (t != null) _towerT = t.transform; }
            // the station focus always uses the menu's own proven lookAt point (TSF_Station_Exterior is a plain
            // hierarchy root and is not reliably positioned at the building itself).
        }

        /// <summary>
        /// Orbits a focus point that blends between the station (k=0) and the top of the tower (k=1).
        /// The intro starts high and wide near the tower and settles down onto the station as the archive log
        /// plays; the outro runs the move in reverse, pulling away from the station and up toward the tower
        /// for its final, distorted line.
        /// </summary>
        private void PlaceCinematicCamera(float t, bool outro)
        {
            CacheCineTargets();
            float span = _page == Page.Intro ? 42f : 26f;
            float k = Mathf.Clamp01(t / span);
            if (!outro) k = 1f - k;
            Vector3 focusStation = lookAt;
            Vector3 focusTower = _towerT != null ? _towerT.position + Vector3.up * 8f : lookAt + Vector3.up * 16f;
            Vector3 focus = Vector3.Lerp(focusStation, focusTower, k);
            float angle = 0.4f + t * 0.03f;
            float radius = Mathf.Lerp(12f, 22f, k);
            float height = Mathf.Lerp(2.6f, 9f, k);
            Vector3 pos = focus + new Vector3(Mathf.Sin(angle) * radius, height, Mathf.Cos(angle) * radius);
            float ground = Ground(pos);
            if (pos.y < ground + 1.2f) pos.y = ground + 1.2f;
            menuCamera.transform.position = pos;
            Vector3 lookTarget = focus + Vector3.up * Mathf.Lerp(1.4f, 3.5f, k);
            menuCamera.transform.rotation = Quaternion.LookRotation((lookTarget - pos).normalized, Vector3.up);
        }

        private void UpdateCinematic(float dt)
        {
            _cineT += dt;
            TSF_VoiceOver voice = TSF_VoiceOver.Instance;
            if (!_cineLinesQueued)
            {
                _cineLinesQueued = true;
                if (voice != null) foreach (string id in (_page == Page.Intro ? IntroLines : OutroLines)) voice.Say(id);
            }
            PlaceCinematicCamera(_cineT, _page == Page.Outro);

            if (_cineFadeOut < 0f)
            {
                bool skip = _cineT > 2f && Keyboard.current != null && Keyboard.current.anyKey.wasPressedThisFrame;
                if (skip)
                {
                    voice?.Interrupt();
                    _cineFadeOut = _cineT;
                }
                else if (_cineHoldAt < 0f && (voice == null || !voice.IsSpeaking) && _cineT > 3f)
                {
                    _cineHoldAt = _cineT;
                }
                else if (_cineHoldAt >= 0f)
                {
                    float hold = _page == Page.Intro ? 3.0f : 1.2f;
                    if (_cineT - _cineHoldAt > hold) _cineFadeOut = _cineT;
                }
            }
            else if (_cineT - _cineFadeOut > CineFadeSeconds)
            {
                FinishCinematic();
            }
        }

        private void FinishCinematic()
        {
            bool wasIntro = _page == Page.Intro;
            _page = Page.Main;
            if (wasIntro) _introSeen = true;
            _cineT = 0f; _cineLinesQueued = false; _cineHoldAt = -1f; _cineFadeOut = -1f;
            _fadeIn = 1f;
        }

        private void Update()
        {
            if (!IsOpen) return;
            float dt = Time.unscaledDeltaTime;
            _t += dt;
            if (_page == Page.Intro || _page == Page.Outro)
            {
                UpdateCinematic(dt);
                return;
            }
            _fadeIn = Mathf.MoveTowards(_fadeIn, 0f, dt / 2.5f);
            PlaceCamera(_t);
            if (_leave >= 0f)
            {
                _leave += dt;
                if (_leave >= 1.3f) { var a = _afterFade; _afterFade = null; _leave = -1f; a?.Invoke(); }
            }
        }

        private void FadeThen(System.Action action)
        {
            if (_leave >= 0f) return;
            _leave = 0f; _afterFade = action;
        }

        private void StartGame()
        {
            TSF_Progress.StartOver();
            StopHarlowSound();                                                 // a new game is Chapter 1 again: its own sound comes back
            IsOpen = false;
            TSF_ScreenGate.HideGameUi = false;
            menuCamera.gameObject.SetActive(false);
            if (playerCamera != null) playerCamera.enabled = true;
            if (_playerEar != null) _playerEar.enabled = true;
            _freezer.Unfreeze();
            TSF_CursorLock cursor = FindAnyObjectByType<TSF_CursorLock>();
            if (cursor != null) cursor.SetLocked(true);
            enabled = false;
        }

        private void OnDisable()
        {
            if (IsOpen) { IsOpen = false; TSF_ScreenGate.HideGameUi = false; }
        }

        // ------------------------------------------------------------------ Harlow behind the menu (after Chapter 1)
        private Texture2D _harlow;
        private bool _harlowTried;

        /// <summary>Once Chapter 1 is done, the title screen moves to Harlow: a still of the flooded town (captured by the
        /// Chapter 2 build) with a slow drift, falling rain and the odd lightning flash. Until then, the cabin.</summary>
        private void DrawHarlow(float w, float h)
        {
            if (!_harlowTried)
            {
                _harlowTried = true;
                if (TSF_Progress.ChapterReached >= 3) _harlow = Resources.Load<Texture2D>("TSF_MenuBackdrop_Ch3");   // Site North-9 once Chapter 2 is done
                if (_harlow == null && TSF_Progress.ChapterReached >= 2) _harlow = Resources.Load<Texture2D>("TSF_MenuBackdrop_Ch2");
                if (_harlow != null) StartHarlowSound();
            }
            if (_harlow == null) return;
            if (menuCamera != null && menuCamera.cullingMask != 0) menuCamera.cullingMask = 0;      // the cabin stops drawing behind it
            float tt = Time.unscaledTime;
            float k = 1.05f + 0.03f * Mathf.Sin(tt * 0.05f);
            float aspect = (float)_harlow.width / _harlow.height;
            float dw = Mathf.Max(w, h * aspect) * k, dh = dw / aspect;
            if (dh < h * k) { dh = h * k; dw = dh * aspect; }
            float ox = (w - dw) * 0.5f + Mathf.Sin(tt * 0.031f) * w * 0.012f, oy = (h - dh) * 0.5f + Mathf.Sin(tt * 0.023f) * h * 0.008f;
            Color c = GUI.color;
            GUI.color = Color.white;
            GUI.DrawTexture(new Rect(ox, oy, dw, dh), _harlow, ScaleMode.StretchToFill);
            // rain, slanting a little in the wind
            Matrix4x4 m = GUI.matrix;
            GUIUtility.RotateAroundPivot(10f, new Vector2(w * 0.5f, h * 0.5f));
            for (int i = 0; i < 160; i++)
            {
                float sx = Hash(i, 1) * w * 1.3f - w * 0.15f, speed = h * (0.9f + Hash(i, 2) * 0.7f), len = h * (0.025f + Hash(i, 3) * 0.04f);
                float y = (Hash(i, 4) * (h + len) + tt * speed) % (h + len) - len;
                GUI.color = new Color(0.82f, 0.86f, 0.9f, 0.06f + Hash(i, 5) * 0.1f);
                GUI.DrawTexture(new Rect(sx, y, Mathf.Max(1f, h / 900f), len), Texture2D.whiteTexture);
            }
            GUI.matrix = m;
            // lightning: a double flash now and then, distant thunder a moment later
            float ph = (tt + 6f) % 15f;
            int strike = Mathf.FloorToInt((tt + 6f) / 15f);
            if (ph > 1.4f && strike != _thunderStrike && _thunder != null && _rainSrc != null) { _thunderStrike = strike; _rainSrc.PlayOneShot(_thunder, 0.7f); }
            float flash = ph < 0.07f ? 0.3f : ph > 0.16f && ph < 0.22f ? 0.18f : 0f;
            if (flash > 0f) { GUI.color = new Color(0.85f, 0.9f, 1f, flash); GUI.DrawTexture(new Rect(0, 0, w, h), Texture2D.whiteTexture); }
            GUI.color = c;
        }

        private AudioSource _rainSrc;
        private AudioClip _thunder;
        private int _thunderStrike = -1;
        private readonly System.Collections.Generic.List<(AudioSource src, float vol)> _hushed = new System.Collections.Generic.List<(AudioSource, float)>();

        /// <summary>Harlow sounds like Harlow: the cabin's own beds go quiet, steady rain and far thunder take over.</summary>
        private void StartHarlowSound()
        {
            foreach (AudioSource a in FindObjectsByType<AudioSource>())
                if (a != null && a.isPlaying && a.loop) { _hushed.Add((a, a.volume)); a.volume = 0f; }
            var rain = Resources.Load<AudioClip>("TSF_MenuRain");
            _thunder = Resources.Load<AudioClip>("TSF_MenuThunder");
            if (rain == null) return;
            _rainSrc = gameObject.AddComponent<AudioSource>();
            _rainSrc.clip = rain; _rainSrc.loop = true; _rainSrc.spatialBlend = 0f; _rainSrc.volume = 0.55f; _rainSrc.ignoreListenerPause = true;
            _rainSrc.Play();
        }

        private void StopHarlowSound()
        {
            if (_rainSrc != null) { _rainSrc.Stop(); Destroy(_rainSrc); _rainSrc = null; }
            foreach (var (src, vol) in _hushed) if (src != null) src.volume = vol;
            _hushed.Clear();
        }

        private static float Hash(int i, int s)
        {
            uint x = (uint)(i * 73856093) ^ (uint)(s * 19349663);
            x ^= x >> 13; x *= 0x5bd1e995; x ^= x >> 15;
            return (x & 0xFFFFFF) / 16777215f;
        }

        private void OnGUI()
        {
            if (!IsOpen) return;
            GUI.depth = -9000;
            float w = Screen.width, h = Screen.height;

            if (_page == Page.Intro || _page == Page.Outro) { DrawCinematic(w, h); return; }
            DrawHarlow(w, h);

            TSF_UIStyle.SideShade(_page == Page.Credits ? w * 0.98f : w * 0.55f, _page == Page.Credits ? 0.9f : 0.85f);
            float x = w * 0.075f;

            if (_page == Page.Main) DrawMain(x, h);
            else if (_page == Page.ConfirmNew) DrawConfirmNew(x, h);
            else if (_page == Page.Settings) { if (TSF_MenuKit.Settings(new Rect(x, h * 0.2f, Mathf.Min(w * 0.42f, 760f), h * 0.7f))) _page = Page.Main; }
            else DrawCredits(x, h);

            if (_fadeIn > 0f) TSF_UIStyle.Fill(new Rect(0, 0, w, h), new Color(0, 0, 0, _fadeIn));
            if (_leave >= 0f) TSF_UIStyle.Fill(new Rect(0, 0, w, h), new Color(0, 0, 0, Mathf.Clamp01(_leave / 1.1f)));
        }

        private void DrawCinematic(float w, float h)
        {
            float bar = h * 0.16f;
            TSF_UIStyle.Fill(new Rect(0, 0, w, bar), Color.black);
            TSF_UIStyle.Fill(new Rect(0, h - bar, w, bar), Color.black);

            TSF_VoiceOver voice = TSF_VoiceOver.Instance;
            if (voice != null && voice.IsSpeaking)
            {
                string sub = voice.CurrentSubtitle;
                if (!string.IsNullOrEmpty(sub))
                {
                    string id = voice.CurrentId ?? "";
                    var who = TSF_UIStyle.Make(TSF_UIStyle.Mono, TSF_UIStyle.Px(15), new Color(0.6f, 0.65f, 0.7f), TextAnchor.MiddleCenter);
                    var body = new GUIStyle(TSF_UIStyle.Make(TSF_UIStyle.Body ?? TSF_UIStyle.Mono, TSF_UIStyle.Px(23), TSF_UIStyle.Ink, TextAnchor.UpperCenter)) { wordWrap = true };
                    string label = id.EndsWith("_8") || id.EndsWith("_4") ? "" : "ARCHIVE  //  COUNTY DISPATCH";
                    float sw = w * 0.7f, sx = (w - sw) * 0.5f;
                    if (!string.IsNullOrEmpty(label)) GUI.Label(new Rect(sx, h - bar - TSF_UIStyle.Px(34), sw, TSF_UIStyle.Px(24)), label, who);
                    GUI.Label(new Rect(sx, h - bar + TSF_UIStyle.Px(10), sw, bar - TSF_UIStyle.Px(16)), sub, body);
                }
            }

            if (_page == Page.Intro && _cineHoldAt >= 0f)
            {
                float cardT = Mathf.Clamp01((_cineT - _cineHoldAt) / 0.8f);
                var big = TSF_UIStyle.Make(TSF_UIStyle.Title, TSF_UIStyle.Px(96), TSF_UIStyle.Ink, TextAnchor.MiddleCenter);
                var tag = TSF_UIStyle.Make(TSF_UIStyle.Mono, TSF_UIStyle.Px(20), TSF_UIStyle.Dim, TextAnchor.MiddleCenter);
                Color prev = GUI.color;
                GUI.color = new Color(1f, 1f, 1f, cardT);
                // sizes and gaps scale with the screen (Px), so the two lines never overlap at any resolution
                float ty = h * 0.5f - TSF_UIStyle.Px(80);
                GUI.Label(new Rect(0, ty, w, TSF_UIStyle.Px(120)), "THE SILENT FREQUENCY", big);
                TSF_UIStyle.Fill(new Rect(w * 0.5f - TSF_UIStyle.Px(60), ty + TSF_UIStyle.Px(128), TSF_UIStyle.Px(120), 2f),
                    new Color(TSF_UIStyle.Accent.r, TSF_UIStyle.Accent.g, TSF_UIStyle.Accent.b, cardT));
                GUI.Label(new Rect(0, ty + TSF_UIStyle.Px(146), w, TSF_UIStyle.Px(32)), "R A D I O   S T A T I O N   N I N E", tag);
                GUI.color = prev;
            }

            if (_cineT > 2f && _cineFadeOut < 0f)
            {
                var hint = TSF_UIStyle.Make(TSF_UIStyle.Mono, TSF_UIStyle.Px(14), new Color(1f, 1f, 1f, 0.4f), TextAnchor.MiddleRight);
                GUI.Label(new Rect(w - TSF_UIStyle.Px(420), h - bar - TSF_UIStyle.Px(30), TSF_UIStyle.Px(400), TSF_UIStyle.Px(24)), "press any key to skip", hint);
            }

            float fadeIn = 1f - Mathf.Clamp01(_cineT / 1.0f);
            if (fadeIn > 0f) TSF_UIStyle.Fill(new Rect(0, 0, w, h), new Color(0, 0, 0, fadeIn));
            if (_cineFadeOut >= 0f) TSF_UIStyle.Fill(new Rect(0, 0, w, h), new Color(0, 0, 0, Mathf.Clamp01((_cineT - _cineFadeOut) / CineFadeSeconds)));
        }

        private void DrawMain(float x, float h)
        {
            var title = TSF_UIStyle.Make(TSF_UIStyle.Title, TSF_UIStyle.Px(96), TSF_UIStyle.Ink);
            var title2 = TSF_UIStyle.Make(TSF_UIStyle.Title, TSF_UIStyle.Px(96), TSF_UIStyle.Accent);
            var tag = TSF_UIStyle.Make(TSF_UIStyle.Mono, TSF_UIStyle.Px(20), TSF_UIStyle.Dim);
            float y = h * 0.16f;
            GUI.Label(new Rect(x, y, 1400f, TSF_UIStyle.Px(110)), "THE SILENT", title);
            GUI.Label(new Rect(x, y + TSF_UIStyle.Px(92), 1400f, TSF_UIStyle.Px(110)), "FREQUENCY", title2);
            GUI.Label(new Rect(x + 4f, y + TSF_UIStyle.Px(206), 1400f, TSF_UIStyle.Px(30)), "W L R F   //   R A D I O   S T A T I O N   9", tag);
            TSF_UIStyle.Fill(new Rect(x + 4f, y + TSF_UIStyle.Px(244), TSF_UIStyle.Px(260), 2f), TSF_UIStyle.Accent);

            float iy = h * 0.5f, ih = TSF_UIStyle.Px(54), iw = TSF_UIStyle.Px(560);
            int cont = TSF_Progress.ContinueChapter();
            if (cont > 0)
            {
                if (TSF_MenuKit.Item(new Rect(x, iy, iw, ih), "CONTINUE  -  " + TSF_Progress.ChapterNumbers[cont - 1]))
                    FadeThen(() => SceneManager.LoadScene(TSF_Progress.ChapterScenes[cont - 1]));
                iy += ih;
            }
            if (TSF_MenuKit.Item(new Rect(x, iy, iw, ih), "NEW GAME")) { if (cont > 0) _page = Page.ConfirmNew; else FadeThen(StartGame); } iy += ih;
            if (TSF_MenuKit.Item(new Rect(x, iy, iw, ih), "SETTINGS")) _page = Page.Settings; iy += ih;
            if (TSF_MenuKit.Item(new Rect(x, iy, iw, ih), "CREDITS")) _page = Page.Credits; iy += ih;
            if (TSF_MenuKit.Item(new Rect(x, iy, iw, ih), "QUIT")) Quit();

            var foot = TSF_UIStyle.Make(TSF_UIStyle.Mono, TSF_UIStyle.Px(16), new Color(0.45f, 0.48f, 0.54f));
            GUI.Label(new Rect(x, h - TSF_UIStyle.Px(60), 1200f, TSF_UIStyle.Px(24)), "A game by Aritra   //   v" + Application.version + "   //   Headphones recommended", foot);
        }

        /// <summary>NEW GAME with a saved chapter: ask first, because it replaces the save.</summary>
        private void DrawConfirmNew(float x, float h)
        {
            var head = TSF_UIStyle.Make(TSF_UIStyle.Title, TSF_UIStyle.Px(54), TSF_UIStyle.Ink);
            var body = new GUIStyle(TSF_UIStyle.Make(TSF_UIStyle.Body ?? TSF_UIStyle.Mono, TSF_UIStyle.Px(22), TSF_UIStyle.Dim)) { wordWrap = true };
            float y = h * 0.34f, iw = TSF_UIStyle.Px(560), ih = TSF_UIStyle.Px(54);
            GUI.Label(new Rect(x, y, 1400f, TSF_UIStyle.Px(70)), "START OVER?", head);
            TSF_UIStyle.Fill(new Rect(x + 4f, y + TSF_UIStyle.Px(72), TSF_UIStyle.Px(160), 2f), TSF_UIStyle.Accent);
            int cont = TSF_Progress.ContinueChapter();
            string saved = cont > 0 ? System.Globalization.CultureInfo.InvariantCulture.TextInfo.ToTitleCase(TSF_Progress.ChapterNumbers[cont - 1].ToLowerInvariant()) : "a later chapter";
            GUI.Label(new Rect(x, y + TSF_UIStyle.Px(100), TSF_UIStyle.Px(620), body.CalcHeight(new GUIContent("x\nx"), TSF_UIStyle.Px(620))),
                "A new game starts again at Chapter One. Your save at " + saved + " will be replaced.", body);
            float iy = y + TSF_UIStyle.Px(190);
            if (TSF_MenuKit.Item(new Rect(x, iy, iw, ih), "START OVER")) FadeThen(StartGame); iy += ih;
            if (TSF_MenuKit.Item(new Rect(x, iy, iw, ih), "BACK") ||
                (Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.Escape)) _page = Page.Main;
        }

        /// <summary>
        /// Credits as role / name groups in up to three columns (Chapter 2 added more), with BACK pinned to the bottom.
        /// </summary>
        private void DrawCredits(float x, float h)
        {
            float w = Screen.width;
            var head = TSF_UIStyle.Make(TSF_UIStyle.Title, TSF_UIStyle.Px(54), TSF_UIStyle.Ink);
            var role = new GUIStyle(TSF_UIStyle.Make(TSF_UIStyle.Mono, TSF_UIStyle.Px(15), TSF_UIStyle.Dim)) { wordWrap = true };
            var names = new GUIStyle(TSF_UIStyle.Make(TSF_UIStyle.Body ?? TSF_UIStyle.Mono, TSF_UIStyle.Px(19), TSF_UIStyle.Ink)) { wordWrap = true };

            float top = h * 0.1f;
            GUI.Label(new Rect(x, top, 1200f, TSF_UIStyle.Px(70)), "CREDITS", head);
            TSF_UIStyle.Fill(new Rect(x + 4f, top + TSF_UIStyle.Px(72), TSF_UIStyle.Px(160), 2f), TSF_UIStyle.Accent);

            // group the flat list: a role line followed by its name lines, groups separated by blank lines
            var groups = new System.Collections.Generic.List<string[]>();
            var cur = new System.Collections.Generic.List<string>();
            foreach (string l in TSF_EndingSequence.Credits)
            {
                if (l == "THE SILENT FREQUENCY") continue;
                if (l.StartsWith("Thank you")) break;
                if (l.Length == 0) { if (cur.Count > 0) { groups.Add(cur.ToArray()); cur.Clear(); } continue; }
                cur.Add(l);
            }
            if (cur.Count > 0) groups.Add(cur.ToArray());
            groups.Add(new[] { "Fonts", "Anton, Anonymous Pro, Fira Sans (SIL Open Font License)" });

            float gap = TSF_UIStyle.Px(40);
            float colW = Mathf.Min((w * 0.95f - x - gap * 2f) / 3f, 560f);
            float y0 = top + TSF_UIStyle.Px(100), bottom = h - TSF_UIStyle.Px(150);
            float cx = x, y = y0;
            foreach (string[] g in groups)
            {
                float gh = 0f;
                for (int i = 0; i < g.Length; i++) gh += (i == 0 ? role : names).CalcHeight(new GUIContent(g[i]), colW);
                if (y + gh > bottom && y > y0 && cx < x + (colW + gap) * 1.5f) { cx += colW + gap; y = y0; }   // next column (three at most)
                for (int i = 0; i < g.Length; i++)
                {
                    GUIStyle st = i == 0 ? role : names;
                    float lh = st.CalcHeight(new GUIContent(g[i]), colW);
                    GUI.Label(new Rect(cx, y, colW, lh), i == 0 ? g[i].ToUpperInvariant() : g[i], st);
                    y += lh;
                }
                y += TSF_UIStyle.Px(14);
            }

            if (TSF_MenuKit.Item(new Rect(x, h - TSF_UIStyle.Px(110), TSF_UIStyle.Px(400), TSF_UIStyle.Px(50)), "BACK") ||
                (Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.Escape)) _page = Page.Main;
        }

        public static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
