using TSF.Interaction;
using UnityEngine;

namespace TSF.Gameplay
{
    /// <summary>A place to hide (under a desk or table, in the storage shed). E to hide; TSF_Hiding does the rest.</summary>
    public sealed class TSF_HidingSpot : TSF_Interactable
    {
        [SerializeField] private Vector3 hidePoint;          // world position of the eye while hidden
        [SerializeField] private float facingYaw;            // which way you look out
        [SerializeField] private string label = "Hide under the desk";
        [SerializeField] private bool slats;                 // looking out between boards (shed)

        public Vector3 HidePoint => hidePoint;
        public float FacingYaw => facingYaw;
        public bool Slats => slats;
        public override string PromptText => label;
        public override bool CanInteract => base.CanInteract && TSF_Hiding.Instance != null && !TSF_Hiding.IsHidden;

        public void Configure(Vector3 eye, float yaw, string prompt, bool boards)
        {
            hidePoint = eye; facingYaw = yaw; label = prompt; slats = boards;
            emitSoundOnInteract = false;
        }

        protected override bool ExecuteInteraction(TSF_InteractContext context)
        {
            if (TSF_Hiding.Instance != null) TSF_Hiding.Instance.Enter(this);
            return false;
        }
    }
}
