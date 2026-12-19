using UnityEditor;
namespace TSF.Editor
{
    public static class TSF_FinalBuild
    {
        public static void Run() { TSF_BuildMenu.BuildMac(); EditorApplication.Exit(0); }
        public static void RunWindows() { TSF_BuildMenu.BuildWindows(); EditorApplication.Exit(0); }
    }
}
