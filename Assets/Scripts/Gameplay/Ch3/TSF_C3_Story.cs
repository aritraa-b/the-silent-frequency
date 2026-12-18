using System.Collections;
using System.Collections.Generic;
using TSF.Audio;
using TSF.Interaction;
using TSF.Radio;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace TSF.Gameplay
{
    /// <summary>
    /// Chapter 3's story director. The title card; "Dispatch" guiding Elias through Site North-9 over the handheld
    /// (only while the radio is on: TSF_C3_Radio); the objective and the radio marker at each step (gate, mast
    /// field, blast door, bunker breakers, transmitter hall, phase console); the Source speaking when the silence is
    /// sent; the run for the north door; and the ending at dawn, with County calling for real. If all six tapes were
    /// found, a last transmission follows: the hidden ending. Then the credits, and back to the title screen.
    /// </summary>
    public sealed class TSF_C3_Story : MonoBehaviour
    {
        [System.Serializable] public struct Guide { public string key; public Transform target; public string label; }

        [SerializeField] private Guide[] guides = new Guide[0];
        [SerializeField] private Transform endEye, endTarget;
        [SerializeField] private float titleSeconds = 4.5f;
        [SerializeField] private int tapeCount = 6;

        private enum Phase { Title, Playing, Outro }
        private Phase _phase = Phase.Title;
        private float _fade = 1f, _cardAlpha, _t;
        private string _card = "", _cardSub = "";
        private TSF_PlayerFreezer _freezer;
        private GUIStyle _cardStyle, _subStyle, _subtitleStyle, _creditStyle, _creditHead;
        private Camera _outroCam;
        private bool _letterbox, _ended, _keyHinted;
        private int _tapesSeen;
        private float _creditScroll = -1f;
        private readonly HashSet<string> _said = new HashSet<string>();

        public void Configure(Guide[] g, Transform eye, Transform target) { guides = g; endEye = eye; endTarget = target; }

        private bool Blocking() => _phase != Phase.Playing;

        private void OnEnable()
        {
            TSF_C3_Zone.Entered += OnZone;
            TSF_C3_Crank.Wound += OnWound;
            TSF_C3_Breaker.PowerChanged += OnPower;
            TSF_C3_Scope.Transmitted += OnTransmitted;
        }

        private void OnDisable()
        {
            TSF_C3_Zone.Entered -= OnZone;
            TSF_C3_Crank.Wound -= OnWound;
            TSF_C3_Breaker.PowerChanged -= OnPower;
            TSF_C3_Scope.Transmitted -= OnTransmitted;
        }

        private void OnDestroy() { TSF_PauseMenu.Blockers.Remove(Blocking); }

        private void Start()
        {
            TSF_Progress.MarkReached(3);
            if (!TSF_PauseMenu.Blockers.Contains(Blocking)) TSF_PauseMenu.Blockers.Add(Blocking);
            foreach (TSF_ReadableNote n in FindObjectsByType<TSF_ReadableNote>()) { TSF_ReadableNote note = n; note.OnOpenChanged += open => { if (open) Journal(note); }; }
            foreach (TSF_C3_Door d in FindObjectsByType<TSF_C3_Door>()) { TSF_C3_Door door = d; door.Opened += () => OnDoor(door); }
            var inv = FindAnyObjectByType<TSF_Inventory>();
            if (inv != null) inv.Changed += OnInventory;
            StartCoroutine(Opening());
        }

        // ---- the beats ------------------------------------------------------------------------------------------

        private IEnumerator Opening()
        {
            _freezer = new TSF_PlayerFreezer();
            _freezer.Freeze();
            Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false;
            _card = "CHAPTER THREE"; _cardSub = "THE SOURCE";
            for (_t = 0f; _t < titleSeconds; _t += Time.deltaTime) { _cardAlpha = Mathf.Clamp01(_t / 1f) * Mathf.Clamp01((titleSeconds - _t) / 1f); yield return null; }
            _cardAlpha = 0f; _card = "";
            _freezer.Unfreeze();
            _phase = Phase.Playing;
            for (_t = 0f; _t < 2f; _t += Time.deltaTime) { _fade = 1f - _t / 2f; yield return null; }
            _fade = 0f;
            TSF_C3_Radio.Say("c3_open_1", "c3_open_2", "c3_open_3", "c3_open_4");
            Objective("Get past the gate. The guardhouse door north of it is the way in.", "gatehouse");
            Hud("R switches the handheld. On, Dispatch guides you, and the hiss carries. Off, you're alone and quiet.", 7f);
        }

        private void OnZone(string id)
        {
            switch (id)
            {
                case "guardhouse":
                    if (!HasKey() && !_keyHinted) { _keyHinted = true; TSF_C3_Radio.Say("c3_key"); Objective("The north door is locked. Find the guards' key in the booth by the gate.", "key"); }
                    break;
                case "field":
                    Once("c3_field_1", "c3_field_2");
                    break;
                case "field_mid":
                    Once("c3_choir");
                    Hud("Something out there is calling in a voice you know. Don't go to it.", 5f);
                    break;
                case "portal":
                    if (TSF_C3_Crank.Done) break;
                    Once("c3_blast");
                    Objective("Wind the blast door's crank. It's loud: wait for a gust to cover it.", "crank");
                    break;
                case "bunker":
                    Once("c3_bunker_1", "c3_bunker_2");
                    PowerObjective();
                    break;
                case "archive":
                    Once("c3_archive");
                    break;
                case "hall":
                    if (TSF_C3_Scope.Sent) break;
                    Once("c3_hall_1", "c3_hall_2");
                    Objective("Dispatch wants the relay finished. Vance's console is on the east gallery.", "scope");
                    break;
                case "ending":
                    if (TSF_C3_Scope.Sent && !_ended) StartCoroutine(Outro());
                    break;
            }
        }

        private void OnInventory()
        {
            if (HasKey() && !_said.Contains("#key"))
            {
                _said.Add("#key");
                Objective("Unlock the guardhouse's north door.", "gatehouse");
            }
        }

        private void OnDoor(TSF_C3_Door door)
        {
            if (DoorName(door).Contains("Guard") && !_said.Contains("#gate"))
            {
                _said.Add("#gate");
                Objective("Cross the mast field. The bunker is in the hill to the north.", "portal");
            }
        }

        private static string DoorName(TSF_C3_Door door)
        {
            Transform t = door.transform;
            while (t.parent != null && !t.name.StartsWith("TSF_C3_Door")) t = t.parent;
            return t.name;
        }

        private void OnWound() { Objective("Go down into the bunker.", "bunker"); }

        private void OnPower(int on)
        {
            if (on == 1) TSF_C3_Radio.Say("c3_breaker_1");
            else if (on == 2) TSF_C3_Radio.Say("c3_breaker_2");
            else if (on >= 3) { TSF_C3_Radio.Say("c3_breaker_3"); Objective("The transmitter hall is open. Go to Dispatch.", "hall"); return; }
            PowerObjective();
        }

        private void PowerObjective()
        {
            if (TSF_C3_Breaker.AllOn) return;
            // the marker goes to the nearest breaker still off
            Transform best = null; float bestD = float.MaxValue;
            Transform p = FindPlayer();
            foreach (TSF_C3_Breaker b in FindObjectsByType<TSF_C3_Breaker>())
            {
                if (b.IsOn) continue;
                float d = p != null ? Vector3.Distance(p.position, b.transform.position) : 0f;
                if (d < bestD) { bestD = d; best = b.transform; }
            }
            var hud = FindAnyObjectByType<TSF_GameHud>();
            if (hud != null) hud.Objective = "Restore the power: throw three breakers. Follow the yellow BREAKER signs (a plan of the bunker hangs by the ramp). " + TSF_C3_Breaker.OnCount + " of 3 on.";
            TSF_C3_Radio.SetGuide(best, "BREAKER");
        }

        private void OnTransmitted() { StartCoroutine(AfterTransmit()); }

        private IEnumerator AfterTransmit()
        {
            var vo = TSF_VoiceOver.Instance;
            if (vo != null) { vo.Interrupt(); vo.Say("c3_send_1"); vo.Say("c3_send_2"); vo.Say("c3_send_3"); }
            Hud("The carrier drops away. Everything goes quiet.", 4f);
            // the hall's lights stutter and go to emergency red
            var hallLights = new List<Light>();
            foreach (Light l in FindObjectsByType<Light>()) if (l.name.StartsWith("TSF_C3_HallLight")) hallLights.Add(l);
            float[] base0 = new float[hallLights.Count];
            for (int i = 0; i < hallLights.Count; i++) base0[i] = hallLights[i].intensity;
            for (_t = 0f; _t < 3f; _t += Time.deltaTime)
            {
                for (int i = 0; i < hallLights.Count; i++) hallLights[i].intensity = base0[i] * (Random.value > 0.5f ? 1f : 0.05f);
                yield return null;
            }
            for (int i = 0; i < hallLights.Count; i++) { hallLights[i].intensity = base0[i] * 0.6f; hallLights[i].color = new Color(1f, 0.18f, 0.12f); }
            float wait = 0f;
            while (vo != null && vo.IsSpeaking && wait < 14f) { wait += Time.deltaTime; yield return null; }
            if (vo != null) vo.Say("c3_run");
            Objective("Get out. The north door, up on the gallery. RUN.", "exit");
        }

        private IEnumerator Outro()
        {
            _ended = true; _phase = Phase.Outro;
            _freezer ??= new TSF_PlayerFreezer();
            _freezer.Freeze();
            Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false;
            var vo = TSF_VoiceOver.Instance;
            if (vo != null) vo.Interrupt();
            for (_t = 0f; _t < 2f; _t += Time.deltaTime) { _fade = _t / 2f; yield return null; }
            _fade = 1f;
            TSF_ScreenGate.HideGameUi = true;
            foreach (var c in FindObjectsByType<MonoBehaviour>()) if (c.GetType().Name.StartsWith("TSF_Choir") || c.GetType().Name == "TSF_Drowned" || c.GetType().Name == "TSF_Watcher" || c.GetType().Name == "TSF_Crawler") c.gameObject.SetActive(false);

            Dawn();
            yield return new WaitForSeconds(1f);
            _letterbox = true;
            for (_t = 0f; _t < 3f; _t += Time.deltaTime) { _fade = 1f - _t / 3f; DriftCamera(); yield return null; }
            _fade = 0f;
            if (vo != null) { vo.Say("c3_end_1"); vo.Say("c3_end_2"); vo.Say("c3_end_3"); vo.Say("c3_end_4"); }
            float shot = 0f;
            while ((vo != null && vo.IsSpeaking) || shot < 8f) { shot += Time.deltaTime; DriftCamera(); if (shot > 50f) break; yield return null; }
            yield return new WaitForSeconds(1.5f);
            for (_t = 0f; _t < 2f; _t += Time.deltaTime) { _fade = _t / 2f; DriftCamera(); yield return null; }
            _fade = 1f; _letterbox = false;

            int tapes = TapesTaken();
            if (tapes >= tapeCount)
            {
                // the hidden ending: it kept a voice. His.
                yield return new WaitForSeconds(2.5f);
                _letterbox = true;
                if (vo != null) vo.Say("c3_secret_1");
                yield return null;
                while (vo != null && vo.IsSpeaking) yield return null;
                _letterbox = false;
                yield return new WaitForSeconds(1.5f);
                _card = "SIX TAPES"; _cardSub = "IT KEPT HIS VOICE";
            }
            else { _card = "THE SILENT FREQUENCY"; _cardSub = "THE END"; }
            for (_t = 0f; _t < 1.5f; _t += Time.deltaTime) { _cardAlpha = _t / 1.5f; yield return null; }
            _cardAlpha = 1f;
            yield return new WaitForSeconds(3.5f);
            if (tapes < tapeCount) { _cardSub = "THE END\n\n<size=" + TSF_UIStyle.Px(22) + ">TAPES FOUND  " + tapes + " / " + tapeCount + "</size>"; yield return new WaitForSeconds(2.5f); }
            for (_t = 0f; _t < 1.2f; _t += Time.deltaTime) { _cardAlpha = 1f - _t / 1.2f; yield return null; }
            _cardAlpha = 0f; _card = "";

            // the credits roll; any key skips to the title screen once they're under way
            PlayerPrefs.SetInt("TSF.GameComplete", 1); PlayerPrefs.Save();
            _creditScroll = 0f;
            float t0 = Time.time;
            while (_creditScroll >= 0f)
            {
                _creditScroll += Time.deltaTime * TSF_UIStyle.Px(52);
                bool skip = Time.time - t0 > 3f && Keyboard.current != null && Keyboard.current.anyKey.wasPressedThisFrame;
                if (skip || _creditScroll > TSF_EndingSequence.Credits.Length * TSF_UIStyle.Px(40) + Screen.height * 1.1f) break;
                yield return null;
            }
            TSF_ScreenGate.HideGameUi = false;
            TSF_MainMenu.ForceOpenOnce = true;          // the title screen, not a fresh Chapter 1
            SceneManager.LoadScene(0);
        }

        private void Dawn()
        {
            var weather = FindAnyObjectByType<TSF_Weather>();
            if (weather != null) weather.enabled = false;
            foreach (ParticleSystem ps in FindObjectsByType<ParticleSystem>()) if (ps.name.Contains("Snow")) ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            RenderSettings.fogColor = new Color(0.72f, 0.6f, 0.58f);
            RenderSettings.fogDensity = 0.006f;
            RenderSettings.ambientSkyColor = new Color(0.7f, 0.62f, 0.66f);
            RenderSettings.ambientEquatorColor = new Color(0.62f, 0.5f, 0.46f);
            RenderSettings.ambientGroundColor = new Color(0.35f, 0.33f, 0.36f);
            foreach (Light l in FindObjectsByType<Light>()) if (l.type == LightType.Directional) l.enabled = false;
            var sun = new GameObject("TSF_C3_Dawn").AddComponent<Light>();
            sun.type = LightType.Directional; sun.color = new Color(1f, 0.7f, 0.5f); sun.intensity = 1.3f; sun.shadows = LightShadows.Soft;
            Vector3 eye = endEye != null ? endEye.position : Vector3.up * 3f;
            Vector3 target = endTarget != null ? endTarget.position : eye + Vector3.forward * 50f;
            Vector3 dir = target - eye; dir.y = 0f; dir.Normalize();
            sun.transform.rotation = Quaternion.LookRotation(-dir + Vector3.down * 0.12f);
            var camGo = new GameObject("TSF_C3_OutroCamera");
            _outroCam = camGo.AddComponent<Camera>();
            _outroCam.depth = 100f; _outroCam.farClipPlane = 2000f; _outroCam.fieldOfView = 48f;
            _outroCam.clearFlags = CameraClearFlags.SolidColor; _outroCam.backgroundColor = new Color(0.82f, 0.66f, 0.6f);
            camGo.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(target - eye));
        }

        private void DriftCamera()
        {
            if (_outroCam == null) return;
            _outroCam.transform.position += _outroCam.transform.right * Time.deltaTime * 0.45f + Vector3.up * Time.deltaTime * 0.12f;   // a slow crane, never into a wall
        }

        private void LateUpdate()
        {
            if (_outroCam != null) foreach (Camera c in Camera.allCameras) if (c != _outroCam && c.enabled) c.enabled = false;
            if (_phase != Phase.Playing) return;
            // a tape found: say how many
            int tapes = TapesTaken();
            if (tapes != _tapesSeen)
            {
                if (tapes > _tapesSeen) Hud("Tapes found: " + tapes + " of " + tapeCount + ".", 3f);
                _tapesSeen = tapes;
            }
        }

        // ---- helpers --------------------------------------------------------------------------------------------

        private float _tapeCheck; private int _tapeCache;
        private int TapesTaken()
        {
            if (Time.time < _tapeCheck) return _tapeCache;
            _tapeCheck = Time.time + 0.5f;
            int n = 0;
            foreach (TSF_CrewTape t in FindObjectsByType<TSF_CrewTape>(FindObjectsInactive.Include)) if (t.Taken) n++;
            return _tapeCache = n;
        }

        private void Once(params string[] ids)
        {
            var fresh = new List<string>();
            foreach (string id in ids) if (_said.Add(id)) fresh.Add(id);
            if (fresh.Count > 0) TSF_C3_Radio.Say(fresh.ToArray());
        }

        private void Objective(string text, string guideKey)
        {
            var hud = FindAnyObjectByType<TSF_GameHud>();
            if (hud != null) hud.Objective = text;
            foreach (Guide g in guides) if (g.key == guideKey) { TSF_C3_Radio.SetGuide(g.target, g.label); return; }
            TSF_C3_Radio.SetGuide(null, "");
        }

        private static void Hud(string text, float seconds)
        {
            var hud = FindAnyObjectByType<TSF_GameHud>();
            if (hud != null) hud.ShowMessage(text, seconds);
        }

        private static bool HasKey()
        {
            var inv = FindAnyObjectByType<TSF_Inventory>();
            return inv != null && inv.Has("c3_guard_key");
        }

        private static void Journal(TSF_ReadableNote note)
        {
            var log = FindAnyObjectByType<TSF_ClueLog>();
            if (log != null) log.AddNote("c3_note_" + note.NoteTitle.GetHashCode(), note.NoteTitle, note.NoteBody);
        }

        private Transform _player;
        private Transform FindPlayer()
        {
            if (_player == null) { var m = FindAnyObjectByType<TSF.Player.TSF_PlayerMotor>(); if (m != null) _player = m.transform; }
            return _player;
        }

        private void OnGUI()
        {
            GUI.depth = -50;
            if (_letterbox)
            {
                float bar = Screen.height * 0.11f;
                TSF_UIStyle.Fill(new Rect(0, 0, Screen.width, bar), Color.black);
                TSF_UIStyle.Fill(new Rect(0, Screen.height - bar, Screen.width, bar), Color.black);
                var vo = TSF_VoiceOver.Instance;
                if (vo != null && vo.IsSpeaking && TSF_ScreenGate.SubtitlesEnabled)
                {
                    if (_subtitleStyle == null) { _subtitleStyle = TSF_UIStyle.Make(TSF_UIStyle.Body, TSF_UIStyle.Px(24), TSF_UIStyle.Ink, TextAnchor.MiddleCenter); _subtitleStyle.wordWrap = true; }
                    GUI.Label(new Rect(Screen.width * 0.15f, Screen.height - bar, Screen.width * 0.7f, bar), vo.CurrentSubtitle, _subtitleStyle);
                }
            }
            if (_fade > 0.001f) TSF_UIStyle.Fill(new Rect(0, 0, Screen.width, Screen.height), new Color(0f, 0f, 0f, _fade));
            if (_card.Length > 0 && _cardAlpha > 0.001f)
            {
                if (_cardStyle == null)
                {
                    _cardStyle = TSF_UIStyle.Make(TSF_UIStyle.Mono, TSF_UIStyle.Px(22), TSF_UIStyle.Dim, TextAnchor.MiddleCenter);
                    _subStyle = TSF_UIStyle.Make(TSF_UIStyle.Title, TSF_UIStyle.Px(78), TSF_UIStyle.Ink, TextAnchor.UpperCenter);
                    _subStyle.wordWrap = true; _subStyle.richText = true;
                }
                Color a = GUI.color; GUI.color = new Color(1f, 1f, 1f, _cardAlpha);
                float cy = Screen.height * 0.42f;
                GUI.Label(new Rect(0, cy - TSF_UIStyle.Px(60), Screen.width, TSF_UIStyle.Px(40)), _card, _cardStyle);
                TSF_UIStyle.Fill(new Rect(Screen.width * 0.5f - TSF_UIStyle.Px(40), cy - TSF_UIStyle.Px(14), TSF_UIStyle.Px(80), 3f), TSF_UIStyle.Accent);
                GUI.Label(new Rect(0, cy, Screen.width, Screen.height * 0.4f), _cardSub, _subStyle);
                GUI.color = a;
            }
            if (_creditScroll >= 0f)
            {
                TSF_UIStyle.Fill(new Rect(0, 0, Screen.width, Screen.height), Color.black);
                if (_creditStyle == null)
                {
                    _creditStyle = TSF_UIStyle.Make(TSF_UIStyle.Body, TSF_UIStyle.Px(22), TSF_UIStyle.Ink, TextAnchor.MiddleCenter);
                    _creditHead = TSF_UIStyle.Make(TSF_UIStyle.Mono, TSF_UIStyle.Px(16), TSF_UIStyle.Dim, TextAnchor.MiddleCenter);
                    _creditStyle.wordWrap = true;
                }
                float y = Screen.height - _creditScroll, lh = TSF_UIStyle.Px(40);
                string[] lines = TSF_EndingSequence.Credits;
                bool head = true;
                for (int i = 0; i < lines.Length; i++)
                {
                    string l = lines[i];
                    if (l.Length == 0) { head = true; y += lh * 0.6f; continue; }
                    float h = i == 0 ? lh * 2.4f : lh;                 // the title line uses the big display face: give it room
                    if (y > -h && y < Screen.height + h)
                        GUI.Label(new Rect(Screen.width * 0.1f, y, Screen.width * 0.8f, h), l, i == 0 ? _subStyle ?? _creditStyle : head ? _creditHead : _creditStyle);
                    head = false;
                    y += h;
                }
            }
        }
    }
}
