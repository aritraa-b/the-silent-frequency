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
    /// Job 3 shadow-cost isolation in real PlayMode (Metal, 1280x800 RT) on TSF_U6c_LightingTest.unity:
    /// S0 as-is, S1 porch shadow off, S2 desk lamp shadow off, S3 both off, S4 post-processing off.
    /// Captures FrameTimingManager every frame across a 16-entry buffer deduplicated by frameStartTimestamp.
    /// </summary>
    public static class TSF_U6c_FrameTiming
    {
        private const string ScenePath = "Assets/Scenes/TSF_U6c_LightingTest.unity";
        private const string ReportPath = "/tmp/tsf_u6c_timing_report.txt";
        private static bool _activeRun;

        [MenuItem("TSF/U6c/Run Job 3 Shadow-Cost Isolation Timing")]
        public static void RunTiming()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            {
                File.WriteAllText(ReportPath, "TIMING_UNAVAILABLE: Null graphics device.", Encoding.UTF8);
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
                var go = new GameObject("_TSF_U6c_PerfRunner");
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
                sb.AppendLine("=== TSF U6c JOB 3 SHADOW-COST ISOLATION (PLAYMODE METAL 1280x800) ===");
                sb.AppendLine($"GraphicsDevice: {SystemInfo.graphicsDeviceName} ({SystemInfo.graphicsDeviceType}), shaderLevel={SystemInfo.graphicsShaderLevel}");
                sb.AppendLine($"vSyncCount={QualitySettings.vSyncCount}, targetFrameRate={Application.targetFrameRate}, Quality={QualitySettings.names[QualitySettings.GetQualityLevel()]}, BatchmodeScreen={Screen.width}x{Screen.height}");

                yield return null;
                yield return null;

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

                GameObject playerGo = GameObject.Find("TSF_Player");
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

                var rt = new RenderTexture(1280, 800, 24, RenderTextureFormat.ARGB32);
                rt.Create();
                cam.targetTexture = rt;
                sb.AppendLine($"Camera={cam.name}, RenderTarget={rt.width}x{rt.height}, FrameTimingEnabled={FrameTimingManager.IsFeatureEnabled()}");

                Light porchLight = GameObject.Find("TSF_Light_Porch_Warm")?.GetComponent<Light>();
                Light deskLight = GameObject.Find("TSF_Light_RoomB_DeskLamp")?.GetComponent<Light>();

                var locations = new (string label, Vector3 pos, Vector3 target)[]
                {
                    ("01_Entrance_Approach",   new Vector3( 1.80f, 2.20f, 24.00f), new Vector3( 0.00f, 1.80f,  0.00f)),
                    ("09b_RoomB_Looking_East", new Vector3( 0.00f, 2.19f, -7.70f), new Vector3(-5.20f, 1.00f, -8.10f)),
                    ("06_RoomD_From_D2",       new Vector3(-2.05f, 2.05f, -4.40f), new Vector3(-4.40f, 1.50f, -5.50f)),
                };

                var configs = new (string name, bool porchShad, bool deskShad, bool postProc)[]
                {
                    ("S0_AsIs",          true,  true,  true),
                    ("S1_NoPorchShadow", false, true,  true),
                    ("S2_NoDeskShadow",  true,  false, true),
                    ("S3_NoPointShadows",false, false, true),
                    ("S4_NoPostProcess", true,  true,  false),
                };

                var timingsBuf = new FrameTiming[16];
                var sw = new System.Diagnostics.Stopwatch();

                foreach (var loc in locations)
                {
                    cam.transform.position = loc.pos;
                    cam.transform.LookAt(loc.target, Vector3.up);

                    foreach (var cfg in configs)
                    {
                        porchLight.shadows = cfg.porchShad ? LightShadows.Soft : LightShadows.None;
                        deskLight.shadows = cfg.deskShad ? LightShadows.Soft : LightShadows.None;
                        uacd.renderPostProcessing = cfg.postProc;

                        // Clear stale timings buffer by calling Capture + GetLatest during warmup
                        for (int w = 0; w < 300; w++)
                        {
                            yield return null;
                            FrameTimingManager.CaptureFrameTimings();
                        }

                        var seenTimestamps = new HashSet<ulong>();
                        // Seed with timestamps currently in buffer so warmup frames are excluded
                        uint preCount = FrameTimingManager.GetLatestTimings((uint)timingsBuf.Length, timingsBuf);
                        for (int p = 0; p < preCount; p++)
                            seenTimestamps.Add(timingsBuf[p].frameStartTimestamp);

                        double[] cpuMs = new double[600];
                        var gpuMsList = new List<double>(600);
                        long sumDrawCalls = 0, sumBatches = 0, sumSetPass = 0, sumTris = 0, sumVerts = 0, sumShadowCasters = 0;

                        sw.Restart();
                        double prevMs = sw.Elapsed.TotalMilliseconds;

                        for (int f = 0; f < 600; f++)
                        {
                            yield return null;
                            double nowMs = sw.Elapsed.TotalMilliseconds;
                            cpuMs[f] = nowMs - prevMs;
                            prevMs = nowMs;

                            FrameTimingManager.CaptureFrameTimings();
                            uint got = FrameTimingManager.GetLatestTimings((uint)timingsBuf.Length, timingsBuf);
                            for (int g = 0; g < got; g++)
                            {
                                if (timingsBuf[g].gpuFrameTime > 0.0 && seenTimestamps.Add(timingsBuf[g].frameStartTimestamp))
                                    gpuMsList.Add(timingsBuf[g].gpuFrameTime);
                            }

                            sumDrawCalls += UnityStats.drawCalls;
                            sumBatches += UnityStats.dynamicBatches + UnityStats.staticBatches + UnityStats.instancedBatches;
                            sumSetPass += UnityStats.setPassCalls;
                            sumTris += UnityStats.triangles;
                            sumVerts += UnityStats.vertices;
                            sumShadowCasters += UnityStats.shadowCasters;
                        }

                        Array.Sort(cpuMs);
                        double cpuMean = 0;
                        for (int i = 0; i < 600; i++) cpuMean += cpuMs[i];
                        cpuMean /= 600.0;
                        double cpuP95 = cpuMs[(int)Math.Ceiling(0.95 * 600) - 1];
                        double cpuMax = cpuMs[599];

                        string gpuStr;
                        if (gpuMsList.Count >= 100)
                        {
                            gpuMsList.Sort();
                            double gm = 0;
                            foreach (double gv in gpuMsList) gm += gv;
                            gm /= gpuMsList.Count;
                            double gp95 = gpuMsList[(int)Math.Ceiling(0.95 * gpuMsList.Count) - 1];
                            double gmax = gpuMsList[gpuMsList.Count - 1];
                            gpuStr = $"samples={gpuMsList.Count}|gpu_mean={gm:F3}|gpu_p95={gp95:F3}|gpu_max={gmax:F3}";
                        }
                        else
                        {
                            gpuStr = $"samples={gpuMsList.Count}|INSUFFICIENT_SAMPLES_LT_100";
                        }

                        double mbAlloc = Profiler.GetTotalAllocatedMemoryLong() / (1024.0 * 1024.0);
                        double mbRes = Profiler.GetTotalReservedMemoryLong() / (1024.0 * 1024.0);
                        double mbGfx = Profiler.GetAllocatedMemoryForGraphicsDriver() / (1024.0 * 1024.0);

                        sb.AppendLine(
                            $"TIMING|{loc.label}|{cfg.name}" +
                            $"|cpu_mean={cpuMean:F3}|cpu_p95={cpuP95:F3}|cpu_max={cpuMax:F3}" +
                            $"|{gpuStr}" +
                            $"|drawCalls={sumDrawCalls / 600.0:F1}|batches={sumBatches / 600.0:F1}|setPass={sumSetPass / 600.0:F1}" +
                            $"|tris={sumTris / 600.0:F0}|verts={sumVerts / 600.0:F0}|shadowCasters={sumShadowCasters / 600.0:F1}" +
                            $"|mem_alloc={mbAlloc:F1}|mem_res={mbRes:F1}|mem_gfx={mbGfx:F1}");
                    }
                }

                porchLight.shadows = LightShadows.Soft;
                deskLight.shadows = LightShadows.Soft;
                uacd.renderPostProcessing = true;
                cam.targetTexture = null;
                rt.Release();
                UnityEngine.Object.DestroyImmediate(rt);

                File.WriteAllText(ReportPath, sb.ToString(), Encoding.UTF8);
                Debug.Log(sb.ToString());
                EditorApplication.ExitPlaymode();
            }
        }
    }
}
