using System;
using TSF.Audio;
using UnityEngine;

namespace TSF.Interaction
{
    /// <summary>
    /// Concrete single-action interactable for props without bespoke motion (e.g. TSF_Prop_FuseBox).
    /// </summary>
    public sealed class TSF_SimpleInteractable : TSF_Interactable
    {
        [SerializeField] private string promptLabel = "Inspect";

        public event Action OnActivated;

        public override string PromptText => promptLabel;

        public void Configure(string prompt, TSF_SoundCategory category, float loudness, float radius)
        {
            promptLabel = prompt;
            ConfigureSound(true, category, loudness, radius);
        }

        protected override bool ExecuteInteraction(TSF_InteractContext context)
        {
            OnActivated?.Invoke();
            return true;
        }
    }
}
