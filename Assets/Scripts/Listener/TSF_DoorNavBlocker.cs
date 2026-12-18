using TSF.Doors;
using UnityEngine;
using UnityEngine.AI;

namespace TSF.Listener
{
    /// <summary>
    /// Sits on a door's hinge. While the door is closed (or locked), a carving NavMeshObstacle on the leaf blocks
    /// the doorway so the Listener cannot pass. It cannot open doors.
    /// </summary>
    [RequireComponent(typeof(TSF_Door))]
    public sealed class TSF_DoorNavBlocker : MonoBehaviour
    {
        [SerializeField] private NavMeshObstacle obstacle;

        private TSF_Door _door;

        public void Configure(NavMeshObstacle leafObstacle)
        {
            obstacle = leafObstacle;
        }

        private void Awake()
        {
            _door = GetComponent<TSF_Door>();
        }

        private void Update()
        {
            if (obstacle == null || _door == null) return;
            bool block = !_door.IsOpen;
            if (obstacle.enabled != block) obstacle.enabled = block;
        }
    }
}
