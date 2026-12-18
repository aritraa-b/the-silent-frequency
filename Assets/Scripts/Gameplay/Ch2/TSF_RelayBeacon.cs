using TSF.Audio;
using TSF.Interaction;
using TSF.Radio;
using UnityEngine;

namespace TSF.Gameplay
{
    /// <summary>
    /// Chapter 2: one of the Sector Four crew's repeater beacons. It blinks a red LED and chirps quietly until the
    /// player switches it off and reads its route card: two of the six patch-panel connections, written into the
    /// journal. The direction finder points at the nearest beacon not yet found.
    /// </summary>
    public sealed class TSF_RelayBeacon : TSF_Interactable
    {
        [SerializeField] private int index;                    // 0-2
        [SerializeField] private string place = "";            // "the hardware store"
        [SerializeField] private string crew = "";             // whose handwriting is on the card
        [SerializeField] private Light led;
        [SerializeField] private Renderer ledGlow;
        [SerializeField] private AudioClip chirp;

        private AudioSource _chirp;
        private Material _ledMat;
        private bool _found;

        public int Index => index;
        public bool Found => _found;
        public override string PromptText => "Switch off the beacon and read its route card";
        public override bool CanInteract => isActiveAndEnabled && !_found;

        public void Configure(int beaconIndex, string where, string crewName, Light light, Renderer glow, AudioClip chirpClip)
        {
            index = beaconIndex; place = where; crew = crewName; led = light; ledGlow = glow; chirp = chirpClip;
        }

        private void Start()
        {
            if (ledGlow != null) { _ledMat = ledGlow.material; _ledMat.EnableKeyword("_EMISSION"); }
            if (chirp != null)
            {
                _chirp = gameObject.AddComponent<AudioSource>();
                _chirp.clip = chirp; _chirp.loop = true; _chirp.spatialBlend = 1f; _chirp.volume = 0.5f;
                _chirp.rolloffMode = AudioRolloffMode.Logarithmic; _chirp.minDistance = 1.5f; _chirp.maxDistance = 14f;
                _chirp.dopplerLevel = 0f; _chirp.time = Random.value * chirp.length; _chirp.Play();
            }
            if (TSF_RelayRoute.IsFound(index)) SwitchOff();     // already found before a checkpoint respawn
        }

        private void Update()
        {
            if (_found) return;
            // a short red blink every 1.5 s
            float k = Mathf.Repeat(Time.time + index * 0.4f, 1.5f) < 0.18f ? 1f : 0.04f;
            if (led != null) led.intensity = 1.6f * k;
            if (_ledMat != null) _ledMat.SetColor("_EmissionColor", new Color(1f, 0.08f, 0.05f) * (3f * k));
        }

        protected override bool ExecuteInteraction(TSF_InteractContext context)
        {
            SwitchOff();
            TSF_RelayRoute.MarkFound(index, transform.position);

            string code = TSF_RelayRoute.CodeText(index);
            var log = FindAnyObjectByType<TSF_ClueLog>();
            if (log != null)
                log.AddNote("c2_beacon" + (index + 1), "Route card " + (index + 1) + " of 3 (" + place + ")",
                    crew + "'s handwriting on the beacon's card: " + code + ". Patch these on the relay panel.");

            var hud = FindAnyObjectByType<TSF_GameHud>();
            if (hud != null)
            {
                hud.ShowMessage("Route card " + (index + 1) + ":  " + code + "   (saved in your journal)", 6f);
                hud.Objective = TSF_RelayRoute.AllFound
                    ? "All three route cards found. Repatch the relay panel in the exchange."
                    : "Find the other repeater beacons (" + TSF_RelayRoute.FoundCount + " of 3). Follow the needle on your handheld.";
            }
            return true;    // the switch clicks: a quiet sound
        }

        private void SwitchOff()
        {
            _found = true;
            if (_chirp != null) _chirp.Stop();
            if (led != null) led.intensity = 0f;
            if (_ledMat != null) _ledMat.SetColor("_EmissionColor", Color.black);
        }
    }
}
