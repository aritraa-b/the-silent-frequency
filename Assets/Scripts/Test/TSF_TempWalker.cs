using TSF.Doors;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace TSF.Test
{
    /// <summary>
    /// TEMPORARY walk + door test controller for Unity U1/U1c.
    /// To be replaced by the real player/interaction system in milestone U2.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public sealed class TSF_TempWalker : MonoBehaviour
    {
        [SerializeField] private Transform cameraTransform;
        [SerializeField] private float walkSpeed = 3.5f;
        [SerializeField] private float sprintSpeed = 6.0f;
        [SerializeField] private float mouseSensitivity = 0.15f;
        [SerializeField] private float gravity = -9.81f;
        [SerializeField] private float interactRange = 2.0f;

        private CharacterController _controller;
        private float _verticalVelocity;
        private float _pitch;
        private bool _cursorLocked;
        private string _statusMessage = "";
        private float _statusTimer;

        private void Awake()
        {
            _controller = GetComponent<CharacterController>();
            if (cameraTransform == null)
            {
                var cam = GetComponentInChildren<Camera>();
                if (cam != null)
                {
                    cameraTransform = cam.transform;
                }
            }
        }

        private void OnEnable()
        {
            SetCursorLock(true);
        }

        private void OnDisable()
        {
            SetCursorLock(false);
        }

        private void Update()
        {
            if (_statusTimer > 0f)
            {
                _statusTimer -= Time.deltaTime;
                if (_statusTimer <= 0f)
                {
                    _statusMessage = "";
                }
            }

#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current;
            var mouse = Mouse.current;

            if (kb != null && kb.escapeKey.wasPressedThisFrame)
            {
                SetCursorLock(false);
            }
            if (mouse != null && mouse.leftButton.wasPressedThisFrame && !_cursorLocked)
            {
                SetCursorLock(true);
            }

            if (mouse != null && _cursorLocked && cameraTransform != null)
            {
                Vector2 delta = mouse.delta.ReadValue();
                transform.Rotate(Vector3.up, delta.x * mouseSensitivity, Space.Self);
                _pitch = Mathf.Clamp(_pitch - delta.y * mouseSensitivity, -85f, 85f);
                cameraTransform.localEulerAngles = new Vector3(_pitch, 0f, 0f);
            }

            if (kb != null && kb.eKey.wasPressedThisFrame)
            {
                TryInteractNearestDoor();
            }

            Vector2 moveInput = Vector2.zero;
            if (kb != null)
            {
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed) moveInput.y += 1f;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed) moveInput.y -= 1f;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) moveInput.x += 1f;
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) moveInput.x -= 1f;
            }
            if (moveInput.sqrMagnitude > 1f)
            {
                moveInput.Normalize();
            }

            float speed = (kb != null && kb.leftShiftKey.isPressed) ? sprintSpeed : walkSpeed;
            Vector3 horizontal = transform.TransformDirection(new Vector3(moveInput.x, 0f, moveInput.y)) * speed;

            if (_controller.isGrounded && _verticalVelocity < 0f)
            {
                _verticalVelocity = -2f;
            }
            else
            {
                _verticalVelocity += gravity * Time.deltaTime;
            }

            Vector3 velocity = horizontal + Vector3.up * _verticalVelocity;
            _controller.Move(velocity * Time.deltaTime);
#endif
        }

        private void TryInteractNearestDoor()
        {
            Vector3 probeOrigin = cameraTransform != null ? cameraTransform.position : transform.position + Vector3.up * 1.4f;
            TSF_Door nearest = null;
            float bestDist = float.MaxValue;

            foreach (TSF_Door door in FindObjectsByType<TSF_Door>())
            {
                Collider col = door.GetComponentInChildren<Collider>();
                Vector3 refPoint = col != null ? col.ClosestPoint(probeOrigin) : door.transform.position;
                float dist = Vector3.Distance(probeOrigin, refPoint);
                if (dist <= interactRange && dist < bestDist)
                {
                    bestDist = dist;
                    nearest = door;
                }
            }

            if (nearest == null)
            {
                return;
            }

            if (!nearest.IsOpen && nearest.IsLocked)
            {
                _statusMessage = "LOCKED";
                _statusTimer = 2.0f;
                return;
            }

            nearest.SetOpen(!nearest.IsOpen);
        }

        private void OnGUI()
        {
            var hintStyle = new GUIStyle(GUI.skin.box)
            {
                fontSize = 14,
                alignment = TextAnchor.UpperLeft,
            };
            GUI.Box(
                new Rect(14, 14, 560, 52),
                "TEMP TEST CONTROLS (replaced in U2):\n" +
                "WASD: Move | Shift: Sprint | Mouse: Look | E: Open/Close Door (2m) | Click: Lock Cursor | Esc: Release Cursor",
                hintStyle
            );

            if (!string.IsNullOrEmpty(_statusMessage))
            {
                var statusStyle = new GUIStyle(GUI.skin.box)
                {
                    fontSize = 24,
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleCenter,
                };
                statusStyle.normal.textColor = Color.red;
                GUI.Box(new Rect((Screen.width - 220f) * 0.5f, (Screen.height - 60f) * 0.5f, 220f, 60f), _statusMessage, statusStyle);
            }
        }

        private void SetCursorLock(bool locked)
        {
            _cursorLocked = locked;
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }
    }
}
