using UnityEngine;

namespace TSF.Player
{
    /// <summary>
    /// First-person look controller: applies yaw around root Y (0..360 wrap) and pitch around
    /// child camera local X clamped within [-maxPitchDeg, +maxPitchDeg].
    /// </summary>
    public sealed class TSF_PlayerLook : MonoBehaviour
    {
        [SerializeField] private Transform cameraTransform;
        [SerializeField] private float sensitivity = 0.15f;
        [SerializeField] private bool invertY = false;
        [SerializeField] private float maxPitchDegrees = 85f;
        [SerializeField] private bool requireLockedCursor = true;

        private ITSFPlayerInput _input;
        private TSF_CursorLock _cursorLock;
        private float _yaw;
        private float _pitch;

        public float Sensitivity
        {
            get => sensitivity;
            set => sensitivity = Mathf.Max(0.001f, value);
        }

        public bool InvertY
        {
            get => invertY;
            set => invertY = value;
        }

        public float MaxPitchDegrees => maxPitchDegrees;
        public float YawDegrees => _yaw;
        public float PitchDegrees => _pitch;
        public Transform CameraTransform => cameraTransform;

        public void SetInputProvider(ITSFPlayerInput input) => _input = input;
        public void SetCameraTransform(Transform camT) => cameraTransform = camT;

        public void SetOrientation(float yawDeg, float pitchDeg)
        {
            _yaw = Mathf.Repeat(yawDeg, 360f);
            _pitch = Mathf.Clamp(pitchDeg, -maxPitchDegrees, maxPitchDegrees);
            ApplyRotation();
        }

        private void Awake()
        {
            if (cameraTransform == null)
            {
                var cam = GetComponentInChildren<Camera>();
                if (cam != null) cameraTransform = cam.transform;
            }
            if (_input == null) _input = GetComponent<ITSFPlayerInput>();
            _cursorLock = GetComponent<TSF_CursorLock>();
            _yaw = Mathf.Repeat(transform.eulerAngles.y, 360f);
            if (cameraTransform != null)
            {
                float x = cameraTransform.localEulerAngles.x;
                if (x > 180f) x -= 360f;
                _pitch = Mathf.Clamp(x, -maxPitchDegrees, maxPitchDegrees);
            }
        }

        private void Update()
        {
            Step();
        }

        public void Step()
        {
            if (_input == null) _input = GetComponent<ITSFPlayerInput>();
            if (_cursorLock == null) _cursorLock = GetComponent<TSF_CursorLock>();
            if (_input == null) return;

            if (requireLockedCursor && _cursorLock != null && !_cursorLock.IsLocked)
                return;

            Vector2 delta = _input.Look;
            if (delta.sqrMagnitude <= 1e-8f) return;

            _yaw = Mathf.Repeat(_yaw + delta.x * sensitivity, 360f);
            float ySign = invertY ? 1f : -1f;
            _pitch = Mathf.Clamp(_pitch + delta.y * sensitivity * ySign, -maxPitchDegrees, maxPitchDegrees);
            ApplyRotation();
        }

        private void ApplyRotation()
        {
            transform.rotation = Quaternion.Euler(0f, _yaw, 0f);
            if (cameraTransform != null)
            {
                cameraTransform.localRotation = Quaternion.Euler(_pitch, 0f, 0f);
            }
        }
    }
}
