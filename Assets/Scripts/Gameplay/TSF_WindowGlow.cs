using UnityEngine;

namespace TSF.Gameplay
{
    /// <summary>
    /// The station windows follow the power: dim night glass while the station is dark, warm glowing glass once main
    /// power is back, and dark again when the ending kills the grid.
    /// </summary>
    public sealed class TSF_WindowGlow : MonoBehaviour
    {
        [SerializeField] private TSF_PowerGrid grid;
        [SerializeField] private Renderer[] windows = new Renderer[0];
        [SerializeField] private Material offMaterial;
        [SerializeField] private Material onMaterial;

        private bool _lit;
        private bool _initialised;

        public bool Lit => _lit;

        public void Configure(TSF_PowerGrid powerGrid, Renderer[] windowRenderers, Material off, Material on)
        {
            grid = powerGrid; windows = windowRenderers ?? new Renderer[0]; offMaterial = off; onMaterial = on;
        }

        private void Update()
        {
            bool lit = grid != null && grid.MainPower && !grid.IsDead;
            if (_initialised && lit == _lit) return;
            _initialised = true;
            _lit = lit;
            Material m = lit ? onMaterial : offMaterial;
            if (m == null) return;
            foreach (Renderer r in windows)
            {
                if (r == null) continue;
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                    if (mats[i] == offMaterial || mats[i] == onMaterial) mats[i] = m;
                r.sharedMaterials = mats;
            }
        }
    }
}
