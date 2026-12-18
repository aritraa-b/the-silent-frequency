using System;
using System.IO;
using System.Linq;
using System.Text;
using TSF.Doors;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace TSF.Editor
{
    /// <summary>
    /// Captures 8 headless 1280x800 PNGs of TSF_U6b_LightingTest.unity (Metal graphics) into Captures/U6b/
    /// and computes full-frame + ROI luminance statistics alongside matching U6a captures in Captures/U6a/.
    /// Never saves changes back to any scene.
    /// </summary>
    public static class TSF_U6b_Captures
    {
        private const string ScenePath = "Assets/Scenes/TSF_U6b_LightingTest.unity";
        private const string OutDir = "/Users/aritra/Documents/Unity/THE SILENT FREQUENCY/Captures/U6b";
        private const string U6aDir = "/Users/aritra/Documents/Unity/THE SILENT FREQUENCY/Captures/U6a";
        private const string ReportPath = "/tmp/tsf_u6b_captures_report.txt";

        private struct Stats
        {
            public double Mean;
            public double Below005;
            public double Above080;
            public double P999;
        }

        [MenuItem("TSF/U6b/Capture 8 Lighting Screenshots & Metrics")]
        public static void CaptureAll()
        {
            var sb = new StringBuilder();
            sb.AppendLine("=== TSF U6b BATCHMODE GRAPHICS CAPTURES (1280x800) ===");
            sb.AppendLine($"GraphicsDevice: {SystemInfo.graphicsDeviceName} ({SystemInfo.graphicsDeviceType}), shaderLevel={SystemInfo.graphicsShaderLevel}");

            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            {
                sb.AppendLine("CAPTURES_UNAVAILABLE: Null graphics device in headless batchmode.");
                File.WriteAllText(ReportPath, sb.ToString(), Encoding.UTF8);
                Debug.LogError(sb.ToString());
                return;
            }

            Directory.CreateDirectory(OutDir);
            Scene scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

            // In-memory door states (never saved): _D2_, _D3_, Main OPEN; _D4_, _D5_ CLOSED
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
                sb.AppendLine($"DOOR_STATE|{door.name}|isOpen={door.IsOpen}");
            }
            Physics.SyncTransforms();

            GameObject playerGo = GameObject.Find("TSF_Player");
            if (playerGo != null)
            {
                foreach (var c in playerGo.GetComponentsInChildren<Camera>(true)) c.enabled = false;
            }

            var camGo = new GameObject("_TSF_U6b_CaptureCam");
            var cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 62f;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 250f;
            cam.clearFlags = CameraClearFlags.Skybox;
            cam.allowHDR = true;
            var uacd = camGo.AddComponent<UniversalAdditionalCameraData>();
            uacd.renderShadows = true;
            uacd.renderPostProcessing = true;
            uacd.volumeLayerMask = 1;

            var rt = new RenderTexture(1280, 800, 24, RenderTextureFormat.ARGB32);
            rt.Create();
            cam.targetTexture = rt;
            RenderTexture.active = rt;

            var shots = new (string file, Vector3 pos, Vector3 lookAt, string u6aMatch, string desc)[]
            {
                ("01_Entrance_Approach.png",      new Vector3( 1.80f, 2.20f, 24.00f), new Vector3( 0.00f, 1.80f,  0.00f), "01_Entrance_Approach.png",    "Entrance approach (same cam as U6a 01)"),
                ("06_RoomD_From_D2.png",          new Vector3(-2.05f, 2.05f, -4.40f), new Vector3(-4.40f, 1.50f, -5.50f), "06_RoomD_From_D2.png",        "Room D from D2 doorway (same cam as U6a 06)"),
                ("07_BreakerPanel_1m.png",        new Vector3(-4.38f, 2.11f, -4.83f), new Vector3(-4.38f, 1.98f, -5.85f), "07_BreakerPanel_1m.png",      "Breaker panel at 1m (same cam as U6a 07)"),
                ("09b_RoomB_Looking_East.png",    new Vector3( 0.00f, 2.19f, -7.70f), new Vector3(-5.20f, 1.00f, -8.10f), null,                          "Room B looking east, eye Z=2.19, D3 open D4/D5 closed"),
                ("09c_RoomB_Looking_NW.png",      new Vector3(-1.20f, 2.19f, -7.40f), new Vector3( 1.50f, 1.40f, -9.90f), null,                          "Room B looking NW to racks & D5, eye Z=2.19"),
                ("10_RoomB_Operator_Console.png", new Vector3(-3.85f, 2.11f, -8.10f), new Vector3(-4.95f, 1.05f, -8.10f), "10_RoomB_Operator_Console.png","Room B operator console (same cam as U6a 10)"),
                ("11_RoomB_Console_CloseUp.png",  new Vector3(-3.95f, 1.45f, -8.00f), new Vector3(-4.88f, 1.00f, -8.00f), "11_RoomB_Console_CloseUp.png", "Room B console 0.9m close-up (same cam as U6a 11)"),
                ("12_RoomB_Desk_And_WinRear.png", new Vector3(-1.80f, 1.95f, -7.80f), new Vector3(-1.50f, 1.45f,-10.10f), "12_RoomB_Desk_And_WinRear.png","Room B Desk/DeskLamp & WIN_REAR (same cam as U6a 12)"),
            };

            var tex = new Texture2D(1280, 800, TextureFormat.RGB24, false);
            foreach (var s in shots)
            {
                cam.transform.position = s.pos;
                cam.transform.LookAt(s.lookAt, Vector3.up);
                cam.Render();

                tex.ReadPixels(new Rect(0, 0, 1280, 800), 0, 0);
                tex.Apply();

                string outPath = Path.Combine(OutDir, s.file);
                File.WriteAllBytes(outPath, tex.EncodeToPNG());
                long sz = new FileInfo(outPath).Length;

                Color32[] px = tex.GetPixels32();
                Stats st = ComputeStats(px, 1280, 800, 0, 1280, 0, 800);
                sb.AppendLine($"U6B|{s.file,-30}|pos={VecStr(s.pos)}|target={VecStr(s.lookAt)}|bytes={sz}|mean={st.Mean:F4}|below0.05={st.Below005:F4}|above0.80={st.Above080:F4}|p99.9={st.P999:F4}|{s.desc}");

                if (!string.IsNullOrEmpty(s.u6aMatch))
                {
                    string u6aPath = Path.Combine(U6aDir, s.u6aMatch);
                    if (File.Exists(u6aPath))
                    {
                        var tOld = new Texture2D(2, 2, TextureFormat.RGB24, false);
                        tOld.LoadImage(File.ReadAllBytes(u6aPath));
                        Stats stOld = ComputeStats(tOld.GetPixels32(), tOld.width, tOld.height, 0, tOld.width, 0, tOld.height);
                        sb.AppendLine($"U6A|{s.u6aMatch,-30}|bytes={new FileInfo(u6aPath).Length}|mean={stOld.Mean:F4}|below0.05={stOld.Below005:F4}|above0.80={stOld.Above080:F4}|p99.9={stOld.P999:F4}");

                        if (s.file == "01_Entrance_Approach.png")
                        {
                            // Image-space lower-middle: x=[40%, 60%), y=[70%, 100%) from TOP => Unity bottom-up py=[0, 30% of H)
                            Stats roiB = ComputeStatsTopDown(px, 1280, 800, 0.40, 0.60, 0.70, 1.00);
                            Stats roiA = ComputeStatsTopDown(tOld.GetPixels32(), tOld.width, tOld.height, 0.40, 0.60, 0.70, 1.00);
                            sb.AppendLine($"ROI_01_LOWER_MID|U6A_mean={roiA.Mean:F4}|U6B_mean={roiB.Mean:F4}|rect_topdown=(x=40..60%,y=70..100%)");
                        }
                        else if (s.file == "11_RoomB_Console_CloseUp.png")
                        {
                            // Central 30%: x=[35%, 65%), y=[35%, 65%)
                            Stats roiB = ComputeStatsTopDown(px, 1280, 800, 0.35, 0.65, 0.35, 0.65);
                            Stats roiA = ComputeStatsTopDown(tOld.GetPixels32(), tOld.width, tOld.height, 0.35, 0.65, 0.35, 0.65);
                            sb.AppendLine($"ROI_11_CENTER30_U6A|mean={roiA.Mean:F4}|below0.05={roiA.Below005:F4}|above0.80={roiA.Above080:F4}|p99.9={roiA.P999:F4}");
                            sb.AppendLine($"ROI_11_CENTER30_U6B|mean={roiB.Mean:F4}|below0.05={roiB.Below005:F4}|above0.80={roiB.Above080:F4}|p99.9={roiB.P999:F4}");
                        }
                        UnityEngine.Object.DestroyImmediate(tOld);
                    }
                }
            }

            RenderTexture.active = null;
            cam.targetTexture = null;
            rt.Release();
            UnityEngine.Object.DestroyImmediate(rt);
            UnityEngine.Object.DestroyImmediate(tex);
            UnityEngine.Object.DestroyImmediate(camGo);

            File.WriteAllText(ReportPath, sb.ToString(), Encoding.UTF8);
            Debug.Log(sb.ToString());
        }

        private static Stats ComputeStatsTopDown(Color32[] px, int w, int h, double x0, double x1, double y0Top, double y1Top)
        {
            int px0 = Mathf.Clamp((int)Math.Round(x0 * w), 0, w);
            int px1 = Mathf.Clamp((int)Math.Round(x1 * w), 0, w);
            // Texture2D.GetPixels32() row 0 is image bottom; top-down [y0Top..y1Top] maps to bottom-up [1-y1Top..1-y0Top]
            int py0 = Mathf.Clamp((int)Math.Round((1.0 - y1Top) * h), 0, h);
            int py1 = Mathf.Clamp((int)Math.Round((1.0 - y0Top) * h), 0, h);
            return ComputeStats(px, w, h, px0, px1, py0, py1);
        }

        private static Stats ComputeStats(Color32[] px, int w, int h, int px0, int px1, int py0, int py1)
        {
            int count = (px1 - px0) * (py1 - py0);
            double[] vals = new double[count];
            double sum = 0.0;
            int low = 0, high = 0, k = 0;
            for (int y = py0; y < py1; y++)
            {
                int row = y * w;
                for (int x = px0; x < px1; x++)
                {
                    Color32 c = px[row + x];
                    double l = (0.2126 * c.r + 0.7152 * c.g + 0.0722 * c.b) / 255.0;
                    vals[k++] = l;
                    sum += l;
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
            };
        }

        private static string VecStr(Vector3 v) => $"({v.x:F2}, {v.y:F2}, {v.z:F2})";
    }
}
