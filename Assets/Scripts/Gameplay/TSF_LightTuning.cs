using UnityEngine;

namespace TSF.Gameplay
{
    /// <summary>
    /// Runtime light fixes that must hold whether or not the scene was rebuilt: the control room desk lamp
    /// (a point light right above a pale desk) is toned down, and its glowing shade is dimmed so bloom does not
    /// blow out the desk. Called by TSF_PowerGrid before it remembers each light's "power on" intensity.
    /// </summary>
    public static class TSF_LightTuning
    {
        public const float DeskLampIntensity = 0.45f, DeskLampRange = 3.6f, DeskLampEmission = 0.2f;
        private static bool _shadeDone;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { _shadeDone = false; }

        public static void Tune(Light l)
        {
            if (l == null) return;
            if (l.name == "TSF_Light_RoomB_DeskLamp")
            {
                l.intensity = Mathf.Min(l.intensity, DeskLampIntensity);
                l.range = Mathf.Min(l.range, DeskLampRange);
                DimShade();
            }
        }

        private static void DimShade()
        {
            GameObject lamp = GameObject.Find("TSF_Prop_DeskLamp");
            if (lamp == null || _shadeDone) return;
            _shadeDone = true;
            foreach (Renderer r in lamp.GetComponentsInChildren<Renderer>(true))
            {
                Material[] mats = r.materials;     // instances: the shared asset is not changed
                foreach (Material m in mats)
                {
                    if (m == null || !m.HasProperty("_EmissionColor") || !m.IsKeywordEnabled("_EMISSION")) continue;
                    m.SetColor("_EmissionColor", m.GetColor("_EmissionColor") * DeskLampEmission);
                }
                r.materials = mats;
            }
        }
    }
}
