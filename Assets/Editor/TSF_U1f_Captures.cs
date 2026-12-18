using System;
using System.IO;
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
    public static class TSF_U1f_Captures
    {
        private const string ScenePath = "Assets/Scenes/TSF_U1f_WorldTest.unity";
        private const string OutDir = "/Users/aritra/Documents/Unity/THE SILENT FREQUENCY/Captures";
        private const string ReportPath = "/tmp/tsf_u1f_captures_report.txt";

        [MenuItem("TSF/U1f/Capture 8 Batchmode Screenshots")]
        public static void CaptureAll()
        {
            var sb = new StringBuilder();
            sb.AppendLine("=== TSF U1f BATCHMODE GRAPHICS CAPTURES (1280x800) ===");
            sb.AppendLine($"GraphicsDevice: {SystemInfo.graphicsDeviceName} ({SystemInfo.graphicsDeviceType}), shaderLevel={SystemInfo.graphicsShaderLevel}");

            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            {
                sb.AppendLine("CAPTURES_UNAVAILABLE: Null graphics device in this headless session.");
                File.WriteAllText(ReportPath, sb.ToString(), Encoding.UTF8);
                return;
            }

            Directory.CreateDirectory(OutDir);
            Scene scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

            // Temporarily open doors in-memory (NEVER saved back to scene) so indoor doorway/pocket shots match gameplay
            foreach (var door in UnityEngine.Object.FindObjectsByType<TSF_Door>(FindObjectsInactive.Include))
            {
                if (door.name.Contains("_D2_") || door.name.Contains("_D3_") || door.name.Contains("Main"))
                {
                    if (!door.SetOpen(true, instant: true))
                        door.HingePivot.localEulerAngles = new Vector3(0f, door.OpenAngle, 0f);
                }
            }
            Physics.SyncTransforms();

            var camGo = new GameObject("_TSF_BatchCaptureCam");
            var cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 62f;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 250f;
            cam.clearFlags = CameraClearFlags.Skybox;
            var uacd = camGo.AddComponent<UniversalAdditionalCameraData>();
            uacd.renderShadows = true;

            var rt = new RenderTexture(1280, 800, 24, RenderTextureFormat.ARGB32);
            rt.Create();
            cam.targetTexture = rt;
            RenderTexture.active = rt;

            var shots = new (string file, Vector3 pos, Vector3 lookAt, string desc)[]
            {
                ("01_Entrance_Approach.png",    new Vector3(  1.80f,  2.20f,  24.00f), new Vector3(  0.00f, 1.80f,   0.00f), "Approach along TSF_Path_Entrance"),
                ("02_Tower_From_Yard.png",      new Vector3( -4.50f,  2.20f,   2.50f), new Vector3(-16.00f,10.50f, -11.00f), "Radio tower from yard"),
                ("03_Generator_Fuel_Area.png",  new Vector3( -9.50f,  2.60f,   1.20f), new Vector3(-15.50f, 1.20f,   5.50f), "Generator, pad, fuel tank & canisters"),
                ("04_Escape_Gate.png",          new Vector3(  4.20f,  2.00f, -13.50f), new Vector3(  5.00f, 1.00f, -20.00f), "Escape gate & escape path"),
                ("05_RoomB_From_D3_East.png",   new Vector3(  0.00f,  1.95f,  -6.25f), new Vector3( -4.90f, 1.40f,  -8.10f), "Room B from D3 doorway looking toward Console (station East / -X)"),
                ("06_RoomD_From_D2.png",        new Vector3( -2.05f,  2.05f,  -4.40f), new Vector3( -4.40f, 1.50f,  -5.50f), "Room D from D2 doorway"),
                ("07_BreakerPanel_1m.png",      new Vector3( -4.38f,  2.11f,  -4.83f), new Vector3( -4.38f, 1.98f,  -5.85f), "Breaker panel from 1.0m standoff"),
                ("08_D2_Hiding_Pocket.png",     new Vector3( -2.74f,  1.49f,  -3.30f), new Vector3( -3.40f, 1.45f,  -4.20f), "Hiding pocket behind open D2 leaf"),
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
                double sumLum = 0;
                double minLum = 1, maxLum = 0;
                foreach (var c in px)
                {
                    double l = (0.2126 * c.r + 0.7152 * c.g + 0.0722 * c.b) / 255.0;
                    sumLum += l;
                    if (l < minLum) minLum = l;
                    if (l > maxLum) maxLum = l;
                }
                double meanLum = sumLum / px.Length;

                string outPath = Path.Combine(OutDir, s.file);
                File.WriteAllBytes(outPath, tex.EncodeToPNG());
                long sz = new FileInfo(outPath).Length;
                sb.AppendLine($"  {s.file,-28} | pos={VecStr(s.pos)} lookAt={VecStr(s.lookAt)} | bytes={sz} | lum(min={minLum:F3}, mean={meanLum:F3}, max={maxLum:F3}) | {s.desc}");
            }

            RenderTexture.active = null;
            cam.targetTexture = null;
            rt.Release();
            UnityEngine.Object.DestroyImmediate(rt);
            UnityEngine.Object.DestroyImmediate(tex);
            UnityEngine.Object.DestroyImmediate(camGo);

            // Never save scene after transient capture camera/door manipulation
            File.WriteAllText(ReportPath, sb.ToString(), Encoding.UTF8);
            Debug.Log(sb.ToString());
        }

        private static string VecStr(Vector3 v) => $"({v.x:F2}, {v.y:F2}, {v.z:F2})";
    }
}
