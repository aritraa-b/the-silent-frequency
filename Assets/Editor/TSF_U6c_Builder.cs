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
    /// Builds Assets/Lighting/U6c/TSF_Mat_Glass_Night2.mat and creates
    /// Assets/Scenes/TSF_U6c_LightingTest.unity as a copy of TSF_U6b_LightingTest.unity
    /// with only the window slot[2] glass material swapped to Glass_Night2.
    /// No lights changed (Job 1 proved the red cast was an Editor Frame-1 capture artifact).
    /// </summary>
    public static class TSF_U6c_Builder
    {
        private const string SourceScenePath = "Assets/Scenes/TSF_U6b_LightingTest.unity";
        private const string TargetScenePath = "Assets/Scenes/TSF_U6c_LightingTest.unity";
        private const string U6cFolder = "Assets/Lighting/U6c";
        private const string NightGlass2Path = "Assets/Lighting/U6c/TSF_Mat_Glass_Night2.mat";
        private const string ReportPath = "/tmp/tsf_u6c_builder_report.txt";

        [MenuItem("TSF/U6c/Build U6c Scene & Glass_Night2")]
        public static void RunBuild()
        {
            var sb = new StringBuilder();
            sb.AppendLine("=== TSF U6c LIGHTING PROTOTYPE BUILDER ===");

            EnsureFolder("Assets/Lighting");
            EnsureFolder(U6cFolder);

            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            if (urpLit == null) throw new InvalidOperationException("Shader 'Universal Render Pipeline/Lit' not found");

            if (File.Exists(NightGlass2Path)) AssetDatabase.DeleteAsset(NightGlass2Path);
            var night2 = new Material(urpLit);
            night2.name = "TSF_Mat_Glass_Night2";
            night2.SetFloat("_Surface", 0f);
            night2.SetFloat("_WorkflowMode", 1f);
            night2.SetFloat("_Smoothness", 0.35f);
            night2.SetFloat("_Metallic", 0.0f);
            night2.SetColor("_BaseColor", new Color(0.12f, 0.16f, 0.22f, 1.0f));
            night2.SetColor("_Color", new Color(0.12f, 0.16f, 0.22f, 1.0f));
            night2.EnableKeyword("_EMISSION");
            night2.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            night2.SetColor("_EmissionColor", new Color(0.14f, 0.09f, 0.04f, 1.0f));

            AssetDatabase.CreateAsset(night2, NightGlass2Path);
            AssetDatabase.SaveAssets();
            night2 = AssetDatabase.LoadAssetAtPath<Material>(NightGlass2Path);
            sb.AppendLine($"Created Material: {NightGlass2Path} (_BaseColor=(0.12,0.16,0.22) sRGB, _Smoothness=0.35, _Metallic=0, _EmissionColor=(0.14,0.09,0.04) linear)");

            if (!File.Exists(SourceScenePath)) throw new FileNotFoundException("Missing source scene: " + SourceScenePath);
            Scene scene = EditorSceneManager.OpenScene(SourceScenePath, OpenSceneMode.Single);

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

            int replaced = 0;
            foreach (GameObject winGo in windowObjects)
            {
                foreach (Renderer r in winGo.GetComponentsInChildren<Renderer>(true))
                {
                    Material[] mats = r.sharedMaterials;
                    bool changed = false;
                    var desc = new List<string>();
                    for (int i = 0; i < mats.Length; i++)
                    {
                        string oldName = mats[i] != null ? mats[i].name : "<null>";
                        if (mats[i] != null && oldName.StartsWith("TSF_Mat_Glass_Night", StringComparison.Ordinal))
                        {
                            mats[i] = night2;
                            changed = true;
                            replaced++;
                            desc.Add($"slot[{i}]: {oldName} -> {night2.name}");
                        }
                        else
                        {
                            desc.Add($"slot[{i}]: {oldName} (kept)");
                        }
                    }
                    if (changed)
                    {
                        r.sharedMaterials = mats;
                        EditorUtility.SetDirty(r);
                    }
                    sb.AppendLine($"WINDOW|{winGo.name}|{string.Join("; ", desc)}");
                }
            }
            sb.AppendLine($"Total window glass material slots overridden: {replaced}");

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
