using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TSF.Radio
{
    /// <summary>
    /// The player's journal. A transmission heard to the end adds an entry (once); a short notice
    /// appears; press J to open or close the journal. Temporary on-screen UI for now.
    /// </summary>
    [RequireComponent(typeof(TSF_TransmissionPlayer))]
    public sealed class TSF_ClueLog : MonoBehaviour
    {
        [SerializeField] private float noticeSeconds = 4f;

        private readonly TSF_ClueBook _book = new TSF_ClueBook();
        private TSF_TransmissionPlayer _player;
        private bool _visible;
        private string _notice;
        private float _noticeUntil;

        private GUIStyle _bodyStyle;
        private GUIStyle _headingStyle;
        private Texture2D _background;
        private readonly GUIContent _journalContent = new GUIContent();
        private bool _journalDirty = true;

        public TSF_ClueBook Book => _book;

        public bool Visible
        {
            get => _visible;
            set
            {
                _visible = value;
                _journalDirty = true;
            }
        }

        private void OnEnable()
        {
            _player = GetComponent<TSF_TransmissionPlayer>();
            _player.TransmissionHeard += OnHeard;
        }

        private void OnDisable()
        {
            if (_player != null) _player.TransmissionHeard -= OnHeard;
        }

        private void OnHeard(TSF_Transmission transmission)
        {
            var entry = new TSF_ClueEntry(transmission.Id, transmission.Title, transmission.ClueSummary, transmission.ClueFragment);
            if (!_book.Add(entry)) return;

            _journalDirty = true;
            _notice = "New journal entry: " + transmission.Title + "     [J] open journal";
            _noticeUntil = Time.unscaledTime + noticeSeconds;
        }

        /// <summary>Add a journal entry that did not come from a transmission (the crew's tapes). Returns false if already there.</summary>
        public bool AddNote(string id, string title, string summary)
        {
            if (!_book.Add(new TSF_ClueEntry(id, title, summary, null))) return false;
            _journalDirty = true;
            _notice = "New journal entry: " + title + "     [J] open journal";
            _noticeUntil = Time.unscaledTime + noticeSeconds;
            return true;
        }

        private void Update()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard != null && keyboard.jKey.wasPressedThisFrame) Visible = !_visible;
        }

        // ------------------------------------------------------------------ on-screen UI

        private void OnGUI()
        {
            if (TSF.Audio.TSF_ScreenGate.HideGameUi) return;
            bool showNotice = !string.IsNullOrEmpty(_notice) && Time.unscaledTime < _noticeUntil;
            if (!showNotice && !_visible) return;

            EnsureStyles();

            if (showNotice)
            {
                var noticeBox = new Rect((Screen.width - 640f) * 0.5f, 24f, 640f, 40f);
                GUI.DrawTexture(noticeBox, _background);
                GUI.Label(new Rect(noticeBox.x + 16f, noticeBox.y + 8f, 608f, 28f), _notice, _bodyStyle);
            }

            if (!_visible) return;

            if (_journalDirty)
            {
                _journalContent.text = BuildJournalText();
                _journalDirty = false;
            }

            float width = Mathf.Min(Screen.width * 0.75f, 900f);
            float textHeight = _bodyStyle.CalcHeight(_journalContent, width - 48f);
            float height = Mathf.Min(textHeight + 90f, Screen.height - 120f);
            var box = new Rect((Screen.width - width) * 0.5f, 90f, width, height);

            GUI.DrawTexture(box, _background);
            GUI.Label(new Rect(box.x + 24f, box.y + 14f, width - 48f, 30f), "JOURNAL      [J] close", _headingStyle);
            GUI.Label(new Rect(box.x + 24f, box.y + 54f, width - 48f, height - 66f), _journalContent, _bodyStyle);
        }

        private string BuildJournalText()
        {
            if (_book.Count == 0)
                return "Nothing yet. Tune the radio to a signal and listen to the end.";

            var sb = new StringBuilder();
            for (int i = 0; i < _book.Count; i++)
            {
                TSF_ClueEntry e = _book.Entries[i];
                sb.Append(i + 1).Append(". ").Append(e.Title).Append('\n');
                sb.Append("    ").Append(e.Summary).Append('\n');
                if (!string.IsNullOrEmpty(e.Fragment))
                    sb.Append("    Sequence fragment: ").Append(e.Fragment).Append('\n');
                sb.Append('\n');
            }
            return sb.ToString();
        }

        private void EnsureStyles()
        {
            if (_bodyStyle == null)
            {
                _bodyStyle = new GUIStyle(GUI.skin.label) { fontSize = 18, wordWrap = true };
                _bodyStyle.normal.textColor = new Color(0.95f, 0.97f, 1f, 1f);
                _headingStyle = new GUIStyle(GUI.skin.label) { fontSize = 20, fontStyle = FontStyle.Bold };
                _headingStyle.normal.textColor = new Color(0.65f, 0.8f, 1f, 1f);
            }
            if (_background == null)
            {
                _background = new Texture2D(1, 1);
                _background.SetPixel(0, 0, new Color(0f, 0f, 0f, 0.8f));
                _background.Apply();
                _background.hideFlags = HideFlags.HideAndDontSave;
            }
        }

        private void OnDestroy()
        {
            if (_background != null) Destroy(_background);
        }
    }
}
