using System;
using TSF.Player;
using UnityEngine;

namespace TSF.Gameplay
{
    /// <summary>Chapter 3: a walk-in trigger that tells the story director the player reached a place (once).</summary>
    [RequireComponent(typeof(BoxCollider))]
    public sealed class TSF_C3_Zone : MonoBehaviour
    {
        [SerializeField] private string zoneId = "";
        public static event Action<string> Entered;
        private bool _done;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { Entered = null; }

        public void Configure(string id) { zoneId = id; }

        private void OnTriggerEnter(Collider other)
        {
            if (_done || other.GetComponentInParent<TSF_PlayerMotor>() == null) return;
            _done = true;
            Entered?.Invoke(zoneId);
        }
    }
}
