using System.Collections.Generic;
using TSF.Interaction;
using TSF.Player;
using TSF.Radio;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TSF.Gameplay
{
    /// <summary>
    /// Two notes shown before the game starts: page 1 the story and mission (NEXT), page 2 the keyboard
    /// controls (ENTER). While they are up the player cannot move, look, interact or use the flashlight
    /// or journal, and a full-screen cover hides every other on-screen text. Enter also works as the key
    /// for either button. When the second note is dismissed the game begins.
    /// </summary>
    public sealed class TSF_IntroNotes : MonoBehaviour
    {
        public const int MissionPage = 0;
        public const int ControlsPage = 1;
        public const int Finished = 2;

        /// <summary>True while any intro notes are on screen (other on-screen text waits).</summary>
        public static bool AnyShowing { get; private set; }

        [SerializeField] private bool showOnStart = true;
        [SerializeField] private string missionTitle = "THE SILENT FREQUENCY";
        [SerializeField, TextArea(4, 12)] private string missionText =
            "Radio Station Nine went off the air without a word. You have come to find out why.\n\n" +
            "Something in these woods listens for sound: every footstep, every switch, every word. " +
            "Move carefully and keep it quiet.\n\n" +
            "MISSION\n" +
            "Get inside, restore power to the station, then tune the radio console and listen. " +
            "The transmissions will tell you what happened here, and how to send the sequence from the console. Then get out.";
        [SerializeField] private string controlsTitle = "CONTROLS";
        [Tooltip("One control per line, written as  Action|Keys")]
        [SerializeField, TextArea(4, 12)] private string controlsText =
            "Move|W A S D\n" +
            "Look|Mouse\n" +
            "Sprint|Left Shift\n" +
            "Crouch|C  or  Left Ctrl\n" +
            "Interact (doors, switches, pick up)|E\n" +
            "Radio dials|E to turn,  Shift + E to turn back\n" +
            "Flashlight|F\n" +
            "Journal|J\n" +
            "Objective reminder|O\n" +
            "Free the cursor|Esc   (click to take control again)";

        private int _page = Finished;
        private readonly List<Behaviour> _frozen = new List<Behaviour>();
        private GUIStyle _titleStyle, _bodyStyle, _keyStyle, _buttonStyle, _hintStyle;
        private Texture2D _cover;

        /// <summary>0 = mission note, 1 = controls note, 2 = finished.</summary>
        public int Page => _page;
        public bool IsShowing => _page != Finished;
        public int FrozenCount => _frozen.Count;
        public string MissionText => missionText;
        public string ControlsText => controlsText;

        private void Start()
        {
            if (showOnStart) Begin();
        }

        /// <summary>Show the notes from the first page and freeze the player.</summary>
        public void Begin()
        {
            if (IsShowing) return;
            _page = MissionPage;
            AnyShowing = true;
            Freeze();
        }

        /// <summary>The NEXT / ENTER button: next note, and after the last one the game starts.</summary>
        public void Advance()
        {
            if (!IsShowing) return;
            if (_page == MissionPage)
            {
                _page = ControlsPage;
                return;
            }
            _page = Finished;
            AnyShowing = false;
            Unfreeze();
        }

        private void Freeze()
        {
            _frozen.Clear();
            Collect(FindObjectsByType<TSF_PlayerLook>());
            Collect(FindObjectsByType<TSF_PlayerMotor>());
            Collect(FindObjectsByType<TSF_InteractionRaycaster>());
            Collect(FindObjectsByType<TSF_Flashlight>());
            Collect(FindObjectsByType<TSF_CursorLock>());   // last: disabling it frees the mouse cursor

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        private void Collect<T>(T[] found) where T : Behaviour
        {
            foreach (T b in found)
            {
                if (b == null || !b.enabled) continue;
                b.enabled = false;
                _frozen.Add(b);
            }
        }

        private void Unfreeze()
        {
            for (int i = _frozen.Count - 1; i >= 0; i--)
            {
                if (_frozen[i] != null) _frozen[i].enabled = true;   // the cursor lock re-captures the mouse
            }
            _frozen.Clear();
        }

        private void OnDisable()
        {
            if (IsShowing)
            {
                _page = Finished;
                AnyShowing = false;
                Unfreeze();
            }
        }

        private void Update()
        {
            if (!IsShowing) return;
            Keyboard kb = Keyboard.current;
            if (kb != null && (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame)) Advance();
        }

        private void EnsureStyles()
        {
            if (_cover == null)
            {
                _cover = new Texture2D(1, 1);
                _cover.SetPixel(0, 0, new Color(0.015f, 0.018f, 0.025f, 1f));
                _cover.Apply();
                _cover.hideFlags = HideFlags.HideAndDontSave;
            }
            if (_titleStyle == null)
            {
                _titleStyle = new GUIStyle(GUI.skin.label) { fontSize = 34, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft };
                _titleStyle.normal.textColor = new Color(0.8f, 0.9f, 1f, 1f);
                _bodyStyle = new GUIStyle(GUI.skin.label) { fontSize = 20, wordWrap = true, richText = false };
                _bodyStyle.normal.textColor = new Color(0.9f, 0.92f, 0.95f, 1f);
                _keyStyle = new GUIStyle(_bodyStyle) { fontStyle = FontStyle.Bold };
                _keyStyle.normal.textColor = new Color(1f, 0.93f, 0.7f, 1f);
                _buttonStyle = new GUIStyle(GUI.skin.button) { fontSize = 22, fontStyle = FontStyle.Bold };
                _hintStyle = new GUIStyle(GUI.skin.label) { fontSize = 13, alignment = TextAnchor.MiddleRight };
                _hintStyle.normal.textColor = new Color(0.6f, 0.7f, 0.85f, 1f);
            }
        }

        private void OnGUI()
        {
            if (TSF.Audio.TSF_ScreenGate.HideGameUi) return;
            if (!IsShowing) return;
            GUI.depth = -10000;                       // drawn on top of everything else
            EnsureStyles();

            GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), _cover);

            float width = Mathf.Min(Screen.width - 80f, 820f);
            float x = (Screen.width - width) * 0.5f;
            bool mission = _page == MissionPage;
            string title = mission ? missionTitle : controlsTitle;
            string body = mission ? missionText : controlsText;

            const float rowHeight = 34f;
            string[] rows = mission ? null : body.Split('\n');
            float bodyHeight = mission ? _bodyStyle.CalcHeight(new GUIContent(body), width) : rows.Length * rowHeight;
            float total = 56f + bodyHeight + 90f;
            float y = Mathf.Max(30f, (Screen.height - total) * 0.5f);

            GUI.Label(new Rect(x, y, width, 48f), title, _titleStyle);
            if (mission)
            {
                GUI.Label(new Rect(x, y + 56f, width, bodyHeight + 4f), body, _bodyStyle);
            }
            else
            {
                for (int i = 0; i < rows.Length; i++)
                {
                    string[] cells = rows[i].Split('|');
                    var rowRect = new Rect(x, y + 56f + i * rowHeight, width, rowHeight);
                    GUI.Label(new Rect(rowRect.x, rowRect.y, width * 0.5f, rowHeight), cells[0], _bodyStyle);
                    if (cells.Length > 1) GUI.Label(new Rect(rowRect.x + width * 0.5f, rowRect.y, width * 0.5f, rowHeight), cells[1], _keyStyle);
                }
            }

            float buttonY = y + 56f + bodyHeight + 30f;
            GUI.Label(new Rect(x, buttonY, width - 200f, 44f), mission ? "1 / 2" : "2 / 2", _hintStyle);
            if (GUI.Button(new Rect(x + width - 180f, buttonY, 180f, 44f), mission ? "NEXT" : "ENTER", _buttonStyle)) Advance();
            GUI.Label(new Rect(x, buttonY + 46f, width, 24f), "or press Enter", _hintStyle);
        }

        private void OnDestroy()
        {
            if (_cover != null) Destroy(_cover);
        }
    }
}
