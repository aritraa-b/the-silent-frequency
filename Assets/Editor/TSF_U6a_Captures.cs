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
    /// Captures 12 headless 1280x800 PNGs of TSF_U6a_LightingTest.unity (Metal graphics) into Captures/U6a/
    /// and computes sRGB luminance metrics alongside the 8 earlier U1f captures in Captures/.
    /// Never saves changes back to any scene.
    /// </summary>
    public static class TSF_U6a_Captures
    {
        private const string ScenePath = "Assets/Scenes/TSF_U6a_LightingTest.unity";
        private const string OutDir = "/Users/aritra/Documents/Unity/THE SILENT FREQUENCY/Captures/U6a";
        private const string OldCapturesDir = "/Users/aritra/Documents/Unity/THE SILENT FREQUENCY/Captures";
        private const string ReportPath = "/tmp/tsf_u6a_captures_report.txt";

        [MenuItem("TSF/U6a/Capture 12 Lighting Screenshots")]
        public static void CaptureAll()
        {
            var sb = new StringBuilder();
            sb.AppendLine("=== TSF U6a BATCHMODE GRAPHICS CAPTURES (1280x800) ===");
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

            // Temporarily open doors in-memory for interior/doorway captures (never saved back)
            foreach (var door in UnityEngine.Object.FindObjectsByType<TSF_Door>(FindObjectsInactive.Include))
            {
                if (door.name.Contains("_D2_") || door.name.Contains("_D3_") || door.name.Contains("Main"))
                {
                    if (!door.SetOpen(true, instant: true))
                        door.HingePivot.localEulerAngles = new Vector3(0f, door.OpenAngle, 0f);
                }
            }
            Physics.SyncTransforms();

            // Disable scene player camera temporarily to prevent interference
            GameObject playerGo = GameObject.Find("TSF_Player");
            if (playerGo != null)
            {
                foreach (var c in playerGo.GetComponentsInChildren<Camera>(true)) c.enabled = false;
            }

            var camGo = new GameObject("_TSF_U6a_CaptureCam");
            var cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 62f;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 250f;
            cam.clearFlags = CameraClearFlags.Skybox;
            cam.allowHDR = true;
            var uacd = camGo.AddComponent<UniversalAdditionalCameraData>();
            uacd.renderShadows = true;
            uacd.renderPostProcessing = true;
            uacd.volumeLayerMask = 1; // Default layer matching TSF_U6a_GlobalVolume

            var rt = new RenderTexture(1280, 800, 24, RenderTextureFormat.ARGB32);
            rt.Create();
            cam.targetTexture = rt;
            RenderTexture.active = rt;

            var shots = new (string file, Vector3 pos, Vector3 lookAt, string desc)[]
            {
                ("01_Entrance_Approach.png",        new Vector3(  1.80f,  2.20f,  24.00f), new Vector3(  0.00f, 1.80f,   0.00f), "Entrance approach (same cam as U1f 01)"),
                ("02_Tower_From_Yard.png",          new Vector3( -4.50f,  2.20f,   2.50f), new Vector3(-16.00f,10.50f, -11.00f), "Radio tower from yard (same cam as U1f 02)"),
                ("03_Generator_Fuel_Area.png",      new Vector3( -9.50f,  2.60f,   1.20f), new Vector3(-15.50f, 1.20f,   5.50f), "Generator & fuel area (same cam as U1f 03)"),
                ("04_Escape_Gate.png",              new Vector3(  4.20f,  2.00f, -13.50f), new Vector3(  5.00f, 1.00f, -20.00f), "Escape gate (same cam as U1f 04)"),
                ("06_RoomD_From_D2.png",            new Vector3( -2.05f,  2.05f,  -4.40f), new Vector3( -4.40f, 1.50f,  -5.50f), "Room D from D2 doorway (same cam as U1f 06)"),
                ("07_BreakerPanel_1m.png",          new Vector3( -4.38f,  2.11f,  -4.83f), new Vector3( -4.38f, 1.98f,  -5.85f), "Breaker panel at 1m (same cam as U1f 07)"),
                ("09_RoomB_From_D3_Open.png",       new Vector3(  0.00f,  1.95f,  -6.30f), new Vector3( -4.90f, 1.40f,  -8.10f), "Room B just inside open D3 looking East (-X)"),
                ("10_RoomB_Operator_Console.png",   new Vector3( -3.85f,  2.11f,  -8.10f), new Vector3( -4.95f, 1.05f,  -8.10f), "Room B operator standing looking at Console"),
                ("11_RoomB_Console_CloseUp.png",    new Vector3( -3.95f,  1.45f,  -8.00f), new Vector3( -4.88f, 1.00f,  -8.00f), "Room B console 0.9m close-up (dials/buttons/switch/lamps)"),
                ("12_RoomB_Desk_And_WinRear.png",   new Vector3( -1.80f,  1.95f,  -7.80f), new Vector3( -1.50f, 1.45f, -10.10f), "Room B Desk/DeskLamp & WIN_REAR"),
                ("13_RoomB_ReceiverRacks_NW.png",   new Vector3( -0.20f,  1.85f,  -8.20f), new Vector3(  1.55f, 1.35f,  -9.86f), "Room B ReceiverRacks NW corner"),
                ("14_RoomA_From_MainDoor_To_D3.png",new Vector3(  0.00f,  2.00f,  -2.55f), new Vector3(  0.00f, 1.55f,  -8.50f), "Room A from open Main Door looking North (-Z) through open D3"),
            };

            var tex = new Texture2D(1280, 800, TextureFormat.RGB24, false);
            foreach (var s in shots)
            {
                cam.transform.position = s.pos;
                cam.transform.LookAt(s.lookAt, Vector3.up);
                cam.Render();

                tex.ReadPixels(new Rect(0, 0, 1280, 800), 0, 0);
                tex.Apply();

                Color32[] px = tex.GetPixels32();
                ComputeStats(px, out double meanLum, out double fracLow, out double fracHigh);

                string outPath = Path.Combine(OutDir, s.file);
                File.WriteAllBytes(outPath, tex.EncodeToPNG());
                long sz = new FileInfo(outPath).Length;
                sb.AppendLine($"  U6A|{s.file,-32}|pos={VecStr(s.pos)}|target={VecStr(s.lookAt)}|bytes={sz}|mean={meanLum:F4}|below0.05={fracLow:F4}|above0.95={fracHigh:F4}|{s.desc}");
            }

            // Compute identical stats on earlier U1f captures in Captures/*.png
            if (Directory.Exists(OldCapturesDir))
            {
                foreach (string oldPng in Directory.GetFiles(OldCapturesDir, "*.png").OrderBy(p => p))
                {
                    var loadTex = new Texture2D(2, 2, TextureFormat.RGB24, false);
                    loadTex.LoadImage(File.ReadAllBytes(oldPng));
                    ComputeStats(loadTex.GetPixels32(), out double meanLum, out double fracLow, out double fracHigh);
                    UnityEngine.Object.DestroyImmediate(loadTex);
                    sb.AppendLine($"  OLD|{Path.GetFileName(oldPng),-32}|bytes={new FileInfo(oldPng).Length}|mean={meanLum:F4}|below0.05={fracLow:F4}|above0.95={fracHigh:F4}");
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

        private static void ComputeStats(Color32[] px, out double meanLum, out double fracBelow005, out double fracAbove095)
        {
            double sum = 0.0;
            int low = 0, high = 0;
            for (int i = 0; i < px.Length; i++)
            {
                Color32 c = px[i];
                double l = (0.2126 * c.r + 0.7152 * c.g + 0.0722 * c.b) / 255.0;
                sum += l;
                if (l < 0.05) low++;
                if (l > 0.95) high++;
            }
            meanLum = sum / px.Length;
            fracBelow005 = (double)low / px.Length;
            fracAbove095 = (double)high / px.Length;
        }

        private static string VecStr(Vector3 v) => $"({v.x:F2}, {v.y:F2}, {v.z:F2})";
    }
}
