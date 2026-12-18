using TSF.Audio;
using TSF.Gameplay;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TSF.Listener
{
    /// <summary>
    /// The Chapter 1 outro, in the same letterboxed, archive style as the intro. Started by TSF_EscapeRun when the
    /// truck cinematic has gone to black:
    ///   1. DISPATCH: behind the truck, the camera cranes up and away; the Listener stands on the road watching, the
    ///      station and tower lights behind it, while the REAL County Dispatch call comes through (real_1..4).
    ///   2. TOWER: the camera leaves the station and climbs toward the tower while the archive addendum plays
    ///      (outro_1..3), then the tower itself (outro_4) and a number-station hint for Chapter 2 (relay_1).
    ///   3. TEASER: "SIGNAL DETECTED // RELAY STATION TWELVE // 104.2 MHz" and the Chapter Two card.
    /// Then it hands back to TSF_EndingSequence for the YOU ESCAPED card and the R / M / Q choices.
    /// Any key (after two seconds) skips it.
    /// </summary>
    public sealed class TSF_OutroCinematic : MonoBehaviour
    {
        private enum Shot { Dispatch, Tower, Teaser, Done }

        private static readonly string[] DispatchLines = { "real_1", "real_2", "real_3", "real_4" };
        private static readonly string[] TowerLines = { "outro_1", "outro_2", "outro_3", "outro_4", "relay_1" };
        private const float FadeSeconds = 0.9f, TeaserSeconds = 7.5f;

        private TSF_EndingSequence _ending;
        private TSF_ListenerBrain _brain;
        private TSF_ListenerAnimator _anim;
        private Camera _cam;
        private Vector3 _truck, _station, _tower, _away;
        private Shot _shot = Shot.Dispatch;
        private float _t, _total, _quiet, _leave = -1f;
        private bool _queued;
        private GUIStyle _who, _body, _hint, _mono, _big, _small;

        public bool Done => _shot == Shot.Done;

        public void Begin(TSF_EndingSequence ending, TSF_ListenerBrain brain, TSF_ListenerAnimator anim, Vector3 truckCenter)
        {
            _ending = ending; _brain = brain; _anim = anim; _truck = truckCenter;
            if (_ending != null) _ending.OutroActive = true;
            TSF_ScreenGate.HideGameUi = true;

            TSF_MainMenu menu = FindAnyObjectByType<TSF_MainMenu>(FindObjectsInactive.Include);
            _station = menu != null ? menu.StationFocus : new Vector3(0.5f, 5.2f, -7f);
            GameObject tower = GameObject.Find("TSF_Tower");
            _tower = tower != null ? tower.transform.position + Vector3.up * 8f : _station + Vector3.up * 16f;
            _away = _truck - _station; _away.y = 0f;
            _away = _away.sqrMagnitude > 0.01f ? _away.normalized : Vector3.forward;

            // our own camera: the menu camera (it already has the right post-processing), else a copy of the player's
            Camera main = Camera.main;
            _cam = menu != null ? menu.MenuCamera : null;
            if (_cam == null)
            {
                var go = new GameObject("TSF_OutroCamera");
                _cam = go.AddComponent<Camera>();
                if (main != null) _cam.CopyFrom(main);
            }
            foreach (Camera c in Camera.allCameras) if (c != _cam) c.enabled = false;
            foreach (AudioListener l in FindObjectsByType<AudioListener>()) l.enabled = false;
            _cam.gameObject.SetActive(true);
            _cam.enabled = true;
            _cam.depth = 100f;      // drawn last, so it wins even if another script turns its own camera back on
            AudioListener ear = _cam.GetComponent<AudioListener>();
            if (ear == null) ear = _cam.gameObject.AddComponent<AudioListener>();
            ear.enabled = true;

            // the Listener stands on the road between the truck and the station, watching us leave
            if (_brain != null) _brain.CinematicPlace(_truck - _away * 17f, _truck);
            if (_anim != null) _anim.ForcedClip = TSF_ListenerAnimator.Listen;

            TSF_VoiceOver.Instance?.Interrupt();
            Place();
        }

        private static float Smooth(float t) { t = Mathf.Clamp01(t); return t * t * (3f - 2f * t); }

        private static float Ground(Vector3 p)
        {
            return Physics.Raycast(new Vector3(p.x, p.y + 60f, p.z), Vector3.down, out RaycastHit hit, 200f, ~0, QueryTriggerInteraction.Ignore) ? hit.point.y : p.y - 10f;
        }

        private void Aim(Vector3 pos, Vector3 target)
        {
            float g = Ground(pos);
            if (pos.y < g + 1.2f) pos.y = g + 1.2f;
            _cam.transform.position = pos;
            _cam.transform.rotation = Quaternion.LookRotation((target - pos).normalized, Vector3.up);
        }

        private void Place()
        {
            if (_cam == null) return;
            if (_shot == Shot.Dispatch)
            {
                // a slow crane up and back behind the truck: the road, the Listener on it, the lit station beyond
                float k = Smooth(_t / 22f);
                Vector3 pos = Vector3.Lerp(_truck + _away * 5f + Vector3.up * 2.0f, _truck + _away * 10f + Vector3.up * 7f, k);
                pos += Vector3.Cross(Vector3.up, _away) * (Mathf.Sin(_t * 0.15f) * 0.6f);
                Vector3 listener = _brain != null ? _brain.transform.position + Vector3.up * 1.8f : _truck - _away * 17f + Vector3.up * 1.8f;
                Vector3 target = Vector3.Lerp(listener, _station + Vector3.up * 1.5f, 0.25f + 0.25f * k);
                Aim(pos, target);
            }
            else
            {
                // from the station up to the tower (the teaser keeps drifting on the tower)
                float k = Smooth(_shot == Shot.Teaser ? 1f : _t / 30f);
                float t = _shot == Shot.Teaser ? 30f + _t : _t;
                Vector3 focus = Vector3.Lerp(_station, _tower, k);
                float angle = 0.4f + t * 0.03f, radius = Mathf.Lerp(12f, 22f, k), height = Mathf.Lerp(2.6f, 9f, k);
                Vector3 pos = focus + new Vector3(Mathf.Sin(angle) * radius, height, Mathf.Cos(angle) * radius);
                Aim(pos, focus + Vector3.up * Mathf.Lerp(1.4f, 3.5f, k));
            }
        }

        private void Next()
        {
            _shot = _shot == Shot.Dispatch ? Shot.Tower : _shot == Shot.Tower ? Shot.Teaser : Shot.Done;
            _t = 0f; _quiet = 0f; _queued = false; _leave = -1f;
            if (_shot == Shot.Done) Finish();
        }

        private void Finish()
        {
            _shot = Shot.Done;
            TSF_VoiceOver.Instance?.Interrupt();
            if (_ending != null) { _ending.OutroActive = false; _ending.OutroFinished = true; }
        }

        private void Update()
        {
            if (_shot == Shot.Done || _cam == null) return;
            float dt = Time.deltaTime;
            _t += dt; _total += dt;

            TSF_VoiceOver vo = TSF_VoiceOver.Instance;
            if (!_queued)
            {
                _queued = true;
                string[] lines = _shot == Shot.Dispatch ? DispatchLines : _shot == Shot.Tower ? TowerLines : null;
                if (vo != null && lines != null) foreach (string id in lines) vo.Say(id);
            }
            _quiet = (vo == null || !vo.IsSpeaking) ? _quiet + dt : 0f;

            Keyboard kb = Keyboard.current;
            if (_total > 2f && _leave < 0f && kb != null && kb.anyKey.wasPressedThisFrame)
            {
                // skip to the Chapter Two teaser (the hint is never lost); a second key press ends it
                vo?.Interrupt();
                if (_shot != Shot.Teaser) _shot = Shot.Tower;
                _leave = 0f;
            }

            if (_leave >= 0f)
            {
                _leave += dt;
                if (_leave >= FadeSeconds) Next();
                return;
            }
            if (_shot == Shot.Dispatch && _t > 3f && _quiet > 1.2f) _leave = 0f;
            else if (_shot == Shot.Tower && _t > 3f && _quiet > 1.0f) _leave = 0f;
            else if (_shot == Shot.Teaser && _t > TeaserSeconds) _leave = 0f;
        }

        /// <summary>
        /// The hybrid camera re-enables the player's head / third-person camera every frame; keep them off while the
        /// outro owns the screen, and move our camera last so nothing else repositions it after us.
        /// </summary>
        private void LateUpdate()
        {
            if (_shot == Shot.Done || _cam == null) return;
            foreach (Camera c in Camera.allCameras) if (c != _cam) c.enabled = false;
            if (!_cam.enabled) _cam.enabled = true;
            Place();
        }

        private void EnsureStyles()
        {
            if (_who != null) return;
            _who = TSF_UIStyle.Make(TSF_UIStyle.Mono, TSF_UIStyle.Px(15), new Color(0.55f, 0.8f, 1f, 0.9f), TextAnchor.MiddleCenter);
            _body = new GUIStyle(TSF_UIStyle.Make(TSF_UIStyle.Body ?? TSF_UIStyle.Mono, TSF_UIStyle.Px(23), TSF_UIStyle.Ink, TextAnchor.UpperCenter)) { wordWrap = true };
            _hint = TSF_UIStyle.Make(TSF_UIStyle.Mono, TSF_UIStyle.Px(14), new Color(1f, 1f, 1f, 0.4f), TextAnchor.MiddleRight);
            _mono = TSF_UIStyle.Make(TSF_UIStyle.Mono, TSF_UIStyle.Px(20), TSF_UIStyle.Accent, TextAnchor.MiddleCenter);
            _big = TSF_UIStyle.Make(TSF_UIStyle.Title, TSF_UIStyle.Px(96), TSF_UIStyle.Ink, TextAnchor.MiddleCenter);
            _small = TSF_UIStyle.Make(TSF_UIStyle.Mono, TSF_UIStyle.Px(20), TSF_UIStyle.Dim, TextAnchor.MiddleCenter);
        }

        private void OnGUI()
        {
            if (_shot == Shot.Done) return;
            EnsureStyles();
            GUI.depth = -9500;
            float w = Screen.width, h = Screen.height, bar = h * 0.16f;

            if (_shot == Shot.Teaser) TSF_UIStyle.Fill(new Rect(0, 0, w, h), new Color(0f, 0f, 0f, 0.7f * Mathf.Clamp01(_t / 1.2f)));
            TSF_UIStyle.Fill(new Rect(0, 0, w, bar), Color.black);
            TSF_UIStyle.Fill(new Rect(0, h - bar, w, bar), Color.black);

            TSF_VoiceOver vo = TSF_VoiceOver.Instance;
            if (_shot != Shot.Teaser && vo != null && vo.IsSpeaking && !string.IsNullOrEmpty(vo.CurrentSubtitle))
            {
                string id = vo.CurrentId ?? "";
                string label = id.StartsWith("real_") ? "COUNTY DISPATCH  //  TRUCK RADIO"
                    : (id == "outro_1" || id == "outro_2" || id == "outro_3") ? "ARCHIVE  //  COUNTY DISPATCH" : "";
                float cx = w * 0.5f;
                if (label.Length > 0) GUI.Label(new Rect(cx - 500f, h - bar - 58f, 1000f, 22f), label, _who);
                GUI.Label(new Rect(cx - 500f, h - bar + 8f, 1000f, bar - 16f), vo.CurrentSubtitle, _body);
            }

            if (_shot == Shot.Teaser)
            {
                float a = Mathf.Clamp01((_t - 0.6f) / 1f);
                float flicker = 0.75f + 0.25f * Mathf.PerlinNoise(Time.time * 9f, 0.3f);
                Color prev = GUI.color;
                float cy = h * 0.5f;
                GUI.color = new Color(1f, 1f, 1f, a * flicker);
                GUI.Label(new Rect(0, cy - TSF_UIStyle.Px(150), w, TSF_UIStyle.Px(30)), "SIGNAL DETECTED   //   RELAY STATION TWELVE   //   104.2 MHz", _mono);
                float b = Mathf.Clamp01((_t - 2.2f) / 1.2f);
                GUI.color = new Color(1f, 1f, 1f, b);
                GUI.Label(new Rect(0, cy - TSF_UIStyle.Px(90), w, TSF_UIStyle.Px(30)), "C H A P T E R   T W O", _small);
                GUI.Label(new Rect(0, cy - TSF_UIStyle.Px(60), w, TSF_UIStyle.Px(110)), "THE RELAY", _big);
                TSF_UIStyle.Fill(new Rect(w * 0.5f - TSF_UIStyle.Px(60), cy + TSF_UIStyle.Px(60), TSF_UIStyle.Px(120), 2f),
                    new Color(TSF_UIStyle.Accent.r, TSF_UIStyle.Accent.g, TSF_UIStyle.Accent.b, b));
                float c = Mathf.Clamp01((_t - 3.6f) / 1f);
                GUI.color = new Color(1f, 1f, 1f, c);
                GUI.Label(new Rect(0, cy + TSF_UIStyle.Px(80), w, TSF_UIStyle.Px(30)), "Someone at Relay Twelve is still listening.", _small);
                GUI.color = prev;
            }

            if (_total > 2f && _leave < 0f)
                GUI.Label(new Rect(w - 260f, h - bar - 30f, 240f, 24f), "press any key to skip", _hint);

            float fadeIn = 1f - Mathf.Clamp01(_t / 1.0f);
            if (fadeIn > 0f) TSF_UIStyle.Fill(new Rect(0, 0, w, h), new Color(0, 0, 0, fadeIn));
            if (_leave >= 0f) TSF_UIStyle.Fill(new Rect(0, 0, w, h), new Color(0, 0, 0, Mathf.Clamp01(_leave / FadeSeconds)));
        }

        private void OnDestroy()
        {
            TSF_ScreenGate.HideGameUi = false;
        }
    }
}
