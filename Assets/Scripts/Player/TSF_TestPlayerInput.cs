using UnityEngine;

namespace TSF.Player
{
    /// <summary>
    /// Deterministic test implementation of ITSFPlayerInput driven directly from PlayMode tests.
    /// </summary>
    public sealed class TSF_TestPlayerInput : ITSFPlayerInput
    {
        public Vector2 Move { get; set; }
        public Vector2 Look { get; set; }
        public bool SprintHeld { get; set; }
        public bool CrouchHeld { get; set; }
        public bool EscapePressed { get; set; }
        public bool LeftClickPressed { get; set; }
        public bool InteractPressed { get; set; }

        public void ResetAll()
        {
            Move = Vector2.zero;
            Look = Vector2.zero;
            SprintHeld = false;
            CrouchHeld = false;
            EscapePressed = false;
            LeftClickPressed = false;
            InteractPressed = false;
        }
    }
}
