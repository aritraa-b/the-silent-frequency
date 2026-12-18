using UnityEngine;

namespace TSF.Player
{
    /// <summary>
    /// Abstraction over player locomotion, camera look, and cursor lock inputs so runtime
    /// hardware InputSystem and deterministic PlayMode tests share one code path.
    /// </summary>
    public interface ITSFPlayerInput
    {
        Vector2 Move { get; }
        Vector2 Look { get; }
        bool SprintHeld { get; }
        bool CrouchHeld { get; }
        bool EscapePressed { get; }
        bool LeftClickPressed { get; }
        bool InteractPressed { get; }
    }
}
