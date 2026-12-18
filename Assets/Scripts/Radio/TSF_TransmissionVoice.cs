using TSF.Audio;
using UnityEngine;

namespace TSF.Radio
{
    /// <summary>
    /// Gives the recorded transmissions a voice: whenever the console moves to a new subtitle line, the matching
    /// recording plays from the console speaker, as loud as the volume dial. Detuning cuts it off.
    /// </summary>
    [RequireComponent(typeof(TSF_TransmissionPlayer))]
    public sealed class TSF_TransmissionVoice : MonoBehaviour
    {
        [SerializeField] private TSF_VoiceBank bank;
        [SerializeField] private float loudness = 1.6f;

        private TSF_TransmissionPlayer _player;
        private TSF_RadioReceiver _receiver;
        private AudioSource _speaker;
        private TSF_Transmission _lastTransmission;
        private int _lastLine = -1;

        public string LastPlayedKey { get; private set; }
        public bool Speaking => _speaker != null && _speaker.isPlaying;

        public void Configure(TSF_VoiceBank voiceBank) { bank = voiceBank; }

        private void Awake()
        {
            _player = GetComponent<TSF_TransmissionPlayer>();
            _receiver = GetComponent<TSF_RadioReceiver>();
            // Own child object: the radio's static is generated in OnAudioFilterRead on this GameObject, and Unity
            // only allows a single AudioSource next to such a filter.
            Transform child = transform.Find("TSF_TransmissionSpeaker");
            if (child == null)
            {
                child = new GameObject("TSF_TransmissionSpeaker").transform;
                child.SetParent(transform, false);
            }
            _speaker = child.GetComponent<AudioSource>();
            if (_speaker == null) _speaker = child.gameObject.AddComponent<AudioSource>();
            _speaker.playOnAwake = false; _speaker.spatialBlend = 0.85f; _speaker.minDistance = 4f; _speaker.maxDistance = 26f;
            _speaker.rolloffMode = AudioRolloffMode.Linear;
        }

        private void Update()
        {
            TSF_TransmissionPlayback pb = _player.Playback;
            if (!pb.IsPlaying)
            {
                if (_lastTransmission != null && !pb.IsComplete) _speaker.Stop();   // lost the signal
                _lastTransmission = null; _lastLine = -1;
                return;
            }
            if (pb.Current != _lastTransmission || pb.LineIndex != _lastLine)
            {
                _lastTransmission = pb.Current; _lastLine = pb.LineIndex;
                TSF_VoiceLine line = bank != null ? bank.Find(pb.CurrentText) : null;
                LastPlayedKey = pb.CurrentText;
                if (line != null && line.clip != null) { _speaker.Stop(); _speaker.clip = line.clip; _speaker.Play(); }
            }
            float vol = _receiver != null ? _receiver.Tuner.Volume : 1f;
            _speaker.volume = Mathf.Clamp01(Mathf.Sqrt(vol) * Mathf.Max(loudness, 1.6f));
        }
    }
}
