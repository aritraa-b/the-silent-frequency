using TSF.Audio;
using TSF.Player;
using TSF.Radio;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace TSF.Gameplay
{
    /// <summary>
    /// The ending. The console's SEND button opens a keypad; the player types the three-digit sequence
    /// from their journal. A wrong code is denied (and makes a noise). The right code makes the tower
    /// answer: a low drone and its voice on screen, a loud noise, and a new objective, to get out through
    /// the gate. Reaching the escape zone ends the game with a black fade and an end card.
    /// </summary>
    public sealed class TSF_EndingSequence : MonoBehaviour
    {
        public enum EndingState { Waiting, Keypad, Answered, Escaped }

        public struct TowerLine
        {
            public float Time;
            public string Text;
            public TowerLine(float time, string text) { Time = time; Text = text; }
        }

        public static readonly TowerLine[] TowerLines =
        {
            new TowerLine(0.0f, "[ static ]"),
            new TowerLine(1.5f, "...we hear you."),
            new TowerLine(5.0f, "Stay where you are."),
            new TowerLine(8.5f, "We are coming for you."),
        };

        [SerializeField] private string code = "739";
        [SerializeField] private TSF_GameHud hud;
        [SerializeField] private TSF_ClueLog clueLog;
        [SerializeField] private Transform player;
        [SerializeField] private Vector3 escapeCenter = new Vector3(0.9f, 1f, 7f);
        [SerializeField] private Vector3 escapeSize = new Vector3(10f, 4f, 4f);
        [SerializeField] private Vector3 truckCenter = new Vector3(3.2f, 1f, 48.6f);
        [SerializeField] private Vector3 truckSize = new Vector3(7f, 4f, 9f);
        [SerializeField] private float cinematicSeconds = 0f;       // set by the escape run (U7b): the truck cinematic before the end card
        [SerializeField] private float towerSeconds = 14f;
        [SerializeField] private float fadeSeconds = 2.5f;

        private readonly TSF_PlayerFreezer _freezer = new TSF_PlayerFreezer();
        private TSF_TransmitterCode _lock;
        private string _status = "";
        private float _time;
        private AudioSource _drone;
        private TSF_ClueBook _subscribedBook;

        private GUIStyle _titleStyle, _displayStyle, _textStyle, _buttonStyle, _smallStyle;
        private Texture2D _solid;

        public EndingState State { get; private set; } = EndingState.Waiting;
        public string CodeEntry => _lock.Entry;
        public string Status => _status;
        public int Attempts => _lock.Attempts;
        public bool PlayerFrozen => _freezer.IsFrozen;
        public float SecondsSinceStateStart => _time;
        /// <summary>True once the player has run out through the front gate after the tower answered.</summary>
        public bool GatePassed { get; private set; }
        public float CinematicSeconds => cinematicSeconds;
        public Vector3 TruckCenter => truckCenter;

        public void ConfigureEscape(Vector3 truckZoneCenter, Vector3 truckZoneSize, float cinematic)
        {
            truckCenter = truckZoneCenter; truckSize = truckZoneSize; cinematicSeconds = Mathf.Max(0f, cinematic);
        }

        public void Configure(TSF_GameHud gameHud, TSF_ClueLog log)
        {
            hud = gameHud;
            clueLog = log;
            Subscribe();
        }

        private void Awake()
        {
            _lock = new TSF_TransmitterCode(code);
            TSF_Twist.ResetForNewRun();          // a new night: Dispatch can slip again (a run after the credits too)
        }

        private void OnEnable()
        {
            if (_lock == null) _lock = new TSF_TransmitterCode(code);
            Subscribe();
        }

        private void OnDisable()
        {
            if (_subscribedBook != null) _subscribedBook.Added -= OnClue;
            _subscribedBook = null;
            if (State == EndingState.Keypad) CloseKeypad();
        }

        private void Subscribe()
        {
            if (_subscribedBook != null) _subscribedBook.Added -= OnClue;
            _subscribedBook = clueLog != null ? clueLog.Book : null;
            if (_subscribedBook != null) _subscribedBook.Added += OnClue;
        }

        private void OnClue(TSF_ClueEntry entry)
        {
            if (State != EndingState.Waiting || _subscribedBook == null) return;
            int fragments = 0;   // the crew's tapes are journal entries too, but carry no part of the sequence
            foreach (TSF_ClueEntry e in _subscribedBook.Entries) if (!string.IsNullOrEmpty(e.Fragment)) fragments++;
            if (fragments < _lock.Length) return;
            if (hud != null)
                hud.Objective = "You have the whole sequence (journal: J). Enter it on the radio console: the rightmost button, SEND.";
        }

        // ------------------------------------------------------------------ keypad

        public void OpenKeypad()
        {
            if (State != EndingState.Waiting) return;
            TSF_Twist.Slip();   // Act 4: if they skipped the last tape, Dispatch still slips here
            State = EndingState.Keypad;
            _lock.Clear();
            _status = "";
            _freezer.Freeze();
        }

        public void CloseKeypad()
        {
            if (State != EndingState.Keypad) return;
            State = EndingState.Waiting;
            _freezer.Unfreeze();
        }

        public void PressDigit(int digit)
        {
            if (State != EndingState.Keypad) return;
            if (_lock.Append(digit)) _status = "";
        }

        public void Backspace()
        {
            if (State != EndingState.Keypad) return;
            _lock.Backspace();
            _status = "";
        }

        public void Submit()
        {
            if (State != EndingState.Keypad) return;
            switch (_lock.Submit())
            {
                case TSF_TransmitterCode.Result.Incomplete:
                    _status = "Type all " + _lock.Length + " digits.";
                    break;
                case TSF_TransmitterCode.Result.Wrong:
                    _status = "ACCESS DENIED";
                    EmitNoise(0.8f, 30f);
                    break;
                case TSF_TransmitterCode.Result.Correct:
                    Answer();
                    break;
            }
        }

        // ------------------------------------------------------------------ the tower answers

        private void Answer()
        {
            _freezer.Unfreeze();
            State = EndingState.Answered;
            _time = 0f;
            _status = "";
            EmitNoise(1f, 40f);
            StartDrone();
            if (hud != null)
            {
                hud.ShowMessage("TRANSMISSION SENT", 3f);
                hud.Objective = EscapeObjective;
            }
        }

        public const string EscapeObjective = "The tower answered. Run! Get back down the road to your truck.";

        /// <summary>The tower's line to show this many seconds after it answered; empty after the last line has passed.</summary>
        public static string TowerLineAt(float seconds, float totalSeconds)
        {
            if (seconds < 0f || seconds >= totalSeconds) return "";
            string text = "";
            for (int i = 0; i < TowerLines.Length; i++)
            {
                if (seconds >= TowerLines[i].Time) text = TowerLines[i].Text;
            }
            return text;
        }

        public string CurrentTowerLine => State == EndingState.Answered ? TowerLineAt(_time, towerSeconds) : "";

        private void StartDrone()
        {
            const int rate = 22050;
            const int seconds = 6;                      // 55, 58 and 110 Hz all fit whole times into 6 s: it loops without a click
            var data = new float[rate * seconds];
            for (int i = 0; i < data.Length; i++)
            {
                float t = i / (float)rate;
                data[i] = 0.45f * Mathf.Sin(2f * Mathf.PI * 55f * t) +
                          0.45f * Mathf.Sin(2f * Mathf.PI * 58f * t) +
                          0.12f * Mathf.Sin(2f * Mathf.PI * 110f * t);
            }
            AudioClip clip = AudioClip.Create("TSF_TowerDrone", data.Length, 1, rate, false);
            clip.SetData(data, 0);

            var droneHolder = new GameObject("TSF_TowerDroneAudio");
            droneHolder.SetActive(false);
            droneHolder.transform.SetParent(transform, false);
            _drone = droneHolder.AddComponent<AudioSource>();
            _drone.playOnAwake = false;
            _drone.clip = clip;
            _drone.loop = true;
            _drone.spatialBlend = 0f;
            _drone.volume = 0f;
            droneHolder.SetActive(true);
            _drone.Play();
        }

        private float DroneVolume()
        {
            if (State == EndingState.Answered) return 0.55f * Mathf.Clamp01(_time / 4f);
            if (State == EndingState.Escaped) return 0.55f * (1f - Mathf.Clamp01(_time / (cinematicSeconds + fadeSeconds + 1.5f)));
            return 0f;
        }

        // ------------------------------------------------------------------ escape

        /// <summary>
        /// While the tower is answering: passing the front gate zone is a checkpoint (GatePassed); reaching the truck at
        /// the bottom of the road ends the game (returns true).
        /// </summary>
        public bool TryEscapeAt(Vector3 position)
        {
            if (State != EndingState.Answered) return false;
            if (new Bounds(escapeCenter, escapeSize).Contains(position)) GatePassed = true;
            if (!new Bounds(truckCenter, truckSize).Contains(position)) return false;
            Escape();
            return true;
        }

        private void Escape()
        {
            State = EndingState.Escaped;
            _time = 0f;
            TSF_Progress.MarkReached(2);
            _freezer.Freeze();
            if (hud != null) hud.HideObjective();
            TSF.Audio.TSF_VoiceOver vo = TSF.Audio.TSF_VoiceOver.Instance;
            if (vo != null) vo.Interrupt();
            _endWhisperDone = false;
            _endLinesDone = false;
            _cardAt = -1f;
        }

        private bool _endWhisperDone;
        private bool _endLinesDone;
        /// <summary>Set by the Chapter 1 outro (TSF_OutroCinematic) while it owns the screen, and when it has finished.</summary>
        [System.NonSerialized] public bool OutroActive, OutroFinished;

        private float _cardAt = -1f;          // Act 5: the end card waits until the real County Dispatch call is over
        private bool EndChoicesReady => State == EndingState.Escaped && _cardAt >= 0f && _time - cinematicSeconds - _cardAt > 2.5f;

        public static readonly string[] Credits =
        {
            "THE SILENT FREQUENCY", "",
            "A game by", "Aritra", "",
            "Design, code and art", "Aritra", "",
            "Built with", "Unity 6  and  Blender", "",
            "Voices", "Piper text-to-speech (Rhasspy)", "",
            "First-person arms", "\"First Person arms\" by bumstrum (Sketchfab, CC BY 4.0)", "",
            "Elias Ward", "Character \"Remy\" and animations from Adobe Mixamo", "",
            "The Listener", "Character \"Parasite L Starkie\" and animations from Adobe Mixamo", "",
            "Trees", "\"Pine trees pack\" by lolipop_1707 (Sketchfab, CC BY 4.0)", "Spruce and fir by Varleyhal (Sketchfab)", "",
            "Ground, rocks, plants, grass, furniture and surfaces", "Poly Haven (CC0)", "",
            "Pickup truck", "\"Muteki Taiga Pickup Rusty\" by Scigh-on (Sketchfab, CC BY 4.0)", "",
            "Generator", "\"Diesel Generator\" by lifmon (Sketchfab, CC BY 4.0)", "",
            "Radio equipment", "\"Comms Room - Assets\" by EvanPetrov, \"Radio_Vostok\" by olegolegperepelica (Sketchfab, CC BY 4.0)", "",
            "The Drowned, the Crawler, the Watchers and the Choir", "Characters and animations from Adobe Mixamo", "",
            "Site North-9: snow, concrete and steel", "Poly Haven (CC0)", "",
            "Wrecked cars", "\"Old Rusty Car\", \"Old Rusty Car 3\" and \"Van Shell\" by kryik1023 (Sketchfab, CC BY-NC 4.0)", "",
            "Street furniture", "Street light by ahmagh2e, chain-link fence by B4_Cobra, dumpster by thethieme, barrels by katykate (Sketchfab, CC BY 4.0)", "",
            "Harlow's buildings", "\"Abandoned building\" by EmilioPa, \"Abandoned Brick Building\" by MadeByYeshe (Sketchfab, CC BY 4.0)", "",
            "Hanging lamps", "Industrial hanging ceiling lights by Mad_Lobster_Workshop (Sketchfab, CC BY 4.0)", "",
            "Ivy", "Ivy by dangry (Sketchfab, CC BY 4.0)", "",
            "Thank you for playing.", "", "", "Some signals should never be answered.",
        };

        /// <summary>Advance the ending (public so tests can drive time).</summary>
        public void Tick(float deltaTime)
        {
            if (State == EndingState.Answered)
            {
                _time += deltaTime;
                if (player == null)
                {
                    TSF_PlayerMotor motor = FindAnyObjectByType<TSF_PlayerMotor>();
                    if (motor != null) player = motor.transform;
                }
                if (player != null) TryEscapeAt(player.position);
            }
            else if (State == EndingState.Escaped)
            {
                _time += deltaTime;
            }

            if (_drone != null) _drone.volume = DroneVolume();
        }

        private void Update()
        {
            Tick(Time.deltaTime);

            Keyboard kb = Keyboard.current;
            if (kb == null) return;

            if (State == EndingState.Keypad)
            {
                for (int d = 0; d <= 9; d++)
                {
                    if (kb[DigitKeys[d]].wasPressedThisFrame || kb[PadKeys[d]].wasPressedThisFrame) PressDigit(d);
                }
                if (kb.backspaceKey.wasPressedThisFrame) Backspace();
                if (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame) Submit();
                if (kb.escapeKey.wasPressedThisFrame) CloseKeypad();
            }
            else if (EndChoicesReady && CanContinue && (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame))
            {
                TSF.Audio.TSF_ScreenGate.HideGameUi = false;
                SceneManager.LoadScene(TSF_Progress.ChapterScenes[1]);        // straight on to Chapter 2
            }
            else if (EndChoicesReady && kb.rKey.wasPressedThisFrame)
            {
                Restart();
            }
            else if (EndChoicesReady && kb.mKey.wasPressedThisFrame)
            {
                TSF_MainMenu.ForceOpenOnce = true;
                SceneManager.LoadScene(0);                                    // back to the title
            }
            else if (EndChoicesReady && kb.qKey.wasPressedThisFrame)
            {
#if UNITY_EDITOR
                UnityEditor.EditorApplication.isPlaying = false;
#else
                Application.Quit();
#endif
            }
        }

        private static readonly Key[] DigitKeys =
        {
            Key.Digit0, Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4, Key.Digit5, Key.Digit6, Key.Digit7, Key.Digit8, Key.Digit9,
        };

        private static readonly Key[] PadKeys =
        {
            Key.Numpad0, Key.Numpad1, Key.Numpad2, Key.Numpad3, Key.Numpad4, Key.Numpad5, Key.Numpad6, Key.Numpad7, Key.Numpad8, Key.Numpad9,
        };

        private static bool CanContinue => TSF_Progress.CanLoad(2);

        private static void Restart()
        {
            TSF_MainMenu.SkipMenuOnce = true;
#if UNITY_EDITOR
            string path = SceneManager.GetActiveScene().path;
            UnityEditor.SceneManagement.EditorSceneManager.LoadSceneInPlayMode(path, new LoadSceneParameters(LoadSceneMode.Single));
#else
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
#endif
        }

        private void EmitNoise(float loudness, float radius)
        {
            var evt = new TSF_SoundEvent(transform.position, loudness, radius, TSF_SoundCategory.Radio, gameObject.GetEntityId().GetHashCode());
            TSF_SoundEventBus.Raise(in evt);
        }

        // ------------------------------------------------------------------ on-screen UI

        private void EnsureStyles()
        {
            if (_solid == null)
            {
                _solid = new Texture2D(1, 1);
                _solid.SetPixel(0, 0, Color.white);
                _solid.Apply();
                _solid.hideFlags = HideFlags.HideAndDontSave;
            }
            if (_titleStyle != null) return;
            _titleStyle = new GUIStyle(GUI.skin.label) { fontSize = 22, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            _titleStyle.normal.textColor = new Color(0.65f, 0.8f, 1f, 1f);
            _displayStyle = new GUIStyle(GUI.skin.label) { fontSize = 48, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            _displayStyle.normal.textColor = new Color(0.7f, 1f, 0.8f, 1f);
            _textStyle = new GUIStyle(GUI.skin.label) { fontSize = 20, alignment = TextAnchor.MiddleCenter, wordWrap = true };
            _textStyle.normal.textColor = Color.white;
            _buttonStyle = new GUIStyle(GUI.skin.button) { fontSize = 24, fontStyle = FontStyle.Bold };
            _smallStyle = new GUIStyle(GUI.skin.label) { fontSize = 13, alignment = TextAnchor.MiddleCenter };
            _smallStyle.normal.textColor = new Color(0.6f, 0.7f, 0.85f, 1f);
        }

        private void Fill(Rect rect, Color color)
        {
            Color prev = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, _solid);
            GUI.color = prev;
        }

        private void OnGUI()
        {
            if (State == EndingState.Waiting) return;
            GUI.depth = -5000;
            EnsureStyles();

            if (State == EndingState.Keypad) DrawKeypad();
            else if (State == EndingState.Answered) DrawTowerLine();
            else DrawEndCard();
        }

        private void DrawKeypad()
        {
            Fill(new Rect(0f, 0f, Screen.width, Screen.height), new Color(0f, 0f, 0f, 0.8f));

            const float w = 400f, h = 560f;
            float x = (Screen.width - w) * 0.5f;
            float y = Mathf.Max(10f, (Screen.height - h) * 0.5f);
            Fill(new Rect(x, y, w, h), new Color(0.05f, 0.07f, 0.1f, 1f));

            GUI.Label(new Rect(x, y + 14f, w, 30f), "TRANSMITTER", _titleStyle);
            GUI.Label(new Rect(x, y + 52f, w, 70f), _lock.Display(), _displayStyle);
            GUI.Label(new Rect(x, y + 122f, w, 30f), _status, _textStyle);

            const float bw = 100f, bh = 64f, gap = 12f;
            float gx = x + (w - (bw * 3f + gap * 2f)) * 0.5f;
            float gy = y + 164f;
            string[] labels = { "1", "2", "3", "4", "5", "6", "7", "8", "9", "DEL", "0", "SEND" };
            for (int i = 0; i < 12; i++)
            {
                var r = new Rect(gx + (i % 3) * (bw + gap), gy + (i / 3) * (bh + gap), bw, bh);
                if (!GUI.Button(r, labels[i], _buttonStyle)) continue;
                if (i == 9) Backspace();
                else if (i == 11) Submit();
                else PressDigit(i == 10 ? 0 : i + 1);
            }

            GUI.Label(new Rect(x, y + h - 50f, w, 40f), "Type the digits, Enter to send, Backspace to delete, Esc to cancel", _smallStyle);
        }

        private void DrawTowerLine()
        {
            string line = CurrentTowerLine;
            if (string.IsNullOrEmpty(line)) return;
            float width = Mathf.Min(Screen.width * 0.7f, 900f);
            var box = new Rect((Screen.width - width) * 0.5f, Screen.height - 170f, width, 80f);
            Fill(box, new Color(0.1f, 0f, 0f, 0.8f));
            var title = new GUIStyle(_titleStyle) { fontSize = 14 };
            title.normal.textColor = new Color(1f, 0.4f, 0.4f, 1f);
            GUI.Label(new Rect(box.x, box.y + 6f, box.width, 22f), "THE TOWER", title);
            GUI.Label(new Rect(box.x + 20f, box.y + 28f, box.width - 40f, 44f), line, _textStyle);
        }

        /// <summary>The cinematic already ends on black, so the card needs no fade of its own then.</summary>
        private float EndFade => cinematicSeconds > 0f ? 0f : fadeSeconds;

        private void DrawEndCard()
        {
            float t0 = _time - cinematicSeconds;
            if (t0 < 0f) return;                       // the escape cinematic owns the screen
            if (OutroActive) return;                   // the outro owns the screen (it plays the real Dispatch call itself)
            if (!OutroFinished && t0 < 0.6f)          // give the outro a moment to start before falling back
            {
                Fill(new Rect(0f, 0f, Screen.width, Screen.height), Color.black);
                return;
            }
            if (OutroFinished)
            {
                _endLinesDone = true; _endWhisperDone = true;     // already heard in the outro
                Fill(new Rect(0f, 0f, Screen.width, Screen.height), Color.black);
                if (_cardAt < 0f) _cardAt = t0;
            }
            if (!_endLinesDone)
            {
                _endLinesDone = true;
                TSF.Audio.TSF_VoiceOver lines = TSF.Audio.TSF_VoiceOver.Instance;
                // Act 5: the REAL County Dispatch finally gets through (the old lines stay as a fallback)
                if (lines != null)
                {
                    if (lines.Say("real_1")) { lines.Say("real_2"); lines.Say("real_3"); lines.Say("real_4"); }
                    else { lines.Say("end_1"); lines.Say("end_2"); }
                }
            }
            float fade = EndFade > 0f ? Mathf.Clamp01(t0 / EndFade) : 1f;
            Fill(new Rect(0f, 0f, Screen.width, Screen.height), new Color(0f, 0f, 0f, fade));
            if (fade < 1f) return;

            TSF.Audio.TSF_VoiceOver voice = TSF.Audio.TSF_VoiceOver.Instance;
            if (_cardAt < 0f)
            {
                // on black, the call plays out; its subtitles are drawn here (the black covers the usual ones)
                if (voice != null && voice.IsSpeaking)
                {
                    string sub = voice.CurrentSubtitle;
                    if (!string.IsNullOrEmpty(sub))
                    {
                        var who = new GUIStyle(_titleStyle) { fontSize = 15 };
                        who.normal.textColor = new Color(0.55f, 0.8f, 1f, 0.9f);
                        string id = voice.CurrentId ?? "";
                        GUI.Label(new Rect(Screen.width * 0.5f - 450f, Screen.height * 0.5f - 34f, 900f, 24f), id.StartsWith("real_") ? "COUNTY DISPATCH" : "DISPATCH", who);
                        GUI.Label(new Rect(Screen.width * 0.5f - 450f, Screen.height * 0.5f - 4f, 900f, 60f), sub, _textStyle);
                    }
                    return;
                }
                if (t0 < 1.2f) return;
                _cardAt = t0 + 1.0f;               // a beat of silence after the last word
            }
            if (t0 < _cardAt) return;

            float t = t0 - _cardAt;
            Color prev = GUI.color;
            float cx = Screen.width * 0.5f;
            float cy = Screen.height * 0.5f;
            var big = new GUIStyle(_titleStyle) { fontSize = 44 };
            big.normal.textColor = Color.white;

            // a simple end card: "you escaped" stays on screen (the credits live in the main menu's CREDITS page)
            float first = Mathf.Clamp01(t / 1.0f);
            GUI.color = new Color(1f, 1f, 1f, first);
            GUI.Label(new Rect(cx - 400f, cy - 70f, 800f, 70f), "YOU ESCAPED", big);
            GUI.Label(new Rect(cx - 400f, cy + 10f, 800f, 80f), "County Dispatch never sent you to Radio Station Nine.\nSomeone else did. And the tower is still answering.", _textStyle);
            // a last whisper from the radio
            if (!_endWhisperDone && t > 5f)
            {
                _endWhisperDone = true;
                TSF.Audio.TSF_VoiceOver vo = TSF.Audio.TSF_VoiceOver.Instance;
                Camera cam = Camera.main;
                if (vo != null) vo.PlayAt("tower_1", cam != null ? cam.transform.position + cam.transform.right * 1.5f : Vector3.zero, 0.6f);
            }
            if (t > 2.5f)
            {
                GUI.color = new Color(1f, 1f, 1f, 0.7f);
                string keys = CanContinue ? "ENTER  continue to Chapter Two     R  play again     M  main menu     Q  quit" : "R  play again     M  main menu     Q  quit";
                GUI.Label(new Rect(cx - 600f, Screen.height - 46f, 1200f, 24f), keys, _smallStyle);
            }
            GUI.color = prev;
        }

        private void OnDestroy()
        {
            if (_solid != null) Destroy(_solid);
        }
    }
}
