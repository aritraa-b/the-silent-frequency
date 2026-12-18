using System;
using System.Reflection;
using TSF.Audio;
using TSF.Player;
using UnityEngine;

namespace TSF.Interaction
{
    /// <summary>
    /// Fuse-box readable overlay note extending TSF_Interactable (TSF_ReadableNote is sealed and forces
    /// emitSoundOnInteract = false in Awake). Opens the note card on E while emitting the fuse-box
    /// sound event once, and dismisses cleanly on E or Esc without re-emitting sound.
    /// </summary>
    public sealed class TSF_FuseBoxNote : TSF_Interactable
    {
        public static TSF_FuseBoxNote ActiveNote { get; private set; }

        [Header("Fuse Box Note Content")]
        [SerializeField] private string promptLabel = "Inspect Fuse Box";
        [SerializeField] private string noteTitle = "Fuse Box [PLACEHOLDER]";
        [SerializeField, TextArea(4, 12)] private string noteBody =
            "[PLACEHOLDER] The fuse panel is open. One fuse slot is empty. A spare fuse is needed before the breakers will hold.";

        private ITSFPlayerInput _input;
        private int _openedFrame = -1;
        private int _closedFrame = -1;

        private Texture2D _backdropTex;
        private GUIStyle _titleStyle;
        private GUIStyle _bodyStyle;
        private GUIStyle _hintStyle;

        public bool IsOpen { get; private set; }
        public string NoteTitle => noteTitle;
        public string NoteBody => noteBody;

        public event Action<bool> OnOpenChanged;

        public override string PromptText => promptLabel;

        private void Reset()
        {
            ConfigureSound(true, TSF_SoundCategory.Object, 0.15f, 3.0f);
        }

        private void OnDisable()
        {
            if (IsOpen) Close();
        }

        private void OnDestroy()
        {
            if (ActiveNote == this) ActiveNote = null;
            if (_backdropTex != null)
            {
                Destroy(_backdropTex);
                _backdropTex = null;
            }
        }

        public void ConfigureNote(string title, string body, string prompt = "Inspect Fuse Box")
        {
            noteTitle = title;
            noteBody = body;
            promptLabel = prompt;
        }

        public void Open()
        {
            if (TSF_ReadableNote.ActiveNote != null)
                TSF_ReadableNote.ActiveNote.Close();
            if (ActiveNote != null && ActiveNote != this)
                ActiveNote.Close();
            if (IsOpen) return;

            IsOpen = true;
            ActiveNote = this;
            _openedFrame = Time.frameCount;
            OnOpenChanged?.Invoke(true);
        }

        public void Close()
        {
            if (!IsOpen) return;
            IsOpen = false;
            _closedFrame = Time.frameCount;
            if (ActiveNote == this) ActiveNote = null;
            OnOpenChanged?.Invoke(false);
        }

        protected override bool ExecuteInteraction(TSF_InteractContext context)
        {
            if (Time.frameCount == _closedFrame)
                return false;

            if (IsOpen)
            {
                Close();
                return false;
            }

            _input = ResolveActiveInput(context);

            Open();
            return true;
        }

        private static ITSFPlayerInput ResolveActiveInput(TSF_InteractContext context)
        {
            TSF_InteractionRaycaster raycaster = context.Interactor != null
                ? context.Interactor.GetComponentInChildren<TSF_InteractionRaycaster>(true)
                : null;
            if (raycaster == null)
                raycaster = UnityEngine.Object.FindAnyObjectByType<TSF_InteractionRaycaster>();

            if (raycaster != null)
            {
                var field = typeof(TSF_InteractionRaycaster).GetField("_input", BindingFlags.Instance | BindingFlags.NonPublic);
                if (field?.GetValue(raycaster) is ITSFPlayerInput boundInput)
                    return boundInput;
            }

            if (context.Interactor != null)
            {
                foreach (var mb in context.Interactor.GetComponentsInChildren<MonoBehaviour>(true))
                {
                    if (mb is ITSFPlayerInput pi && mb.isActiveAndEnabled)
                        return pi;
                }
            }
            return null;
        }

        private void Update()
        {
            if (!IsOpen || Time.frameCount == _openedFrame || _input == null) return;
            if (_input.EscapePressed || _input.InteractPressed)
            {
                Close();
            }
        }

        private void EnsureStyles()
        {
            if (_backdropTex == null)
            {
                _backdropTex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
                _backdropTex.SetPixel(0, 0, new Color(0.08f, 0.08f, 0.07f, 0.90f));
                _backdropTex.Apply();
            }
            if (_titleStyle == null)
            {
                _titleStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 20,
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.UpperLeft,
                    wordWrap = true,
                };
                _titleStyle.normal.textColor = new Color(0.95f, 0.90f, 0.72f, 1f);
            }
            if (_bodyStyle == null)
            {
                _bodyStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 15,
                    alignment = TextAnchor.UpperLeft,
                    wordWrap = true,
                };
                _bodyStyle.normal.textColor = new Color(0.92f, 0.91f, 0.86f, 1f);
            }
            if (_hintStyle == null)
            {
                _hintStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 13,
                    fontStyle = FontStyle.Italic,
                    alignment = TextAnchor.LowerRight,
                };
                _hintStyle.normal.textColor = new Color(0.75f, 0.75f, 0.70f, 1f);
            }
        }

        private void OnGUI()
        {
            if (TSF.Audio.TSF_ScreenGate.HideGameUi) return;
            if (!IsOpen) return;
            EnsureStyles();

            float w = Mathf.Min(540f, Screen.width - 40f);
            float h = Mathf.Min(320f, Screen.height - 40f);
            float x = (Screen.width - w) * 0.5f;
            float y = (Screen.height - h) * 0.5f;

            GUI.DrawTexture(new Rect(x, y, w, h), _backdropTex);
            GUI.Label(new Rect(x + 20f, y + 18f, w - 40f, 36f), noteTitle, _titleStyle);
            GUI.Label(new Rect(x + 20f, y + 60f, w - 40f, h - 104f), noteBody, _bodyStyle);
            GUI.Label(new Rect(x + 20f, y + h - 34f, w - 40f, 22f), "[E / Esc] Close", _hintStyle);
        }
    }
}
