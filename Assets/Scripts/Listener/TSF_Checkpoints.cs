using TSF.Audio;
using TSF.Gameplay;
using TSF.Player;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TSF.Listener
{
    /// <summary>
    /// Chapter 1 checkpoints. Progress is never thrown away: being caught after a checkpoint keeps the world exactly
    /// as it is (fuse, breakers, generator, tapes, journal, doors) and only puts the player back at the checkpoint,
    /// with the Listener calmed and sent to the far side of its patrol. Milestones:
    ///   Generator running, Power restored, Whole sequence found, The tower answered (escape run), Past the gate.
    /// Created automatically in any scene that has a Listener, so it needs no scene rebuild.
    /// </summary>
    public sealed class TSF_Checkpoints : MonoBehaviour
    {
        public static TSF_Checkpoints Instance { get; private set; }

        private static readonly string[] Names = { "Generator running", "Power restored", "Whole sequence found", "The tower answered", "Past the gate" };

        private TSF_ListenerBrain _brain;
        private TSF_PlayerMotor _motor;
        private TSF_PlayerLook _look;
        private TSF_PowerGrid _grid;
        private TSF_GameHud _hud;
        private TSF_EndingSequence _ending;
        private TSF_GameOverScreen _gameOver;

        private int _next;                 // index of the next milestone to reach
        private bool _pending;             // the milestone is reached, waiting for a safe moment to record it
        private bool _has;
        private Vector3 _pos;
        private float _yaw;
        private string _name = "";
        private float _toast = -10f, _fadeIn = -10f;
        private GUIStyle _small, _big;

        public bool Has => _has;
        public string CheckpointName => _name;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            Ensure();
        }

        private static void OnSceneLoaded(Scene s, LoadSceneMode m) { Ensure(); }

        private static void Ensure()
        {
            if (Instance != null) return;
            // any chapter with something hunting the player, or walk-in checkpoints (Chapter 2+)
            if (FindAnyObjectByType<TSF_ListenerBrain>() == null && FindAnyObjectByType<TSF_CreatureBase>() == null
                && FindAnyObjectByType<TSF_CheckpointTrigger>() == null) return;
            new GameObject("TSF_Checkpoints").AddComponent<TSF_Checkpoints>();
        }

        private void Awake() { Instance = this; }
        private void OnDestroy() { if (Instance == this) Instance = null; }

        private void Start()
        {
            _brain = FindAnyObjectByType<TSF_ListenerBrain>();
            _motor = FindAnyObjectByType<TSF_PlayerMotor>();
            _look = _motor != null ? _motor.GetComponent<TSF_PlayerLook>() : null;
            _grid = FindAnyObjectByType<TSF_PowerGrid>();
            _hud = FindAnyObjectByType<TSF_GameHud>();
            _ending = FindAnyObjectByType<TSF_EndingSequence>();
            _gameOver = FindAnyObjectByType<TSF_GameOverScreen>();
        }

        private bool Reached(int i)
        {
            switch (i)
            {
                case 0: return _grid != null && (_grid.HasRunningGenerator || _grid.MainPower);
                case 1: return _grid != null && _grid.MainPower;
                case 2: return _hud != null && !string.IsNullOrEmpty(_hud.Objective) && _hud.Objective.StartsWith("You have the whole sequence");
                case 3: return _ending != null && _ending.State == TSF_EndingSequence.EndingState.Answered;
                case 4: return _ending != null && _ending.State == TSF_EndingSequence.EndingState.Answered && _ending.GatePassed;
            }
            return false;
        }

        private void Update()
        {
            if (_motor == null) return;
            if (_ending != null && _ending.State == TSF_EndingSequence.EndingState.Escaped) return;

            // skip ahead over milestones already behind us (e.g. the sequence before the power, in an odd order)
            while (!_pending && _next < Names.Length && Reached(_next)) { _pending = true; }
            if (!_pending) return;

            // record only at a safe moment: standing on the ground, not hiding, not being shown the game over card
            if (TSF_Hiding.IsHidden || (_gameOver != null && _gameOver.IsShowing)) return;
            var cc = _motor.GetComponent<CharacterController>();
            if (cc != null && !cc.isGrounded) return;

            int reached = _next;
            while (reached + 1 < Names.Length && Reached(reached + 1)) reached++;
            _pos = _motor.transform.position;
            _yaw = _look != null ? _look.transform.eulerAngles.y : _motor.transform.eulerAngles.y;
            _name = Names[reached];
            _has = true;
            _next = reached + 1;
            _pending = false;
            _toast = Time.unscaledTime;
        }

        /// <summary>Record a checkpoint now (walk-in checkpoints in Chapter 2+; Chapter 1 uses its milestones).</summary>
        public void Record(string checkpointName, Vector3 position, float yaw)
        {
            _pos = position; _yaw = yaw; _name = checkpointName; _has = true;
            _toast = Time.unscaledTime;
        }

        /// <summary>Back to the last checkpoint, world progress kept. Called from the game over card.</summary>
        public void Respawn()
        {
            if (!_has) return;
            if (TSF_Hiding.Instance != null) TSF_Hiding.Instance.Expose();
            if (_gameOver != null) _gameOver.Hide();
            _motor.ResetVelocityAndPose(_pos, _yaw);
            if (_look != null) _look.SetOrientation(_yaw, 0f);
            // every creature in the scene: the Chapter 1 Listener and the Chapter 2+ creatures alike
            foreach (MonoBehaviour mb in FindObjectsByType<MonoBehaviour>())
                if (mb is TSF_ICreature creature) creature.RespawnAway(_pos, 4f);
            TSF_C3_Battery.Instance?.EnsureAtLeast(0.3f);   // Chapter 3: a retry never starts in the dark
            TSF_VoiceOver.Instance?.Interrupt();
            _fadeIn = Time.unscaledTime;
        }

        private void OnGUI()
        {
            float now = Time.unscaledTime;
            if (now - _fadeIn < 1.4f)
            {
                GUI.depth = -5900;
                TSF_UIStyle.Fill(new Rect(0, 0, Screen.width, Screen.height), new Color(0, 0, 0, 1f - Mathf.Clamp01((now - _fadeIn) / 1.4f)));
            }
            float t = now - _toast;
            if (t > 3.5f) return;
            if (TSF_ScreenGate.HideGameUi) return;
            if (_small == null)
            {
                _small = TSF_UIStyle.Make(TSF_UIStyle.Mono, TSF_UIStyle.Px(15), TSF_UIStyle.Accent);
                _big = TSF_UIStyle.Make(TSF_UIStyle.Mono, TSF_UIStyle.Px(19), TSF_UIStyle.Ink);
            }
            float a = Mathf.Clamp01(t / 0.3f) * Mathf.Clamp01((3.5f - t) / 0.6f);
            Color prev = GUI.color;
            GUI.color = new Color(1, 1, 1, a);
            float x = TSF_UIStyle.Px(32), y = Screen.height - TSF_UIStyle.Px(150);
            TSF_UIStyle.Fill(new Rect(x - 12f, y + 2f, 3f, TSF_UIStyle.Px(46)), TSF_UIStyle.Accent);
            GUI.Label(new Rect(x, y, 600f, TSF_UIStyle.Px(22)), "CHECKPOINT", _small);
            GUI.Label(new Rect(x, y + TSF_UIStyle.Px(22), 600f, TSF_UIStyle.Px(26)), _name, _big);
            GUI.color = prev;
        }
    }
}
