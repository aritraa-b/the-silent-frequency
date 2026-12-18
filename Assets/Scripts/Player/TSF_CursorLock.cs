using UnityEngine;

namespace TSF.Player
{
    /// <summary>
    /// Manages cursor lock/visibility: Esc releases, left-click recaptures.
    /// Driven through ITSFPlayerInput so tests can verify transitions deterministically.
    /// </summary>
    public sealed class TSF_CursorLock : MonoBehaviour
    {
        [SerializeField] private bool lockOnEnable = true;

        private ITSFPlayerInput _input;

        public bool IsLocked { get; private set; }

        public void SetInputProvider(ITSFPlayerInput input)
        {
            _input = input;
        }

        private void Awake()
        {
            if (_input == null)
            {
                _input = GetComponent<ITSFPlayerInput>();
            }
        }

        private void OnEnable()
        {
            SetLocked(lockOnEnable);
        }

        private void OnDisable()
        {
            SetLocked(false);
        }

        private void Update()
        {
            Step();
        }

        public void Step()
        {
            if (_input == null) _input = GetComponent<ITSFPlayerInput>();
            if (_input == null) return;

            if (_input.EscapePressed)
            {
                SetLocked(false);
            }
            else if (_input.LeftClickPressed && !IsLocked)
            {
                SetLocked(true);
            }
        }

        public void SetLocked(bool locked)
        {
            IsLocked = locked;
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }
    }
}
