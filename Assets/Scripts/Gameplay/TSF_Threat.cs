using UnityEngine;

namespace TSF.Gameplay
{
    /// <summary>Where the Listener is, for systems that react to it (hiding, the radio detector). Set by its brain.</summary>
    public static class TSF_Threat
    {
        public static Vector3 Position;
        public static bool Active;

        public static void Report(Vector3 position, bool active) { Position = position; Active = active; }

        public static float DistanceTo(Vector3 p) => Active ? Vector3.Distance(Position, p) : float.PositiveInfinity;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { Active = false; }
    }
}
