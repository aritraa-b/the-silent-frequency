using TSF.Audio;
using UnityEngine;

namespace TSF.Gameplay
{
    /// <summary>
    /// Chapter 2: the handheld's direction finder. Once switched on (when the player reaches the exchange) it shows,
    /// bottom right, a needle pointing at the nearest repeater beacon not yet found, a 12-segment signal bar that climbs
    /// as the player gets closer, whether the beacon is above or below, and how many have been found. A soft ping
    /// quickens as the signal grows.
    /// </summary>
    public sealed class TSF_DirectionFinder : MonoBehaviour
    {
        [SerializeField] private AudioClip ping;
        [SerializeField] private float maxRange = 120f;
        [SerializeField] private bool activeOnStart;

        private TSF_RelayBeacon[] _beacons = new TSF_RelayBeacon[0];
        private TSF_RelayBeacon _target;
        private AudioSource _src;
        private float _strength, _shownStrength, _needle, _pingTimer, _vertical;
        private bool _active;
        private GUIStyle _title, _small;

        public static TSF_DirectionFinder Instance { get; private set; }
        /// <summary>The needle came on (the player reached the exchange).</summary>
        public static event System.Action Activated;
        public bool Active => _active;

        public void Configure(AudioClip pingClip) { ping = pingClip; }

        private void Awake()
        {
            Instance = this;
            TSF_RelayRoute.ResetAll();          // a new scene (or a chapter restart): no beacons found yet
        }

        private void OnDestroy() { if (Instance == this) Instance = null; }

        private void Start()
        {
            _beacons = FindObjectsByType<TSF_RelayBeacon>(FindObjectsInactive.Exclude);
            _src = gameObject.AddComponent<AudioSource>();
            _src.playOnAwake = false; _src.spatialBlend = 0f; _src.volume = 0.32f;
            if (activeOnStart) _active = true;
        }

        /// <summary>Switch the needle on (the first time the player reaches the exchange).</summary>
        public void Activate()
        {
            if (_active) return;
            _active = true;
            Activated?.Invoke();
            var hud = FindAnyObjectByType<TSF_GameHud>();
            if (hud != null && !TSF_RelayRoute.AllFound)
            {
                hud.ShowMessage("Your handheld picks up the crew's repeater beacons. The needle points to the nearest one.", 6f);
                hud.Objective = "Find the crew's three repeater beacons. Follow the needle on your handheld.";
            }
        }

        private void Update()
        {
            if (!_active || TSF_MainMenu.IsOpen) return;
            Camera cam = TSF_Weather.ActiveCamera();
            if (cam == null) return;
            float dt = Time.deltaTime;

            // nearest beacon still blinking
            _target = null; float best = float.MaxValue;
            Vector3 me = cam.transform.position;
            foreach (TSF_RelayBeacon b in _beacons)
            {
                if (b == null || b.Found || TSF_RelayRoute.IsFound(b.Index)) continue;
                float d = (b.transform.position - me).sqrMagnitude;
                if (d < best) { best = d; _target = b; }
            }

            if (_target == null) { _strength = 0f; _shownStrength = Mathf.MoveTowards(_shownStrength, 0f, dt); return; }

            Vector3 to = _target.transform.position - me;
            _vertical = to.y;
            float dist = to.magnitude;
            _strength = Mathf.Clamp01(1f - dist / maxRange);
            _strength *= _strength;                                  // the bar fills mostly in the last stretch
            _shownStrength = Mathf.MoveTowards(_shownStrength, _strength + 0.03f * Mathf.PerlinNoise(Time.time * 5f, 0f), dt * 0.8f);

            Vector3 f = cam.transform.forward; f.y = 0f; to.y = 0f;
            float angle = to.sqrMagnitude > 0.01f ? Vector3.SignedAngle(f, to, Vector3.up) : 0f;
            _needle = Mathf.LerpAngle(_needle, angle + Mathf.Sin(Time.time * 7f) * (1f - _strength) * 6f, dt * 6f);

            // ping: every 2.4 s far away, four times a second right next to it
            _pingTimer -= dt;
            if (_pingTimer <= 0f && ping != null && !TSF_PauseMenu.IsPaused)
            {
                float closeness = Mathf.Clamp01(1f - dist / 60f);
                _pingTimer = Mathf.Lerp(2.4f, 0.25f, closeness * closeness);
                _src.pitch = 0.9f + 0.25f * closeness;
                _src.PlayOneShot(ping, 0.5f + 0.5f * closeness);
            }
        }

        private GUIStyle _right;

        private void OnGUI()
        {
            if (!_active || TSF_ScreenGate.HideGameUi || TSF_MainMenu.IsOpen) return;
            if (_title == null)
            {
                _title = TSF_UIStyle.Make(TSF_UIStyle.Mono, TSF_UIStyle.Px(15), TSF_UIStyle.Dim, TextAnchor.MiddleLeft);
                _small = TSF_UIStyle.Make(TSF_UIStyle.Mono, TSF_UIStyle.Px(14), TSF_UIStyle.Ink, TextAnchor.MiddleLeft);
            }
            // layout (all in scaled pixels): title row, then the dial on the left and the signal bars on the right, then the
            // footer. Everything is placed from the panel's own size so nothing overlaps or runs off the edge.
            float pad = TSF_UIStyle.Px(12);
            float w = TSF_UIStyle.Px(300), h = TSF_UIStyle.Px(140);
            float x = Screen.width - w - TSF_UIStyle.Px(24), y = Screen.height - h - TSF_UIStyle.Px(24);
            TSF_UIStyle.Fill(new Rect(x, y, w, h), new Color(0.02f, 0.03f, 0.04f, 0.55f));
            float rowH = TSF_UIStyle.Px(20);
            GUI.Label(new Rect(x + pad, y + pad * 0.5f, w - pad * 2f, rowH), "DIRECTION FINDER", _title);

            bool done = _target == null;
            float footY = y + h - rowH - pad * 0.5f;
            GUI.Label(new Rect(x + pad, footY, w - pad * 2f, rowH), "BEACONS " + TSF_RelayRoute.FoundCount + "/" + TSF_RelayRoute.BeaconCount, _small);
            if (done)
            {
                if (_right == null) { _right = new GUIStyle(_small) { alignment = TextAnchor.MiddleRight }; }
                GUI.Label(new Rect(x + pad, footY, w - pad * 2f, rowH), "ROUTE COMPLETE", _right);
            }

            // the dial and its needle, in the space between the title and the footer
            float top = y + pad * 0.5f + rowH + TSF_UIStyle.Px(8), bottom = footY - TSF_UIStyle.Px(6);
            float r = Mathf.Min(TSF_UIStyle.Px(30), (bottom - top) * 0.5f - 3f);
            Vector2 c = new Vector2(x + pad + r + 3f, (top + bottom) * 0.5f);
            for (int i = 0; i < 24; i++)
            {
                float a = i * 15f * Mathf.Deg2Rad;
                Vector2 p = c + new Vector2(Mathf.Sin(a), -Mathf.Cos(a)) * r;
                float s = i % 6 == 0 ? 4f : 2f;
                TSF_UIStyle.Fill(new Rect(p.x - s * 0.5f, p.y - s * 0.5f, s, s), new Color(0.56f, 0.6f, 0.66f, i == 0 ? 0.9f : 0.45f));
            }
            if (!done)
            {
                Matrix4x4 m = GUI.matrix;
                GUIUtility.RotateAroundPivot(_needle, c);
                TSF_UIStyle.Fill(new Rect(c.x - 1.5f, c.y - r + 4f, 3f, r - 4f), TSF_UIStyle.Accent);
                TSF_UIStyle.Fill(new Rect(c.x - 1f, c.y, 2f, r * 0.35f), new Color(0.86f, 0.84f, 0.78f, 0.6f));
                GUI.matrix = m;
            }
            TSF_UIStyle.Fill(new Rect(c.x - 3f, c.y - 3f, 6f, 6f), TSF_UIStyle.Ink);

            // signal bar: 12 rising bars fitted exactly into the space right of the dial
            float bx = c.x + r + TSF_UIStyle.Px(18), bRight = x + w - pad;
            float gap = TSF_UIStyle.Px(4);
            float bw = Mathf.Max(2f, (bRight - bx - gap * 11f) / 12f);
            float baseY = c.y + TSF_UIStyle.Px(14), maxH = TSF_UIStyle.Px(32);
            for (int i = 0; i < 12; i++)
            {
                float on = (i + 0.5f) / 12f <= _shownStrength ? 1f : 0f;
                Color col = i >= 9 ? TSF_UIStyle.Accent : (i >= 6 ? TSF_UIStyle.Warm : TSF_UIStyle.Ink);
                col.a = 0.15f + 0.8f * on;
                float bh = maxH * (0.2f + 0.8f * i / 11f);
                TSF_UIStyle.Fill(new Rect(bx + i * (bw + gap), baseY - bh, bw, bh), col);
            }
            // above/below hint: on the footer row, right-aligned (the slot "ROUTE COMPLETE" uses once the route is done)
            if (!done && Mathf.Abs(_vertical) > 2.5f)
            {
                if (_right == null) { _right = new GUIStyle(_small) { alignment = TextAnchor.MiddleRight }; }
                GUI.Label(new Rect(x + pad, footY, w - pad * 2f, rowH), _vertical > 0f ? "SIGNAL ABOVE" : "SIGNAL BELOW", _right);
            }
        }
    }
}
