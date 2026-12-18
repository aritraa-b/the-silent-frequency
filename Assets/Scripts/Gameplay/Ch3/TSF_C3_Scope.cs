using System;
using TSF.Audio;
using TSF.Interaction;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TSF.Gameplay
{
    /// <summary>
    /// Chapter 3's last puzzle: the phase-cancellation console beside the transmitter. The carrier on the screen is
    /// three tones (Station Nine, Relay Twelve, North-Nine) laid over one another. Each has a phase knob; set a
    /// tone exactly against itself (half a turn out) and it vanishes. Flatten all three and the console can send the
    /// silence. Keys: 1 / 2 / 3 (or Tab) choose a tone, A / D turn its knob (Shift for fine), hold Enter to transmit,
    /// E or Q to step back (the knobs stay where they are). The console makes the carrier louder while it is open,
    /// and that sound draws the creatures. Needs the power on.
    /// </summary>
    public sealed class TSF_C3_Scope : TSF_Interactable
    {
        [SerializeField] private AudioClip tick, carrier;
        [SerializeField] private float holdSeconds = 3f;
        [SerializeField] private float tolerance = 0.12f;      // residual amplitude per tone (of 2) that counts as flat

        public static bool Sent { get; private set; }
        public static event Action Transmitted;
        public static event Action<bool> PanelChanged;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { Sent = false; Transmitted = null; PanelChanged = null; }

        private static readonly string[] Names = { "STATION 9", "RELAY 12", "NORTH-9" };
        private static readonly float[] Freq = { 1f, 2f, 3f };
        private readonly float[] _phase = new float[3];   // the carrier's (fixed per game)
        private readonly float[] _knob = new float[3];    // the player's
        private int _sel;
        private bool _open;
        private float _hold, _nextNoise, _flatFor, _closedAt = -9f;
        private int _openFrame;
        private TSF_PlayerFreezer _freezer;
        private AudioSource _carrier, _tick;
        private GUIStyle _title, _label, _small;

        public bool IsOpen => _open;
        public override string PromptText => !TSF_C3_Breaker.AllOn ? "The console is dead (no power)" : "Use the phase console";
        public override bool CanInteract => isActiveAndEnabled && !Sent && !_open && Time.time > _closedAt + 0.4f;

        public void Configure(AudioClip tickClip, AudioClip carrierClip) { tick = tickClip; carrier = carrierClip; }

        private void Awake()
        {
            Sent = false;
            var rng = new System.Random(Environment.TickCount);
            for (int i = 0; i < 3; i++) { _phase[i] = (float)rng.NextDouble() * Mathf.PI * 2f; _knob[i] = (float)rng.NextDouble() * Mathf.PI * 2f; }
            _carrier = gameObject.AddComponent<AudioSource>();
            _carrier.clip = carrier; _carrier.loop = true; _carrier.spatialBlend = 1f; _carrier.minDistance = 3f; _carrier.maxDistance = 45f; _carrier.volume = 0.25f;
            if (carrier != null) _carrier.Play();
            _tick = gameObject.AddComponent<AudioSource>(); _tick.playOnAwake = false; _tick.spatialBlend = 0f; _tick.clip = tick;
        }

        protected override bool ExecuteInteraction(TSF_InteractContext context)
        {
            if (!TSF_C3_Breaker.AllOn)
            {
                var hud = FindAnyObjectByType<TSF_GameHud>();
                if (hud != null) hud.ShowMessage("No power. The breakers are still off.", 3f);
                return false;
            }
            SetOpen(true);
            return false;
        }

        private void SetOpen(bool open)
        {
            if (_open == open) return;
            _open = open; _hold = 0f;
            if (open) _openFrame = Time.frameCount; else _closedAt = Time.time;
            _freezer ??= new TSF_PlayerFreezer();
            if (open) _freezer.Freeze(); else _freezer.Unfreeze();
            PanelChanged?.Invoke(open);
        }

        /// <summary>How much of tone i is left on the line: 0 (cancelled) to 2 (doubled).</summary>
        private float Residual(int i)
        {
            float d = _knob[i] - _phase[i];
            return 2f * Mathf.Abs(Mathf.Cos(d * 0.5f));
        }

        private float Sample(float x, bool withKnobs)
        {
            float y = 0f;
            for (int i = 0; i < 3; i++)
            {
                y += Mathf.Sin(Freq[i] * x + _phase[i]);
                if (withKnobs) y += Mathf.Sin(Freq[i] * x + _knob[i]);
            }
            return y;
        }

        private bool AllFlat() { for (int i = 0; i < 3; i++) if (Residual(i) > tolerance) return false; return true; }

        private void Update()
        {
            float total = Sent ? 0f : (Residual(0) + Residual(1) + Residual(2)) / 6f;
            if (_carrier != null) _carrier.volume = Sent ? 0f : Mathf.Lerp(0.05f, _open ? 0.9f : 0.3f, total);

            if (!_open) return;
            Keyboard kb = Keyboard.current;
            if (kb == null || TSF_PauseMenu.IsPaused) return;
            if (Time.frameCount > _openFrame && (kb.eKey.wasPressedThisFrame || kb.qKey.wasPressedThisFrame)) { SetOpen(false); return; }
            if (kb.digit1Key.wasPressedThisFrame) _sel = 0;
            if (kb.digit2Key.wasPressedThisFrame) _sel = 1;
            if (kb.digit3Key.wasPressedThisFrame) _sel = 2;
            if (kb.tabKey.wasPressedThisFrame) _sel = (_sel + 1) % 3;
            float dir = (kb.dKey.isPressed || kb.rightArrowKey.isPressed ? 1f : 0f) - (kb.aKey.isPressed || kb.leftArrowKey.isPressed ? 1f : 0f);
            if (dir != 0f)
            {
                float speed = kb.leftShiftKey.isPressed ? 0.25f : 1.4f;     // radians per second
                float before = _knob[_sel];
                _knob[_sel] = Mathf.Repeat(_knob[_sel] + dir * speed * Time.deltaTime, Mathf.PI * 2f);
                if (tick != null && Mathf.FloorToInt(before * 8f) != Mathf.FloorToInt(_knob[_sel] * 8f)) _tick.PlayOneShot(tick, 0.35f);
            }

            // the open console sings: the carrier carries
            _nextNoise -= Time.deltaTime;
            if (_nextNoise <= 0f)
            {
                _nextNoise = 2.2f;
                TSF_SoundEventBus.Raise(new TSF_SoundEvent(transform.position, 0.5f, 20f * Mathf.Max(0.25f, total), TSF_SoundCategory.Radio, 0));
            }

            bool flat = AllFlat();
            _flatFor = flat ? _flatFor + Time.deltaTime : 0f;
            bool enter = kb.enterKey.isPressed || kb.numpadEnterKey.isPressed;
            _hold = flat && enter ? _hold + Time.deltaTime : Mathf.Max(0f, _hold - Time.deltaTime * 2f);
            if (_hold >= holdSeconds) Send();
        }

        private void Send()
        {
            Sent = true;
            SetOpen(false);
            var log = FindAnyObjectByType<TSF.Radio.TSF_ClueLog>();
            if (log != null) log.AddNote("c3_sent", "The silence", "I cancelled the carrier with its own shape and sent it north, south, everywhere. The line went quiet.");
            Transmitted?.Invoke();
        }

        private void OnGUI()
        {
            if (!_open || TSF_ScreenGate.HideGameUi || TSF_PauseMenu.IsPaused) return;
            if (_title == null)
            {
                _title = TSF_UIStyle.Make(TSF_UIStyle.MonoBold, TSF_UIStyle.Px(20), new Color(0.6f, 1f, 0.65f), TextAnchor.MiddleLeft);
                _label = TSF_UIStyle.Make(TSF_UIStyle.Mono, TSF_UIStyle.Px(16), new Color(0.6f, 1f, 0.65f), TextAnchor.MiddleLeft);
                _small = TSF_UIStyle.Make(TSF_UIStyle.Mono, TSF_UIStyle.Px(14), new Color(0.45f, 0.75f, 0.5f), TextAnchor.MiddleCenter);
            }
            float W = Mathf.Min(Screen.width * 0.8f, Screen.height * 1.3f), H = W * 0.62f;
            Rect p = new Rect((Screen.width - W) * 0.5f, (Screen.height - H) * 0.5f, W, H);
            TSF_UIStyle.Fill(new Rect(0, 0, Screen.width, Screen.height), new Color(0f, 0f, 0f, 0.35f));
            TSF_UIStyle.Fill(p, new Color(0.02f, 0.05f, 0.03f, 0.95f));
            float pad = W * 0.03f, line = TSF_UIStyle.Px(26);
            GUI.Label(new Rect(p.x + pad, p.y + pad * 0.6f, W - pad * 2f, line), "NORTH-9  PHASE CANCELLATION  //  CARRIER 311.0", _title);

            // the trace: the carrier as it would go out now (the tones plus the knobs' copies)
            Rect scope = new Rect(p.x + pad, p.y + pad + line, W - pad * 2f, H * 0.45f);
            TSF_UIStyle.Fill(scope, new Color(0f, 0.09f, 0.04f, 1f));
            for (int g = 1; g < 8; g++) TSF_UIStyle.Fill(new Rect(scope.x + scope.width * g / 8f, scope.y, 1f, scope.height), new Color(0.2f, 0.5f, 0.25f, 0.25f));
            TSF_UIStyle.Fill(new Rect(scope.x, scope.center.y, scope.width, 1f), new Color(0.3f, 0.7f, 0.35f, 0.4f));
            int n = Mathf.RoundToInt(scope.width / 2f);
            float jitter = Time.time * 0.6f;
            for (int i = 0; i < n; i++)
            {
                float x = (i / (float)n) * Mathf.PI * 4f + jitter;
                float y = Sample(x, true) / 6.5f;                            // -1..1 at full strength
                float py = scope.center.y - y * scope.height * 0.46f;
                TSF_UIStyle.Fill(new Rect(scope.x + i * 2f, py - 1.5f, 2f, 3f), new Color(0.55f, 1f, 0.6f, 0.95f));
            }

            // the three knobs
            float ky = scope.yMax + pad * 0.6f, kw = (W - pad * 2f) / 3f;
            for (int i = 0; i < 3; i++)
            {
                Rect k = new Rect(p.x + pad + kw * i, ky, kw - pad * 0.5f, H * 0.22f);
                TSF_UIStyle.Fill(k, i == _sel ? new Color(0.1f, 0.3f, 0.14f, 1f) : new Color(0.04f, 0.12f, 0.06f, 1f));
                GUI.Label(new Rect(k.x + pad * 0.4f, k.y + 4f, k.width, line), (i + 1) + "  " + Names[i], _label);
                float deg = _knob[i] * Mathf.Rad2Deg;
                GUI.Label(new Rect(k.x + pad * 0.4f, k.y + line + 4f, k.width, line), "PHASE  " + deg.ToString("000.0") + "\u00b0", _label);
                float r = Residual(i) / 2f;
                Rect bar = new Rect(k.x + pad * 0.4f, k.y + line * 2.3f, k.width - pad * 0.8f, TSF_UIStyle.Px(8));
                TSF_UIStyle.Fill(bar, new Color(0f, 0f, 0f, 0.6f));
                TSF_UIStyle.Fill(new Rect(bar.x, bar.y, bar.width * r, bar.height), r * 2f <= tolerance ? new Color(0.6f, 1f, 0.6f) : new Color(1f, 0.55f, 0.25f));
            }

            float hy = ky + H * 0.22f + pad * 0.4f;
            string help = AllFlat()
                ? (_hold > 0f ? "TRANSMITTING " + Mathf.RoundToInt(_hold / holdSeconds * 100f) + "%  -  keep holding ENTER" : "THE LINE IS FLAT.  HOLD ENTER TO SEND THE SILENCE")
                : "1 / 2 / 3 or TAB: tone     A / D: turn the knob (SHIFT: fine)     E: step back";
            GUI.Label(new Rect(p.x, hy, W, line), help, _small);
            if (_hold > 0f) TSF_UIStyle.Fill(new Rect(p.x + pad, p.yMax - pad * 0.8f, (W - pad * 2f) * Mathf.Clamp01(_hold / holdSeconds), TSF_UIStyle.Px(6)), new Color(0.6f, 1f, 0.6f));
        }
    }
}
