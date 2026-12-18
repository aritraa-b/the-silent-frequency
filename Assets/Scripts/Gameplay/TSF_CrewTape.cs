using TSF.Audio;
using TSF.Interaction;
using TSF.Radio;
using UnityEngine;

namespace TSF.Gameplay
{
    /// <summary>
    /// Act 3 "The Recordings": a cassette the relief crew left in the station. Taking it plays it on the
    /// player's handheld (with subtitles) and adds a journal entry. Tapes are optional lore; they carry no
    /// part of the transmitter sequence.
    /// </summary>
    public sealed class TSF_CrewTape : TSF_Interactable
    {
        [SerializeField] private string tapeId = "tape1";
        [SerializeField] private string title = "Tape";
        [SerializeField, TextArea] private string summary = "";
        [SerializeField] private string[] lineIds = new string[0];
        [Tooltip("Act 4: after this tape, Dispatch answers, and its voice slips.")]
        [SerializeField] private bool triggersTwist;

        private bool _taken;

        public void Configure(string id, string tapeTitle, string journalSummary, string[] lines)
        {
            tapeId = id; title = tapeTitle; summary = journalSummary; lineIds = lines ?? new string[0];
        }

        public void SetTriggersTwist(bool on) { triggersTwist = on; }

        /// <summary>True once the player has taken (and started playing) this tape.</summary>
        public bool Taken => _taken;

        public override string PromptText => "Take the tape: " + title;
        public override bool CanInteract => isActiveAndEnabled && !_taken;

        protected override bool ExecuteInteraction(TSF_InteractContext context)
        {
            _taken = true;
            foreach (var r in GetComponentsInChildren<Renderer>()) r.enabled = false;
            foreach (var c in GetComponentsInChildren<Collider>()) c.enabled = false;

            var vo = TSF_VoiceOver.Instance;
            if (vo != null) foreach (string id in lineIds) vo.Say(id);
            if (triggersTwist) TSF_Twist.Slip();

            var log = FindAnyObjectByType<TSF_ClueLog>();
            if (log != null) log.AddNote("crew_" + tapeId, "Tape: " + title, summary);

            var hud = FindAnyObjectByType<TSF_GameHud>();
            if (hud != null) hud.ShowMessage("Cassette: " + title + ". Playing it on your handheld.", 3.5f);
            return true;    // a soft click: the Listener can hear it close by
        }
    }
}
