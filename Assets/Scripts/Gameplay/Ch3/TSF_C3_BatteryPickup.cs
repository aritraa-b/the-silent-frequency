using TSF.Interaction;
using UnityEngine;

namespace TSF.Gameplay
{
    /// <summary>A spare flashlight battery lying somewhere in the site.</summary>
    public sealed class TSF_C3_BatteryPickup : TSF_Interactable
    {
        [SerializeField] private float amount = 0.5f;
        private bool _taken;

        public override string PromptText => "Take the battery";
        public override bool CanInteract => isActiveAndEnabled && !_taken;

        protected override bool ExecuteInteraction(TSF_InteractContext context)
        {
            _taken = true;
            if (TSF_C3_Battery.Instance != null) TSF_C3_Battery.Instance.Add(amount);
            var hud = FindAnyObjectByType<TSF_GameHud>();
            if (hud != null) hud.ShowMessage("A spare battery. The flashlight is good for a while longer.", 3f);
            gameObject.SetActive(false);
            return true;
        }
    }
}
