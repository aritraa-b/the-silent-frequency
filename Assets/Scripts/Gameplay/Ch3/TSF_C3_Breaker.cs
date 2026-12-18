using System;
using TSF.Audio;
using TSF.Interaction;
using UnityEngine;

namespace TSF.Gameplay
{
    /// <summary>
    /// Chapter 3: one of the bunker's three breakers (communications, the Archive, the pump hall). Throwing it brings
    /// its section's lights up from emergency red to white, starts the hum, and makes a loud clunk the creatures hear.
    /// When all three are on, the transmitter hall's door opens (TSF_C3_Door, Lock.Power).
    /// </summary>
    public sealed class TSF_C3_Breaker : TSF_Interactable
    {
        [SerializeField] private int index;
        [SerializeField] private string section = "";
        [SerializeField] private Light[] work = new Light[0];        // switched on with the breaker
        [SerializeField] private Light[] emergency = new Light[0];   // switched off with it
        [SerializeField] private Renderer lamp;                      // the indicator on the box
        [SerializeField] private Material lampOn;
        [SerializeField] private Transform lever;
        [SerializeField] private AudioClip clunk, hum;

        public static int OnCount { get; private set; }
        public static bool AllOn => OnCount >= 3;
        public static event Action<int> PowerChanged;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { OnCount = 0; PowerChanged = null; }

        private bool _on;
        public bool IsOn => _on;

        public override string PromptText => "Throw the " + section + " breaker";
        public override bool CanInteract => isActiveAndEnabled && !_on;

        public void Configure(int i, string name, Light[] workLights, Light[] emergencyLights, Renderer indicator, Material onMat, Transform handle, AudioClip clunkClip, AudioClip humClip)
        {
            index = i; section = name; work = workLights; emergency = emergencyLights; lamp = indicator; lampOn = onMat; lever = handle; clunk = clunkClip; hum = humClip;
        }

        private void Awake()
        {
            OnCount = 0;
            foreach (Light l in work) if (l != null) l.enabled = false;
        }

        protected override bool ExecuteInteraction(TSF_InteractContext context)
        {
            SwitchOn();
            return false;
        }

        public void SwitchOn()
        {
            if (_on) return;
            _on = true; OnCount++;
            foreach (Light l in work) if (l != null) l.enabled = true;
            foreach (Light l in emergency) if (l != null) l.enabled = false;
            if (lamp != null && lampOn != null) lamp.sharedMaterial = lampOn;
            if (lever != null) lever.localRotation *= Quaternion.Euler(-70f, 0f, 0f);
            if (clunk != null) AudioSource.PlayClipAtPoint(clunk, transform.position, 1f);
            if (hum != null)
            {
                var s = gameObject.AddComponent<AudioSource>();
                s.clip = hum; s.loop = true; s.spatialBlend = 1f; s.minDistance = 2f; s.maxDistance = 22f; s.volume = 0.55f; s.Play();
            }
            TSF_SoundEventBus.Raise(new TSF_SoundEvent(transform.position, 0.9f, 22f, TSF_SoundCategory.Object, 0));
            var hud = FindAnyObjectByType<TSF_GameHud>();
            if (hud != null) hud.ShowMessage("Breaker " + (index + 1) + " of 3: " + section + ". The lights come up.", 3.5f);
            var log = FindAnyObjectByType<TSF.Radio.TSF_ClueLog>();
            if (log != null) log.AddNote("c3_breaker_" + index, "Breaker: " + section, "Power restored to " + section + ". " + OnCount + " of 3.");
            PowerChanged?.Invoke(OnCount);
        }
    }
}
