using UnityEditor;
using UnityEditor.SceneManagement;

namespace TSF.Editor
{
    /// <summary>
    /// Pressing Play in the editor starts the game the way the built game does: at the main menu (the first scene in
    /// the build), whichever scene is open. Toggle with TSF > Play From Main Menu (on by default) when you want Play to
    /// drop straight into the open scene instead.
    /// </summary>
    [InitializeOnLoad]
    public static class TSF_PlayFromMenu
    {
        private const string Key = "TSF.PlayFromMenu";
        private const string MenuPath = "TSF/Play From Main Menu";

        static TSF_PlayFromMenu() { EditorApplication.delayCall += Apply; }

        private static bool On
        {
            get => EditorPrefs.GetBool(Key, true);
            set => EditorPrefs.SetBool(Key, value);
        }

        [MenuItem(MenuPath, false, 0)]
        private static void Toggle() { On = !On; Apply(); }

        [MenuItem(MenuPath, true)]
        private static bool ToggleValidate() { Menu.SetChecked(MenuPath, On); return true; }

        private static void Apply()
        {
            SceneAsset start = null;
            if (On && EditorBuildSettings.scenes.Length > 0)
                start = AssetDatabase.LoadAssetAtPath<SceneAsset>(EditorBuildSettings.scenes[0].path);
            EditorSceneManager.playModeStartScene = start;
        }
    }
}
