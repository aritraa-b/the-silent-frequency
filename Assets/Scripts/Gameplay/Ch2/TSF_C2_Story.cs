using System.Collections;
using TSF.Audio;
using TSF.Interaction;
using TSF.Radio;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace TSF.Gameplay
{
    /// <summary>
    /// Chapter 2's story director. The title card, then "Dispatch" on the handheld guiding Elias in; its lines when he
    /// reaches the exchange, finds the last beacon and patches the relay; the twist when the dish turns north (the
    /// voice thanks him, and it is not Dispatch); the run back to the truck; and the outro: relay lights waking one after
    /// another toward the horizon, the County's incident report, and the Chapter 3 card. The crew's log and notebook are
    /// copied into the journal when read.
    /// </summary>
    public sealed class TSF_C2_Story : MonoBehaviour
    {
        [SerializeField] private Transform truck;            // the escape ends here
        [SerializeField] private Transform outroEye;         // where the outro camera looks from
        [SerializeField] private Transform outroTarget;      // ...and towards (north)
        [SerializeField] private float titleSeconds = 4f;
        [SerializeField] private Material relayLampMaterial;  // a material asset, so its shader is in the build (Shader.Find alone gets stripped)

        public static TSF_C2_Story Instance { get; private set; }

        private enum Phase { Title, Playing, Outro }
        private Phase _phase = Phase.Title;
        private float _fade = 1f, _cardAlpha, _t;
        private string _card = "", _cardSub = "";
        private TSF_PlayerFreezer _freezer;
        private GUIStyle _cardStyle, _subStyle, _subtitleStyle;
        private Camera _outroCam;
        private bool _escaping, _ended, _letterbox;

        public void Configure(Transform truckPoint, Transform eye, Transform target) { truck = truckPoint; outroEye = eye; outroTarget = target; }
        public void ConfigureLamp(Material lamp) { relayLampMaterial = lamp; }

        private void Awake() { Instance = this; }
        private void OnDestroy() { if (Instance == this) Instance = null; TSF_PauseMenu.Blockers.Remove(Blocking); }

        private bool Blocking() => _phase != Phase.Playing;

        private void OnEnable()
        {
            TSF_DirectionFinder.Activated += OnExchange;
            TSF_RelayRoute.BeaconFound += OnBeacon;
            TSF_PatchPanel.RelayPatched += OnPatched;
            TSF_DishCrank.DishAligned += OnAligned;
        }

        private void OnDisable()
        {
            TSF_DirectionFinder.Activated -= OnExchange;
            TSF_RelayRoute.BeaconFound -= OnBeacon;
            TSF_PatchPanel.RelayPatched -= OnPatched;
            TSF_DishCrank.DishAligned -= OnAligned;
        }

        private void Start()
        {
            TSF_Progress.MarkReached(2);
            if (!TSF_PauseMenu.Blockers.Contains(Blocking)) TSF_PauseMenu.Blockers.Add(Blocking);
            foreach (TSF_ReadableNote n in FindObjectsByType<TSF_ReadableNote>()) { TSF_ReadableNote note = n; note.OnOpenChanged += open => { if (open) Journal(note); }; }
            StartCoroutine(Opening());
        }

        // ---- the beats ------------------------------------------------------------------------------------------

        private IEnumerator Opening()
        {
            _freezer = new TSF_PlayerFreezer();
            _freezer.Freeze();
            Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false;
            _card = "CHAPTER TWO"; _cardSub = "THE RELAY";
            for (_t = 0f; _t < titleSeconds; _t += Time.deltaTime) { _cardAlpha = Mathf.Clamp01(_t / 1f) * Mathf.Clamp01((titleSeconds - _t) / 1f); yield return null; }
            _cardAlpha = 0f; _card = "";
            _freezer.Unfreeze();
            _phase = Phase.Playing;
            for (_t = 0f; _t < 1.6f; _t += Time.deltaTime) { _fade = 1f - _t / 1.6f; yield return null; }
            _fade = 0f;
            Say("c2_open_1", "c2_open_2", "c2_open_3", "c2_open_4");
        }

        private void OnExchange() => Say("c2_ex_1", "c2_ex_2");
        private void OnBeacon(int beacon, Vector3 where) { if (TSF_RelayRoute.AllFound) Say("c2_beacons"); }
        private void OnPatched() => Say("c2_patched_1", "c2_patched_2");

        private void OnAligned()
        {
            Say("c2_twist_1", "c2_twist_2");
            _escaping = true;
            StartCoroutine(AfterTwist());
        }

        private IEnumerator AfterTwist()
        {
            var vo = TSF_VoiceOver.Instance;
            float wait = 0f;
            while (vo != null && vo.IsSpeaking && wait < 15f) { wait += Time.deltaTime; yield return null; }
            var hud = FindAnyObjectByType<TSF_GameHud>();
            if (hud != null)
            {
                hud.ShowMessage("That wasn't Dispatch. It never was.", 4f);
                hud.Objective = "Run. Back across the rail bridge to the truck.";
            }
            var log = FindAnyObjectByType<TSF_ClueLog>();
            if (log != null) log.AddNote("c2_twist", "It wasn't Dispatch", "The voice on the handheld thanked me for opening the line north. Sector Four refused to. That is why they are gone.");
        }

        private void Update()
        {
            if (_phase != Phase.Playing || !_escaping || _ended || truck == null) return;
            Transform player = FindPlayer();
            if (player != null && Vector3.Distance(player.position, truck.position) < 6f) StartCoroutine(Outro());
        }

        private IEnumerator Outro()
        {
            _ended = true; _phase = Phase.Outro;
            _freezer ??= new TSF_PlayerFreezer();
            _freezer.Freeze();
            Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false;
            var vo = TSF_VoiceOver.Instance;
            if (vo != null) vo.Interrupt();
            for (_t = 0f; _t < 1.5f; _t += Time.deltaTime) { _fade = _t / 1.5f; yield return null; }
            _fade = 1f;
            TSF_ScreenGate.HideGameUi = true;

            // the outro shot: high over the town, looking north, the relays waking one after another
            var lights = BuildRelayChain();
            yield return new WaitForSeconds(0.6f);
            _letterbox = true;
            for (_t = 0f; _t < 2f; _t += Time.deltaTime) { _fade = 1f - _t / 2f; yield return null; }
            _fade = 0f;
            Say("c2_out_1", "c2_out_2", "c2_out_3", "c2_out_4");
            float shot = 0f;
            while ((vo != null && vo.IsSpeaking) || shot < 6f)
            {
                shot += Time.deltaTime;
                DriveChain(lights, shot);
                if (_outroCam != null) _outroCam.transform.position += _outroCam.transform.forward * Time.deltaTime * 1.2f;
                if (shot > 45f) break;
                yield return null;
            }
            for (_t = 0f; _t < 1.5f; _t += Time.deltaTime) { DriveChain(lights, shot += Time.deltaTime); _fade = _t / 1.5f; yield return null; }
            _fade = 1f; _letterbox = false;

            // the card
            _card = "CHAPTER THREE"; _cardSub = "THE SOURCE";
            for (_t = 0f; _t < 1.2f; _t += Time.deltaTime) { _cardAlpha = _t / 1.2f; yield return null; }
            _cardAlpha = 1f;
            yield return new WaitForSeconds(3f);
            bool next = TSF_Progress.CanLoad(3);
            if (next) TSF_Progress.MarkReached(3);
            _cardSub = "THE SOURCE\n\n<size=" + TSF_UIStyle.Px(22) + ">" + (next ? "PRESS ANY KEY TO CONTINUE" : "COMING SOON  //  PRESS ANY KEY") + "</size>";
            while (Keyboard.current == null || !Keyboard.current.anyKey.wasPressedThisFrame) yield return null;
            TSF_ScreenGate.HideGameUi = false;
            if (next) SceneManager.LoadScene(TSF_Progress.ChapterScenes[2]);   // on to Chapter 3
            else { TSF_MainMenu.ForceOpenOnce = true; SceneManager.LoadScene(0); }     // back to the main menu
        }

        private Light[] BuildRelayChain()
        {
            Vector3 eye = outroEye != null ? outroEye.position : Vector3.up * 40f;
            Vector3 target = outroTarget != null ? outroTarget.position : eye + Vector3.forward * 100f;
            Vector3 north = target - eye; north.y = 0f; north.Normalize();

            var camGo = new GameObject("TSF_C2_OutroCamera");
            _outroCam = camGo.AddComponent<Camera>();
            _outroCam.depth = 100f; _outroCam.farClipPlane = 3000f; _outroCam.fieldOfView = 50f;
            _outroCam.clearFlags = CameraClearFlags.SolidColor; _outroCam.backgroundColor = new Color(0.02f, 0.025f, 0.035f);
            camGo.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(north * 10f + Vector3.down * 1.2f));
            RenderSettings.fog = false;

            // the relay lamps' material: the asset the builder wired in; failing that, whatever shader the build kept
            Material mat = relayLampMaterial;
            if (mat == null)
            {
                Shader sh = Shader.Find("Universal Render Pipeline/Unlit");
                if (sh == null) sh = Shader.Find("Universal Render Pipeline/Lit");
                if (sh == null) sh = Shader.Find("Sprites/Default");
                if (sh != null) { mat = new Material(sh); mat.SetColor("_BaseColor", new Color(1f, 0.12f, 0.08f)); mat.color = new Color(1f, 0.12f, 0.08f); }
            }
            const int count = 14;
            var lights = new Light[count];
            for (int i = 0; i < count; i++)
            {
                float d = 70f + i * i * 9f + i * 45f;                                  // further and further apart, to the horizon
                Vector3 side = Vector3.Cross(Vector3.up, north) * Mathf.Sin(i * 1.7f) * (10f + d * 0.08f);
                Vector3 p = eye + north * d + side; p.y = 25f + d * 0.02f;
                var dot = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Destroy(dot.GetComponent<Collider>());
                dot.transform.position = p; dot.transform.localScale = Vector3.one * (0.6f + d * 0.004f);
                if (mat != null) dot.GetComponent<Renderer>().sharedMaterial = mat;
                dot.SetActive(false);
                var l = new GameObject("RelayLight_" + i).AddComponent<Light>();
                l.transform.SetParent(dot.transform, false);
                l.type = LightType.Point; l.color = new Color(1f, 0.15f, 0.1f); l.range = 12f + d * 0.03f; l.intensity = 0f;
                lights[i] = l;
            }
            return lights;
        }

        private static void DriveChain(Light[] lights, float t)
        {
            for (int i = 0; i < lights.Length; i++)
            {
                float on = t - 1.5f - i * 0.55f;                                       // each relay wakes after the one before
                bool lit = on > 0f;
                GameObject dot = lights[i].transform.parent.gameObject;
                if (dot.activeSelf != lit) dot.SetActive(lit);
                if (!lit) continue;
                float pulse = Mathf.Repeat(on, 1.8f) < 0.25f ? 1f : 0.35f;
                lights[i].intensity = 2.5f * pulse;
                dot.transform.localScale = Vector3.one * (0.6f + Vector3.Distance(dot.transform.position, lights[0].transform.position) * 0.004f) * (0.8f + 0.4f * pulse);
            }
        }

        private void LateUpdate()
        {
            // nothing else renders over the outro (the hybrid camera re-enables itself every frame)
            if (_outroCam == null) return;
            foreach (Camera c in Camera.allCameras) if (c != _outroCam && c.enabled) c.enabled = false;
        }

        // ---- helpers --------------------------------------------------------------------------------------------

        private static void Say(params string[] ids)
        {
            var vo = TSF_VoiceOver.Instance;
            if (vo == null) return;
            foreach (string id in ids) vo.Say(id);
        }

        private static void Journal(TSF_ReadableNote note)
        {
            var log = FindAnyObjectByType<TSF_ClueLog>();
            if (log != null) log.AddNote("c2_note_" + note.NoteTitle.GetHashCode(), note.NoteTitle, note.NoteBody);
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
                    _subStyle.wordWrap = true;
                }
                Color a = GUI.color; GUI.color = new Color(1f, 1f, 1f, _cardAlpha);
                float cy = Screen.height * 0.42f;
                GUI.Label(new Rect(0, cy - TSF_UIStyle.Px(60), Screen.width, TSF_UIStyle.Px(40)), _card, _cardStyle);
                TSF_UIStyle.Fill(new Rect(Screen.width * 0.5f - TSF_UIStyle.Px(40), cy - TSF_UIStyle.Px(14), TSF_UIStyle.Px(80), 3f), TSF_UIStyle.Accent);
                GUI.Label(new Rect(0, cy, Screen.width, Screen.height * 0.4f), _cardSub, _subStyle);
                GUI.color = a;
            }
        }
    }
}
