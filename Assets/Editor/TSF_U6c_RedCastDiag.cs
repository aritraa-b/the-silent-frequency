using System;
using System.Collections;
using System.Collections.Generic;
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
    /// Job 1 read-only diagnostic: bisects Capture 01 across V0..V4, runs 13-light ablation on V4,
    /// dumps all light parameters/distances/URP caps, and compares Editor cam.Render() vs Live PlayMode render.
    /// Never saves changes to any scene or asset.
    /// </summary>
    public static class TSF_U6c_RedCastDiag
    {
        private const string U6aScenePath = "Assets/Scenes/TSF_U6a_LightingTest.unity";
        private const string U6bScenePath = "Assets/Scenes/TSF_U6b_LightingTest.unity";
        private const string NightGlassPath = "Assets/Lighting/U6b/TSF_Mat_Glass_Night.mat";
        private const string ReportPath = "/tmp/tsf_u6c_job1_diag.txt";
        private static readonly Vector3 CamPos = new Vector3(1.80f, 2.20f, 24.00f);
        private static readonly Vector3 CamTarget = new Vector3(0.00f, 1.80f, 0.00f);

        private static bool _runningPlayModeDiag;
        private static StringBuilder _sb;
        private static int _pmStage;

        private struct RegionMetrics
        {
            public double R, G, B, Lum;
            public double RB => B > 1e-9 ? R / B : 0.0;
        }

        public static void ProbeCauses()
        {
            var sb = new StringBuilder();
            OpenAndPrepareScene(U6bScenePath, out Camera cam, out RenderTexture rt, out Texture2D tex);
            var uacd = cam.GetComponent<UniversalAdditionalCameraData>();

            RenderShot(cam, rt, tex, out Color32[] p1);
            MeasureAndLog(sb, "U6b_shot1_raw", p1, 1280, 800);

            RenderShot(cam, rt, tex, out Color32[] p2);
            MeasureAndLog(sb, "U6b_shot2_steady", p2, 1280, 800);

            uacd.renderShadows = false;
            RenderShot(cam, rt, tex, out Color32[] pNoShad);
            MeasureAndLog(sb, "U6b_steady_noShadows", pNoShad, 1280, 800);
            uacd.renderShadows = true;

            uacd.renderPostProcessing = false;
            RenderShot(cam, rt, tex, out Color32[] pNoPP);
            MeasureAndLog(sb, "U6b_steady_noPostProc", pNoPP, 1280, 800);
            uacd.renderPostProcessing = true;

            CleanupCam(cam, rt, tex);

            // Also test fresh OpenScene + DynamicGI.UpdateEnvironment() before first shot
            OpenAndPrepareScene(U6bScenePath, out cam, out rt, out tex);
            DynamicGI.UpdateEnvironment();
            RenderShot(cam, rt, tex, out Color32[] pGI1);
            MeasureAndLog(sb, "U6b_afterGI_shot1", pGI1, 1280, 800);
            RenderShot(cam, rt, tex, out Color32[] pGI2);
            MeasureAndLog(sb, "U6b_afterGI_shot2", pGI2, 1280, 800);
            CleanupCam(cam, rt, tex);

            File.WriteAllText("/tmp/tsf_u6c_probe_causes.txt", sb.ToString(), Encoding.UTF8);
            Debug.Log(sb.ToString());
        }

        public static void ProbeShot1Sync()
        {
            RunShot1Probe(allowAsync: false, outPath: "/tmp/tsf_u6c_probe_sync.txt");
        }

        public static void ProbeShot1Default()
        {
            RunShot1Probe(allowAsync: true, outPath: "/tmp/tsf_u6c_probe_default.txt");
        }

        private static void RunShot1Probe(bool allowAsync, string outPath)
        {
            var sb = new StringBuilder();
            bool prevAsync = ShaderUtil.allowAsyncCompilation;
            ShaderUtil.allowAsyncCompilation = allowAsync;
            sb.AppendLine($"PROBE|allowAsync={allowAsync} (was {prevAsync})|anythingCompiling_before={ShaderUtil.anythingCompiling}");

            OpenAndPrepareScene(U6bScenePath, out Camera cam, out RenderTexture rt, out Texture2D tex);
            for (int k = 1; k <= 4; k++)
            {
                bool compBefore = ShaderUtil.anythingCompiling;
                RenderShot(cam, rt, tex, out Color32[] px);
                bool compAfter = ShaderUtil.anythingCompiling;
                RegionMetrics lm = MeasureAndLog(sb, $"U6b_shot{k}", px, 1280, 800);
                sb.AppendLine($"  shot{k}: compiling_before={compBefore}, compiling_after={compAfter}, lowMid_RB={lm.RB:F4}");
            }
            CleanupCam(cam, rt, tex);

            ShaderUtil.allowAsyncCompilation = prevAsync;
            File.WriteAllText(outPath, sb.ToString(), Encoding.UTF8);
            Debug.Log(sb.ToString());
        }

        [MenuItem("TSF/U6c/Run Job 1 Red-Cast Diagnosis")]
        public static void RunDiagnosis()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            {
                File.WriteAllText(ReportPath, "UNAVAILABLE: Null graphics device.", Encoding.UTF8);
                EditorApplication.Exit(1);
                return;
            }

            _sb = new StringBuilder();
            _sb.AppendLine("=== TSF U6c JOB 1 RED-CAST DIAGNOSIS (READ-ONLY IN-MEMORY) ===");
            _sb.AppendLine($"GraphicsDevice: {SystemInfo.graphicsDeviceName} ({SystemInfo.graphicsDeviceType})");

            var rp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (rp != null)
            {
                _sb.AppendLine($"URPAsset={rp.name}|maxAdditionalLightsLimit={rp.maxAdditionalLightsCount}|supportsHDR={rp.supportsHDR}|mainShadowRes={rp.mainLightShadowmapResolution}|addShadowRes={rp.additionalLightsShadowmapResolution}|shadowDist={rp.shadowDistance}|cascades={rp.shadowCascadeCount}|URPMaxVisibleAdditional={UniversalRenderPipeline.maxVisibleAdditionalLights}");
            }

            // Part A: Editor cam.Render() Bisection (V0 first frame, V0 warmed, V1, V2, V3, V4)
            RunEditorBisectionAndAblation(_sb);

            // Part C2: Live PlayMode render for U6b (V4) and U6a (V0)
            _runningPlayModeDiag = true;
            _pmStage = 0;
            EditorApplication.playModeStateChanged -= OnPlayModeState;
            EditorApplication.playModeStateChanged += OnPlayModeState;
            EditorSceneManager.OpenScene(U6bScenePath, OpenSceneMode.Single);
            EditorApplication.EnterPlaymode();
        }

        private static void OnPlayModeState(PlayModeStateChange state)
        {
            if (!_runningPlayModeDiag) return;

            if (state == PlayModeStateChange.EnteredPlayMode)
            {
                var go = new GameObject("_TSF_U6c_PMDiag");
                UnityEngine.Object.DontDestroyOnLoad(go);
                go.AddComponent<PlayModeDiagRunner>();
            }
            else if (state == PlayModeStateChange.EnteredEditMode)
            {
                if (_pmStage == 1)
                {
                    _pmStage = 2;
                    EditorSceneManager.OpenScene(U6aScenePath, OpenSceneMode.Single);
                    EditorApplication.EnterPlaymode();
                }
                else
                {
                    _runningPlayModeDiag = false;
                    EditorApplication.playModeStateChanged -= OnPlayModeState;
                    File.WriteAllText(ReportPath, _sb.ToString(), Encoding.UTF8);
                    Debug.Log("JOB1_DIAG_DONE");
                    EditorApplication.Exit(0);
                }
            }
        }

        private sealed class PlayModeDiagRunner : MonoBehaviour
        {
            private IEnumerator Start()
            {
                string tag = _pmStage == 0 ? "PM_V4_U6b" : "PM_V0_U6a";
                _pmStage++;

                for (int f = 0; f < 5; f++) yield return null;

                ApplyDoorsInMemory();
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
                cam.transform.position = CamPos;
                cam.transform.LookAt(CamTarget, Vector3.up);
                cam.fieldOfView = 62f;

                var rt = new RenderTexture(1280, 800, 24, RenderTextureFormat.ARGB32);
                rt.Create();
                cam.targetTexture = rt;

                // Wait 5 live PlayMode frames so URP renders naturally onto the 1280x800 RT
                for (int f = 0; f < 5; f++) yield return null;

                RenderTexture prev = RenderTexture.active;
                RenderTexture.active = rt;
                var tex = new Texture2D(1280, 800, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, 1280, 800), 0, 0);
                tex.Apply();
                RenderTexture.active = prev;

                MeasureAndLog(_sb, tag, tex.GetPixels32(), 1280, 800);

                cam.targetTexture = null;
                rt.Release();
                UnityEngine.Object.DestroyImmediate(rt);
                UnityEngine.Object.DestroyImmediate(tex);

                EditorApplication.ExitPlaymode();
            }
        }

        private static void RunEditorBisectionAndAblation(StringBuilder sb)
        {
            // V0: U6a exact
            OpenAndPrepareScene(U6aScenePath, out Camera cam, out RenderTexture rt, out Texture2D tex);
            RenderShot(cam, rt, tex, out Color32[] pxV0First);
            MeasureAndLog(sb, "V0_U6a_shot1", pxV0First, 1280, 800);
            // Second render on V0 after 1 warmup to detect any async shader warmup diff
            RenderShot(cam, rt, tex, out Color32[] pxV0Warm);
            MeasureAndLog(sb, "V0_U6a_shot2_warm", pxV0Warm, 1280, 800);
            CleanupCam(cam, rt, tex);

            // V1: U6a + Moon 0.65 -> 0.52
            OpenAndPrepareScene(U6aScenePath, out cam, out rt, out tex);
            GameObject.Find("TSF_Light_Moon").GetComponent<Light>().intensity = 0.52f;
            RenderShot(cam, rt, tex, out Color32[] pxV1);
            MeasureAndLog(sb, "V1_U6a_Moon052", pxV1, 1280, 800);
            CleanupCam(cam, rt, tex);

            // V2: U6a + MeterLamps Spot change only
            OpenAndPrepareScene(U6aScenePath, out cam, out rt, out tex);
            var meterGo = GameObject.Find("TSF_Light_RoomB_MeterLamps");
            var meterLight = meterGo.GetComponent<Light>();
            meterGo.transform.position = new Vector3(-4.20f, 1.95f, -8.05f);
            meterGo.transform.LookAt(new Vector3(-4.85f, 1.00f, -8.05f), Vector3.up);
            meterLight.type = LightType.Spot;
            meterLight.color = new Color(0.58f, 0.78f, 1.00f, 1f);
            meterLight.intensity = 0.60f;
            meterLight.range = 2.50f;
            meterLight.spotAngle = 80.0f;
            meterLight.innerSpotAngle = 48.0f;
            meterLight.shadows = LightShadows.None;
            RenderShot(cam, rt, tex, out Color32[] pxV2);
            MeasureAndLog(sb, "V2_U6a_MeterSpot", pxV2, 1280, 800);
            CleanupCam(cam, rt, tex);

            // V3: U6a + Window Glass_Night override only
            OpenAndPrepareScene(U6aScenePath, out cam, out rt, out tex);
            Material nightMat = AssetDatabase.LoadAssetAtPath<Material>(NightGlassPath);
            foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects())
            {
                foreach (Transform tf in root.GetComponentsInChildren<Transform>(true))
                {
                    if (!tf.name.StartsWith("TSF_Station_Window_", StringComparison.Ordinal)) continue;
                    foreach (Renderer r in tf.GetComponentsInChildren<Renderer>(true))
                    {
                        Material[] mats = r.sharedMaterials;
                        bool chg = false;
                        for (int i = 0; i < mats.Length; i++)
                        {
                            if (mats[i] != null && (mats[i].name.StartsWith("TSF_Mat_Glass_Warm") || mats[i].name.StartsWith("TSF_Mat_Glass_Dark")))
                            {
                                mats[i] = nightMat;
                                chg = true;
                            }
                        }
                        if (chg) r.sharedMaterials = mats;
                    }
                }
            }
            RenderShot(cam, rt, tex, out Color32[] pxV3);
            MeasureAndLog(sb, "V3_U6a_GlassNight", pxV3, 1280, 800);
            CleanupCam(cam, rt, tex);

            // V4: U6b exact + Light details + 13-light single ablation
            OpenAndPrepareScene(U6bScenePath, out cam, out rt, out tex);
            RenderShot(cam, rt, tex, out Color32[] pxV4);
            RegionMetrics v4LowMid = MeasureAndLog(sb, "V4_U6b_exact", pxV4, 1280, 800);

            Light[] allLights = UnityEngine.Object.FindObjectsByType<Light>(FindObjectsInactive.Include)
                .OrderBy(l => l.name, StringComparer.Ordinal).ToArray();
            sb.AppendLine($"=== ALL LIGHTS IN V4 ({allLights.Length}) & DISTANCES FROM CAM {CamPos} ===");
            foreach (Light l in allLights)
            {
                float d = Vector3.Distance(CamPos, l.transform.position);
                sb.AppendLine($"LIGHT_INFO|{l.name}|type={l.type}|color=({l.color.r:F3},{l.color.g:F3},{l.color.b:F3})|I={l.intensity:F2}|range={l.range:F2}|spot={l.spotAngle:F1}|pos={l.transform.position}|dist_from_cam={d:F2}m|shadows={l.shadows}|layer={LayerMask.LayerToName(l.gameObject.layer)}({l.gameObject.layer})|cullingMask=0x{l.cullingMask:X8}");
            }

            sb.AppendLine("=== V4 SINGLE-LIGHT ABLATION ===");
            foreach (Light l in allLights)
            {
                bool wasEnabled = l.enabled;
                l.enabled = false;
                RenderShot(cam, rt, tex, out Color32[] pxAbl);
                l.enabled = wasEnabled;
                RegionMetrics lm = MeasureAndLog(sb, $"ABL_NO_{l.name}", pxAbl, 1280, 800);
                double deltaRbPct = v4LowMid.RB > 1e-9 ? ((lm.RB - v4LowMid.RB) / v4LowMid.RB) * 100.0 : 0.0;
                sb.AppendLine($"  ABL_DELTA|{l.name}|lowMid_RB={lm.RB:F4}|v4_RB={v4LowMid.RB:F4}|delta_RB_pct={deltaRbPct:+0.00;-0.00;0.00}%|gt5pct={(Math.Abs(deltaRbPct) > 5.0)}");
            }
            CleanupCam(cam, rt, tex);
        }

        private static void OpenAndPrepareScene(string scenePath, out Camera cam, out RenderTexture rt, out Texture2D tex)
        {
            EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            ApplyDoorsInMemory();
            Physics.SyncTransforms();

            GameObject playerGo = GameObject.Find("TSF_Player");
            if (playerGo != null)
            {
                foreach (var c in playerGo.GetComponentsInChildren<Camera>(true)) c.enabled = false;
            }

            var camGo = new GameObject("_TSF_U6c_DiagCam");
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
            cam.transform.position = CamPos;
            cam.transform.LookAt(CamTarget, Vector3.up);

            rt = new RenderTexture(1280, 800, 24, RenderTextureFormat.ARGB32);
            rt.Create();
            cam.targetTexture = rt;
            tex = new Texture2D(1280, 800, TextureFormat.RGB24, false);
        }

        private static void RenderShot(Camera cam, RenderTexture rt, Texture2D tex, out Color32[] px)
        {
            RenderTexture prev = RenderTexture.active;
            RenderTexture.active = rt;
            cam.Render();
            tex.ReadPixels(new Rect(0, 0, 1280, 800), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            px = tex.GetPixels32();
        }

        private static void CleanupCam(Camera cam, RenderTexture rt, Texture2D tex)
        {
            cam.targetTexture = null;
            rt.Release();
            UnityEngine.Object.DestroyImmediate(rt);
            UnityEngine.Object.DestroyImmediate(tex);
            UnityEngine.Object.DestroyImmediate(cam.gameObject);
        }

        private static void ApplyDoorsInMemory()
        {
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
        }

        private static RegionMetrics MeasureAndLog(StringBuilder sb, string label, Color32[] px, int w, int h)
        {
            RegionMetrics full = ComputeRegion(px, w, h, 0.0, 1.0, 0.0, 1.0);
            RegionMetrics lowMid = ComputeRegion(px, w, h, 0.40, 0.60, 0.70, 1.00);
            RegionMetrics skyUL = ComputeRegion(px, w, h, 0.00, 0.30, 0.00, 0.20);
            sb.AppendLine(
                $"DIAG|{label,-26}" +
                $"|full=({full.R:F4},{full.G:F4},{full.B:F4},L={full.Lum:F4})" +
                $"|lowMid=({lowMid.R:F4},{lowMid.G:F4},{lowMid.B:F4},L={lowMid.Lum:F4},R/B={lowMid.RB:F4})" +
                $"|skyUL=({skyUL.R:F4},{skyUL.G:F4},{skyUL.B:F4},L={skyUL.Lum:F4})");
            return lowMid;
        }

        private static RegionMetrics ComputeRegion(Color32[] px, int w, int h, double x0, double x1, double y0Top, double y1Top)
        {
            int px0 = Mathf.Clamp((int)Math.Round(x0 * w), 0, w);
            int px1 = Mathf.Clamp((int)Math.Round(x1 * w), 0, w);
            int py0 = Mathf.Clamp((int)Math.Round((1.0 - y1Top) * h), 0, h);
            int py1 = Mathf.Clamp((int)Math.Round((1.0 - y0Top) * h), 0, h);
            double sr = 0, sg = 0, sb = 0, sl = 0;
            int n = 0;
            for (int y = py0; y < py1; y++)
            {
                int row = y * w;
                for (int x = px0; x < px1; x++)
                {
                    Color32 c = px[row + x];
                    double r = c.r / 255.0;
                    double g = c.g / 255.0;
                    double b = c.b / 255.0;
                    sr += r; sg += g; sb += b;
                    sl += 0.2126 * r + 0.7152 * g + 0.0722 * b;
                    n++;
                }
            }
            return new RegionMetrics { R = sr / n, G = sg / n, B = sb / n, Lum = sl / n };
        }
    }
}
