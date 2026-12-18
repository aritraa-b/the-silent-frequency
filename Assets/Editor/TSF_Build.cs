using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace TSF.Editor
{
    /// <summary>
    /// One-click macOS build of THE SILENT FREQUENCY: sets the identity (bundle id, version, icon, splash), builds a
    /// Universal app (Apple Silicon + Intel) of the scenes in Build Settings to Builds/macOS, and reveals it in Finder.
    /// A development build (with the in-game console for errors) is available too.
    /// </summary>
    public static class TSF_Build
    {
        private const string IconPath = "Assets/Art/UI/TSF_AppIcon.png";
        private const string BundleId = "com.aritra.thesilentfrequency";
        private const string OutDir = "Builds/macOS";
        private const string AppName = "The Silent Frequency.app";

        [MenuItem("TSF/Build/macOS Build")]
        public static void BuildMac() { Build(false); }

        [MenuItem("TSF/Build/macOS Development Build (shows errors in game)")]
        public static void BuildMacDev() { Build(true); }

        private static void ApplyIdentity()
        {
            PlayerSettings.companyName = "Aritra";
            PlayerSettings.productName = "THE SILENT FREQUENCY";
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Standalone, BundleId);
            if (string.IsNullOrEmpty(PlayerSettings.bundleVersion)) PlayerSettings.bundleVersion = "1.0.0";

            // the app icon (Finder, Dock): make sure it imports as a plain, readable, full-size texture first
            var ti = AssetImporter.GetAtPath(IconPath) as TextureImporter;
            if (ti != null)
            {
                bool dirty = false;
                if (ti.textureType != TextureImporterType.Default) { ti.textureType = TextureImporterType.Default; dirty = true; }
                if (ti.maxTextureSize < 1024) { ti.maxTextureSize = 1024; dirty = true; }
                if (ti.textureCompression != TextureImporterCompression.Uncompressed) { ti.textureCompression = TextureImporterCompression.Uncompressed; dirty = true; }
                if (ti.mipmapEnabled) { ti.mipmapEnabled = false; dirty = true; }
                if (dirty) ti.SaveAndReimport();
            }
            var icon = AssetDatabase.LoadAssetAtPath<Texture2D>(IconPath);
            if (icon != null) PlayerSettings.SetIcons(NamedBuildTarget.Unknown, new[] { icon }, IconKind.Any);
            else Debug.LogWarning("[TSF Build] App icon not found at " + IconPath);

            // splash: black, light logo (matches the game's opening)
            PlayerSettings.SplashScreen.backgroundColor = Color.black;
            PlayerSettings.SplashScreen.unityLogoStyle = PlayerSettings.SplashScreen.UnityLogoStyle.LightOnDark;

            // window: fullscreen at native resolution, can be switched in SETTINGS
            PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow;
            PlayerSettings.defaultIsNativeResolution = true;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.runInBackground = false;

            // one app for both Apple Silicon and Intel Macs
            EditorUserBuildSettings.SetPlatformSettings("Standalone", "OSXUniversal", "Architecture", "x64ARM64");
        }

        private static void Build(bool development)
        {
            if (EditorApplication.isPlaying) { Debug.LogWarning("[TSF Build] Stop Play mode first."); return; }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            ApplyIdentity();
            AssetDatabase.SaveAssets();

            string[] scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
            if (scenes.Length == 0) { Debug.LogError("[TSF Build] No scenes in Build Settings."); return; }

            string dir = development ? OutDir + "_Dev" : OutDir;
            Directory.CreateDirectory(dir);
            var options = new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = Path.Combine(dir, AppName),
                target = BuildTarget.StandaloneOSX,
                targetGroup = BuildTargetGroup.Standalone,
                options = development ? (BuildOptions.Development | BuildOptions.AllowDebugging) : BuildOptions.None,
            };

            Debug.Log("[TSF Build] Building " + (development ? "development " : "") + "macOS app (" + string.Join(", ", scenes) + ")...");
            BuildReport report = BuildPipeline.BuildPlayer(options);
            BuildSummary sum = report.summary;

            string log = "THE SILENT FREQUENCY macOS build\n" +
                         "Result: " + sum.result + "\n" +
                         "Output: " + sum.outputPath + "\n" +
                         "Size: " + (sum.totalSize / (1024f * 1024f)).ToString("0.0") + " MB\n" +
                         "Time: " + sum.totalTime + "\n" +
                         "Errors: " + sum.totalErrors + "   Warnings: " + sum.totalWarnings + "\n";
            foreach (var step in report.steps)
                foreach (var m in step.messages)
                    if (m.type == LogType.Error || m.type == LogType.Exception) log += "ERROR: " + m.content + "\n";
            File.WriteAllText(Path.Combine(dir, "build_report.txt"), log);

            if (sum.result == BuildResult.Succeeded)
            {
                Debug.Log("[TSF Build] Succeeded: " + sum.outputPath + " (" + (sum.totalSize / (1024f * 1024f)).ToString("0") + " MB)");
                EditorUtility.RevealInFinder(sum.outputPath);
            }
            else Debug.LogError("[TSF Build] " + sum.result + " with " + sum.totalErrors + " errors. See " + dir + "/build_report.txt");
        }
    }
}
