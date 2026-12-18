using TSF.Interaction;
using UnityEngine;

namespace TSF.Gameplay
{
    /// <summary>An item lying in the world: E picks it up into the inventory and hides it.</summary>
    public sealed class TSF_PickupItem : TSF_Interactable
    {
        [SerializeField] private string itemId = "fuse";
        [SerializeField] private string displayName = "Spare Fuse";
        [SerializeField] private TSF_Inventory inventory;
        [SerializeField] private TSF_GameHud hud;

        public string ItemId => itemId;
        public string DisplayName => displayName;

        public override string PromptText => "Take " + displayName;

        public void Configure(TSF_Inventory inventoryRef, TSF_GameHud hudRef, string id, string displayLabel)
        {
            inventory = inventoryRef;
            hud = hudRef;
            itemId = id;
            displayName = displayLabel;
        }

        protected override bool ExecuteInteraction(TSF_InteractContext context)
        {
            if (inventory == null || !inventory.Add(itemId)) return false;

            if (hud != null) hud.ShowMessage("Picked up: " + displayName);
            gameObject.SetActive(false);
            return true;
        }
    }
}
