using UnityEngine;

namespace TSF.Gameplay
{
    /// <summary>Shared look for the menus: Anton titles, Anonymous Pro menu text, Fira Sans body, a red radio accent.</summary>
    public static class TSF_UIStyle
    {
        public static Font Title, Mono, MonoBold, Body;
        public static readonly Color Ink = new Color(0.86f, 0.84f, 0.78f);
        public static readonly Color Dim = new Color(0.56f, 0.6f, 0.66f);
        public static readonly Color Accent = new Color(0.86f, 0.16f, 0.12f);
        public static readonly Color Warm = new Color(0.85f, 0.72f, 0.48f);

        private static Texture2D _white;
        public static Texture2D White
        {
            get
            {
                if (_white == null) { _white = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave }; _white.SetPixel(0, 0, Color.white); _white.Apply(); }
                return _white;
            }
        }

        public static void SetFonts(Font title, Font mono, Font monoBold, Font body)
        {
            if (title != null) Title = title;
            if (mono != null) Mono = mono;
            if (monoBold != null) MonoBold = monoBold;
            if (body != null) Body = body;
        }

        public static GUIStyle Make(Font f, int size, Color c, TextAnchor anchor = TextAnchor.MiddleLeft, FontStyle style = FontStyle.Normal)
        {
            var s = new GUIStyle(GUI.skin.label) { font = f, fontSize = size, alignment = anchor, fontStyle = f == null ? style : FontStyle.Normal, richText = true, wordWrap = false };
            s.normal.textColor = c;
            return s;
        }

        /// <summary>Scale text with the screen (designed at 1080p).</summary>
        public static int Px(float size) => Mathf.Max(10, Mathf.RoundToInt(size * Screen.height / 1080f));

        public static void Fill(Rect r, Color c)
        {
            Color p = GUI.color; GUI.color = c; GUI.DrawTexture(r, White); GUI.color = p;
        }

        /// <summary>Left-to-right dark gradient behind the menu column.</summary>
        public static void SideShade(float width, float alpha)
        {
            const int steps = 24;
            for (int i = 0; i < steps; i++)
            {
                float t = i / (float)steps;
                Fill(new Rect(width * t, 0f, width / steps + 1f, Screen.height), new Color(0.01f, 0.015f, 0.03f, alpha * (1f - t * t)));
            }
        }
    }
}
