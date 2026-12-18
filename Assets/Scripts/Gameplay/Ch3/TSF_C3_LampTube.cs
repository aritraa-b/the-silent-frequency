using UnityEngine;

namespace TSF.Gameplay
{
    /// <summary>Chapter 3: a strip lamp's glowing tube, lit only while its light is on (the bunker's breakers switch them).</summary>
    public sealed class TSF_C3_LampTube : MonoBehaviour
    {
        [SerializeField] private Light source;
        private Renderer _r;

        public void Configure(Light light) { source = light; }

        private void Awake() { _r = GetComponent<Renderer>(); }

        private void LateUpdate()
        {
            bool on = source != null && source.enabled;
            if (_r != null && _r.enabled != on) _r.enabled = on;
        }
    }
}
