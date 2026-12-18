using System.Collections.Generic;
using TSF.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace TSF.Editor
{
    /// <summary>F3b — adds the layered night ambience (wind, placed night sounds, the station settling) next to the crickets bed.</summary>
    public static class TSF_F3b_AmbienceBuilder
    {
        private const string Dir = "Assets/Audio/Ambience/";

        private static AudioClip Clip(string name, bool loop)
        {
            string path = Dir + name + ".wav";
            var imp = AssetImporter.GetAtPath(path) as AudioImporter;
            if (imp == null) return null;
            var s = imp.defaultSampleSettings;
            AudioClipLoadType want = loop ? AudioClipLoadType.Streaming : AudioClipLoadType.CompressedInMemory;
            if (s.loadType != want || (!loop && !imp.forceToMono))
            {
                s.loadType = want; s.compressionFormat = AudioCompressionFormat.Vorbis; s.quality = loop ? 0.6f : 0.75f;
                imp.defaultSampleSettings = s; imp.forceToMono = !loop; imp.loadInBackground = true;
                imp.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<AudioClip>(path);
        }

        private static AudioClip[] Set(string kind, int count)
        {
            var list = new List<AudioClip>();
            for (int i = 1; i <= count; i++) { var c = Clip("TSF_Amb_" + kind + "_" + i.ToString("00"), false); if (c != null) list.Add(c); }
            return list.ToArray();
        }

        public static void AddToOpenScene()
        {
            var night = Object.FindAnyObjectByType<TSF_NightAmbience>(FindObjectsInactive.Include);
            if (night == null) { Debug.LogError("[TSF F3b] No TSF_NightAmbience in the scene (U3a systems)."); return; }
            var layers = night.GetComponent<TSF_AmbienceLayers>();
            if (layers == null) layers = night.gameObject.AddComponent<TSF_AmbienceLayers>();
            var interior = Object.FindAnyObjectByType<TSF_StationInterior>(FindObjectsInactive.Include);
            GameObject tower = GameObject.Find("TSF_Tower");
            var wind = Clip("TSF_Amb_WindPines_Loop", true);
            var trees = Set("TreeCreak", 4); var snaps = Set("BranchSnap", 3); var owls = Set("Owl", 3);
            var groans = Set("TowerGroan", 2); var rustles = Set("Rustle", 3); var house = Set("HouseCreak", 6);
            layers.Configure(wind, trees, snaps, owls, groans, rustles, house, interior, tower != null ? tower.transform : null);
            EditorUtility.SetDirty(layers);
            Debug.Log($"[TSF F3b] Night ambience layers: wind {(wind != null ? "loop" : "MISSING")}, tree creaks {trees.Length}, branch snaps {snaps.Length}, "
                      + $"owls {owls.Length}, tower groans {groans.Length} {(tower != null ? "(at the tower)" : "(no TSF_Tower found)")}, rustles {rustles.Length}, "
                      + $"station creaks {house.Length}.");
        }

        [MenuItem("TSF/F3/Add Night Ambience Layers To Open Scene")]
        public static void Apply()
        {
            if (EditorApplication.isPlaying) { Debug.LogWarning("[TSF F3b] Stop Play mode first."); return; }
            AddToOpenScene();
            var scene = EditorSceneManager.GetActiveScene();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }
    }
}
