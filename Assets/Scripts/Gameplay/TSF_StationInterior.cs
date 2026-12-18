using UnityEngine;

namespace TSF.Gameplay
{
    /// <summary>
    /// Knows whether the player is inside the station building (a box in world space: the interior
    /// is 11.5 x 7.5 m). The night sound and the unpowered darkness both use it.
    /// </summary>
    public sealed class TSF_StationInterior : MonoBehaviour
    {
        [SerializeField] private Vector3 boundsMin = new Vector3(-5.76f, 0.3f, -10.26f);
        [SerializeField] private Vector3 boundsMax = new Vector3(5.76f, 3.7f, -2.74f);

        private Transform _subject;

        public bool IsInside { get; private set; }

        public void Configure(Vector3 min, Vector3 max)
        {
            boundsMin = min;
            boundsMax = max;
        }

        public void SetSubject(Transform subject)
        {
            _subject = subject;
            Refresh();
        }

        public bool Contains(Vector3 p)
        {
            return p.x >= boundsMin.x && p.x <= boundsMax.x &&
                   p.y >= boundsMin.y && p.y <= boundsMax.y &&
                   p.z >= boundsMin.z && p.z <= boundsMax.z;
        }

        /// <summary>Re-check now (also runs every frame).</summary>
        public void Refresh()
        {
            // the player's head, not whichever camera is drawing (third person draws from behind the shoulder)
            if (_subject == null)
            {
                var look = FindAnyObjectByType<TSF.Player.TSF_PlayerLook>();
                if (look != null && look.CameraTransform != null) _subject = look.CameraTransform;
                else if (Camera.main != null) _subject = Camera.main.transform;
            }
            IsInside = _subject != null && Contains(_subject.position);
        }

        private void Update()
        {
            Refresh();
        }
    }
}
