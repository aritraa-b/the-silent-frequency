using TSF.Player;
using UnityEngine;

namespace TSF.Gameplay
{
    /// <summary>A walk-in trigger at the exchange: switches the handheld's direction finder on the first time.</summary>
    [RequireComponent(typeof(BoxCollider))]
    public sealed class TSF_DFActivator : MonoBehaviour
    {
        private void Reset() { GetComponent<BoxCollider>().isTrigger = true; }

        private void OnTriggerEnter(Collider other)
        {
            if (other.GetComponentInParent<TSF_PlayerMotor>() == null) return;
            if (TSF_DirectionFinder.Instance != null) TSF_DirectionFinder.Instance.Activate();
        }
    }
}
