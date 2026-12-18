using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace TSF.Gameplay
{
    /// <summary>
    /// Controls how dark the night is. Outdoors the ambient light is cut to "outdoorScale" (a dark
    /// night). While the player is inside the building with main power off it is cut further to
    /// "unpoweredScale". Listed "dimmed lights" follow the same idea: the moon is dimmed outdoors,
    /// and dimmed much more inside the dead station (it would otherwise leak in through the windows);
    /// the porch light (no shadows, so it shines through walls) is dimmed whenever the player is
    /// inside. Everything eases between states, and the originals are restored when disabled.
    /// </summary>
    public sealed class TSF_InteriorAmbient : MonoBehaviour
    {
        /// <summary>A light that is dimmed outdoors and/or while the player is inside the building.</summary>
        [Serializable]
        public struct DimmedLight
        {
            public Light light;
            [Tooltip("Intensity multiplier while the player is inside (and powered off, if the box below is ticked).")]
            [Range(0f, 1f)] public float insideScale;
            [Tooltip("True: only dimmed inside while power is off. False: dimmed whenever the player is inside.")]
            public bool onlyWhenUnpowered;
            [Tooltip("Intensity multiplier while the player is outdoors (1 = unchanged).")]
            [Range(0f, 1f)] public float outsideScale;

            public DimmedLight(Light light, float insideScale, bool onlyWhenUnpowered, float outsideScale = 1f)
            {
                this.light = light;
                this.insideScale = insideScale;
                this.onlyWhenUnpowered = onlyWhenUnpowered;
                this.outsideScale = outsideScale;
            }
        }

        [SerializeField] private TSF_StationInterior interior;
        [SerializeField] private TSF_PowerGrid grid;
        [Tooltip("Ambient light colour multiplier outdoors, and indoors while powered (lower = darker night).")]
        [SerializeField, Range(0.05f, 1f)] private float outdoorScale = 0.5f;
        [Tooltip("Ambient light colour multiplier while inside with no power (lower = darker).")]
        [SerializeField, Range(0.05f, 1f)] private float unpoweredScale = 0.2f;
        [SerializeField] private DimmedLight[] dimmedLights = new DimmedLight[0];
        [SerializeField] private float transitionSeconds = 0.8f;

        private bool _captured;
        private bool _applied;
        private Color _sky, _equator, _ground, _flat;
        private AmbientMode _mode;
        private float[] _baseIntensity = new float[0];
        private float _dark;      // 0..1: how far into the unpowered-and-inside state
        private float _inside;    // 0..1: how far inside the building
        private float _scale = 1f;

        public float CurrentScale => _scale;
        public float OutdoorScale => outdoorScale;
        public float UnpoweredScale => unpoweredScale;
        public int DimmedLightCount => dimmedLights.Length;

        public static float TargetScale(bool inside, bool powered, float scaleWhenDark, float scaleOtherwise = 1f)
        {
            return (inside && !powered) ? scaleWhenDark : scaleOtherwise;
        }

        public void Configure(TSF_StationInterior stationInterior, TSF_PowerGrid powerGrid)
        {
            interior = stationInterior;
            grid = powerGrid;
        }

        /// <summary>Replace the list of dimmed lights.</summary>
        public void SetDimmedLights(DimmedLight[] lights)
        {
            RestoreLights();
            dimmedLights = lights ?? new DimmedLight[0];
            if (_captured) CaptureLights();
            _applied = false;
        }

        private void OnEnable()
        {
            Capture();
        }

        private void OnDisable()
        {
            Restore();
        }

        private void Update()
        {
            Evaluate(Time.deltaTime);
        }

        /// <summary>The intensity multiplier now applied to the dimmed light at this index.</summary>
        public float LightScale(int index)
        {
            if (index < 0 || index >= dimmedLights.Length) return 1f;
            DimmedLight d = dimmedLights[index];
            float blend = d.onlyWhenUnpowered ? _dark : _inside;
            return Mathf.Lerp(d.outsideScale, d.insideScale, blend);
        }

        /// <summary>Move toward the target state (public so tests can drive time).</summary>
        public void Evaluate(float deltaTime)
        {
            Capture();

            bool inside = interior != null && interior.IsInside;
            bool powered = grid != null && grid.MainPower;
            float step = deltaTime / Mathf.Max(0.01f, transitionSeconds);

            float darkBefore = _dark;
            float insideBefore = _inside;
            _dark = Mathf.MoveTowards(_dark, (inside && !powered) ? 1f : 0f, step);
            _inside = Mathf.MoveTowards(_inside, inside ? 1f : 0f, step);
            if (_applied && _dark == darkBefore && _inside == insideBefore) return;
            _applied = true;

            _scale = Mathf.Lerp(outdoorScale, unpoweredScale, _dark);
            ApplyAmbient(_scale);
            ApplyLights();
        }

        private void Capture()
        {
            if (_captured) return;
            _mode = RenderSettings.ambientMode;
            _sky = RenderSettings.ambientSkyColor;
            _equator = RenderSettings.ambientEquatorColor;
            _ground = RenderSettings.ambientGroundColor;
            _flat = RenderSettings.ambientLight;
            _captured = true;
            CaptureLights();
        }

        private void CaptureLights()
        {
            _baseIntensity = new float[dimmedLights.Length];
            for (int i = 0; i < dimmedLights.Length; i++)
            {
                if (dimmedLights[i].light != null) _baseIntensity[i] = dimmedLights[i].light.intensity;
            }
        }

        private void Restore()
        {
            if (!_captured) return;
            ApplyAmbient(1f);
            RestoreLights();
            _scale = 1f;
            _dark = 0f;
            _inside = 0f;
            _applied = false;
            _captured = false;
        }

        private void RestoreLights()
        {
            for (int i = 0; i < dimmedLights.Length && i < _baseIntensity.Length; i++)
            {
                if (dimmedLights[i].light != null) dimmedLights[i].light.intensity = _baseIntensity[i];
            }
        }

        private void ApplyLights()
        {
            for (int i = 0; i < dimmedLights.Length && i < _baseIntensity.Length; i++)
            {
                if (dimmedLights[i].light == null) continue;
                dimmedLights[i].light.intensity = _baseIntensity[i] * LightScale(i);
            }
        }

        private void ApplyAmbient(float scale)
        {
            if (_mode == AmbientMode.Trilight)
            {
                RenderSettings.ambientSkyColor = Scaled(_sky, scale);
                RenderSettings.ambientEquatorColor = Scaled(_equator, scale);
                RenderSettings.ambientGroundColor = Scaled(_ground, scale);
            }
            else if (_mode == AmbientMode.Flat)
            {
                RenderSettings.ambientLight = Scaled(_flat, scale);
            }
            else
            {
                return;
            }

            DynamicGI.UpdateEnvironment();   // make sure the ambient probe follows the colour change
        }

        private static Color Scaled(Color c, float scale)
        {
            return new Color(c.r * scale, c.g * scale, c.b * scale, c.a);
        }
    }
}
