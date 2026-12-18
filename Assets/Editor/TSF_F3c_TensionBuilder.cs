using TSF.Gameplay;
using TSF.Listener;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace TSF.Editor
{
    /// <summary>F3c — adds the Listener-driven tension music (drone, pulse, chase stems) to the game systems.</summary>
    public static class TSF_F3c_TensionBuilder
    {
        private const string Dir = "Assets/Audio/Music/";

        private static AudioClip Stem(string name)
        {
            string path = Dir + name + ".wav";
            var imp = AssetImporter.GetAtPath(path) as AudioImporter;
            if (imp == null) return null;
            var s = imp.defaultSampleSettings;
            if (s.loadType != AudioClipLoadType.CompressedInMemory)
            {
                // compressed in memory (not streamed): three stems scheduled to the same sample stay locked together
                s.loadType = AudioClipLoadType.CompressedInMemory; s.compressionFormat = AudioCompressionFormat.Vorbis; s.quality = 0.7f;
                imp.defaultSampleSettings = s; imp.loadInBackground = false; imp.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<AudioClip>(path);
        }

        public static void AddToOpenScene()
        {
            var night = Object.FindAnyObjectByType<TSF_NightAmbience>(FindObjectsInactive.Include);
            var brain = Object.FindAnyObjectByType<TSF_ListenerBrain>(FindObjectsInactive.Include);
            if (night == null || brain == null) { Debug.LogError("[TSF F3c] Game systems or the Listener missing from the scene."); return; }
            var music = night.GetComponent<TSF_TensionMusic>();
            if (music == null) music = night.gameObject.AddComponent<TSF_TensionMusic>();
            var d = Stem("TSF_Music_Tension_Drone"); var p = Stem("TSF_Music_Tension_Pulse"); var c = Stem("TSF_Music_Tension_Chase");
            music.Configure(d, p, c, brain, Object.FindAnyObjectByType<TSF_EndingSequence>(FindObjectsInactive.Include));
            EditorUtility.SetDirty(music);
            Debug.Log($"[TSF F3c] Tension music: drone {(d ? "ok" : "MISSING")}, pulse {(p ? "ok" : "MISSING")}, chase {(c ? "ok" : "MISSING")}, following {brain.name}.");
        }

        [MenuItem("TSF/F3/Add Tension Music To Open Scene")]
        public static void Apply()
        {
            if (EditorApplication.isPlaying) { Debug.LogWarning("[TSF F3c] Stop Play mode first."); return; }
            AddToOpenScene();
            var scene = EditorSceneManager.GetActiveScene();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }
    }
}
