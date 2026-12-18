using UnityEngine;

namespace TSF.Interaction
{
    /// <summary>
    /// Pure metadata marker populated from tsf_roomb_markers.json for Room B interactables.
    /// Holds no behaviour or input handling (interaction system arrives in U2).
    /// </summary>
    public sealed class TSF_InteractMarker : MonoBehaviour
    {
        public string action;
        public string requiredState;
        public string noiseLevel;
        public string promptText;
    }
}
