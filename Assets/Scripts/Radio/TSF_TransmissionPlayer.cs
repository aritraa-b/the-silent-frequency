using System;
using UnityEngine;

namespace TSF.Radio
{
    /// <summary>
    /// Plays a transmission as subtitles while the radio is locked onto it and loud enough to hear.
    /// Losing the signal (detuning, switching off, or turning the volume to silence) stops it; locking
    /// on again starts it from the beginning. Hearing it through to the last line raises
    /// TransmissionHeard (the journal listens to that).
    /// </summary>
    [RequireComponent(typeof(TSF_RadioReceiver))]
    public sealed class TSF_TransmissionPlayer : MonoBehaviour
    {
        [SerializeField] private bool showSubtitles = true;

        private TSF_RadioReceiver _receiver;
        private readonly TSF_TransmissionPlayback _playback = new TSF_TransmissionPlayback();
        private string _activeSignalId;

        private GUIStyle _textStyle;
        private GUIStyle _titleStyle;
        private Texture2D _background;
        private readonly GUIContent _content = new GUIContent();
        private string _contentText;

        public TSF_TransmissionPlayback Playback => _playback;
        public string ActiveSignalId => _activeSignalId;

        /// <summary>Raised when a transmission has been heard to its last line.</summary>
        public event Action<TSF_Transmission> TransmissionHeard;

        private void Awake()
        {
            _receiver = GetComponent<TSF_RadioReceiver>();
            _playback.Completed += OnCompleted;
        }

        private void OnCompleted(TSF_Transmission transmission)
        {
            TransmissionHeard?.Invoke(transmission);
        }

        private void Update()
        {
            Advance(Time.deltaTime);
        }

        /// <summary>Follow the tuner's lock and advance the subtitles (public so tests can drive time).</summary>
        public void Advance(float deltaTime)
        {
            TSF_RadioTuner tuner = _receiver.Tuner;
            string id = (tuner.IsLocked && tuner.Volume >= _receiver.MinAudibleVolume) ? tuner.LockedSignalId : null;

            if (id != _activeSignalId)
            {
                _activeSignalId = id;
                if (id == null) _playback.Stop();
                else _playback.Start(_receiver.FindTransmission(id));
            }

            _playback.Tick(deltaTime);
        }

        // ------------------------------------------------------------------ subtitles

        private void OnGUI()
        {
            if (TSF.Audio.TSF_ScreenGate.HideGameUi) return;
            if (!showSubtitles || !_playback.IsPlaying) return;

            if (_textStyle == null)
            {
                _textStyle = new GUIStyle(GUI.skin.label) { fontSize = 20, wordWrap = true };
                _textStyle.normal.textColor = new Color(1f, 1f, 1f, 1f);
                _titleStyle = new GUIStyle(GUI.skin.label) { fontSize = 14, fontStyle = FontStyle.Bold };
                _titleStyle.normal.textColor = new Color(0.65f, 0.8f, 1f, 1f);
            }
            if (_background == null)
            {
                _background = new Texture2D(1, 1);
                _background.SetPixel(0, 0, new Color(0f, 0f, 0f, 0.7f));
                _background.Apply();
                _background.hideFlags = HideFlags.HideAndDontSave;
            }

            string text = _playback.CurrentText;
            if (text != _contentText)
            {
                _contentText = text;
                _content.text = text;
            }

            float width = Mathf.Min(Screen.width * 0.7f, 1000f);
            float textHeight = _textStyle.CalcHeight(_content, width - 40f);
            var box = new Rect((Screen.width - width) * 0.5f, Screen.height - 150f - textHeight, width, textHeight + 52f);

            GUI.DrawTexture(box, _background);
            GUI.Label(new Rect(box.x + 20f, box.y + 8f, width - 40f, 24f), _playback.Current.Title, _titleStyle);
            GUI.Label(new Rect(box.x + 20f, box.y + 34f, width - 40f, textHeight), _content, _textStyle);
        }

        private void OnDestroy()
        {
            _playback.Completed -= OnCompleted;
            if (_background != null) Destroy(_background);
        }
    }
}
