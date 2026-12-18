using UnityEngine;

namespace TSF.Gameplay
{
    /// <summary>
    /// Keeps standing floodwater alive: slides its two ripple layers (the normal map and the finer detail normal map)
    /// slowly in different directions, so the surface shimmers and the lamp glints crawl across it instead of sitting
    /// on a flat sheet. Works on a per-renderer copy of the material, so the asset on disk never changes in Play mode.
    /// </summary>
    [RequireComponent(typeof(Renderer))]
    public sealed class TSF_WaterSurface : MonoBehaviour
    {
        [SerializeField] private float speed = 1f;
        [SerializeField] private Vector2 driftA = new Vector2(0.011f, 0.007f);
        [SerializeField] private Vector2 driftB = new Vector2(-0.017f, 0.023f);

        private Material _mat;
        private static readonly int BaseMap = Shader.PropertyToID("_BaseMap");
        private static readonly int DetailMap = Shader.PropertyToID("_DetailAlbedoMap");

        public void Configure(float flowSpeed) { speed = flowSpeed; }

        private void Start()
        {
            var r = GetComponent<Renderer>();
            if (r != null) _mat = r.material;
        }

        private void Update()
        {
            if (_mat == null) return;
            float t = Time.time * speed;
            _mat.SetTextureOffset(BaseMap, driftA * t);       // URP Lit's normal map shares the base map's tiling/offset
            _mat.SetTextureOffset(DetailMap, driftB * t);     // the detail normal map uses the detail map's tiling/offset
        }

        private void OnDestroy()
        {
            if (_mat != null) Destroy(_mat);
        }
    }
}
