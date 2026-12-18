using System;
using TSF.Audio;
using TSF.Interaction;
using TSF.Radio;
using UnityEngine;

namespace TSF.Gameplay
{
    /// <summary>
    /// Chapter 2, puzzle 2: the relay patch panel. Pressing E at the panel opens it close up: six input jacks on the
    /// left, six outputs on the right. Click an input, then an output, to run a cable (click a patched input to pull its
    /// cable). The route cards found so far are pinned beside it. Throwing the TEST switch checks the route against the
    /// beacons' cards (TSF_RelayRoute.Route): all six right and the relay comes alive; anything wrong and the panel
    /// shrieks with feedback, loud enough for the creatures to come and look, and each input's lamp shows red or green.
    /// The world keeps running while the panel is open: step away with E or a right-click.
    /// </summary>
    public sealed class TSF_PatchPanel : TSF_Interactable
    {
        [SerializeField] private AudioClip plugClip, squealClip, successClip;
        [SerializeField] private Light statusLight;
        [SerializeField] private float squealRadius = 40f;

        public static TSF_PatchPanel Open { get; private set; }
        public static bool Patched { get; private set; }
        public static event Action RelayPatched;

        /// <summary>Testing only (F2): treat the relay as patched.</summary>
        public static void DevPatch() { if (Patched) return; Patched = true; RelayPatched?.Invoke(); }

        private readonly int[] _cables = { -1, -1, -1, -1, -1, -1 };    // output (0-5) for each input, -1 = none
        private readonly int[] _lamp = new int[6];                        // 0 off, 1 green, -1 red (after a test)
        private int _held = -1;
        private bool _open;
        private TSF_PlayerFreezer _freezer;
        private AudioSource _src;
        private GUIStyle _title, _label, _small, _cardStyle;
        private float _squealFlash;
        private int _openFrame, _closedFrame = -10;

        public override string PromptText => Patched ? "The relay is patched" : "Work the relay patch panel";
        public override bool CanInteract => isActiveAndEnabled && !Patched && !_open;

        public void Configure(AudioClip plug, AudioClip squeal, AudioClip success, Light status)
        {
            plugClip = plug; squealClip = squeal; successClip = success; statusLight = status;
        }

        private void Awake()
        {
            Patched = false;
            _src = gameObject.AddComponent<AudioSource>();
            _src.playOnAwake = false; _src.spatialBlend = 1f; _src.minDistance = 2f; _src.maxDistance = 45f;
            _src.rolloffMode = AudioRolloffMode.Logarithmic;
            if (!TSF_PauseMenu.Blockers.Contains(BlocksPause)) TSF_PauseMenu.Blockers.Add(BlocksPause);
        }

        private void OnDestroy()
        {
            TSF_PauseMenu.Blockers.Remove(BlocksPause);
            if (Open == this) Open = null;
            if (_open) _freezer?.Unfreeze();
        }

        private bool BlocksPause() => _open || Time.frameCount <= _closedFrame + 1;   // the Esc that closed it does not pause

        protected override bool ExecuteInteraction(TSF_InteractContext context)
        {
            _open = true; Open = this; _held = -1; _openFrame = Time.frameCount;
            _freezer ??= new TSF_PlayerFreezer();
            _freezer.Freeze();
            return false;
        }

        /// <summary>Step away from the panel (also used when the player is caught).</summary>
        public void Close()
        {
            if (!_open) return;
            _open = false; _held = -1; _closedFrame = Time.frameCount;
            if (Open == this) Open = null;
            _freezer?.Unfreeze();
        }

        private void Update()
        {
            _squealFlash = Mathf.Max(0f, _squealFlash - Time.deltaTime);
            if (statusLight != null)
                statusLight.color = Patched ? new Color(0.3f, 1f, 0.4f) : (_squealFlash > 0f ? new Color(1f, 0.15f, 0.1f) : new Color(1f, 0.6f, 0.2f));
            if (!_open || Time.frameCount <= _openFrame) return;   // the E that opened it
            var kb = UnityEngine.InputSystem.Keyboard.current;
            var mouse = UnityEngine.InputSystem.Mouse.current;
            if ((kb != null && (kb.eKey.wasPressedThisFrame || kb.escapeKey.wasPressedThisFrame)) || (mouse != null && mouse.rightButton.wasPressedThisFrame)) Close();
        }

        private void Plug(int input, int output)
        {
            for (int i = 0; i < 6; i++) if (_cables[i] == output) _cables[i] = -1;   // one cable per output
            _cables[input] = output;
            Array.Clear(_lamp, 0, 6);
            if (plugClip != null) _src.PlayOneShot(plugClip, 0.8f);
        }

        private void Test()
        {
            bool all = true;
            for (int i = 0; i < 6; i++)
            {
                bool ok = _cables[i] == TSF_RelayRoute.Route[i] - 1;
                _lamp[i] = ok ? 1 : -1;
                all &= ok;
            }
            var hud = FindAnyObjectByType<TSF_GameHud>();
            if (all)
            {
                Patched = true;
                if (successClip != null) _src.PlayOneShot(successClip, 1f);
                var log = FindAnyObjectByType<TSF_ClueLog>();
                if (log != null) log.AddNote("c2_patched", "The relay is patched", "The route from the three beacons is on the panel and the relay is carrying again. The dish on the mast still points the wrong way.");
                if (hud != null)
                {
                    hud.ShowMessage("The relay clicks into life. Every link lights up.", 5f);
                    hud.Objective = "The relay is patched. Climb the mast on the roof and realign the dish.";
                }
                RelayPatched?.Invoke();
                Close();
            }
            else
            {
                // feedback: a shriek through the building that brings the creatures to look
                if (squealClip != null) _src.PlayOneShot(squealClip, 1f);
                _squealFlash = 2f;
                EmitSound(TSF_SoundCategory.Object, 1f, squealRadius, transform.position);
                int right = 0; foreach (int l in _lamp) if (l > 0) right++;
                if (hud != null) hud.ShowMessage("Feedback! The panel shrieks. " + right + " of 6 links are right.", 4f);
            }
        }

        // ---- the close-up view ---------------------------------------------------------------------------------

        private void OnGUI()
        {
            if (!_open) return;
            GUI.depth = -10;
            if (_title == null)
            {
                _title = TSF_UIStyle.Make(TSF_UIStyle.Mono, TSF_UIStyle.Px(22), TSF_UIStyle.Ink, TextAnchor.MiddleLeft);
                _label = TSF_UIStyle.Make(TSF_UIStyle.Mono, TSF_UIStyle.Px(17), TSF_UIStyle.Ink, TextAnchor.MiddleCenter);
                _small = TSF_UIStyle.Make(TSF_UIStyle.Mono, TSF_UIStyle.Px(15), TSF_UIStyle.Dim, TextAnchor.MiddleLeft);
                _cardStyle = TSF_UIStyle.Make(TSF_UIStyle.Mono, TSF_UIStyle.Px(15), TSF_UIStyle.Warm, TextAnchor.UpperLeft);
                _cardStyle.wordWrap = true;
            }
            TSF_UIStyle.Fill(new Rect(0, 0, Screen.width, Screen.height), new Color(0f, 0f, 0f, 0.55f));

            float u = Screen.height / 1080f;
            float pw = 760f * u, ph = 600f * u;
            float px = Screen.width * 0.5f - pw * 0.62f, py = Screen.height * 0.5f - ph * 0.5f;
            TSF_UIStyle.Fill(new Rect(px, py, pw, ph), new Color(0.09f, 0.1f, 0.11f, 0.97f));
            TSF_UIStyle.Fill(new Rect(px, py, pw, 3f), TSF_UIStyle.Accent);
            GUI.Label(new Rect(px + 24 * u, py + 14 * u, pw, 34 * u), "RELAY PATCH PANEL  //  STATION TWELVE", _title);

            float colIn = px + 150 * u, colOut = px + pw - 150 * u, top = py + 100 * u, step = 66 * u, jack = 34 * u;
            GUI.Label(new Rect(colIn - 60 * u, top - 50 * u, 120 * u, 30 * u), "INPUTS", _small);
            GUI.Label(new Rect(colOut - 60 * u, top - 50 * u, 120 * u, 30 * u), "OUTPUTS", _small);

            // cables first, under the jacks
            for (int i = 0; i < 6; i++)
            {
                if (_cables[i] < 0) continue;
                Vector2 a = new Vector2(colIn, top + i * step), b = new Vector2(colOut, top + _cables[i] * step);
                Color c = _lamp[i] > 0 ? new Color(0.35f, 0.9f, 0.45f) : _lamp[i] < 0 ? new Color(0.95f, 0.3f, 0.25f) : new Color(0.85f, 0.72f, 0.48f);
                Line(a, b, 4f * u, c);
            }
            Vector2 mouse = Event.current.mousePosition;
            if (_held >= 0) Line(new Vector2(colIn, top + _held * step), mouse, 3f * u, new Color(0.85f, 0.72f, 0.48f, 0.7f));

            for (int i = 0; i < 6; i++)
            {
                float y = top + i * step;
                // input jack + its lamp
                Rect rin = new Rect(colIn - jack * 0.5f, y - jack * 0.5f, jack, jack);
                Color lamp = _lamp[i] > 0 ? new Color(0.3f, 1f, 0.4f) : _lamp[i] < 0 ? new Color(1f, 0.2f, 0.15f) : new Color(0.25f, 0.25f, 0.25f);
                TSF_UIStyle.Fill(new Rect(colIn - 95 * u, y - 7 * u, 14 * u, 14 * u), lamp);
                GUI.Label(new Rect(colIn - 80 * u, y - 15 * u, 50 * u, 30 * u), (i + 1).ToString(), _label);
                Jack(rin, _held == i, _cables[i] >= 0);
                if (Click(rin))
                {
                    if (_cables[i] >= 0 && _held < 0) { _cables[i] = -1; Array.Clear(_lamp, 0, 6); if (plugClip != null) _src.PlayOneShot(plugClip, 0.5f); }
                    else _held = _held == i ? -1 : i;
                }
                // output jack
                Rect rout = new Rect(colOut - jack * 0.5f, y - jack * 0.5f, jack, jack);
                GUI.Label(new Rect(colOut + 28 * u, y - 15 * u, 50 * u, 30 * u), (i + 1).ToString(), _label);
                bool used = Array.IndexOf(_cables, i) >= 0;
                Jack(rout, false, used);
                if (Click(rout) && _held >= 0) { Plug(_held, i); _held = -1; }
            }

            // the test switch
            Rect test = new Rect(px + pw * 0.5f - 110 * u, py + ph - 80 * u, 220 * u, 50 * u);
            bool hover = test.Contains(mouse);
            TSF_UIStyle.Fill(test, hover ? new Color(0.55f, 0.12f, 0.1f) : new Color(0.32f, 0.08f, 0.07f));
            GUI.Label(test, "TEST ROUTE", _label);
            if (Click(test)) Test();
            GUI.Label(new Rect(px + 24 * u, py + ph - 30 * u, pw, 24 * u), "Click an input, then an output.  Click a patched input to unplug.  E / right-click: step away", _small);

            // the route cards found so far, pinned beside the panel
            float cx = px + pw + 20 * u, cw = 300 * u;
            TSF_UIStyle.Fill(new Rect(cx, py, cw, ph), new Color(0.12f, 0.11f, 0.09f, 0.95f));
            GUI.Label(new Rect(cx + 16 * u, py + 14 * u, cw, 30 * u), "ROUTE CARDS", _small);
            string cards = "";
            for (int b = 0; b < TSF_RelayRoute.BeaconCount; b++)
                cards += "Card " + (b + 1) + ":\n" + (TSF_RelayRoute.IsFound(b) ? TSF_RelayRoute.CodeText(b).Replace(",  ", "\n") : "(beacon not found)") + "\n\n";
            GUI.Label(new Rect(cx + 16 * u, py + 54 * u, cw - 32 * u, ph - 70 * u), cards, _cardStyle);
        }

        private static bool Click(Rect r)
        {
            Event e = Event.current;
            if (e.type == EventType.MouseDown && e.button == 0 && r.Contains(e.mousePosition)) { e.Use(); return true; }
            return false;
        }

        private static void Jack(Rect r, bool held, bool used)
        {
            TSF_UIStyle.Fill(r, held ? TSF_UIStyle.Warm : new Color(0.55f, 0.57f, 0.6f));
            float inset = r.width * 0.28f;
            TSF_UIStyle.Fill(new Rect(r.x + inset, r.y + inset, r.width - inset * 2f, r.height - inset * 2f), used ? new Color(0.85f, 0.72f, 0.48f) : new Color(0.03f, 0.03f, 0.03f));
        }

        private static void Line(Vector2 a, Vector2 b, float width, Color c)
        {
            Vector2 d = b - a;
            float len = d.magnitude;
            if (len < 1f) return;
            float angle = Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg;
            Matrix4x4 m = GUI.matrix;
            GUIUtility.RotateAroundPivot(angle, a);
            TSF_UIStyle.Fill(new Rect(a.x, a.y - width * 0.5f, len, width), c);
            GUI.matrix = m;
        }
    }
}
