using System;
using TSF.Audio;
using TSF.Interaction;
using UnityEngine;

namespace TSF.Gameplay
{
    /// <summary>
    /// Chapter 3's doors. A door leaf slides by an offset when the door opens. What opens it:
    /// Item, the player uses it while carrying the item (the guardhouse key); Power, all three breakers are on (the
    /// transmitter hall); Transmit, the silence has been sent (the north exit); Script, only Open() (the blast door,
    /// opened by its crank). Opening is loud. The leaf carries a carving NavMeshObstacle, so creatures path round a
    /// closed door and through an open one.
    /// </summary>
    public sealed class TSF_C3_Door : TSF_Interactable
    {
        public enum Lock { Item, Power, Transmit, Script }

        [SerializeField] private Lock lockType = Lock.Script;
        [SerializeField] private string itemId = "";
        [SerializeField] private string label = "door";
        [SerializeField] private Transform leaf;
        [SerializeField] private Vector3 openOffset = new Vector3(0f, 2.6f, 0f);
        [SerializeField] private float seconds = 2.5f;
        [SerializeField] private AudioClip openClip;
        [SerializeField] private float openNoiseRadius = 18f;

        public bool IsOpen => _open;
        public event Action Opened;

        private bool _open;
        private float _t = -1f;
        private Vector3 _closed;

        public override string PromptText => lockType == Lock.Item ? (HasItem() ? "Unlock the " + label : "The " + label + " is locked") : "The " + label;
        public override bool CanInteract => isActiveAndEnabled && !_open && lockType == Lock.Item;

        public void Configure(Lock type, string item, string doorLabel, Transform doorLeaf, Vector3 offset, float openSeconds, AudioClip clip, float noise)
        {
            lockType = type; itemId = item; label = doorLabel; leaf = doorLeaf; openOffset = offset; seconds = openSeconds; openClip = clip; openNoiseRadius = noise;
        }

        private void Awake() { if (leaf != null) _closed = leaf.localPosition; }

        private void OnEnable()
        {
            TSF_C3_Breaker.PowerChanged += OnPower;
            TSF_C3_Scope.Transmitted += OnTransmitted;
        }

        private void OnDisable()
        {
            TSF_C3_Breaker.PowerChanged -= OnPower;
            TSF_C3_Scope.Transmitted -= OnTransmitted;
        }

        private void OnPower(int on) { if (lockType == Lock.Power && TSF_C3_Breaker.AllOn) Open(); }
        private void OnTransmitted() { if (lockType == Lock.Transmit) Open(); }

        private bool HasItem()
        {
            var inv = FindAnyObjectByType<TSF_Inventory>();
            return inv != null && inv.Has(itemId);
        }

        protected override bool ExecuteInteraction(TSF_InteractContext context)
        {
            var hud = FindAnyObjectByType<TSF_GameHud>();
            if (!HasItem())
            {
                if (hud != null) hud.ShowMessage("Locked. There must be a key somewhere.", 3f);
                return false;
            }
            if (hud != null) hud.ShowMessage("The key turns.", 2f);
            Open();
            return false;
        }

        public void Open()
        {
            if (_open) return;
            _open = true; _t = 0f;
            if (openClip != null) AudioSource.PlayClipAtPoint(openClip, transform.position, 1f);
            TSF_SoundEventBus.Raise(new TSF_SoundEvent(transform.position, 0.8f, openNoiseRadius, TSF_SoundCategory.Door, 0));
            Opened?.Invoke();
        }

        private void Update()
        {
            if (_t < 0f || leaf == null) return;
            _t += Time.deltaTime / Mathf.Max(0.05f, seconds);
            leaf.localPosition = _closed + openOffset * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(_t));
            if (_t >= 1f) _t = -1f;
        }
    }
}
