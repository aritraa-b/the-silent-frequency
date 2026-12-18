using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TSF.Editor
{
    /// <summary>
    /// Builds Assets/Lighting/U6b/TSF_Mat_Glass_Night.mat and creates
    /// Assets/Scenes/TSF_U6b_LightingTest.unity as a tuned copy of TSF_U6a_LightingTest.unity.
    /// Never modifies TSF_U6a_LightingTest.unity or any existing asset.
    /// </summary>
    public static class TSF_U6b_Builder
    {
        private const string SourceScenePath = "Assets/Scenes/TSF_U6a_LightingTest.unity";
        private const string TargetScenePath = "Assets/Scenes/TSF_U6b_LightingTest.unity";
        private const string U6bFolder = "Assets/Lighting/U6b";
        private const string NightGlassMatPath = "Assets/Lighting/U6b/TSF_Mat_Glass_Night.mat";
        private const string ReportPath = "/tmp/tsf_u6b_builder_report.txt";

        [MenuItem("TSF/U6b/Build Tuned Prototype Scene")]
        public static void RunBuild()
        {
            var sb = new StringBuilder();
            sb.AppendLine("=== TSF U6b LIGHTING PROTOTYPE BUILDER ===");

            EnsureFolder("Assets/Lighting");
            EnsureFolder(U6bFolder);

            // C. Create new TSF_Mat_Glass_Night.mat (URP/Lit)
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            if (urpLit == null) throw new InvalidOperationException("Shader 'Universal Render Pipeline/Lit' not found");

            if (File.Exists(NightGlassMatPath)) AssetDatabase.DeleteAsset(NightGlassMatPath);
            var nightMat = new Material(urpLit);
            nightMat.name = "TSF_Mat_Glass_Night";
            nightMat.SetFloat("_Surface", 0f); // Opaque
            nightMat.SetFloat("_WorkflowMode", 1f); // Metallic
            nightMat.SetFloat("_Smoothness", 0.85f);
            nightMat.SetFloat("_Metallic", 0.0f);
            nightMat.SetColor("_BaseColor", new Color(0.12f, 0.16f, 0.22f, 1.0f));
            nightMat.SetColor("_Color", new Color(0.12f, 0.16f, 0.22f, 1.0f));
            nightMat.EnableKeyword("_EMISSION");
            nightMat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            nightMat.SetColor("_EmissionColor", new Color(0.50f, 0.33f, 0.14f, 1.0f));

            AssetDatabase.CreateAsset(nightMat, NightGlassMatPath);
            AssetDatabase.SaveAssets();
            nightMat = AssetDatabase.LoadAssetAtPath<Material>(NightGlassMatPath);
            sb.AppendLine($"Created Material: {NightGlassMatPath} (shader={nightMat.shader.name}, _BaseColor=(0.12,0.16,0.22), _Smoothness=0.85, _Metallic=0, _EmissionColor=(0.50,0.33,0.14) linear)");

            // Open U6a copy -> will save as U6b without ever saving back to U6a
            if (!File.Exists(SourceScenePath)) throw new FileNotFoundException("Missing source scene: " + SourceScenePath);
            Scene scene = EditorSceneManager.OpenScene(SourceScenePath, OpenSceneMode.Single);

            // A. Moon intensity: 0.65 -> 0.52 (nothing else changed)
            GameObject moonGo = GameObject.Find("TSF_Light_Moon");
            if (moonGo == null) throw new InvalidOperationException("TSF_Light_Moon not found");
            Light moonLight = moonGo.GetComponent<Light>();
            float moonBeforeI = moonLight.intensity;
            moonLight.intensity = 0.52f;
            sb.AppendLine($"CHANGE_A|TSF_Light_Moon|intensity: {moonBeforeI:F2} -> {moonLight.intensity:F2} (color={moonLight.color}, euler={moonGo.transform.eulerAngles}, shadows={moonLight.shadows})");

            // B. Console meter light (TSF_Light_RoomB_MeterLamps): Point -> Spot at Unity (-4.20, 1.95, -8.05) aimed at (-4.85, 1.00, -8.05)
            GameObject meterGo = GameObject.Find("TSF_Light_RoomB_MeterLamps");
            if (meterGo == null) throw new InvalidOperationException("TSF_Light_RoomB_MeterLamps not found");
            Light meterLight = meterGo.GetComponent<Light>();
            sb.AppendLine($"CHANGE_B_BEFORE|TSF_Light_RoomB_MeterLamps|type={meterLight.type}|pos=({meterGo.transform.position.x:F4},{meterGo.transform.position.y:F4},{meterGo.transform.position.z:F4})|euler=({meterGo.transform.eulerAngles.x:F2},{meterGo.transform.eulerAngles.y:F2},{meterGo.transform.eulerAngles.z:F2})|color=({meterLight.color.r:F3},{meterLight.color.g:F3},{meterLight.color.b:F3})|I={meterLight.intensity:F2}|range={meterLight.range:F2}|spotAngle={meterLight.spotAngle:F1}|shadows={meterLight.shadows}");

            Vector3 spotPos = new Vector3(-4.20f, 1.95f, -8.05f);   // Blender (4.20, 8.05, 1.95)
            Vector3 spotTarget = new Vector3(-4.85f, 1.00f, -8.05f); // Blender (4.85, 8.05, 1.00)
            meterGo.transform.position = spotPos;
            meterGo.transform.LookAt(spotTarget, Vector3.up);

            meterLight.type = LightType.Spot;
            meterLight.color = new Color(0.58f, 0.78f, 1.00f, 1.0f);
            meterLight.intensity = 0.60f;
            meterLight.range = 2.50f;
            meterLight.spotAngle = 80.0f;
            meterLight.innerSpotAngle = 48.0f;
            meterLight.shadows = LightShadows.None;
            sb.AppendLine($"CHANGE_B_AFTER|TSF_Light_RoomB_MeterLamps|type={meterLight.type}|pos=({meterGo.transform.position.x:F4},{meterGo.transform.position.y:F4},{meterGo.transform.position.z:F4})|target=({spotTarget.x:F4},{spotTarget.y:F4},{spotTarget.z:F4})|euler=({meterGo.transform.eulerAngles.x:F2},{meterGo.transform.eulerAngles.y:F2},{meterGo.transform.eulerAngles.z:F2})|forward=({meterGo.transform.forward.x:F4},{meterGo.transform.forward.y:F4},{meterGo.transform.forward.z:F4})|color=({meterLight.color.r:F3},{meterLight.color.g:F3},{meterLight.color.b:F3})|I={meterLight.intensity:F2}|range={meterLight.range:F2}|spotAngle={meterLight.spotAngle:F1}|innerSpotAngle={meterLight.innerSpotAngle:F1}|shadows={meterLight.shadows}");

            // C. Override TSF_Mat_Glass_Warm / TSF_Mat_Glass_Dark slots on all six TSF_Station_Window_* objects in COPY only
            var windowObjects = new List<GameObject>();
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                foreach (Transform tf in root.GetComponentsInChildren<Transform>(true))
                {
                    if (tf.name.StartsWith("TSF_Station_Window_", StringComparison.Ordinal))
                        windowObjects.Add(tf.gameObject);
                }
            }

            windowObjects = windowObjects.OrderBy(g => g.name, StringComparer.Ordinal).ToList();
            sb.AppendLine($"Found {windowObjects.Count} TSF_Station_Window_* object(s).");

            int totalSlotsOverridden = 0;
            foreach (GameObject winGo in windowObjects)
            {
                Renderer[] renderers = winGo.GetComponentsInChildren<Renderer>(true);
                foreach (Renderer r in renderers)
                {
                    Material[] mats = r.sharedMaterials;
                    bool changed = false;
                    var slotSummary = new List<string>();
                    for (int i = 0; i < mats.Length; i++)
                    {
                        string oldName = mats[i] != null ? mats[i].name : "<null>";
                        if (mats[i] != null && (oldName.StartsWith("TSF_Mat_Glass_Warm", StringComparison.Ordinal) ||
                                                oldName.StartsWith("TSF_Mat_Glass_Dark", StringComparison.Ordinal)))
                        {
                            mats[i] = nightMat;
                            changed = true;
                            totalSlotsOverridden++;
                            slotSummary.Add($"slot[{i}]: {oldName} -> {nightMat.name}");
                        }
                        else
                        {
                            slotSummary.Add($"slot[{i}]: {oldName} (kept)");
                        }
                    }
                    if (changed)
                    {
                        r.sharedMaterials = mats;
                        EditorUtility.SetDirty(r);
                    }
                    sb.AppendLine($"WINDOW|{winGo.name}|renderer={r.name}|{string.Join("; ", slotSummary)}");
                }
            }
            sb.AppendLine($"Total window glass material slots overridden: {totalSlotsOverridden}");

            bool saved = EditorSceneManager.SaveScene(scene, TargetScenePath);
            if (!saved) throw new InvalidOperationException("Failed saving " + TargetScenePath);
            AssetDatabase.SaveAssets();

            sb.AppendLine($"Saved Scene: {TargetScenePath}");
            File.WriteAllText(ReportPath, sb.ToString(), Encoding.UTF8);
            Debug.Log(sb.ToString());
        }

        private static void EnsureFolder(string folder)
        {
            if (AssetDatabase.IsValidFolder(folder)) return;
            string parent = Path.GetDirectoryName(folder).Replace('\\', '/');
            string leaf = Path.GetFileName(folder);
            AssetDatabase.CreateFolder(parent, leaf);
        }
    }
}
