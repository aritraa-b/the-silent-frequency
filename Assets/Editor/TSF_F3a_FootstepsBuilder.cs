using System.Collections.Generic;
using TSF.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace TSF.Editor
{
    /// <summary>F3a — gives the player's footsteps their surface sets (porch, forest floor, gravel; indoors keeps the wood steps).</summary>
    public static class TSF_F3a_FootstepsBuilder
    {
        private const string Dir = "Assets/Audio/Footsteps/Surfaces/";

        private static AudioClip[] Load(string kind)
        {
            var list = new List<AudioClip>();
            for (int i = 1; i <= 12; i++)
            {
                string path = Dir + "TSF_Step_" + kind + "_" + i.ToString("00") + ".wav";
                var imp = AssetImporter.GetAtPath(path) as AudioImporter;
                if (imp == null) continue;
                var s = imp.defaultSampleSettings;
                if (s.loadType != AudioClipLoadType.DecompressOnLoad || !imp.forceToMono)
                {
                    s.loadType = AudioClipLoadType.DecompressOnLoad; s.compressionFormat = AudioCompressionFormat.Vorbis; s.quality = 0.8f;
                    imp.defaultSampleSettings = s; imp.forceToMono = true; imp.SaveAndReimport();
                }
                var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                if (clip != null) list.Add(clip);
            }
            return list.ToArray();
        }

        public static void AddToOpenScene()
        {
            var steps = Object.FindAnyObjectByType<TSF_PlayerFootsteps>(FindObjectsInactive.Include);
            if (steps == null) { Debug.LogError("[TSF F3a] No TSF_PlayerFootsteps on the player."); return; }
            var pw = Load("Porch_Walk"); var pr = Load("Porch_Run");
            var fw = Load("Forest_Walk"); var fr = Load("Forest_Run");
            var gw = Load("Gravel_Walk"); var gr = Load("Gravel_Run");
            steps.ConfigureSurfaces(pw, pr, fw, fr, gw, gr);
            EditorUtility.SetDirty(steps);
            Debug.Log($"[TSF F3a] Surface footsteps: porch {pw.Length}+{pr.Length}, forest {fw.Length}+{fr.Length}, gravel {gw.Length}+{gr.Length} (walk+run); wood floor keeps the recorded steps.");
        }

        [MenuItem("TSF/F3/Add Surface Footsteps To Open Scene")]
        public static void Apply()
        {
            if (EditorApplication.isPlaying) { Debug.LogWarning("[TSF F3a] Stop Play mode first."); return; }
            AddToOpenScene();
            var scene = EditorSceneManager.GetActiveScene();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }
    }
}
