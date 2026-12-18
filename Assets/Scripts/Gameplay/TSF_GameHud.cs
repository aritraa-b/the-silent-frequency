using UnityEngine;
using UnityEngine.InputSystem;

namespace TSF.Gameplay
{
    /// <summary>
    /// Temporary on-screen guidance: the current objective (top-left, with the key hints) and short
    /// messages (top-centre). Other systems set the objective and call ShowMessage.
    /// </summary>
    public sealed class TSF_GameHud : MonoBehaviour
    {
        [SerializeField] private string objective = "";
        [SerializeField] private string controlsHint = "";
        [SerializeField] private float defaultMessageSeconds = 4f;

        [SerializeField] private float objectiveAutoShowSeconds = 6f;

        private bool _objectiveVisible;
        private bool _autoHidePending;
        private float _autoHideAt = -1f;
        private string _message = "";
        private float _messageUntil;

        private GUIStyle _objectiveStyle;
        private GUIStyle _labelStyle;
        private GUIStyle _messageStyle;
        private Texture2D _background;
        private readonly GUIContent _objectiveContent = new GUIContent();
        private string _shownObjective;

        public string Objective
        {
            get => objective;
            set
            {
                string v = value ?? "";
                if (v == objective) return;
                objective = v;
                if (v.Length > 0) ShowObjective(true);          // new objective: show it for a few seconds
            }
        }

        /// <summary>Whether the objective box is on screen (toggled with the O key).</summary>
        public bool ObjectiveVisible => _objectiveVisible;

        /// <summary>Show or hide the objective box. A timed show hides itself after a few seconds.</summary>
        public void ShowObjective(bool timed)
        {
            _objectiveVisible = true;
            _autoHidePending = timed;
            _autoHideAt = -1f;
        }

        public void HideObjective()
        {
            _objectiveVisible = false;
            _autoHidePending = false;
        }

        public void ToggleObjective()
        {
            if (_objectiveVisible) HideObjective();
            else ShowObjective(false);
        }

        private void Start()
        {
            if (!string.IsNullOrEmpty(objective) && !_objectiveVisible) ShowObjective(true);
        }

        private void Update()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard != null && keyboard.oKey.wasPressedThisFrame && !TSF_IntroNotes.AnyShowing) ToggleObjective();
            Tick(Time.unscaledTime);
        }

        /// <summary>Runs the auto-hide timer (public so tests can drive time). It waits while the intro notes are up.</summary>
        public void Tick(float now)
        {
            if (!_objectiveVisible || !_autoHidePending || TSF_IntroNotes.AnyShowing) return;
            if (_autoHideAt < 0f) _autoHideAt = now + objectiveAutoShowSeconds;
            else if (now >= _autoHideAt) HideObjective();
        }

        /// <summary>The message currently on screen, or an empty string once it has expired.</summary>
        public string CurrentMessage => Time.unscaledTime < _messageUntil ? _message : "";

        public void ShowMessage(string text, float seconds = -1f)
        {
            _message = text ?? "";
            _messageUntil = Time.unscaledTime + (seconds > 0f ? seconds : defaultMessageSeconds);
        }

        private void EnsureStyles()
        {
            if (_objectiveStyle == null)
            {
                _objectiveStyle = new GUIStyle(GUI.skin.label) { fontSize = 17, wordWrap = true };
                _objectiveStyle.normal.textColor = new Color(0.95f, 0.97f, 1f, 1f);
                _labelStyle = new GUIStyle(GUI.skin.label) { fontSize = 12, fontStyle = FontStyle.Bold };
                _labelStyle.normal.textColor = new Color(0.65f, 0.8f, 1f, 1f);
                _messageStyle = new GUIStyle(GUI.skin.label) { fontSize = 20, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
                _messageStyle.normal.textColor = new Color(1f, 0.93f, 0.7f, 1f);
            }
            if (_background == null)
            {
                _background = new Texture2D(1, 1);
                _background.SetPixel(0, 0, new Color(0f, 0f, 0f, 0.65f));
                _background.Apply();
                _background.hideFlags = HideFlags.HideAndDontSave;
            }
        }

        private void OnGUI()
        {
            if (TSF.Audio.TSF_ScreenGate.HideGameUi) return;
            string message = CurrentMessage;
            bool hasObjective = _objectiveVisible && !string.IsNullOrEmpty(objective);
            if (!hasObjective && string.IsNullOrEmpty(message)) return;

            EnsureStyles();

            if (hasObjective)
            {
                if (objective != _shownObjective)
                {
                    _shownObjective = objective;
                    _objectiveContent.text = objective;
                }

                const float width = 560f;
                float textHeight = _objectiveStyle.CalcHeight(_objectiveContent, width - 28f);
                bool hasHint = !string.IsNullOrEmpty(controlsHint);
                var box = new Rect(16f, 16f, width, textHeight + (hasHint ? 56f : 34f));
                GUI.DrawTexture(box, _background);
                GUI.Label(new Rect(box.x + 14f, box.y + 6f, width - 28f, 18f), "OBJECTIVE", _labelStyle);
                GUI.Label(new Rect(box.x + 14f, box.y + 24f, width - 28f, textHeight), _objectiveContent, _objectiveStyle);
                if (hasHint) GUI.Label(new Rect(box.x + 14f, box.y + 28f + textHeight, width - 28f, 20f), controlsHint, _labelStyle);
            }

            if (!string.IsNullOrEmpty(message))
            {
                var box = new Rect((Screen.width - 640f) * 0.5f, 80f, 640f, 44f);
                GUI.DrawTexture(box, _background);
                GUI.Label(box, message, _messageStyle);
            }
        }

        private void OnDestroy()
        {
            if (_background != null) Destroy(_background);
        }
    }
}
