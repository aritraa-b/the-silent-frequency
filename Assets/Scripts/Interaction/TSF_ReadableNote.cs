using System;
using UnityEngine;

namespace TSF.Interaction
{
    /// <summary>
    /// Readable note prop displaying a non-blocking OnGUI text overlay.
    /// Silent when opened; dismissed via E or Esc through TSF_InteractionRaycaster or Close().
    /// </summary>
    public sealed class TSF_ReadableNote : TSF_Interactable
    {
        public static TSF_ReadableNote ActiveNote { get; private set; }

        [Header("Note Content (Placeholder Allowed in U2b)")]
        [SerializeField] private string promptLabel = "Read Note";
        [SerializeField] private string noteTitle = "Field Note [PLACEHOLDER]";
        [SerializeField, TextArea(4, 12)] private string noteBody = "[PLACEHOLDER] Note contents pending final narrative pass.";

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
            emitSoundOnInteract = false;
            soundLoudness = 0f;
            soundRadius = 0f;
        }

        private void Awake()
        {
            emitSoundOnInteract = false;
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

        public void ConfigureNote(string title, string body, string prompt = "Read Note")
        {
            noteTitle = title;
            noteBody = body;
            promptLabel = prompt;
        }

        public void Open()
        {
            if (ActiveNote != null && ActiveNote != this)
            {
                ActiveNote.Close();
            }
            if (IsOpen) return;
            IsOpen = true;
            ActiveNote = this;
            OnOpenChanged?.Invoke(true);
        }

        public void Close()
        {
            if (!IsOpen) return;
            IsOpen = false;
            if (ActiveNote == this) ActiveNote = null;
            OnOpenChanged?.Invoke(false);
        }

        protected override bool ExecuteInteraction(TSF_InteractContext context)
        {
            if (IsOpen) Close();
            else Open();
            return false;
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
