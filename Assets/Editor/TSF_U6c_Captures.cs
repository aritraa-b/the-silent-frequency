using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using TSF.Doors;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace TSF.Editor
{
    /// <summary>
    /// Job 4 captures for TSF_U6c_LightingTest.unity into Captures/U6c/ (01, 06, 09b, 10, 12, 15)
    /// plus U6b vs U6c full-frame and glass-pane ROI comparisons. Never modifies any scene.
    /// </summary>
    public static class TSF_U6c_Captures
    {
        private const string U6cScenePath = "Assets/Scenes/TSF_U6c_LightingTest.unity";
        private const string U6bScenePath = "Assets/Scenes/TSF_U6b_LightingTest.unity";
        private const string OutDir = "/Users/aritra/Documents/Unity/THE SILENT FREQUENCY/Captures/U6c";
        private const string U6bDir = "/Users/aritra/Documents/Unity/THE SILENT FREQUENCY/Captures/U6b";
        private const string ReportPath = "/tmp/tsf_u6c_captures_report.txt";

        private struct Stats
        {
            public double Mean, Below005, Above080, P999;
            public double MeanR, MeanG, MeanB;
        }

        [MenuItem("TSF/U6c/Run Job 4 Captures & Comparison")]
        public static void CaptureAll()
        {
            var sb = new StringBuilder();
            sb.AppendLine("=== TSF U6c BATCHMODE GRAPHICS CAPTURES (1280x800) ===");
            sb.AppendLine($"GraphicsDevice: {SystemInfo.graphicsDeviceName} ({SystemInfo.graphicsDeviceType}), shaderLevel={SystemInfo.graphicsShaderLevel}");

            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                sb.AppendLine("CAPTURES_UNAVAILABLE: Null graphics device.");
                File.WriteAllText(ReportPath, sb.ToString(), Encoding.UTF8);
                return;
            }

            Directory.CreateDirectory(OutDir);

            var shots = new (string file, Vector3 pos, Vector3 lookAt, string u6bFile, string desc)[]
            {
                ("01_Entrance_Approach.png",     new Vector3( 1.80f, 2.20f, 24.00f), new Vector3( 0.00f, 1.80f,  0.00f), "01_Entrance_Approach.png",     "Entrance approach (warmed)"),
                ("06_RoomD_From_D2.png",         new Vector3(-2.05f, 2.05f, -4.40f), new Vector3(-4.40f, 1.50f, -5.50f), "06_RoomD_From_D2.png",         "Room D from D2 doorway"),
                ("09b_RoomB_Looking_East.png",   new Vector3( 0.00f, 2.19f, -7.70f), new Vector3(-5.20f, 1.00f, -8.10f), "09b_RoomB_Looking_East.png",   "Room B looking east, eye Z=2.19"),
                ("10_RoomB_Operator_Console.png",new Vector3(-3.85f, 2.11f, -8.10f), new Vector3(-4.95f, 1.05f, -8.10f), "10_RoomB_Operator_Console.png","Room B operator console"),
                ("12_RoomB_Desk_And_WinRear.png",new Vector3(-1.80f, 1.95f, -7.80f), new Vector3(-1.50f, 1.45f,-10.10f), "12_RoomB_Desk_And_WinRear.png","Room B Desk/DeskLamp & WIN_REAR"),
                ("15_Entrance_Window_Target.png",new Vector3( 1.80f, 2.20f, 24.00f), new Vector3( 0.00f, 2.10f,  0.00f), null,                           "Entrance approach aimed at lit station windows (0, 2.10, 0)"),
            };

            // Render U6c (after DynamicGI + 3 warmup renders so Frame-1 artifact cannot occur)
            SetupSceneAndCam(U6cScenePath, out Camera cam, out RenderTexture rt, out Texture2D tex);
            for (int w = 0; w < 3; w++)
            {
                cam.transform.position = shots[0].pos;
                cam.transform.LookAt(shots[0].lookAt, Vector3.up);
                cam.Render();
            }

            var u6cGlassRects = new Dictionary<string, (int x0, int x1, int y0Top, int y1Top, string winName)>();
            var u6cPixels = new Dictionary<string, Color32[]>();

            foreach (var s in shots)
            {
                cam.transform.position = s.pos;
                cam.transform.LookAt(s.lookAt, Vector3.up);
                cam.Render();

                RenderTexture prev = RenderTexture.active;
                RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, 1280, 800), 0, 0);
                tex.Apply();
                RenderTexture.active = prev;

                string outPath = Path.Combine(OutDir, s.file);
                File.WriteAllBytes(outPath, tex.EncodeToPNG());
                long sz = new FileInfo(outPath).Length;

                Color32[] px = tex.GetPixels32();
                u6cPixels[s.file] = px;
                Stats st = ComputeStats(px, 1280, 800, 0, 1280, 0, 800);
                sb.AppendLine($"U6C|{s.file,-30}|pos={VecStr(s.pos)}|target={VecStr(s.lookAt)}|bytes={sz}|mean={st.Mean:F4}|below0.05={st.Below005:F4}|above0.80={st.Above080:F4}|p99.9={st.P999:F4}|{s.desc}");

                if (s.file == "06_RoomD_From_D2.png")
                {
                    var rect = ProjectWindowGlassRect(cam, "TSF_Station_Window_East_1", 1280, 800);
                    u6cGlassRects[s.file] = rect;
                    Stats gSt = ComputeStatsTopDown(px, 1280, 800, rect.x0, rect.x1, rect.y0Top, rect.y1Top);
                    sb.AppendLine($"  GLASS_ROI_U6C|06|{rect.winName}|rect_px=(x={rect.x0}..{rect.x1},y_top={rect.y0Top}..{rect.y1Top})|RGB=({gSt.MeanR:F4},{gSt.MeanG:F4},{gSt.MeanB:F4})|meanL={gSt.Mean:F4}");
                }
                else if (s.file == "15_Entrance_Window_Target.png")
                {
                    // Pick the most central visible lit front window (TSF_Station_Window_A vs Front_R)
                    var rA = ProjectWindowGlassRect(cam, "TSF_Station_Window_A", 1280, 800);
                    var rFR = ProjectWindowGlassRect(cam, "TSF_Station_Window_Front_R", 1280, 800);
                    var chosen = ((rFR.x1 - rFR.x0) * (rFR.y1Top - rFR.y0Top) >= (rA.x1 - rA.x0) * (rA.y1Top - rA.y0Top)) ? rFR : rA;
                    u6cGlassRects[s.file] = chosen;
                    Stats gSt = ComputeStatsTopDown(px, 1280, 800, chosen.x0, chosen.x1, chosen.y0Top, chosen.y1Top);
                    sb.AppendLine($"  GLASS_ROI_U6C|15|{chosen.winName}|rect_px=(x={chosen.x0}..{chosen.x1},y_top={chosen.y0Top}..{chosen.y1Top})|RGB=({gSt.MeanR:F4},{gSt.MeanG:F4},{gSt.MeanB:F4})|meanL={gSt.Mean:F4}");
                    // Also report the other front window rect for completeness
                    var other = chosen.winName == rFR.winName ? rA : rFR;
                    Stats oSt = ComputeStatsTopDown(px, 1280, 800, other.x0, other.x1, other.y0Top, other.y1Top);
                    sb.AppendLine($"  GLASS_ROI_U6C|15|{other.winName}|rect_px=(x={other.x0}..{other.x1},y_top={other.y0Top}..{other.y1Top})|RGB=({oSt.MeanR:F4},{oSt.MeanG:F4},{oSt.MeanB:F4})|meanL={oSt.Mean:F4}");
                }
            }
            CleanupCam(cam, rt, tex);

            // Compare U6b PNGs on disk + in-memory warmed U6b (including Capture 15 and Capture 01 warmed)
            foreach (var s in shots)
            {
                if (!string.IsNullOrEmpty(s.u6bFile))
                {
                    string p = Path.Combine(U6bDir, s.u6bFile);
                    if (File.Exists(p))
                    {
                        var ld = new Texture2D(2, 2, TextureFormat.RGB24, false);
                        ld.LoadImage(File.ReadAllBytes(p));
                        Color32[] oldPx = ld.GetPixels32();
                        Stats st = ComputeStats(oldPx, ld.width, ld.height, 0, ld.width, 0, ld.height);
                        sb.AppendLine($"U6B_DISK|{s.u6bFile,-30}|bytes={new FileInfo(p).Length}|mean={st.Mean:F4}|below0.05={st.Below005:F4}|above0.80={st.Above080:F4}|p99.9={st.P999:F4}");
                        if (u6cGlassRects.TryGetValue(s.file, out var rect))
                        {
                            Stats gSt = ComputeStatsTopDown(oldPx, ld.width, ld.height, rect.x0, rect.x1, rect.y0Top, rect.y1Top);
                            sb.AppendLine($"  GLASS_ROI_U6B_DISK|06|{rect.winName}|rect_px=(x={rect.x0}..{rect.x1},y_top={rect.y0Top}..{rect.y1Top})|RGB=({gSt.MeanR:F4},{gSt.MeanG:F4},{gSt.MeanB:F4})|meanL={gSt.Mean:F4}");
                        }
                        UnityEngine.Object.DestroyImmediate(ld);
                    }
                }
            }

            // Render U6b warmed in-memory for clean apples-to-apples comparison on 01, 06, 15 (never written to Captures/U6b/)
            SetupSceneAndCam(U6bScenePath, out cam, out rt, out tex);
            for (int w = 0; w < 3; w++)
            {
                cam.transform.position = shots[0].pos;
                cam.transform.LookAt(shots[0].lookAt, Vector3.up);
                cam.Render();
            }
            foreach (var s in shots)
            {
                cam.transform.position = s.pos;
                cam.transform.LookAt(s.lookAt, Vector3.up);
                cam.Render();
                RenderTexture prev = RenderTexture.active;
                RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, 1280, 800), 0, 0);
                tex.Apply();
                RenderTexture.active = prev;
                Color32[] px = tex.GetPixels32();
                Stats st = ComputeStats(px, 1280, 800, 0, 1280, 0, 800);
                sb.AppendLine($"U6B_WARM|{s.file,-30}|mean={st.Mean:F4}|below0.05={st.Below005:F4}|above0.80={st.Above080:F4}|p99.9={st.P999:F4}");
                if (s.file == "06_RoomD_From_D2.png" || s.file == "15_Entrance_Window_Target.png")
                {
                    var rect = u6cGlassRects[s.file];
                    Stats gSt = ComputeStatsTopDown(px, 1280, 800, rect.x0, rect.x1, rect.y0Top, rect.y1Top);
                    sb.AppendLine($"  GLASS_ROI_U6B_WARM|{(s.file.StartsWith("06") ? "06" : "15")}|{rect.winName}|rect_px=(x={rect.x0}..{rect.x1},y_top={rect.y0Top}..{rect.y1Top})|RGB=({gSt.MeanR:F4},{gSt.MeanG:F4},{gSt.MeanB:F4})|meanL={gSt.Mean:F4}");
                }
            }
            CleanupCam(cam, rt, tex);

            File.WriteAllText(ReportPath, sb.ToString(), Encoding.UTF8);
            Debug.Log(sb.ToString());
        }

        private static (int x0, int x1, int y0Top, int y1Top, string winName) ProjectWindowGlassRect(Camera cam, string winName, int w, int h)
        {
            GameObject go = GameObject.Find(winName);
            Bounds b = go.GetComponentInChildren<Renderer>(true).bounds;
            // Shrink by 25% on each axis around center to stay inside the inner glass pane (exclude wooden frame)
            Vector3 c = b.center;
            Vector3 e = b.extents * 0.55f;
            float minX = w, maxX = 0, minYTop = h, maxYTop = 0;
            for (int sx = -1; sx <= 1; sx += 2)
            for (int sy = -1; sy <= 1; sy += 2)
            for (int sz = -1; sz <= 1; sz += 2)
            {
                Vector3 wp = c + new Vector3(sx * e.x, sy * e.y, sz * e.z);
                Vector3 sp = cam.WorldToScreenPoint(wp);
                if (sp.z <= 0) continue;
                float yTop = h - sp.y;
                if (sp.x < minX) minX = sp.x;
                if (sp.x > maxX) maxX = sp.x;
                if (yTop < minYTop) minYTop = yTop;
                if (yTop > maxYTop) maxYTop = yTop;
            }
            int x0 = Mathf.Clamp(Mathf.FloorToInt(minX), 0, w - 1);
            int x1 = Mathf.Clamp(Mathf.CeilToInt(maxX), x0 + 1, w);
            int y0 = Mathf.Clamp(Mathf.FloorToInt(minYTop), 0, h - 1);
            int y1 = Mathf.Clamp(Mathf.CeilToInt(maxYTop), y0 + 1, h);
            return (x0, x1, y0, y1, winName);
        }

        private static void SetupSceneAndCam(string scenePath, out Camera cam, out RenderTexture rt, out Texture2D tex)
        {
            EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            foreach (var door in UnityEngine.Object.FindObjectsByType<TSF_Door>(FindObjectsInactive.Include))
            {
                if (door.name.Contains("_D2_") || door.name.Contains("_D3_") || door.name.Contains("Main"))
                {
                    if (!door.SetOpen(true, instant: true) && door.HingePivot != null)
                        door.HingePivot.localEulerAngles = new Vector3(0f, door.OpenAngle, 0f);
                }
                else if (door.name.Contains("_D4_") || door.name.Contains("_D5_"))
                {
                    if (!door.SetOpen(false, instant: true) && door.HingePivot != null)
                        door.HingePivot.localEulerAngles = Vector3.zero;
                }
            }
            Physics.SyncTransforms();
            DynamicGI.UpdateEnvironment();

            GameObject playerGo = GameObject.Find("TSF_Player");
            if (playerGo != null)
            {
                foreach (var c in playerGo.GetComponentsInChildren<Camera>(true)) c.enabled = false;
            }

            var camGo = new GameObject("_TSF_U6c_CaptureCam");
            cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 62f;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 250f;
            cam.clearFlags = CameraClearFlags.Skybox;
            cam.allowHDR = true;
            var uacd = camGo.AddComponent<UniversalAdditionalCameraData>();
            uacd.renderShadows = true;
            uacd.renderPostProcessing = true;
            uacd.volumeLayerMask = 1;

            rt = new RenderTexture(1280, 800, 24, RenderTextureFormat.ARGB32);
            rt.Create();
            cam.targetTexture = rt;
            tex = new Texture2D(1280, 800, TextureFormat.RGB24, false);
        }

        private static void CleanupCam(Camera cam, RenderTexture rt, Texture2D tex)
        {
            cam.targetTexture = null;
            rt.Release();
            UnityEngine.Object.DestroyImmediate(rt);
            UnityEngine.Object.DestroyImmediate(tex);
            UnityEngine.Object.DestroyImmediate(cam.gameObject);
        }

        private static Stats ComputeStatsTopDown(Color32[] px, int w, int h, int x0, int x1, int y0Top, int y1Top)
        {
            int py0 = Mathf.Clamp(h - y1Top, 0, h);
            int py1 = Mathf.Clamp(h - y0Top, 0, h);
            return ComputeStats(px, w, h, x0, x1, py0, py1);
        }

        private static Stats ComputeStats(Color32[] px, int w, int h, int px0, int px1, int py0, int py1)
        {
            int count = Math.Max(1, (px1 - px0) * (py1 - py0));
            double[] vals = new double[count];
            double sum = 0, sr = 0, sg = 0, sb = 0;
            int low = 0, high = 0, k = 0;
            for (int y = py0; y < py1; y++)
            {
                int row = y * w;
                for (int x = px0; x < px1; x++)
                {
                    Color32 c = px[row + x];
                    double r = c.r / 255.0, g = c.g / 255.0, b = c.b / 255.0;
                    double l = 0.2126 * r + 0.7152 * g + 0.0722 * b;
                    vals[k++] = l;
                    sum += l; sr += r; sg += g; sb += b;
                    if (l < 0.05) low++;
                    if (l > 0.80) high++;
                }
            }
            Array.Sort(vals);
            int pIdx = Math.Clamp((int)Math.Ceiling(0.999 * count) - 1, 0, count - 1);
            return new Stats
            {
                Mean = sum / count,
                Below005 = (double)low / count,
                Above080 = (double)high / count,
                P999 = vals[pIdx],
                MeanR = sr / count,
                MeanG = sg / count,
                MeanB = sb / count,
            };
        }

        private static string VecStr(Vector3 v) => $"({v.x:F2}, {v.y:F2}, {v.z:F2})";
    }
}
