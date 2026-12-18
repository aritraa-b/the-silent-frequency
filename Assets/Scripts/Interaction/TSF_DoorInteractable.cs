using System;
using TSF.Audio;
using TSF.Doors;
using UnityEngine;

namespace TSF.Interaction
{
    /// <summary>
    /// Wraps TSF_Door (plus optional linked leaf doors such as D3 double doors) as an ITSFInteractable.
    /// Emits Door acoustic stimuli on toggle or locked rattle.
    /// </summary>
    public sealed class TSF_DoorInteractable : TSF_Interactable
    {
        [Header("Door Targets")]
        [SerializeField] private TSF_Door door;
        [SerializeField] private TSF_Door[] linkedDoors;

        [Header("Door Sound Tunables")]
        [SerializeField, Range(0f, 1f)] private float openCloseLoudness = 0.4f;
        [SerializeField] private float openCloseRadius = 7.0f;
        [SerializeField, Range(0f, 1f)] private float lockedLoudness = 0.3f;
        [SerializeField] private float lockedRadius = 5.0f;

        public TSF_Door Door => door;
        public bool IsOpen => door != null && door.IsOpen;
        public bool IsLocked => door != null && door.IsLocked;

        public event Action<bool> OnToggled;
        public event Action OnLockedRattle;

        public override string PromptText
        {
            get
            {
                if (door == null) return "Open";
                if (door.IsLocked) return "Locked";
                return door.IsOpen ? "Close" : "Open";
            }
        }

        public void ConfigureDoors(TSF_Door primaryDoor, params TSF_Door[] linked)
        {
            door = primaryDoor;
            linkedDoors = linked;
        }

        private void Reset()
        {
            soundCategory = TSF_SoundCategory.Door;
            soundLoudness = openCloseLoudness;
            soundRadius = openCloseRadius;
        }

        private void Awake()
        {
            if (door == null)
            {
                door = GetComponent<TSF_Door>();
                if (door == null) door = GetComponentInParent<TSF_Door>();
            }
            soundCategory = TSF_SoundCategory.Door;
        }

        protected override bool ExecuteInteraction(TSF_InteractContext context)
        {
            if (door == null) return false;

            if (door.IsLocked)
            {
                EmitSound(TSF_SoundCategory.Door, lockedLoudness, lockedRadius, transform.position);
                OnLockedRattle?.Invoke();
                return false;
            }

            bool nextOpen = !door.IsOpen;
            if (!door.SetOpen(nextOpen)) return false;

            if (linkedDoors != null)
            {
                for (int i = 0; i < linkedDoors.Length; i++)
                {
                    if (linkedDoors[i] != null && linkedDoors[i] != door)
                    {
                        linkedDoors[i].SetOpen(nextOpen);
                    }
                }
            }

            EmitSound(TSF_SoundCategory.Door, openCloseLoudness, openCloseRadius, transform.position);
            OnToggled?.Invoke(nextOpen);
            return false;
        }
    }
}
