using TSF.Player;
using UnityEngine;

namespace TSF.Listener
{
    /// <summary>A walk-in checkpoint (Chapter 2+): the first time the player enters it, it becomes the respawn point.</summary>
    [RequireComponent(typeof(BoxCollider))]
    public sealed class TSF_CheckpointTrigger : MonoBehaviour
    {
        [SerializeField] private string checkpointName = "Checkpoint";
        [SerializeField] private Transform respawnPoint;
        private bool _done;

        public void Configure(string name, Transform respawn) { checkpointName = name; respawnPoint = respawn; }

        private void Reset() { GetComponent<BoxCollider>().isTrigger = true; }

        private void OnTriggerEnter(Collider other)
        {
            if (_done) return;
            var motor = other.GetComponentInParent<TSF_PlayerMotor>();
            if (motor == null || TSF_Checkpoints.Instance == null) return;
            _done = true;
            Transform t = respawnPoint != null ? respawnPoint : motor.transform;
            TSF_Checkpoints.Instance.Record(checkpointName, t.position, t.eulerAngles.y);
        }
    }
}
