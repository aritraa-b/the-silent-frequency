using TSF.Interaction;
using UnityEngine;

namespace TSF.Gameplay
{
    /// <summary>
    /// The fuse box. With a spare fuse in the inventory, E seats it (and the power grid is told);
    /// without one it says the slot is empty.
    /// </summary>
    public sealed class TSF_FuseSocket : TSF_Interactable
    {
        [SerializeField] private TSF_Inventory inventory;
        [SerializeField] private TSF_PowerGrid grid;
        [SerializeField] private TSF_GameHud hud;
        [SerializeField] private string fuseItemId = "fuse";
        [SerializeField] private TSF_FuseBoxLid lid;

        /// <summary>True once the fuse is in (the arms play the insert animation the moment this turns on).</summary>
        public bool FuseSeated => grid != null && grid.FuseInstalled;

        public TSF_FuseBoxLid Lid => lid;

        /// <summary>The animated cover (optional).</summary>
        public void SetLid(TSF_FuseBoxLid fuseBoxLid)
        {
            lid = fuseBoxLid;
        }

        public void Configure(TSF_Inventory inventoryRef, TSF_PowerGrid gridRef, TSF_GameHud hudRef)
        {
            inventory = inventoryRef;
            grid = gridRef;
            hud = hudRef;
        }

        public override string PromptText
        {
            get
            {
                if (grid != null && grid.FuseInstalled) return "Fuse Box";
                if (inventory != null && inventory.Has(fuseItemId)) return "Install Fuse";
                return "Inspect Fuse Box";
            }
        }

        protected override bool ExecuteInteraction(TSF_InteractContext context)
        {
            if (grid == null) return false;

            if (grid.FuseInstalled)
            {
                if (hud != null) hud.ShowMessage("The fuse is seated.");
                return false;
            }

            if (inventory != null && inventory.Remove(fuseItemId))
            {
                grid.InstallFuse();
                if (lid != null) lid.PlayInsert();
                return true;   // seating a fuse makes a small noise
            }

            if (lid != null) lid.PlayInspect();
            if (hud != null) hud.ShowMessage("The fuse slot is empty. You need a spare fuse.");
            return false;
        }
    }
}
