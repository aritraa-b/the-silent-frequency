using UnityEngine;

namespace TSF.Interaction
{
    /// <summary>
    /// Context passed when a player or test harness activates an interactable.
    /// </summary>
    public readonly struct TSF_InteractContext
    {
        public readonly GameObject Interactor;
        public readonly bool ReverseModifierHeld;

        public TSF_InteractContext(GameObject interactor, bool reverseModifierHeld = false)
        {
            Interactor = interactor;
            ReverseModifierHeld = reverseModifierHeld;
        }
    }

    /// <summary>
    /// Contract implemented by all world objects focusable and usable by TSF_InteractionRaycaster.
    /// </summary>
    public interface ITSFInteractable
    {
        string PromptText { get; }
        bool CanInteract { get; }
        Transform InteractionTransform { get; }
        void Interact(TSF_InteractContext context);
    }
}
