using System.Collections.Generic;
using TSF.Audio;
using TSF.Interaction;
using TSF.Player;
using UnityEngine;

namespace TSF.Gameplay
{
    /// <summary>
    /// The playable opening: you start on the forest road below the station, the screen fades in, and County
    /// Dispatch briefs you over the radio while you walk up. Controls are introduced as small hints when they become
    /// useful. The Listener does not hunt and objectives are not read out until you are through the front gate.
    /// </summary>
    public sealed class TSF_Opening : MonoBehaviour
    {
        [SerializeField] private TSF_PlayerMotor player;
        [SerializeField] private TSF_InteractionRaycaster raycaster;
        [SerializeField] private TSF_GameHud hud;
        [SerializeField] private TSF_PowerGrid grid;
        [SerializeField] private Vector3 startPosition = new Vector3(2.85f, 0.6f, 44f);
        [SerializeField] private float startYaw = 184.5f;
        [SerializeField] private float gateZ = 8f;               // walking past this line (toward the station) ends the opening
        [SerializeField] private float gateHalfWidth = 14f;
        [SerializeField] private float fadeSeconds = 3f;
        [SerializeField] private float briefingDelay = 4.2f;
        [SerializeField] private string walkObjective = "Walk up the road to Radio Station Nine.";

        public static readonly string[] Briefing = { "brief_1", "brief_2", "brief_3", "brief_4", "brief_5", "brief_6" };

        /// <summary>True from the start of the game until the player is through the front gate.</summary>
        public static bool Active { get; private set; }

        private float _time;
        private bool _briefingQueued;
        private bool _briefingOver;
        private bool _finished;
        private Vector3 _lastPos;
        private float _walked;
        private readonly Queue<string> _hints = new Queue<string>();
        private readonly HashSet<string> _shown = new HashSet<string>();
        private string _hint;
        private float _hintTime;
        private GUIStyle _hintStyle, _titleStyle;
        private Texture2D _black, _box;

        public bool Finished => _finished;
        public string CurrentHint => _hint;

        public void Configure(TSF_PlayerMotor motor, TSF_InteractionRaycaster interaction, TSF_GameHud gameHud, TSF_PowerGrid powerGrid,
            Vector3 start, float yaw, float gateLineZ)
        {
            player = motor; raycaster = interaction; hud = gameHud; grid = powerGrid;
            startPosition = start; startYaw = yaw; gateZ = gateLineZ;
        }

        private void Awake()
        {
            Active = enabled;
        }

        private void OnDisable()
        {
            Active = false;
            TSF_RadioVoiceCues.BriefingDone = true;
        }

        private void Start()
        {
            Active = true;
            TSF_RadioVoiceCues.BriefingDone = false;
            if (player != null)
            {
                player.ResetVelocityAndPose(startPosition, startYaw);
                _lastPos = player.transform.position;
            }
        }

        private void Hint(string text)
        {
            if (_shown.Add(text)) _hints.Enqueue(text);
        }

        private bool _begun;

        private void Update()
        {
            if (TSF_MainMenu.IsOpen) return;                 // the game starts when the menu closes
            if (!_begun)
            {
                _begun = true;
                if (hud != null) hud.Objective = walkObjective;
            }
            float dt = Time.deltaTime;
            _time += dt;

            if (!_briefingQueued && _time >= Mathf.Max(briefingDelay, 4.2f))
            {
                _briefingQueued = true;
                TSF_VoiceOver vo = TSF_VoiceOver.Instance;
                if (vo != null) foreach (string id in Briefing) vo.Say(id);
            }
            if (_briefingQueued && !_briefingOver)
            {
                TSF_VoiceOver vo = TSF_VoiceOver.Instance;
                if (vo == null || !vo.IsSpeaking) _briefingOver = true;
            }

            // control hints, each when it becomes useful
            if (_time >= fadeSeconds) Hint("W A S D   move        Mouse   look        Esc   pause");
            if (player != null)
            {
                Vector3 p = player.transform.position;
                _walked += new Vector2(p.x - _lastPos.x, p.z - _lastPos.z).magnitude;
                _lastPos = p;
                if (_walked > 4f) Hint("Left Shift   sprint        C   crouch        (the quieter, the better)");
                if (_walked > 10f) Hint("F   flashlight");
                if (!_finished && p.z < gateZ && Mathf.Abs(p.x) < gateHalfWidth) Finish();
            }
            if (raycaster != null && raycaster.CurrentFocus != null)
            {
                string type = raycaster.CurrentFocus.GetType().Name;
                Hint("E   interact");
                if (type.Contains("Dial")) Hint("E   turn the dial        Shift + E   turn it back");
            }
            if (_finished) Hint("J   journal        O   objective reminder");

            if (_finished && _briefingOver) TSF_RadioVoiceCues.BriefingDone = true;

            // hint display
            if (_hint != null)
            {
                _hintTime += dt;
                if (_hintTime > 5.5f) _hint = null;
            }
            if (_hint == null && _hints.Count > 0) { _hint = _hints.Dequeue(); _hintTime = 0f; }
        }

        /// <summary>Through the gate: the night begins.</summary>
        public void Finish()
        {
            if (_finished) return;
            _finished = true;
            Active = false;
            if (grid != null) grid.Evaluate();      // puts the real objective back
        }

        private void OnGUI()
        {
            if (_hintStyle == null)
            {
                _hintStyle = new GUIStyle(GUI.skin.label) { fontSize = 14, alignment = TextAnchor.MiddleLeft };
                _hintStyle.normal.textColor = new Color(0.85f, 0.85f, 0.8f);
                _titleStyle = new GUIStyle(GUI.skin.label) { fontSize = 34, alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
            }
            // textures made in an earlier Play session are destroyed on exit (fast Enter Play Mode keeps the styles), so check them on their own
            if (_black == null) { _black = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave }; _black.SetPixel(0, 0, Color.black); _black.Apply(); }
            if (_box == null) { _box = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave }; _box.SetPixel(0, 0, new Color(0f, 0f, 0f, 0.5f)); _box.Apply(); }

            if (TSF_MainMenu.IsOpen) return;
            // fade in from black after the chapter card
            float fade = 1f - Mathf.Clamp01((_time - 2.6f) / fadeSeconds);
            float card = Mathf.Clamp01((_time - 0.3f) / 0.8f) * (1f - Mathf.Clamp01((_time - 3.8f) / 1.0f));
            if (fade > 0f || card > 0f)
            {
                GUI.depth = -100;
                Color c = GUI.color;
                GUI.color = new Color(1f, 1f, 1f, fade);
                GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), _black);
                var small = TSF_UIStyle.Make(TSF_UIStyle.Mono, TSF_UIStyle.Px(22), TSF_UIStyle.Dim, TextAnchor.MiddleCenter);
                var big = TSF_UIStyle.Make(TSF_UIStyle.Title, TSF_UIStyle.Px(84), TSF_UIStyle.Ink, TextAnchor.MiddleCenter);
                GUI.color = new Color(1f, 1f, 1f, card);
                float cy = Screen.height * 0.42f;
                GUI.Label(new Rect(0f, cy - TSF_UIStyle.Px(60), Screen.width, TSF_UIStyle.Px(30)), "C H A P T E R   O N E", small);
                GUI.Label(new Rect(0f, cy - TSF_UIStyle.Px(20), Screen.width, TSF_UIStyle.Px(100)), "THE STATION", big);
                TSF_UIStyle.Fill(new Rect(Screen.width * 0.5f - TSF_UIStyle.Px(60), cy + TSF_UIStyle.Px(92), TSF_UIStyle.Px(120), 2f),
                    new Color(TSF_UIStyle.Accent.r, TSF_UIStyle.Accent.g, TSF_UIStyle.Accent.b, card));
                GUI.color = c;
            }

            if (_hint != null)
            {
                float a = Mathf.Clamp01(_hintTime / 0.4f) * Mathf.Clamp01((5.5f - _hintTime) / 0.6f);
                if (a <= 0f) return;
                Color c = GUI.color;
                GUI.color = new Color(1f, 1f, 1f, a);
                Vector2 size = _hintStyle.CalcSize(new GUIContent(_hint));
                var r = new Rect(24f, Screen.height - 120f, size.x + 28f, 34f);
                GUI.DrawTexture(r, _box);
                GUI.Label(new Rect(r.x + 14f, r.y, size.x + 4f, r.height), _hint, _hintStyle);
                GUI.color = c;
            }
        }
    }
}
