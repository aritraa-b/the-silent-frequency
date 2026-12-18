using System;
using UnityEngine;

namespace TSF.Doors
{
    /// <summary>
    /// Hinged door controller rotating a hinge pivot smoothly between closedAngle and openAngle.
    /// Contains no player input handling; driven externally by interaction or test scripts.
    /// </summary>
    public sealed class TSF_Door : MonoBehaviour
    {
        [SerializeField] private Transform hingePivot;
        [SerializeField] private float closedAngle = 0f;
        [SerializeField] private float openAngle = 90f;
        [SerializeField] private float openSpeed = 180f;
        [SerializeField] private bool isLocked = false;

        private float _currentAngle;
        private float _targetAngle;
        private bool _isMoving;

        public bool IsOpen { get; private set; }
        public bool IsLocked => isLocked;
        public float ClosedAngle => closedAngle;
        public float OpenAngle => openAngle;
        public Transform HingePivot => hingePivot != null ? hingePivot : transform;

        public event Action OnOpened;
        public event Action OnClosed;

        private void Awake()
        {
            if (hingePivot == null)
            {
                hingePivot = transform;
            }
            _currentAngle = closedAngle;
            _targetAngle = closedAngle;
            ApplyAngle(_currentAngle);
        }

        private void Update()
        {
            if (!_isMoving)
            {
                return;
            }

            _currentAngle = Mathf.MoveTowards(_currentAngle, _targetAngle, openSpeed * Time.deltaTime);
            ApplyAngle(_currentAngle);

            if (Mathf.Abs(_currentAngle - _targetAngle) <= 0.01f)
            {
                _currentAngle = _targetAngle;
                ApplyAngle(_currentAngle);
                _isMoving = false;
                if (IsOpen)
                {
                    OnOpened?.Invoke();
                }
                else
                {
                    OnClosed?.Invoke();
                }
            }
        }

        public bool SetOpen(bool open)
        {
            return SetOpen(open, instant: false);
        }

        public bool SetOpen(bool open, bool instant)
        {
            if (open && isLocked)
            {
                return false;
            }

            IsOpen = open;
            _targetAngle = open ? openAngle : closedAngle;

            if (instant)
            {
                _currentAngle = _targetAngle;
                _isMoving = false;
                ApplyAngle(_currentAngle);
                Physics.SyncTransforms();
                if (IsOpen)
                {
                    OnOpened?.Invoke();
                }
                else
                {
                    OnClosed?.Invoke();
                }
            }
            else
            {
                _isMoving = true;
            }

            return true;
        }

        public void Configure(Transform pivot, float closedAng, float openAng, bool locked, float speed = 180f)
        {
            hingePivot = pivot;
            closedAngle = closedAng;
            openAngle = openAng;
            isLocked = locked;
            openSpeed = speed;
            IsOpen = false;
            _currentAngle = closedAng;
            _targetAngle = closedAng;
            _isMoving = false;
            ApplyAngle(_currentAngle);
        }

        private void ApplyAngle(float angle)
        {
            Transform target = hingePivot != null ? hingePivot : transform;
            Vector3 euler = target.localEulerAngles;
            euler.x = 0f;
            euler.y = angle;
            euler.z = 0f;
            target.localEulerAngles = euler;
        }
    }
}
