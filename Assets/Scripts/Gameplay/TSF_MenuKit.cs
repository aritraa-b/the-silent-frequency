using UnityEngine;

namespace TSF.Gameplay
{
    /// <summary>
    /// IMGUI widgets shared by the main menu and the pause menu: menu items with a hover bar and a soft radio blip,
    /// slim sliders and toggles, and the settings page.
    /// </summary>
    public static class TSF_MenuKit
    {
        private static GUIStyle _item, _itemHover, _itemOff, _label, _value, _small, _track, _thumb;
        private static Texture2D _trackTex, _thumbTex;
        private static AudioSource _blipSource;
        private static AudioClip _blip;
        private static string _lastHover;
        private static int _lastSize;

        private static void Ensure()
        {
            int size = TSF_UIStyle.Px(30);
            if (_item != null && size == _lastSize) return;
            _lastSize = size;
            Font f = TSF_UIStyle.Mono;
            _item = TSF_UIStyle.Make(f, size, TSF_UIStyle.Ink);
            _itemHover = TSF_UIStyle.Make(TSF_UIStyle.MonoBold ?? f, size, Color.white);
            _itemOff = TSF_UIStyle.Make(f, size, new Color(0.4f, 0.42f, 0.46f));
            _label = TSF_UIStyle.Make(f, TSF_UIStyle.Px(22), TSF_UIStyle.Ink);
            _value = TSF_UIStyle.Make(f, TSF_UIStyle.Px(22), TSF_UIStyle.Warm, TextAnchor.MiddleRight);
            _small = TSF_UIStyle.Make(f, TSF_UIStyle.Px(17), TSF_UIStyle.Dim);
            if (_trackTex == null)
            {
                _trackTex = Solid(new Color(0.5f, 0.52f, 0.56f, 0.55f));
                _thumbTex = Solid(TSF_UIStyle.Ink);
            }
            _track = new GUIStyle { margin = new RectOffset(), padding = new RectOffset(), border = new RectOffset() };   // drawn by hand
            _thumb = new GUIStyle { fixedWidth = ThumbW, fixedHeight = ThumbH, margin = new RectOffset() };
            _thumb.normal.background = _thumbTex; _thumb.hover.background = _thumbTex; _thumb.active.background = _thumbTex;
        }

        private static Texture2D Solid(Color c)
        {
            var t = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
            t.SetPixel(0, 0, c); t.Apply(); return t;
        }

        private static void Blip()
        {
            if (_blip == null)
            {
                const int rate = 22050; int n = rate / 25;
                var d = new float[n];
                var rnd = new System.Random(7);
                for (int i = 0; i < n; i++)
                {
                    float t = i / (float)rate, env = Mathf.Exp(-t * 90f);
                    d[i] = env * (0.5f * Mathf.Sin(2f * Mathf.PI * 1250f * t) + 0.25f * (float)(rnd.NextDouble() * 2 - 1));
                }
                _blip = AudioClip.Create("TSF_MenuBlip", n, 1, rate, false); _blip.SetData(d, 0);
            }
            if (_blipSource == null)
            {
                var go = new GameObject("TSF_MenuBlip") { hideFlags = HideFlags.HideAndDontSave };
                go.SetActive(false);
                _blipSource = go.AddComponent<AudioSource>();
                _blipSource.playOnAwake = false; _blipSource.spatialBlend = 0f; _blipSource.ignoreListenerPause = true;
                go.SetActive(true);
            }
            _blipSource.PlayOneShot(_blip, 0.35f);
        }

        /// <summary>A menu line. Returns true when clicked.</summary>
        public static bool Item(Rect r, string label, bool enabled = true)
        {
            Ensure();
            bool hover = enabled && r.Contains(Event.current.mousePosition);
            if (hover && Event.current.type == EventType.Repaint && _lastHover != label) { _lastHover = label; Blip(); }
            if (!hover && _lastHover == label && Event.current.type == EventType.Repaint) _lastHover = null;
            if (hover)
            {
                TSF_UIStyle.Fill(new Rect(r.x - 18f, r.y + r.height * 0.22f, 4f, r.height * 0.56f), TSF_UIStyle.Accent);
                GUI.Label(new Rect(r.x + 10f, r.y, r.width, r.height), label, _itemHover);
            }
            else GUI.Label(r, label, enabled ? _item : _itemOff);
            return enabled && GUI.Button(r, GUIContent.none, GUIStyle.none);
        }

        // Settings rows: label | control | value, on one baseline. The slider track is drawn by hand and the
        // IMGUI slider (invisible track, visible thumb) sits on a rect exactly as tall as the thumb, centred on the
        // row, so the thumb sits ON the line instead of hanging below it.
        private const float ThumbW = 12f, ThumbH = 22f;

        private static void Columns(Rect r, out Rect label, out Rect control, out Rect value)
        {
            float labelW = r.width * 0.42f, valueW = TSF_UIStyle.Px(110);
            label = new Rect(r.x, r.y, labelW, r.height);
            value = new Rect(r.xMax - valueW, r.y, valueW, r.height);
            control = new Rect(label.xMax, r.y, value.x - label.xMax - TSF_UIStyle.Px(24), r.height);
        }

        private static float Slider(Rect r, string label, float v, float min, float max, string shown)
        {
            Ensure();
            Columns(r, out Rect lr, out Rect cr, out Rect vr);
            GUI.Label(lr, label, _label);
            GUI.Label(vr, shown, _value);
            float cy = cr.y + cr.height * 0.5f;
            TSF_UIStyle.Fill(new Rect(cr.x, cy - 1.5f, cr.width, 3f), new Color(0.5f, 0.52f, 0.56f, 0.55f));
            float k = Mathf.InverseLerp(min, max, v);
            TSF_UIStyle.Fill(new Rect(cr.x, cy - 1.5f, cr.width * k, 3f), TSF_UIStyle.Accent);
            var sr = new Rect(cr.x - ThumbW * 0.5f, cy - ThumbH * 0.5f, cr.width + ThumbW, ThumbH);
            return GUI.HorizontalSlider(sr, v, min, max, _track, _thumb);
        }

        private static bool Toggle(Rect r, string label, bool v)
        {
            Ensure();
            Columns(r, out Rect lr, out Rect cr, out Rect vr);
            GUI.Label(lr, label, _label);
            // a small switch in the control column, its state in the value column
            float cy = cr.y + cr.height * 0.5f, sw = TSF_UIStyle.Px(46), sh = TSF_UIStyle.Px(20);
            var box = new Rect(cr.x, cy - sh * 0.5f, sw, sh);
            TSF_UIStyle.Fill(box, v ? new Color(TSF_UIStyle.Accent.r, TSF_UIStyle.Accent.g, TSF_UIStyle.Accent.b, 0.85f) : new Color(0.5f, 0.52f, 0.56f, 0.45f));
            float kx = v ? box.xMax - sh + 3f : box.x + 3f;
            TSF_UIStyle.Fill(new Rect(kx, box.y + 3f, sh - 6f, sh - 6f), TSF_UIStyle.Ink);
            GUI.Label(vr, v ? "ON" : "OFF", _value);
            var hit = new Rect(lr.x, r.y, r.width, r.height);
            if (GUI.Button(hit, GUIContent.none, GUIStyle.none)) { Blip(); GUI.changed = true; return !v; }
            return v;
        }

        /// <summary>The settings page. Returns true when the player chose BACK.</summary>
        public static bool Settings(Rect area)
        {
            Ensure();
            TSF_GameSettings.Load();
            float row = TSF_UIStyle.Px(52), y = area.y;
            var heading = TSF_UIStyle.Make(TSF_UIStyle.Title, TSF_UIStyle.Px(54), TSF_UIStyle.Ink);
            GUI.Label(new Rect(area.x, y, area.width, TSF_UIStyle.Px(70)), "SETTINGS", heading);
            y += TSF_UIStyle.Px(90);

            TSF_GameSettings.Sensitivity = Slider(new Rect(area.x, y, area.width, row), "Mouse sensitivity", TSF_GameSettings.Sensitivity, 0.03f, 0.45f,
                Mathf.RoundToInt(TSF_GameSettings.Sensitivity / 0.15f * 100f) + "%"); y += row;
            TSF_GameSettings.InvertY = Toggle(new Rect(area.x, y, area.width, row), "Invert mouse Y", TSF_GameSettings.InvertY); y += row;
            TSF_GameSettings.MasterVolume = Slider(new Rect(area.x, y, area.width, row), "Volume", TSF_GameSettings.MasterVolume, 0f, 1f,
                Mathf.RoundToInt(TSF_GameSettings.MasterVolume * 100f) + "%"); y += row;
            TSF_GameSettings.Brightness = Slider(new Rect(area.x, y, area.width, row), "Brightness", TSF_GameSettings.Brightness, -0.8f, 1.2f,
                (TSF_GameSettings.Brightness >= 0 ? "+" : "") + TSF_GameSettings.Brightness.ToString("0.0")); y += row;
            TSF_GameSettings.Subtitles = Toggle(new Rect(area.x, y, area.width, row), "Radio subtitles", TSF_GameSettings.Subtitles); y += row;
            TSF_GameSettings.Fullscreen = Toggle(new Rect(area.x, y, area.width, row), "Fullscreen", TSF_GameSettings.Fullscreen); y += row;
            if (GUI.changed) TSF_GameSettings.Apply();

            y += row * 0.6f;
            GUI.Label(new Rect(area.x, y, area.width, row), "Settings are saved automatically.", _small);
            y += row * 1.2f;
            if (Item(new Rect(area.x, y, area.width, TSF_UIStyle.Px(50)), "BACK") ||
                (Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.Escape))
            {
                TSF_GameSettings.Save();
                return true;
            }
            return false;
        }
    }
}
