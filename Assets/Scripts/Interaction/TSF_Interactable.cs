using TSF.Audio;
using UnityEngine;

namespace TSF.Interaction
{
    /// <summary>
    /// Base MonoBehaviour for interactables that publish a TSF_SoundEvent to TSF_SoundEventBus.
    /// </summary>
    public abstract class TSF_Interactable : MonoBehaviour, ITSFInteractable
    {
        [Header("Acoustic Event")]
        [SerializeField] protected bool emitSoundOnInteract = true;
        [SerializeField] protected TSF_SoundCategory soundCategory = TSF_SoundCategory.Object;
        [SerializeField, Range(0f, 1f)] protected float soundLoudness = 0.2f;
        [SerializeField] protected float soundRadius = 3.0f;

        public abstract string PromptText { get; }
        public virtual bool CanInteract => isActiveAndEnabled;
        public Transform InteractionTransform => transform;

        public void ConfigureSound(bool emit, TSF_SoundCategory category, float loudness, float radius)
        {
            emitSoundOnInteract = emit;
            soundCategory = category;
            soundLoudness = Mathf.Clamp01(loudness);
            soundRadius = Mathf.Max(0f, radius);
        }

        public void Interact(TSF_InteractContext context)
        {
            if (!CanInteract) return;
            if (ExecuteInteraction(context) && emitSoundOnInteract)
            {
                EmitConfiguredSound();
            }
        }

        /// <summary>
        /// Perform target-specific interaction; return true to emit the default configured sound.
        /// </summary>
        protected abstract bool ExecuteInteraction(TSF_InteractContext context);

        protected void EmitConfiguredSound()
        {
            EmitSound(soundCategory, soundLoudness, soundRadius, transform.position);
        }

        protected void EmitSound(TSF_SoundCategory category, float loudness, float radius, Vector3 worldPos)
        {
            var evt = new TSF_SoundEvent(
                worldPos,
                loudness,
                radius,
                category,
                gameObject.GetEntityId().GetHashCode());
            TSF_SoundEventBus.Raise(in evt);
        }
    }
}
