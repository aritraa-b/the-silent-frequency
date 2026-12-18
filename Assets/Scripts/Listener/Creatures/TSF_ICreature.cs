using UnityEngine;

namespace TSF.Listener
{
    /// <summary>Anything that hunts the player. Checkpoint respawns call this on every creature in the scene.</summary>
    public interface TSF_ICreature
    {
        /// <summary>Forget the catch, move far from where the player is coming back, and stay still for a moment.</summary>
        void RespawnAway(Vector3 playerPos, float graceSeconds);
    }
}
