using TSF.Audio;
using TSF.Gameplay;
using TSF.Player;
using UnityEngine;

namespace TSF.Listener
{
    /// <summary>
    /// The escape: after the tower answers and the Listener is unleashed, the player runs from the station down the road
    /// to the truck. RUN title and red flash, the station alarm, a heartbeat and red vignette that rise as the Listener
    /// closes in, and Dispatch on the radio at the gate, half way and near the truck. The Listener's speed is held so it
    /// stays a few metres behind a sprinting player but catches anyone who walks or stops.
    /// Reaching the truck plays the closing cinematic: letterbox, the camera turns back to the Listener standing on the
    /// road, the tower speaks through it, it screams and charges, the camera whips to the door, black, the door slams,
    /// the engine cranks while it hits the truck, catches, and drives away. Then the end card and credits.
    /// </summary>
    [DefaultExecutionOrder(500)]
    public sealed class TSF_EscapeRun : MonoBehaviour
    {
        public const float CinematicLength = 10f;

        [SerializeField] private TSF_EndingSequence ending;
        [SerializeField] private TSF_ListenerBrain brain;
        [SerializeField] private TSF_ListenerAnimator listenerAnim;
        [SerializeField] private Transform truck;
        [SerializeField] private Vector3 doorPoint = new Vector3(4.2f, 1.6f, 48.1f);
        [SerializeField] private Vector3 alarmPoint = new Vector3(0f, 5f, -6f);
        [SerializeField] private AudioClip alarm, heartbeat, doorSlam, truckBang, engine;

        private TSF_PlayerMotor _motor;
        private TSF_PlayerLook _look;
        private AudioSource _alarm, _heart, _sfx, _muffled;
        private AudioClip _scream;
        private bool _runStarted, _saidGate, _saidMid, _saidTruck;
        private float _runTime, _beatTimer, _beatFlash, _proximity, _titleTime = -1f;

        private bool _cine;
        private TSF_OutroCinematic _outro;
        private float _ct;
        private float _yawA, _pitchA;
        private bool _whispered, _screamed, _slammed, _engineOn, _banged;
        private Texture2D _black, _vignette;
        private GUIStyle _title;

        public bool RunStarted => _runStarted;
        public bool InCinematic => _cine && _ct < CinematicLength + 0.5f;
        public float Proximity => _proximity;

        public void Configure(TSF_EndingSequence endingSequence, TSF_ListenerBrain listenerBrain, TSF_ListenerAnimator animator,
            Transform truckRoot, Vector3 door, Vector3 alarmAt, AudioClip alarmClip, AudioClip heartClip, AudioClip slamClip,
            AudioClip bangClip, AudioClip engineClip)
        {
            ending = endingSequence; brain = listenerBrain; listenerAnim = animator; truck = truckRoot;
            doorPoint = door; alarmPoint = alarmAt; alarm = alarmClip; heartbeat = heartClip; doorSlam = slamClip;
            truckBang = bangClip; engine = engineClip;
        }

        private void Awake()
        {
            // Sources are created on an inactive holder and configured before it wakes: a new AudioSource would
            // otherwise try to play (with no clip) the moment it is added.
            var holder = new GameObject("TSF_EscapeAudio");
            holder.SetActive(false);
            holder.transform.SetParent(transform, false);
            _heart = Source(holder, 0f);
            _sfx = Source(holder, 0f);

            var a = new GameObject("TSF_EscapeAlarm");
            a.SetActive(false);
            a.transform.SetParent(holder.transform, false);
            a.transform.position = alarmPoint;
            _alarm = Source(a, 0.75f);
            _alarm.loop = true; _alarm.minDistance = 8f; _alarm.maxDistance = 90f; _alarm.rolloffMode = AudioRolloffMode.Linear; _alarm.volume = 0f;

            var m = new GameObject("TSF_EscapeMuffled");
            m.SetActive(false);
            m.transform.SetParent(holder.transform, false);
            _muffled = Source(m, 0f);
            m.AddComponent<AudioLowPassFilter>().cutoffFrequency = 900f;   // heard from inside the cab

            a.SetActive(true); m.SetActive(true); holder.SetActive(true);
        }

        private static AudioSource Source(GameObject go, float spatial)
        {
            var s = go.AddComponent<AudioSource>();
            s.playOnAwake = false; s.spatialBlend = spatial; s.clip = null;
            return s;
        }

        private void Update()
        {
            if (ending == null) return;
            if (_motor == null) _motor = FindAnyObjectByType<TSF_PlayerMotor>();
            if (_look == null && _motor != null) _look = _motor.GetComponent<TSF_PlayerLook>();
            float dt = Time.deltaTime;

            if (ending.State == TSF_EndingSequence.EndingState.Answered) RunUpdate(dt);
            else if (ending.State == TSF_EndingSequence.EndingState.Escaped)
            {
                if (!_cine) StartCinematic();
                CinematicUpdate(dt);
                // the truck cinematic has gone to black: the letterboxed outro takes over (real Dispatch call, Chapter 2 hint)
                if (_outro == null && _ct >= CinematicLength)
                {
                    _outro = gameObject.AddComponent<TSF_OutroCinematic>();
                    _outro.Begin(ending, brain, listenerAnim, ending.TruckCenter);
                }
            }

            _beatFlash = Mathf.MoveTowards(_beatFlash, 0f, dt * 3f);
            if (_titleTime >= 0f) _titleTime += dt;
        }

        // ------------------------------------------------------------------ the run

        private void StartRun()
        {
            _runStarted = true;
            _titleTime = 0f;
            if (alarm != null) { _alarm.clip = alarm; _alarm.Play(); }
        }

        private void RunUpdate(float dt)
        {
            if (!_runStarted && brain != null && brain.Unleashed) StartRun();
            if (!_runStarted || _motor == null) return;
            _runTime += dt;
            _alarm.volume = Mathf.MoveTowards(_alarm.volume, 0.75f, dt * 0.5f);

            Vector3 p = _motor.transform.position;
            TSF_VoiceOver vo = TSF_VoiceOver.Instance;
            if (vo != null)
            {
                if (!_saidGate && ending.GatePassed) { _saidGate = true; vo.Say("esc_gate"); }
                if (!_saidMid && p.z > 24f)
                {
                    _saidMid = true; vo.Say("esc_mid");
                    if (brain != null) vo.PlayAt("tower_5", brain.transform.position + Vector3.up * 2f, 1f);
                }
                if (!_saidTruck && p.z > 38f) { _saidTruck = true; vo.Interrupt(); vo.Say("esc_truck"); }
            }

            float d = 30f;
            if (brain != null)
            {
                Vector3 lp = brain.transform.position;
                d = new Vector2(lp.x - p.x, lp.z - p.z).magnitude;
                float ps = _motor.CurrentHorizontalSpeed;
                float speed;
                if (d > 16f) speed = 4.8f;                                   // never lose it completely
                else if (d > 9f) speed = 3.7f;
                else speed = ps > 2.6f ? Mathf.Max(2.2f, ps * 0.9f) : 2.8f;  // a sprinter stays ahead, a walker is caught
                brain.SpeedOverride = speed;
            }
            _proximity = 1f - Mathf.Clamp01((d - 3f) / 22f);
            Heartbeat(dt, Mathf.Lerp(1.0f, 0.42f, _proximity), Mathf.Lerp(0.3f, 0.95f, _proximity));
        }

        private void Heartbeat(float dt, float interval, float volume)
        {
            if (heartbeat == null) return;
            _beatTimer -= dt;
            if (_beatTimer > 0f) return;
            _beatTimer = interval;
            _heart.PlayOneShot(heartbeat, volume);
            _beatFlash = 1f;
        }

        // ------------------------------------------------------------------ the cinematic

        private Vector3 CamPos => _look != null && _look.CameraTransform != null ? _look.CameraTransform.position :
            (_motor != null ? _motor.transform.position + Vector3.up * 1.6f : Vector3.zero);

        private void StartCinematic()
        {
            _cine = true; _ct = 0f;
            if (brain != null) brain.SpeedOverride = -1f;
            Vector3 p = _motor != null ? _motor.transform.position : ending.TruckCenter;

            // stage the Listener on the road behind the player, in view
            if (brain != null)
            {
                Vector3 lp = brain.transform.position;
                Vector3 off = lp - p; off.y = 0f;
                float d = off.magnitude;
                if (d < 8f || d > 26f)
                {
                    Vector3 dir = d > 0.5f ? off / d : Vector3.back;
                    if (Vector3.Dot(dir, Vector3.back) < 0.3f) dir = Vector3.back;   // up the road, toward the station
                    brain.CinematicPlace(p + dir * 14f, p);
                }
                else brain.CinematicFace(p);
            }
            if (listenerAnim != null) listenerAnim.ForcedClip = TSF_ListenerAnimator.Listen;
            if (_look != null) { _yawA = _look.transform.eulerAngles.y; _pitchA = _look.PitchDegrees; }
            _scream = TSF_ListenerScream.Create();
        }

        private static void Angles(Vector3 from, Vector3 to, out float yaw, out float pitch)
        {
            Vector3 d = to - from;
            yaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
            pitch = -Mathf.Atan2(d.y, new Vector2(d.x, d.z).magnitude) * Mathf.Rad2Deg;
        }

        private static float Smooth(float t) { t = Mathf.Clamp01(t); return t * t * (3f - 2f * t); }

        private void CinematicUpdate(float dt)
        {
            _ct += dt;
            Vector3 head = brain != null ? brain.transform.position + Vector3.up * 1.9f : CamPos + Vector3.back * 10f;
            Angles(CamPos, head, out float yawB, out float pitchB);
            Angles(CamPos, doorPoint, out float yawC, out float pitchC);

            float yaw, pitch;
            if (_ct < 1.4f) { float k = Smooth(_ct / 1.4f); yaw = Mathf.LerpAngle(_yawA, yawB, k); pitch = Mathf.Lerp(_pitchA, pitchB, k); }
            else if (_ct < 4.5f) { yaw = yawB; pitch = pitchB; }
            else { float k = Smooth((_ct - 4.5f) / 0.35f); yaw = Mathf.LerpAngle(yawB, yawC, k); pitch = Mathf.Lerp(pitchB, pitchC, k); }
            if (_ct > 3.3f && _ct < 4.6f)                                   // the scream shakes the view
            {
                float s = 1.2f * (1f - Mathf.Clamp01((_ct - 3.3f) / 1.3f));
                yaw += (Mathf.PerlinNoise(_ct * 18f, 0f) - 0.5f) * s;
                pitch += (Mathf.PerlinNoise(0f, _ct * 18f) - 0.5f) * s;
            }
            if (_look != null && _ct < 5.0f) _look.SetOrientation(yaw, pitch);

            TSF_VoiceOver vo = TSF_VoiceOver.Instance;
            if (!_whispered && _ct > 1.7f)
            {
                _whispered = true;
                if (vo != null) vo.PlayAt("tower_4", head, 1f);
            }
            if (!_screamed && _ct > 3.3f)
            {
                _screamed = true;
                if (listenerAnim != null) listenerAnim.ForcedClip = TSF_ListenerAnimator.Scream;
                if (_scream != null && brain != null) AudioSource.PlayClipAtPoint(_scream, head, 1f);
            }
            if (_ct > 4.3f && _ct < 5.0f && brain != null)
            {
                if (listenerAnim != null) listenerAnim.ForcedClip = TSF_ListenerAnimator.Run;
                Vector3 to = CamPos - brain.transform.position; to.y = 0f;
                if (to.magnitude > 2.5f) brain.CinematicMove(to.normalized * 6.5f * dt);
                brain.CinematicFace(CamPos);
            }
            if (!_slammed && _ct > 4.95f)
            {
                _slammed = true;
                if (doorSlam != null) _sfx.PlayOneShot(doorSlam, 1f);
                _heart.Stop();
            }
            if (!_engineOn && _ct > 5.4f)
            {
                _engineOn = true;
                if (engine != null) _sfx.PlayOneShot(engine, 0.9f);
            }
            if (!_banged && _ct > 6.2f)
            {
                _banged = true;
                if (truckBang != null) _sfx.PlayOneShot(truckBang, 1f);
                if (_scream != null) _muffled.PlayOneShot(_scream, 0.55f);
            }
            if (_ct < 5f) Heartbeat(dt, 0.4f, 0.95f);
            _alarm.volume = _ct < 5f ? _alarm.volume : Mathf.MoveTowards(_alarm.volume, 0f, dt * 0.25f);
        }

        // ------------------------------------------------------------------ screen

        private void EnsureGui()
        {
            if (_black != null) return;
            _black = new Texture2D(1, 1); _black.SetPixel(0, 0, Color.black); _black.Apply(); _black.hideFlags = HideFlags.HideAndDontSave;
            const int n = 128;
            _vignette = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f;
                    float r = Mathf.Sqrt(dx * dx + dy * dy) / 1.41f;
                    float a = Smooth((r - 0.35f) / 0.65f);
                    _vignette.SetPixel(x, y, new Color(0.45f, 0f, 0f, a));
                }
            _vignette.Apply();
            _title = new GUIStyle(GUI.skin.label) { fontSize = 64, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
        }

        private void OnGUI()
        {
            if (ending == null || !(_runStarted || _cine)) return;
            if (_cine && _ct > CinematicLength + 0.5f) return;
            EnsureGui();
            GUI.depth = -4000;
            Color prev = GUI.color;
            var full = new Rect(0f, 0f, Screen.width, Screen.height);

            if (!_cine || _ct < 4.95f)
            {
                float vig = 0.15f + 0.45f * _proximity + 0.25f * _beatFlash * _proximity;
                if (_cine) vig = 0.55f + 0.25f * _beatFlash;
                GUI.color = new Color(1f, 1f, 1f, Mathf.Clamp01(vig));
                GUI.DrawTexture(full, _vignette);
            }

            if (!_cine && _titleTime >= 0f && _titleTime < 3f)
            {
                float flash = 1f - Mathf.Clamp01(_titleTime / 0.9f);
                GUI.color = new Color(0.6f, 0f, 0f, 0.45f * flash);
                GUI.DrawTexture(full, Texture2D.whiteTexture);
                float a = Mathf.Clamp01(_titleTime / 0.25f) * (1f - Mathf.Clamp01((_titleTime - 2f) / 1f));
                GUI.color = new Color(0.85f, 0.1f, 0.08f, a);
                GUI.Label(new Rect(0f, Screen.height * 0.38f, Screen.width, 90f), "RUN", _title);
            }

            if (_cine)
            {
                float bars = Smooth(_ct / 1.2f) * Screen.height * 0.12f;
                GUI.color = Color.black;
                GUI.DrawTexture(new Rect(0f, 0f, Screen.width, bars), _black);
                GUI.DrawTexture(new Rect(0f, Screen.height - bars, Screen.width, bars), _black);
                if (_ct >= 4.95f) GUI.DrawTexture(full, _black);
            }
            GUI.color = prev;
        }

        private void OnDisable()
        {
            if (brain != null) brain.SpeedOverride = -1f;
            if (listenerAnim != null) listenerAnim.ForcedClip = null;
        }

        private void OnDestroy()
        {
            if (_black != null) Destroy(_black);
            if (_vignette != null) Destroy(_vignette);
        }
    }
}
