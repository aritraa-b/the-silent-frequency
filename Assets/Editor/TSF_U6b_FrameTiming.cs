using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using TSF.Doors;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace TSF.Editor
{
    /// <summary>
    /// Runs real PlayMode frame-timing measurements with Metal graphics at 1280x800 across 3 camera
    /// positions and 3 configurations (300 warmup + 600 measured frames each). Never modifies the scene.
    /// </summary>
    public static class TSF_U6b_FrameTiming
    {
        private const string ScenePath = "Assets/Scenes/TSF_U6b_LightingTest.unity";
        private const string ReportPath = "/tmp/tsf_u6b_timing_report.txt";
        private static bool _activeRun;

        [MenuItem("TSF/U6b/Run PlayMode Frame Timing (Metal)")]
        public static void RunTiming()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            {
                string msg = "TIMING_UNAVAILABLE: GraphicsDeviceType is Null (-nographics).";
                File.WriteAllText(ReportPath, msg, Encoding.UTF8);
                Debug.LogError(msg);
                EditorApplication.Exit(1);
                return;
            }

            _activeRun = true;
            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            EditorApplication.EnterPlaymode();
        }

        private static void OnPlayModeChanged(PlayModeStateChange state)
        {
            if (!_activeRun) return;
            if (state == PlayModeStateChange.EnteredPlayMode)
            {
                var go = new GameObject("_TSF_U6b_PerfRunner");
                UnityEngine.Object.DontDestroyOnLoad(go);
                go.AddComponent<PerfRunnerBehaviour>();
            }
            else if (state == PlayModeStateChange.EnteredEditMode)
            {
                _activeRun = false;
                EditorApplication.playModeStateChanged -= OnPlayModeChanged;
                EditorApplication.Exit(0);
            }
        }

        private sealed class PerfRunnerBehaviour : MonoBehaviour
        {
            private IEnumerator Start()
            {
                var sb = new StringBuilder();
                sb.AppendLine("=== TSF U6b PLAYMODE FRAME TIMING (1280x800) ===");
                sb.AppendLine($"GraphicsDevice: {SystemInfo.graphicsDeviceName} ({SystemInfo.graphicsDeviceType}), shaderLevel={SystemInfo.graphicsShaderLevel}");
                sb.AppendLine($"QualitySettings.vSyncCount={QualitySettings.vSyncCount}, Application.targetFrameRate={Application.targetFrameRate}, QualityLevel={QualitySettings.names[QualitySettings.GetQualityLevel()]}");
                sb.AppendLine($"BatchmodeScreen={Screen.width}x{Screen.height}");
                Debug.Log("TIMING_PLAYMODE_STARTED");

                // Wait 2 frames for PlayMode scripts to initialize
                yield return null;
                yield return null;

                // Open _D2_, _D3_, Main; close _D4_, _D5_ matching Step 4 captures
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

                // Freeze player controller / look scripts so PlayerCamera stays fixed at each benchmark pose
                GameObject playerGo = GameObject.Find("TSF_Player");
                if (playerGo == null)
                {
                    sb.AppendLine("ERROR: TSF_Player not found.");
                    Finish(sb);
                    yield break;
                }
                foreach (var mb in playerGo.GetComponentsInChildren<MonoBehaviour>(true))
                {
                    if (mb is UniversalAdditionalCameraData) continue;
                    mb.enabled = false;
                }
                var cc = playerGo.GetComponent<CharacterController>();
                if (cc != null) cc.enabled = false;

                Camera cam = playerGo.GetComponentInChildren<Camera>(true);
                var uacd = cam.GetComponent<UniversalAdditionalCameraData>();
                cam.transform.SetParent(null, true);

                // Detach into an explicit 1280x800 RenderTexture so URP Forward+ + Shadows + PostProcess execute at exact 1280x800 in batchmode PlayMode
                var rt = new RenderTexture(1280, 800, 24, RenderTextureFormat.ARGB32);
                rt.Create();
                cam.targetTexture = rt;
                sb.AppendLine($"Camera={cam.name}, RenderTarget={rt.width}x{rt.height}, FrameTimingEnabled={FrameTimingManager.IsFeatureEnabled()}");

                Light porchLight = GameObject.Find("TSF_Light_Porch_Warm")?.GetComponent<Light>();
                Light deskLight = GameObject.Find("TSF_Light_RoomB_DeskLamp")?.GetComponent<Light>();
                if (porchLight == null || deskLight == null)
                {
                    sb.AppendLine("ERROR: Missing porch or desk lamp light.");
                    Finish(sb);
                    yield break;
                }

                var locations = new (string label, Vector3 pos, Vector3 target)[]
                {
                    ("01_Entrance_Approach",   new Vector3( 1.80f, 2.20f, 24.00f), new Vector3( 0.00f, 1.80f,  0.00f)),
                    ("09b_RoomB_Looking_East", new Vector3( 0.00f, 2.19f, -7.70f), new Vector3(-5.20f, 1.00f, -8.10f)),
                    ("06_RoomD_From_D2",       new Vector3(-2.05f, 2.05f, -4.40f), new Vector3(-4.40f, 1.50f, -5.50f)),
                };

                var configs = new (string name, bool pointShadows, bool postProc)[]
                {
                    ("1_AsIs",           true,  true),
                    ("2_NoPointShadows", false, true),
                    ("3_NoPostProcess",  true,  false),
                };

                var timingsBuf = new FrameTiming[16];
                var sw = new System.Diagnostics.Stopwatch();

                // Probe whether batchmode PlayMode automatically renders PlayerCamera or requires explicit cam.Render()
                cam.transform.position = locations[0].pos;
                cam.transform.LookAt(locations[0].target, Vector3.up);
                yield return null;
                bool needsExplicitRender = UnityStats.drawCalls == 0;
                sb.AppendLine($"AutoRenderDrawCalls={UnityStats.drawCalls}, ExplicitCamRender={needsExplicitRender}");
                Debug.Log($"TIMING_PROBE|AutoRenderDrawCalls={UnityStats.drawCalls}|ExplicitCamRender={needsExplicitRender}");

                foreach (var loc in locations)
                {
                    cam.transform.position = loc.pos;
                    cam.transform.LookAt(loc.target, Vector3.up);

                    foreach (var cfg in configs)
                    {
                        porchLight.shadows = cfg.pointShadows ? LightShadows.Soft : LightShadows.None;
                        deskLight.shadows = cfg.pointShadows ? LightShadows.Soft : LightShadows.None;
                        uacd.renderPostProcessing = cfg.postProc;

                        // 300 warmup frames
                        for (int w = 0; w < 300; w++)
                        {
                            if (needsExplicitRender) cam.Render();
                            yield return null;
                        }

                        double[] cpuMs = new double[600];
                        var gpuMsList = new List<double>(600);
                        long sumDrawCalls = 0, sumBatches = 0, sumSetPass = 0, sumTris = 0, sumVerts = 0, sumShadowCasters = 0;

                        sw.Restart();
                        double prevMs = sw.Elapsed.TotalMilliseconds;

                        for (int f = 0; f < 600; f++)
                        {
                            if (needsExplicitRender) cam.Render();
                            yield return null;
                            double nowMs = sw.Elapsed.TotalMilliseconds;
                            cpuMs[f] = nowMs - prevMs;
                            prevMs = nowMs;

                            FrameTimingManager.CaptureFrameTimings();
                            uint got = FrameTimingManager.GetLatestTimings(1, timingsBuf);
                            if (got > 0 && timingsBuf[0].gpuFrameTime > 0.0)
                                gpuMsList.Add(timingsBuf[0].gpuFrameTime);

                            sumDrawCalls += UnityStats.drawCalls;
                            sumBatches += UnityStats.dynamicBatches + UnityStats.staticBatches + UnityStats.instancedBatches;
                            sumSetPass += UnityStats.setPassCalls;
                            sumTris += UnityStats.triangles;
                            sumVerts += UnityStats.vertices;
                            sumShadowCasters += UnityStats.shadowCasters;
                        }

                        Array.Sort(cpuMs);
                        double cpuMean = 0;
                        for (int i = 0; i < cpuMs.Length; i++) cpuMean += cpuMs[i];
                        cpuMean /= cpuMs.Length;
                        double cpuP95 = cpuMs[(int)Math.Ceiling(0.95 * 600) - 1];
                        double cpuMax = cpuMs[599];

                        string gpuStr;
                        if (gpuMsList.Count > 0)
                        {
                            gpuMsList.Sort();
                            double gm = 0;
                            foreach (double g in gpuMsList) gm += g;
                            gm /= gpuMsList.Count;
                            double gp95 = gpuMsList[(int)Math.Ceiling(0.95 * gpuMsList.Count) - 1];
                            gpuStr = $"mean={gm:F3}ms|p95={gp95:F3}ms|n={gpuMsList.Count}";
                        }
                        else
                        {
                            gpuStr = "unavailable (FrameTimingManager returned 0)";
                        }

                        double mbAlloc = Profiler.GetTotalAllocatedMemoryLong() / (1024.0 * 1024.0);
                        double mbRes = Profiler.GetTotalReservedMemoryLong() / (1024.0 * 1024.0);
                        double mbGfx = Profiler.GetAllocatedMemoryForGraphicsDriver() / (1024.0 * 1024.0);

                        sb.AppendLine(
                            $"TIMING|{loc.label}|{cfg.name}" +
                            $"|cpu_mean_ms={cpuMean:F3}|cpu_p95_ms={cpuP95:F3}|cpu_max_ms={cpuMax:F3}" +
                            $"|gpu={gpuStr}" +
                            $"|drawCalls={sumDrawCalls / 600.0:F1}|batches={sumBatches / 600.0:F1}|setPass={sumSetPass / 600.0:F1}" +
                            $"|tris={sumTris / 600.0:F0}|verts={sumVerts / 600.0:F0}|shadowCasters={sumShadowCasters / 600.0:F1}" +
                            $"|mem_alloc_MB={mbAlloc:F1}|mem_reserved_MB={mbRes:F1}|mem_gfx_MB={mbGfx:F1}");
                    }
                }

                // Restore defaults in-memory before exiting PlayMode
                porchLight.shadows = LightShadows.Soft;
                deskLight.shadows = LightShadows.Soft;
                uacd.renderPostProcessing = true;
                cam.targetTexture = null;
                rt.Release();
                UnityEngine.Object.DestroyImmediate(rt);

                Finish(sb);
            }

            private static void Finish(StringBuilder sb)
            {
                File.WriteAllText(ReportPath, sb.ToString(), Encoding.UTF8);
                Debug.Log(sb.ToString());
                EditorApplication.ExitPlaymode();
            }
        }
    }
}
