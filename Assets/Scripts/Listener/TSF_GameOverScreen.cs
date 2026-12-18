using TSF.Gameplay;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace TSF.Listener
{
    /// <summary>The "game over" card: fade to black, a title and line, then R restarts the scene.</summary>
    public sealed class TSF_GameOverScreen : MonoBehaviour
    {
        [SerializeField] private float fadeSeconds = 1.2f;
        [SerializeField] private float restartDelaySeconds = 2.5f;

        private readonly TSF_PlayerFreezer _freezer = new TSF_PlayerFreezer();
        private string _title = "";
        private string _line = "";
        private float _time;
        private GUIStyle _titleStyle, _lineStyle, _hintStyle;
        private Texture2D _solid;

        public bool IsShowing { get; private set; }
        public string Title => _title;
        public float SecondsShowing => _time;
        public bool CanRestart => IsShowing && _time >= restartDelaySeconds;

        public void Show(string title, string line)
        {
            if (IsShowing) return;
            IsShowing = true;
            _title = title;
            _line = line;
            _time = 0f;
            _freezer.Freeze();
        }

        /// <summary>Freeze the player again (something else that had them frozen, like the patch panel, just let go).</summary>
        public void Refreeze()
        {
            if (!IsShowing) return;
            _freezer.Unfreeze();
            _freezer.Freeze();
        }

        /// <summary>Close the card without reloading (checkpoint respawn).</summary>
        public void Hide()
        {
            if (!IsShowing) return;
            IsShowing = false;
            _time = 0f;
            _freezer.Unfreeze();
        }

        public void Tick(float deltaTime)
        {
            if (IsShowing) _time += deltaTime;
        }

        private void Update()
        {
            Tick(Time.unscaledDeltaTime);
            Keyboard kb = Keyboard.current;
            bool checkpoint = TSF_Checkpoints.Instance != null && TSF_Checkpoints.Instance.Has;
            if (CanRestart && kb != null && kb.rKey.wasPressedThisFrame) { if (checkpoint) TSF_Checkpoints.Instance.Respawn(); else Restart(); }
            else if (CanRestart && checkpoint && kb != null && kb.nKey.wasPressedThisFrame) Restart();
            if (CanRestart && kb != null && kb.qKey.wasPressedThisFrame) Quit();
        }

        private void OnDisable()
        {
            TSF.Gameplay.TSF_PauseMenu.Blockers.Remove(BlocksPause);
            if (IsShowing)
            {
                IsShowing = false;
                _freezer.Unfreeze();
            }
        }

        private void OnEnable() { TSF.Gameplay.TSF_PauseMenu.Blockers.Add(BlocksPause); }
        private bool BlocksPause() => IsShowing;

        private static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        private static void Restart()
        {
            TSF.Gameplay.TSF_MainMenu.SkipMenuOnce = true;
#if UNITY_EDITOR
            string path = SceneManager.GetActiveScene().path;
            UnityEditor.SceneManagement.EditorSceneManager.LoadSceneInPlayMode(path, new LoadSceneParameters(LoadSceneMode.Single));
#else
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
#endif
        }

        private void OnGUI()
        {
            if (!IsShowing) return;
            GUI.depth = -6000;

            if (_solid == null)
            {
                _solid = new Texture2D(1, 1);
                _solid.SetPixel(0, 0, Color.white);
                _solid.Apply();
                _solid.hideFlags = HideFlags.HideAndDontSave;
                _titleStyle = new GUIStyle(GUI.skin.label) { fontSize = 48, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
                _titleStyle.normal.textColor = new Color(0.85f, 0.15f, 0.15f, 1f);
                _lineStyle = new GUIStyle(GUI.skin.label) { fontSize = 20, alignment = TextAnchor.MiddleCenter, wordWrap = true };
                _lineStyle.normal.textColor = new Color(0.9f, 0.9f, 0.9f, 1f);
                _hintStyle = new GUIStyle(_lineStyle) { fontSize = 14 };
                _hintStyle.normal.textColor = new Color(0.6f, 0.7f, 0.85f, 1f);
            }

            float fade = Mathf.Clamp01(_time / Mathf.Max(0.1f, fadeSeconds));
            Color prev = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, fade);
            GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), _solid);

            float text = Mathf.Clamp01((_time - fadeSeconds) / 1f);
            GUI.color = new Color(1f, 1f, 1f, text);
            float cx = Screen.width * 0.5f, cy = Screen.height * 0.5f;
            GUI.Label(new Rect(cx - 450f, cy - 80f, 900f, 80f), _title, _titleStyle);
            GUI.Label(new Rect(cx - 450f, cy + 10f, 900f, 60f), _line, _lineStyle);
            if (CanRestart)
            {
                var cp = TSF_Checkpoints.Instance;
                string hint = cp != null && cp.Has
                    ? "R  continue from checkpoint (" + cp.CheckpointName + ")   \u2022   N  restart chapter   \u2022   Q  quit"
                    : "Press R to try again   \u2022   Q to quit";
                GUI.Label(new Rect(cx - 450f, cy + 90f, 900f, 24f), hint, _hintStyle);
            }
            GUI.color = prev;
        }

        private void OnDestroy()
        {
            if (_solid != null) Destroy(_solid);
        }
    }
}
