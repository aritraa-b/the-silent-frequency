using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace TSF.Editor
{
    /// <summary>
    /// One-click standalone builds of THE SILENT FREQUENCY: Chapter 1 (scene 0, with the main menu), Chapter 2 and Chapter 3, into
    /// Builds/ next to Assets. The macOS build goes to Builds/macOS_v2 so the original Chapter 1 build in Builds/macOS
    /// is never overwritten.
    /// Also sets the player details: name, company, version, 1920x1080 fullscreen window.
    /// </summary>
    public static class TSF_BuildMenu
    {
        private static readonly string[] Scenes = { "Assets/Scenes/TSF_U3a_RadioTest.unity", "Assets/Scenes/TSF_Ch2_Relay.unity", "Assets/Scenes/TSF_Ch3_Source.unity" };

        private static void ApplyPlayerSettings()
        {
            PlayerSettings.companyName = "Aritra";
            PlayerSettings.productName = "THE SILENT FREQUENCY";
            PlayerSettings.bundleVersion = "1.2.1";                       // 1.2: Chapter 3 (the full game); 1.2.1: fresh-start saves
            // collision meshes cooked at build time, not on load (186 static mesh colliders: rocks, the town's blockout)
            PlayerSettings.bakeCollisionMeshes = true;
            // the terrain's grass detail texture must stay readable for the terrain to scatter it
            var grass = AssetImporter.GetAtPath("Assets/Art/Real/Terrain/TSF_GrassCard.png") as TextureImporter;
            if (grass != null && !grass.isReadable) { grass.isReadable = true; grass.SaveAndReimport(); }
            PlayerSettings.defaultScreenWidth = 1920;
            PlayerSettings.defaultScreenHeight = 1080;
            PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow;
            PlayerSettings.runInBackground = false;
            PlayerSettings.resizableWindow = true;
            EditorBuildSettings.scenes = System.Array.ConvertAll(Scenes, p => new EditorBuildSettingsScene(p, true));
        }

        [MenuItem("TSF/Build/macOS App")]
        public static void BuildMac() => Build(BuildTarget.StandaloneOSX, "Builds/macOS_v2/The Silent Frequency.app");

        [MenuItem("TSF/Build/Windows (needs Windows Build Support)")]
        public static void BuildWindows() => Build(BuildTarget.StandaloneWindows64, "Builds/Windows/The Silent Frequency.exe");

        private static void Build(BuildTarget target, string path)
        {
            if (EditorApplication.isPlaying) { Debug.LogWarning("[TSF Build] Stop Play mode first."); return; }
            if (!BuildPipeline.IsBuildTargetSupported(BuildPipeline.GetBuildTargetGroup(target), target))
            {
                EditorUtility.DisplayDialog("TSF Build", target + " build support is not installed. Add it in Unity Hub > Installs > Add modules.", "OK");
                return;
            }
            ApplyPlayerSettings();
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
            var options = new BuildPlayerOptions
            {
                scenes = Scenes,
                locationPathName = path,
                target = target,
                options = BuildOptions.None,
            };
            BuildReport report = BuildPipeline.BuildPlayer(options);
            BuildSummary s = report.summary;
            if (s.result == BuildResult.Succeeded)
            {
                Debug.Log("[TSF Build] " + target + " build succeeded: " + Path.GetFullPath(path) + " (" + (s.totalSize / (1024 * 1024)) + " MB, " + s.totalTime.TotalSeconds.ToString("F0") + " s)");
                EditorUtility.RevealInFinder(Path.GetFullPath(path));
            }
            else Debug.LogError("[TSF Build] " + target + " build " + s.result + " with " + s.totalErrors + " error(s). See the Console above.");
        }
    }
}
