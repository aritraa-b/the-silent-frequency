using UnityEngine;

namespace TSF.Interaction
{
    /// <summary>
    /// Minimal asset-free OnGUI center dot and focus prompt driven by TSF_InteractionRaycaster.
    /// </summary>
    public sealed class TSF_InteractionPrompt : MonoBehaviour
    {
        [SerializeField] private TSF_InteractionRaycaster raycaster;
        [SerializeField] private float dotSize = 4f;
        [SerializeField] private float promptOffsetY = 26f;
        [SerializeField] private int fontSize = 18;

        private Texture2D _dotTex;
        private GUIStyle _labelStyle;
        private string _lastRawPrompt = string.Empty;
        private string _formattedPrompt = string.Empty;

        public bool IsDotVisible => isActiveAndEnabled && raycaster != null && TSF_ReadableNote.ActiveNote == null;
        public bool IsPromptVisible => IsDotVisible && raycaster.CurrentFocus != null && !string.IsNullOrEmpty(DisplayedPromptText);
        public string DisplayedPromptText
        {
            get
            {
                if (raycaster == null || raycaster.CurrentFocus == null || TSF_ReadableNote.ActiveNote != null)
                {
                    return string.Empty;
                }
                string raw = raycaster.CurrentPrompt;
                if (!ReferenceEquals(raw, _lastRawPrompt))
                {
                    _lastRawPrompt = raw;
                    _formattedPrompt = string.IsNullOrEmpty(raw)
                        ? string.Empty
                        : (raw == "Locked" ? "Locked" : "[E] " + raw);
                }
                return _formattedPrompt;
            }
        }

        public void SetRaycaster(TSF_InteractionRaycaster target)
        {
            raycaster = target;
        }

        private void Awake()
        {
            if (raycaster == null)
            {
                raycaster = GetComponentInChildren<TSF_InteractionRaycaster>();
                if (raycaster == null) raycaster = GetComponentInParent<TSF_InteractionRaycaster>();
            }
        }

        private void OnDestroy()
        {
            if (_dotTex != null)
            {
                Destroy(_dotTex);
                _dotTex = null;
            }
        }

        private void EnsureGuiResources()
        {
            if (_dotTex == null)
            {
                _dotTex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
                _dotTex.SetPixel(0, 0, Color.white);
                _dotTex.Apply();
            }
            if (_labelStyle == null)
            {
                _labelStyle = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.MiddleCenter,
                    fontSize = fontSize,
                    fontStyle = FontStyle.Bold,
                };
                _labelStyle.normal.textColor = new Color(0.95f, 0.96f, 0.92f, 1f);
            }
        }

        private void OnGUI()
        {
            if (TSF.Audio.TSF_ScreenGate.HideGameUi) return;
            if (!IsDotVisible) return;
            EnsureGuiResources();

            float cx = Screen.width * 0.5f;
            float cy = Screen.height * 0.5f;
            string prompt = DisplayedPromptText;
            bool hasFocus = !string.IsNullOrEmpty(prompt);

            Color prevColor = GUI.color;
            GUI.color = hasFocus ? new Color(1f, 0.92f, 0.55f, 0.95f) : new Color(1f, 1f, 1f, 0.65f);
            float half = dotSize * 0.5f;
            GUI.DrawTexture(new Rect(cx - half, cy - half, dotSize, dotSize), _dotTex);
            GUI.color = prevColor;

            if (hasFocus)
            {
                GUI.Label(new Rect(cx - 220f, cy + promptOffsetY - 16f, 440f, 32f), prompt, _labelStyle);
            }
        }
    }
}
