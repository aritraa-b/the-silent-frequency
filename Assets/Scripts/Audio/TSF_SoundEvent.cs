using UnityEngine;

namespace TSF.Audio
{
    public enum TSF_SoundCategory
    {
        Footstep = 0,
        Door = 1,
        Object = 2,
        Radio = 3,
        Other = 4,
    }

    /// <summary>
    /// Immutable acoustic stimulus emitted by gameplay actions (footsteps, doors, props, radio)
    /// for consumption by AI listeners and telemetry without per-event heap allocations.
    /// </summary>
    public readonly struct TSF_SoundEvent
    {
        public readonly Vector3 WorldPosition;
        public readonly float Loudness;
        public readonly float Radius;
        public readonly TSF_SoundCategory Category;
        public readonly int SourceObjectId;

        public TSF_SoundEvent(
            Vector3 worldPosition,
            float loudness,
            float radius,
            TSF_SoundCategory category,
            int sourceObjectId = 0)
        {
            WorldPosition = worldPosition;
            Loudness = Mathf.Clamp01(loudness);
            Radius = Mathf.Max(0f, radius);
            Category = category;
            SourceObjectId = sourceObjectId;
        }
    }
}
