using UnityEngine;
using UnityEngine.InputSystem;

namespace TSF.Player
{
    /// <summary>
    /// Reads New Input System actions from Assets/Settings/TSF_PlayerInput.inputactions (map "Player")
    /// plus Escape/Left-Click device state for cursor locking.
    /// </summary>
    public sealed class TSF_InputSystemPlayerInput : MonoBehaviour, ITSFPlayerInput
    {
        [SerializeField] private InputActionAsset actionsAsset;
        [SerializeField] private string actionMapName = "Player";

        private InputActionMap _map;
        private InputAction _moveAction;
        private InputAction _lookAction;
        private InputAction _sprintAction;
        private InputAction _crouchAction;
        private InputAction _interactAction;

        public InputActionAsset ActionsAsset => actionsAsset;

        public Vector2 Move => _moveAction != null ? _moveAction.ReadValue<Vector2>() : Vector2.zero;
        public Vector2 Look => _lookAction != null ? _lookAction.ReadValue<Vector2>() : Vector2.zero;
        public bool SprintHeld => _sprintAction != null && _sprintAction.IsPressed();
        public bool CrouchHeld => _crouchAction != null && _crouchAction.IsPressed();
        public bool EscapePressed => Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame;
        public bool LeftClickPressed => Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;
        public bool InteractPressed => _interactAction != null && _interactAction.WasPressedThisFrame();

        public void AssignActionsAsset(InputActionAsset asset)
        {
            actionsAsset = asset;
            BindActions();
            if (isActiveAndEnabled) _map?.Enable();
        }

        private void Awake()
        {
            BindActions();
        }

        private void OnEnable()
        {
            if (_map == null) BindActions();
            _map?.Enable();
        }

        private void OnDisable()
        {
            _map?.Disable();
        }

        private void BindActions()
        {
            if (actionsAsset == null)
            {
                _map = null;
                _moveAction = null;
                _lookAction = null;
                _sprintAction = null;
                _crouchAction = null;
                _interactAction = null;
                return;
            }
            _map = actionsAsset.FindActionMap(actionMapName, throwIfNotFound: false);
            if (_map != null)
            {
                _moveAction = _map.FindAction("Move", throwIfNotFound: false);
                _lookAction = _map.FindAction("Look", throwIfNotFound: false);
                _sprintAction = _map.FindAction("Sprint", throwIfNotFound: false);
                _crouchAction = _map.FindAction("Crouch", throwIfNotFound: false);
                _interactAction = _map.FindAction("Interact", throwIfNotFound: false);
            }
        }
    }
}
