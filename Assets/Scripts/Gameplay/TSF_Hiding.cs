using TSF.Audio;
using TSF.Interaction;
using TSF.Player;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TSF.Gameplay
{
    /// <summary>
    /// Hiding. The camera tucks into the spot and you can only look around a little. The Listener cannot catch a hidden
    /// player, but it is never far from hearing one: while it is close your breathing is audible (hold SPACE to hold
    /// your breath, a few seconds at most), and running out of air makes you gasp. If it hears you from right beside
    /// your hiding place, it drags you out (the Listener's brain decides that). E leaves.
    /// </summary>
    [DefaultExecutionOrder(200)]
    public sealed class TSF_Hiding : MonoBehaviour
    {
        public static TSF_Hiding Instance { get; private set; }
        public static bool IsHidden => Instance != null && Instance._hidden;
        public static Vector3 HidePoint => Instance != null && Instance._spot != null ? Instance._spot.HidePoint : Vector3.zero;

        [SerializeField] private TSF_PlayerMotor motor;
        [SerializeField] private TSF_PlayerLook look;
        [SerializeField] private TSF_InteractionRaycaster raycaster;
        [SerializeField] private AudioClip breathLoop, release, gasp, heartbeat;
        [SerializeField] private float holdSeconds = 7f;
        [SerializeField] private float nearDistance = 7f;

        private bool _hidden, _leaving;
        private TSF_HidingSpot _spot;
        private float _t, _breath = 1f, _held, _lockout, _breathNoise, _beat, _hiddenTime;
        private Vector3 _camLocal, _fromWorld;
        private AudioSource _breathSrc, _oneShot;
        private Texture2D _vignette;
        private GUIStyle _hint;

        public float Breath => _breath;
        public bool HoldingBreath { get; private set; }

        public void Configure(TSF_PlayerMotor playerMotor, TSF_PlayerLook playerLook, TSF_InteractionRaycaster interaction,
            AudioClip breathClip, AudioClip releaseClip, AudioClip gaspClip, AudioClip heartClip)
        {
            motor = playerMotor; look = playerLook; raycaster = interaction;
            breathLoop = breathClip; release = releaseClip; gasp = gaspClip; heartbeat = heartClip;
        }

        private void Awake()
        {
            Instance = this;
            var holder = new GameObject("TSF_HidingAudio");
            holder.SetActive(false);
            holder.transform.SetParent(transform, false);
            _breathSrc = holder.AddComponent<AudioSource>();
            _breathSrc.playOnAwake = false; _breathSrc.loop = true; _breathSrc.spatialBlend = 0f; _breathSrc.volume = 0f;
            _oneShot = holder.AddComponent<AudioSource>();
            _oneShot.playOnAwake = false; _oneShot.spatialBlend = 0f;
            holder.SetActive(true);
        }

        private void OnDestroy() { if (Instance == this) Instance = null; if (_vignette != null) Destroy(_vignette); }

        private Transform Cam => look != null ? look.CameraTransform : null;

        public void Enter(TSF_HidingSpot spot)
        {
            if (_hidden || spot == null || Cam == null) return;
            _spot = spot; _hidden = true; _leaving = false; _t = 0f; _hiddenTime = 0f;
            _camLocal = Cam.localPosition; _fromWorld = Cam.position;
            if (motor != null) motor.enabled = false;
            if (raycaster != null) raycaster.enabled = false;
            if (look != null) look.SetOrientation(spot.FacingYaw, 10f);
            Emit(0.22f, 3f);
            if (breathLoop != null) { _breathSrc.clip = breathLoop; _breathSrc.Play(); }
        }

        public void Leave()
        {
            if (!_hidden || _leaving) return;
            _leaving = true; _t = 0f;
            Emit(0.22f, 3f);
        }

        /// <summary>Found: out at once, no animation.</summary>
        public void Expose()
        {
            if (!_hidden) return;
            Finish();
        }

        private void Finish()
        {
            _hidden = false; _leaving = false;
            if (Cam != null) Cam.localPosition = _camLocal;
            if (motor != null) motor.enabled = true;
            if (raycaster != null) raycaster.enabled = true;
            _breathSrc.Stop();
            HoldingBreath = false;
        }

        private void Emit(float loudness, float radius)
        {
            Vector3 at = _spot != null ? _spot.HidePoint : transform.position;
            var evt = new TSF_SoundEvent(at, loudness, radius, TSF_SoundCategory.Other, gameObject.GetEntityId().GetHashCode());
            TSF_SoundEventBus.Raise(in evt);
        }

        private void Update()
        {
            if (!_hidden || TSF_PauseMenu.IsPaused) return;
            float dt = Time.deltaTime;
            _hiddenTime += dt;
            Keyboard kb = Keyboard.current;
            if (!_leaving && _t >= 1f && kb != null && kb.eKey.wasPressedThisFrame && _hiddenTime > 0.6f) Leave();

            float d = TSF_Threat.DistanceTo(_spot.HidePoint);
            bool near = d < nearDistance;
            bool wantHold = kb != null && kb.spaceKey.isPressed && _lockout <= 0f && !_leaving;
            if (_lockout > 0f) _lockout -= dt;

            if (wantHold && _breath > 0f)
            {
                HoldingBreath = true;
                _held += dt;
                _breath -= dt / holdSeconds;
                if (_breath <= 0f)
                {
                    _breath = 0f; HoldingBreath = false; _lockout = 2.5f; _held = 0f;
                    if (gasp != null) _oneShot.PlayOneShot(gasp, 1f);
                    Emit(0.95f, 9f);                                     // it will hear that
                }
            }
            else
            {
                if (HoldingBreath && _held > 1.5f && release != null) { _oneShot.PlayOneShot(release, 0.7f); Emit(0.25f, 2.4f); }
                HoldingBreath = false; _held = 0f;
                _breath = Mathf.Min(1f, _breath + dt / 3.5f);
                if (near)
                {
                    _breathNoise -= dt;
                    if (_breathNoise <= 0f) { _breathNoise = 1.6f; Emit(0.3f, 3.2f); }   // audible only up close
                }
            }
            _breathSrc.volume = Mathf.MoveTowards(_breathSrc.volume, HoldingBreath ? 0f : (near ? 0.55f : 0.25f), dt * 2f);

            if (near && heartbeat != null)
            {
                _beat -= dt;
                if (_beat <= 0f) { _beat = Mathf.Lerp(0.45f, 1.0f, Mathf.Clamp01((d - 1.5f) / (nearDistance - 1.5f))); _oneShot.PlayOneShot(heartbeat, 0.8f); }
            }
        }

        private void LateUpdate()
        {
            if (!_hidden || Cam == null) return;
            float dt = Time.deltaTime;
            _t = Mathf.Min(1f, _t + dt / 0.45f);
            float k = _t * _t * (3f - 2f * _t);
            Vector3 home = transform.TransformPoint(_camLocal);
            if (_leaving)
            {
                Cam.position = Vector3.Lerp(_spot.HidePoint, home, k);
                if (_t >= 1f) Finish();
                return;
            }
            Cam.position = Vector3.Lerp(_fromWorld, _spot.HidePoint, k);
            if (look != null)
            {
                float yaw = Mathf.DeltaAngle(_spot.FacingYaw, look.transform.eulerAngles.y);
                float clampedYaw = _spot.FacingYaw + Mathf.Clamp(yaw, -70f, 70f);
                float pitch = Mathf.Clamp(look.PitchDegrees, -25f, 35f);
                if (Mathf.Abs(clampedYaw - look.transform.eulerAngles.y) > 0.01f || Mathf.Abs(pitch - look.PitchDegrees) > 0.01f)
                    look.SetOrientation(clampedYaw, pitch);
            }
        }

        private void OnGUI()
        {
            if (!_hidden || TSF_ScreenGate.HideGameUi) return;
            if (_vignette == null)
            {
                const int n = 64;
                _vignette = new Texture2D(n, n) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
                for (int y = 0; y < n; y++)
                    for (int x = 0; x < n; x++)
                    {
                        float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f;
                        float r = Mathf.Sqrt(dx * dx * 0.8f + dy * dy * 1.3f);
                        _vignette.SetPixel(x, y, new Color(0f, 0f, 0f, Mathf.Clamp01((r - 0.45f) / 0.6f)));
                    }
                _vignette.Apply();
            }
            var full = new Rect(0, 0, Screen.width, Screen.height);
            float air = 1f - _breath;
            GUI.color = new Color(1f, 1f, 1f, 0.85f + 0.15f * air);
            GUI.DrawTexture(full, _vignette);
            if (_spot.Slats)
            {
                for (int i = 0; i < 7; i++)
                {
                    float y = Screen.height * (i / 7f);
                    TSF_UIStyle.Fill(new Rect(0, y, Screen.width, Screen.height * 0.085f), new Color(0.02f, 0.015f, 0.01f, 0.92f));
                }
            }
            if (HoldingBreath) TSF_UIStyle.Fill(full, new Color(0f, 0f, 0f, 0.35f * air));
            GUI.color = Color.white;

            if (_hint == null) _hint = TSF_UIStyle.Make(TSF_UIStyle.Mono, TSF_UIStyle.Px(20), TSF_UIStyle.Ink, TextAnchor.MiddleCenter);
            float cx = Screen.width * 0.5f, by = Screen.height - TSF_UIStyle.Px(150);
            bool near = TSF_Threat.DistanceTo(_spot.HidePoint) < nearDistance;
            string line = near ? (_lockout > 0f ? "...catch your breath" : "Hold SPACE to hold your breath") : "E  leave";
            GUI.Label(new Rect(cx - 400f, by, 800f, TSF_UIStyle.Px(30)), line, _hint);
            if (near || _breath < 1f)
            {
                float w = TSF_UIStyle.Px(260), h = 6f;
                TSF_UIStyle.Fill(new Rect(cx - w * 0.5f, by + TSF_UIStyle.Px(36), w, h), new Color(1f, 1f, 1f, 0.15f));
                Color c = _breath < 0.3f ? TSF_UIStyle.Accent : TSF_UIStyle.Ink;
                TSF_UIStyle.Fill(new Rect(cx - w * 0.5f, by + TSF_UIStyle.Px(36), w * _breath, h), c);
            }
        }
    }
}
