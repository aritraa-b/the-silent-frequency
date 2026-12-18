using System.Collections.Generic;
using TSF.Audio;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;

namespace TSF.Gameplay
{
    /// <summary>
    /// Chapter 3: the handheld is a guide and a risk. R switches it on or off.
    /// On: Dispatch can reach Elias (its lines play), and a marker at the top of the screen points to where it wants him
    /// to go. But the set hisses, and every few seconds that hiss is a Radio sound the creatures can hear; a voice
    /// coming through it is louder still. Off: silence, and no guidance. Lines sent while it is off wait, and play when
    /// it comes back on. Cassettes play through the same speaker, so a tape is noise whether the set is on or not.
    /// </summary>
    public sealed class TSF_C3_Radio : MonoBehaviour
    {
        [SerializeField] private AudioClip staticLoop, clickClip;
        [SerializeField] private float hissRadius = 9f, voiceRadius = 16f;

        public static TSF_C3_Radio Instance { get; private set; }
        public static bool On => Instance == null || Instance._on;
        public static event System.Action<bool> Toggled;

        private bool _on = true;
        private AudioSource _static, _click;
        private Transform _player, _guide;
        private string _guideLabel = "";
        private float _nextHiss = 2f;
        private readonly List<string> _pending = new List<string>();
        private GUIStyle _style, _small;
        private NavMeshPath _path;
        private float _routeAt = -1f, _routeLen;
        private Vector3 _routeAim;
        private bool _routeOk;
        private float _hintUntil;

        public void Configure(AudioClip loop, AudioClip click) { staticLoop = loop; clickClip = click; }

        private void Awake()
        {
            Instance = this;
            _static = gameObject.AddComponent<AudioSource>();
            _static.clip = staticLoop; _static.loop = true; _static.playOnAwake = false; _static.spatialBlend = 0f; _static.volume = 0.05f;
            if (staticLoop != null) _static.Play();
            _click = gameObject.AddComponent<AudioSource>();
            _click.playOnAwake = false; _click.spatialBlend = 0f;
        }

        private void OnDestroy() { if (Instance == this) Instance = null; }

        /// <summary>Dispatch speaks: played now if the radio is on, else held until it is.</summary>
        public static void Say(params string[] ids)
        {
            if (Instance == null || Instance._on) { var vo = TSF_VoiceOver.Instance; if (vo != null) foreach (string id in ids) vo.Say(id); return; }
            Instance._pending.AddRange(ids);
            Instance._hintUntil = Time.time + 4f;
        }

        /// <summary>Where Dispatch is guiding Elias now (null: nowhere).</summary>
        public static void SetGuide(Transform target, string label)
        {
            if (Instance == null) return;
            Instance._guide = target; Instance._guideLabel = label ?? ""; Instance._routeAt = -1f;
        }

        public void SetOn(bool on)
        {
            if (_on == on) return;
            _on = on;
            if (clickClip != null) _click.PlayOneShot(clickClip, 0.9f);
            if (on)
            {
                var vo = TSF_VoiceOver.Instance;
                if (vo != null) foreach (string id in _pending) vo.Say(id);
                _pending.Clear();
                _nextHiss = 0.5f;
            }
            else
            {
                var vo = TSF_VoiceOver.Instance;
                // a Dispatch line cut off mid-word is lost (the cassettes are on their own speaker and keep playing)
                if (vo != null && vo.CurrentId != null && vo.CurrentId.StartsWith("c3_")) vo.Interrupt();
            }
            Toggled?.Invoke(on);
        }

        private void Update()
        {
            if (_player == null) { var m = FindAnyObjectByType<TSF.Player.TSF_PlayerMotor>(); if (m != null) _player = m.transform; }
            Keyboard kb = Keyboard.current;
            if (kb != null && kb.rKey.wasPressedThisFrame && !TSF_PauseMenu.IsPaused && !TSF_MainMenu.IsOpen && !TSF_ScreenGate.HideGameUi) SetOn(!_on);

            var vo = TSF_VoiceOver.Instance;
            bool speaking = vo != null && vo.IsSpeaking;
            _static.volume = Mathf.MoveTowards(_static.volume, _on ? (speaking ? 0.035f : 0.07f) : 0f, Time.deltaTime * 0.5f);

            if (_on && _guide != null && _player != null && Time.unscaledTime >= _routeAt) { _routeAt = Time.unscaledTime + 0.4f; Route(); }

            // the noise the set makes, as the creatures hear it
            if (_player == null || (!_on && !speaking)) return;
            _nextHiss -= Time.deltaTime;
            if (_nextHiss > 0f) return;
            _nextHiss = speaking ? 1.2f : 3f;
            float r = speaking ? voiceRadius : hissRadius;
            TSF_SoundEventBus.Raise(new TSF_SoundEvent(_player.position + Vector3.up, speaking ? 0.55f : 0.3f, r, TSF_SoundCategory.Radio, 0));
        }

        private void OnGUI()
        {
            if (TSF_ScreenGate.HideGameUi || TSF_PauseMenu.IsPaused) return;
            if (_style == null)
            {
                _style = TSF_UIStyle.Make(TSF_UIStyle.Mono, TSF_UIStyle.Px(17), TSF_UIStyle.Ink, TextAnchor.MiddleCenter);
                _small = TSF_UIStyle.Make(TSF_UIStyle.Mono, TSF_UIStyle.Px(14), TSF_UIStyle.Dim, TextAnchor.MiddleLeft);
            }
            // the set's state, bottom right, small
            float px = TSF_UIStyle.Px(16);
            string state = _on ? "RADIO ON  [R]" : "RADIO OFF  [R]";
            Color c = GUI.color;
            GUI.color = _on ? new Color(0.75f, 0.95f, 0.75f, 0.85f) : new Color(1f, 1f, 1f, 0.5f);
            GUI.Label(new Rect(Screen.width - TSF_UIStyle.Px(220), Screen.height - TSF_UIStyle.Px(44), TSF_UIStyle.Px(200), TSF_UIStyle.Px(24)), state, _small);
            GUI.color = c;
            if (!_on && Time.time < _hintUntil)
            {
                GUI.color = new Color(1f, 1f, 1f, 0.8f);
                GUI.Label(new Rect(0, Screen.height * 0.82f, Screen.width, TSF_UIStyle.Px(30)), "The handheld is off. Dispatch is trying to reach you.", _style);
                GUI.color = c;
            }

            // Dispatch's guidance: a marker along the top edge, toward the target
            if (!_on || _guide == null || _player == null) return;
            Camera cam = TSF_Weather.ActiveCamera();
            if (cam == null) return;
            Vector3 to = _guide.position - _player.position;
            float dist = new Vector2(to.x, to.z).magnitude;
            // follow the walkable route (round corners, through doorways, down stairs) instead of a line through the walls (Update)
            Vector3 aim = to;
            if (_routeOk) { aim = _routeAim - _player.position; dist = _routeLen; }
            Vector3 f = cam.transform.forward; f.y = 0f;
            float a = Vector3.SignedAngle(f, new Vector3(aim.x, 0f, aim.z), Vector3.up);
            float x = Screen.width * 0.5f + Mathf.Clamp(a / 90f, -1f, 1f) * Screen.width * 0.3f;
            float flick = 0.55f + 0.35f * Mathf.PerlinNoise(Time.time * 3f, 0.3f);
            float w = TSF_UIStyle.Px(260), y = TSF_UIStyle.Px(24);
            TSF_UIStyle.Fill(new Rect(Screen.width * 0.2f, y + px * 0.5f, Screen.width * 0.6f, 1f), new Color(1f, 1f, 1f, 0.12f));
            TSF_UIStyle.Fill(new Rect(x - 2f, y, 4f, px), new Color(0.75f, 0.95f, 0.75f, flick));
            GUI.color = new Color(0.75f, 0.95f, 0.75f, flick);
            string arrow = Mathf.Abs(a) > 90f ? (a > 0f ? "  >>" : "<<  ") : "";
            GUI.Label(new Rect(x - w * 0.5f, y + px * 1.1f, w, px * 1.4f), arrow + _guideLabel + "  " + Mathf.RoundToInt(dist) + " m" + (Mathf.Abs(to.y) > 3f ? (to.y < 0f ? "  (below)" : "  (above)") : ""), _style);
            GUI.color = c;
        }

        /// <summary>The NavMesh route from Elias to the guide target: aim at the first corner a few metres ahead, and
        /// show the route's length. Falls back to the straight line when either end is off the NavMesh.</summary>
        private void Route()
        {
            _routeOk = false;
            if (_guide == null || _player == null) return;
            if (!NavMesh.SamplePosition(_player.position, out NavMeshHit from, 2.5f, NavMesh.AllAreas)) return;
            // look for floor just under the target first (a breaker on a wall is nearer the slab above it than you'd think)
            if (!NavMesh.SamplePosition(_guide.position + Vector3.down * 1.2f, out NavMeshHit to, 1.6f, NavMesh.AllAreas)
                && !NavMesh.SamplePosition(_guide.position, out to, 4f, NavMesh.AllAreas)) return;
            if (_path == null) _path = new NavMeshPath();
            if (!NavMesh.CalculatePath(from.position, to.position, NavMesh.AllAreas, _path) || _path.status != NavMeshPathStatus.PathComplete) return;
            Vector3[] c = _path.corners;
            if (c.Length < 2) return;
            float len = 0f;
            for (int i = 1; i < c.Length; i++) len += Vector3.Distance(c[i - 1], c[i]);
            Vector3 aim = c[c.Length - 1];
            for (int i = 1; i < c.Length; i++)
            {
                Vector3 d = c[i] - _player.position; d.y = 0f;
                if (d.magnitude > 2.5f) { aim = c[i]; break; }
            }
            _routeAim = aim; _routeLen = len; _routeOk = true;
        }
    }
}
