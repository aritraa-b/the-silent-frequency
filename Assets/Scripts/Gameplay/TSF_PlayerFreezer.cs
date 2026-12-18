using System.Collections.Generic;
using TSF.Interaction;
using TSF.Player;
using TSF.Radio;
using UnityEngine;

namespace TSF.Gameplay
{
    /// <summary>Switches the player's controls off (look, move, interact, flashlight) and back on.</summary>
    public sealed class TSF_PlayerFreezer
    {
        private readonly List<Behaviour> _frozen = new List<Behaviour>();

        public int FrozenCount => _frozen.Count;
        public bool IsFrozen => _frozen.Count > 0;

        public void Freeze()
        {
            if (IsFrozen) return;
            Collect(Object.FindObjectsByType<TSF_PlayerLook>());
            Collect(Object.FindObjectsByType<TSF_PlayerMotor>());
            Collect(Object.FindObjectsByType<TSF_InteractionRaycaster>());
            Collect(Object.FindObjectsByType<TSF_Flashlight>());
            Collect(Object.FindObjectsByType<TSF_CursorLock>());   // last: disabling it frees the mouse cursor
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        public void Unfreeze()
        {
            for (int i = _frozen.Count - 1; i >= 0; i--)
            {
                if (_frozen[i] != null) _frozen[i].enabled = true;   // the cursor lock re-captures the mouse
            }
            _frozen.Clear();
        }

        private void Collect<T>(T[] found) where T : Behaviour
        {
            foreach (T b in found)
            {
                if (b == null || !b.enabled) continue;
                b.enabled = false;
                _frozen.Add(b);
            }
        }
    }
}
