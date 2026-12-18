using TSF.Gameplay;
using TSF.Player;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace TSF.Editor
{
    /// <summary>
    /// F1 — main menu (over the live Chapter 1 scene, with its own drifting camera), pause menu, settings, chapter card
    /// and progress. Adds TSF_MenuCamera (a copy of the player camera with post-processing and its own AudioListener,
    /// inactive until the menu opens) and the TSF_MainMenu / TSF_PauseMenu components on the game systems object.
    /// </summary>
    public static class TSF_F1_MenuBuilder
    {
        private const string Fonts = "Assets/Art/Fonts/";

        public static void AddToOpenScene(int chapter = 1)
        {
            var ending = Object.FindAnyObjectByType<TSF_EndingSequence>();
            var look = Object.FindAnyObjectByType<TSF_PlayerLook>();
            if (ending == null || look == null || look.CameraTransform == null) { Debug.LogError("[TSF F1] Game systems or player camera missing."); return; }
            Camera playerCam = look.CameraTransform.GetComponent<Camera>();

            var pause = ending.GetComponent<TSF_PauseMenu>();
            if (pause == null) pause = ending.gameObject.AddComponent<TSF_PauseMenu>();
            pause.Configure(ending, chapter);
            EditorUtility.SetDirty(pause);

            if (chapter == 1)
            {
                GameObject old = GameObject.Find("TSF_MenuCamera");
                if (old != null) Object.DestroyImmediate(old);
                var go = new GameObject("TSF_MenuCamera");
                var cam = go.AddComponent<Camera>();
                cam.CopyFrom(playerCam);
                cam.fieldOfView = 52f;
                go.tag = "Untagged";
                var data = cam.GetUniversalAdditionalCameraData();
                var pdata = playerCam.GetUniversalAdditionalCameraData();
                data.renderPostProcessing = true;
                data.antialiasing = pdata.antialiasing;
                data.renderShadows = true;
                var ear = go.AddComponent<AudioListener>();
                ear.enabled = false;
                go.SetActive(false);

                var menu = ending.GetComponent<TSF_MainMenu>();
                if (menu == null) menu = ending.gameObject.AddComponent<TSF_MainMenu>();
                menu.Configure(cam, playerCam,
                    AssetDatabase.LoadAssetAtPath<Font>(Fonts + "Anton-Regular.ttf"),
                    AssetDatabase.LoadAssetAtPath<Font>(Fonts + "AnonymousPro-Regular.ttf"),
                    AssetDatabase.LoadAssetAtPath<Font>(Fonts + "AnonymousPro-Bold.ttf"),
                    AssetDatabase.LoadAssetAtPath<Font>(Fonts + "FiraSans-Regular.ttf"));
                EditorUtility.SetDirty(menu);
            }
            Debug.Log("[TSF F1] Menus added (chapter " + chapter + ").");
        }

        [MenuItem("TSF/F1/Apply Menus To Open Scene")]
        public static void ApplyToOpenScene()
        {
            if (EditorApplication.isPlaying) { Debug.LogWarning("[TSF F1] Stop Play mode first."); return; }
            AddToOpenScene(1);
            var scene = EditorSceneManager.GetActiveScene();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }
    }
}
