using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace TSF.Editor
{
    public static class TSF_TourBuild
    {
        public static void Build()
        {
            var m = typeof(TSF_BuildMenu).GetMethod("ApplyPlayerSettings", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            if (m != null) m.Invoke(null, null);
            TSF_CinematicAssets.Create();
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.defaultScreenWidth = 1600; PlayerSettings.defaultScreenHeight = 900;
            PlayerSettings.runInBackground = true;
            var r = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                scenes = new[] { "Assets/Scenes/TSF_U3a_RadioTest.unity", "Assets/Scenes/TSF_Ch2_Relay.unity", "Assets/Scenes/TSF_Ch3_Source.unity" },
                locationPathName = System.Environment.GetEnvironmentVariable("TSF_TOURBUILD"),
                target = BuildTarget.StandaloneOSX, options = BuildOptions.None });
            Debug.Log("[TSF Tour] build " + r.summary.result + " errors=" + r.summary.totalErrors);
            EditorApplication.Exit(r.summary.result == BuildResult.Succeeded ? 0 : 1);
        }
    }
}
