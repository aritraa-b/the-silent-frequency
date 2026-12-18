using UnityEngine;
using UnityEngine.InputSystem;

namespace TSF.Gameplay
{
    /// <summary>
    /// A simple flashlight on the player camera: press F to toggle. A spot light is created under
    /// this object on first use. It makes no noise and never runs out (for now).
    /// </summary>
    public sealed class TSF_Flashlight : MonoBehaviour
    {
        [SerializeField] private float range = 14f;
        [SerializeField, Range(10f, 120f)] private float spotAngle = 55f;
        [SerializeField] private float intensity = 3.5f;
        [SerializeField] private Color color = new Color(1f, 0.95f, 0.85f, 1f);

        private Light _light;

        public bool IsOn => _light != null && _light.enabled;
        public Light LightSource
        {
            get
            {
                EnsureLight();
                return _light;
            }
        }

        private void Awake()
        {
            EnsureLight();
        }

        private void EnsureLight()
        {
            if (_light != null) return;

            var go = new GameObject("TSF_FlashlightLight");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0.12f, -0.1f, 0.1f);
            go.transform.localRotation = Quaternion.identity;

            _light = go.AddComponent<Light>();
            _light.type = LightType.Spot;
            _light.range = range;
            _light.spotAngle = spotAngle;
            _light.innerSpotAngle = spotAngle * 0.6f;
            _light.intensity = intensity;
            _light.color = color;
            _light.shadows = LightShadows.None;
            _light.enabled = false;
        }

        public void SetOn(bool on)
        {
            EnsureLight();
            _light.enabled = on;
        }

        public void Toggle()
        {
            SetOn(!IsOn);
        }

        private void Update()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard != null && keyboard.fKey.wasPressedThisFrame) Toggle();
        }
    }
}
