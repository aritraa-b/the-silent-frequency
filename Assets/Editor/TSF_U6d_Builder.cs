using System;
using System.IO;
using System.Text;
using TSF.Audio;
using TSF.Interaction;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TSF.Editor
{
    /// <summary>
    /// Creates Assets/Scenes/TSF_U6d_PlayTest.unity as a copy of TSF_U6c_LightingTest.unity with:
    /// A. TSF_Light_Porch_Warm.shadows = None (was Soft)
    /// B. TSF_Prop_FuseBox TSF_SimpleInteractable replaced by TSF_FuseBoxNote with prompt/title/body and sound (Object, 0.15, 3.0m)
    /// C. Everything else identical to U6c.
    /// </summary>
    public static class TSF_U6d_Builder
    {
        private const string SourceScenePath = "Assets/Scenes/TSF_U6c_LightingTest.unity";
        private const string TargetScenePath = "Assets/Scenes/TSF_U6d_PlayTest.unity";
        private const string ReportPath = "/tmp/tsf_u6d_builder_report.txt";

        [MenuItem("TSF/U6d/Build TSF_U6d_PlayTest Scene")]
        public static void RunBuild()
        {
            var sb = new StringBuilder();
            sb.AppendLine("=== TSF U6d PLAYTEST SCENE BUILDER ===");

            if (!File.Exists(SourceScenePath)) throw new FileNotFoundException("Missing source scene: " + SourceScenePath);
            Scene scene = EditorSceneManager.OpenScene(SourceScenePath, OpenSceneMode.Single);

            // A. Porch Light shadows: Soft -> None
            GameObject porchGo = GameObject.Find("TSF_Light_Porch_Warm");
            if (porchGo == null) throw new InvalidOperationException("TSF_Light_Porch_Warm not found");
            Light porchLight = porchGo.GetComponent<Light>();
            LightShadows beforeShadows = porchLight.shadows;
            porchLight.shadows = LightShadows.None;
            EditorUtility.SetDirty(porchLight);
            sb.AppendLine($"CHANGE_A|TSF_Light_Porch_Warm|shadows: {beforeShadows} -> {porchLight.shadows} (type={porchLight.type}, I={porchLight.intensity:F2}, range={porchLight.range:F2}, pos={porchGo.transform.position})");

            // B. TSF_Prop_FuseBox: replace TSF_SimpleInteractable with TSF_FuseBoxNote
            GameObject fuseGo = GameObject.Find("TSF_Prop_FuseBox");
            if (fuseGo == null) throw new InvalidOperationException("TSF_Prop_FuseBox not found");

            var oldSimple = fuseGo.GetComponent<TSF_SimpleInteractable>();
            if (oldSimple == null) throw new InvalidOperationException("TSF_SimpleInteractable not found on TSF_Prop_FuseBox");

            var soOld = new SerializedObject(oldSimple);
            string beforePrompt = oldSimple.PromptText;
            bool beforeEmit = soOld.FindProperty("emitSoundOnInteract").boolValue;
            int beforeCat = soOld.FindProperty("soundCategory").intValue;
            float beforeLoud = soOld.FindProperty("soundLoudness").floatValue;
            float beforeRad = soOld.FindProperty("soundRadius").floatValue;
            int layerBefore = fuseGo.layer;
            Collider[] colsBefore = fuseGo.GetComponents<Collider>();
            sb.AppendLine($"CHANGE_B_BEFORE|TSF_Prop_FuseBox|comp=TSF_SimpleInteractable|prompt={beforePrompt}|emit={beforeEmit}|cat={(TSF_SoundCategory)beforeCat}|loudness={beforeLoud:F2}|radius={beforeRad:F1}|layer={LayerMask.LayerToName(layerBefore)}({layerBefore})|colliders={colsBefore.Length}(isTrigger={colsBefore[0].isTrigger})");

            UnityEngine.Object.DestroyImmediate(oldSimple);

            var fuseNote = fuseGo.AddComponent<TSF_FuseBoxNote>();
            fuseNote.ConfigureNote(
                "Fuse Box [PLACEHOLDER]",
                "[PLACEHOLDER] The fuse panel is open. One fuse slot is empty. A spare fuse is needed before the breakers will hold.",
                "Inspect Fuse Box");
            fuseNote.ConfigureSound(true, TSF_SoundCategory.Object, 0.15f, 3.0f);
            EditorUtility.SetDirty(fuseNote);
            EditorUtility.SetDirty(fuseGo);

            var soNew = new SerializedObject(fuseNote);
            sb.AppendLine($"CHANGE_B_AFTER|TSF_Prop_FuseBox|comp=TSF_FuseBoxNote|prompt={fuseNote.PromptText}|title={fuseNote.NoteTitle}|body={fuseNote.NoteBody}|emit={soNew.FindProperty("emitSoundOnInteract").boolValue}|cat={(TSF_SoundCategory)soNew.FindProperty("soundCategory").intValue}|loudness={soNew.FindProperty("soundLoudness").floatValue:F2}|radius={soNew.FindProperty("soundRadius").floatValue:F1}|layer={LayerMask.LayerToName(fuseGo.layer)}({fuseGo.layer})|colliders={fuseGo.GetComponents<Collider>().Length}(isTrigger={fuseGo.GetComponents<Collider>()[0].isTrigger})");

            bool saved = EditorSceneManager.SaveScene(scene, TargetScenePath);
            if (!saved) throw new InvalidOperationException("Failed saving " + TargetScenePath);
            AssetDatabase.SaveAssets();

            sb.AppendLine($"Saved Scene: {TargetScenePath}");
            File.WriteAllText(ReportPath, sb.ToString(), Encoding.UTF8);
            Debug.Log(sb.ToString());
        }
    }
}
