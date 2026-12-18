using System;
using System.Collections;
using System.IO;
using System.Text;
using TSF.Doors;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace TSF.Editor
{
    /// <summary>
    /// Job 4 shadow atlas check: runs 600 PlayMode frames (Metal, 1280x800 RT) at a given scene and
    /// camera location, records CPU mean/p95, triangles, shadow casters, draw calls, and per-run
    /// "shadow atlas" / "Reduced additional" log counts via Application.logMessageReceived.
    /// </summary>
    public static class TSF_U6d_AtlasCheck
    {
        private static string _targetScenePath;
        private static string _locLabel;
        private static Vector3 _camPos;
        private static Vector3 _camTarget;
        private static string _outReportPath;
        private static bool _active;

        public static void RunU6c_01() => StartRun("Assets/Scenes/TSF_U6c_LightingTest.unity", "01_Entrance_Approach", new Vector3(1.80f, 2.20f, 24.00f), new Vector3(0.00f, 1.80f, 0.00f), "/tmp/tsf_u6d_job4_u6c_01.txt");
        public static void RunU6c_09b() => StartRun("Assets/Scenes/TSF_U6c_LightingTest.unity", "09b_RoomB_Looking_East", new Vector3(0.00f, 2.19f, -7.70f), new Vector3(-5.20f, 1.00f, -8.10f), "/tmp/tsf_u6d_job4_u6c_09b.txt");
        public static void RunU6c_06() => StartRun("Assets/Scenes/TSF_U6c_LightingTest.unity", "06_RoomD_From_D2", new Vector3(-2.05f, 2.05f, -4.40f), new Vector3(-4.40f, 1.50f, -5.50f), "/tmp/tsf_u6d_job4_u6c_06.txt");

        public static void RunU6d_01() => StartRun("Assets/Scenes/TSF_U6d_PlayTest.unity", "01_Entrance_Approach", new Vector3(1.80f, 2.20f, 24.00f), new Vector3(0.00f, 1.80f, 0.00f), "/tmp/tsf_u6d_job4_u6d_01.txt");
        public static void RunU6d_09b() => StartRun("Assets/Scenes/TSF_U6d_PlayTest.unity", "09b_RoomB_Looking_East", new Vector3(0.00f, 2.19f, -7.70f), new Vector3(-5.20f, 1.00f, -8.10f), "/tmp/tsf_u6d_job4_u6d_09b.txt");
        public static void RunU6d_06() => StartRun("Assets/Scenes/TSF_U6d_PlayTest.unity", "06_RoomD_From_D2", new Vector3(-2.05f, 2.05f, -4.40f), new Vector3(-4.40f, 1.50f, -5.50f), "/tmp/tsf_u6d_job4_u6d_06.txt");

        private static void StartRun(string scenePath, string locLabel, Vector3 pos, Vector3 target, string outPath)
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            {
                File.WriteAllText(outPath, "UNAVAILABLE: Null graphics device.", Encoding.UTF8);
                EditorApplication.Exit(1);
                return;
            }
            _targetScenePath = scenePath;
            _locLabel = locLabel;
            _camPos = pos;
            _camTarget = target;
            _outReportPath = outPath;
            _active = true;

            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            EditorSceneManager.OpenScene(_targetScenePath, OpenSceneMode.Single);
            EditorApplication.EnterPlaymode();
        }

        private static void OnPlayModeChanged(PlayModeStateChange state)
        {
            if (!_active) return;
            if (state == PlayModeStateChange.EnteredPlayMode)
            {
                var go = new GameObject("_TSF_U6d_AtlasRunner");
                UnityEngine.Object.DontDestroyOnLoad(go);
                go.AddComponent<AtlasRunnerBehaviour>();
            }
            else if (state == PlayModeStateChange.EnteredEditMode)
            {
                _active = false;
                EditorApplication.playModeStateChanged -= OnPlayModeChanged;
                EditorApplication.Exit(0);
            }
        }

        private sealed class AtlasRunnerBehaviour : MonoBehaviour
        {
            private IEnumerator Start()
            {
                int atlasHits = 0;
                int reducedHits = 0;
                string firstAtlasMsg = "";
                Application.LogCallback cb = (cond, stack, type) =>
                {
                    if (cond.Contains("shadow atlas")) { atlasHits++; if (firstAtlasMsg == "") firstAtlasMsg = cond; }
                    if (cond.Contains("Reduced additional")) reducedHits++;
                };
                Application.logMessageReceived += cb;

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
                cam.transform.SetParent(null, true);
                cam.transform.position = _camPos;
                cam.transform.LookAt(_camTarget, Vector3.up);

                var rt = new RenderTexture(1280, 800, 24, RenderTextureFormat.ARGB32);
                rt.Create();
                cam.targetTexture = rt;

                // 30 warmup frames
                for (int w = 0; w < 30; w++) yield return null;

                double[] cpuMs = new double[600];
                long sumDrawCalls = 0, sumTris = 0, sumShadowCasters = 0;
                var sw = System.Diagnostics.Stopwatch.StartNew();
                double prev = sw.Elapsed.TotalMilliseconds;

                for (int f = 0; f < 600; f++)
                {
                    yield return null;
                    double now = sw.Elapsed.TotalMilliseconds;
                    cpuMs[f] = now - prev;
                    prev = now;
                    sumDrawCalls += UnityStats.drawCalls;
                    sumTris += UnityStats.triangles;
                    sumShadowCasters += UnityStats.shadowCasters;
                }

                Application.logMessageReceived -= cb;

                Array.Sort(cpuMs);
                double mean = 0;
                for (int i = 0; i < 600; i++) mean += cpuMs[i];
                mean /= 600.0;
                double p95 = cpuMs[(int)Math.Ceiling(0.95 * 600) - 1];

                string line =
                    $"ATLAS|scene={Path.GetFileNameWithoutExtension(_targetScenePath)}|loc={_locLabel}" +
                    $"|cpu_mean={mean:F3}|cpu_p95={p95:F3}|tris={sumTris / 600.0:F0}" +
                    $"|shadowCasters={sumShadowCasters / 600.0:F1}|drawCalls={sumDrawCalls / 600.0:F1}" +
                    $"|rt_atlas_hits={atlasHits}|rt_reduced_hits={reducedHits}|msg={firstAtlasMsg}";
                File.WriteAllText(_outReportPath, line + "\n", Encoding.UTF8);
                Debug.Log(line);

                cam.targetTexture = null;
                rt.Release();
                UnityEngine.Object.DestroyImmediate(rt);
                EditorApplication.ExitPlaymode();
            }
        }
    }
}
