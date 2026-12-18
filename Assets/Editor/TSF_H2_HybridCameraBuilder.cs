using TSF.Gameplay;
using TSF.Player;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace TSF.Editor
{
    /// <summary>
    /// H2 — puts Elias (TSF_Elias.prefab) under the player and adds TSF_HybridCamera. The head camera, look, motor,
    /// interaction, flashlight and arms are untouched. Re-running replaces the previous Elias instance.
    /// </summary>
    public static class TSF_H2_HybridCameraBuilder
    {
        private const string PrefabPath = "Assets/Art/Characters/Elias/TSF_Elias.prefab";
        private const string BodyName = "TSF_EliasBody";

        public static bool AddToOpenScene()
        {
            var look = Object.FindAnyObjectByType<TSF_PlayerLook>(FindObjectsInactive.Include);
            if (look == null) { Debug.LogError("[TSF H2] No player (TSF_PlayerLook) in the open scene."); return false; }
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (prefab == null) { Debug.LogError("[TSF H2] Build Elias first (TSF > H1 > Build Elias Character)."); return false; }
            Transform player = look.transform;

            var old = player.Find(BodyName);
            if (old != null) Object.DestroyImmediate(old.gameObject);
            var elias = (GameObject)PrefabUtility.InstantiatePrefab(prefab, player);
            elias.name = BodyName;
            elias.transform.localPosition = Vector3.zero;
            elias.transform.localRotation = Quaternion.identity;
            elias.transform.localScale = Vector3.one;

            var hybrid = player.GetComponent<TSF_HybridCamera>();
            if (hybrid == null) hybrid = player.gameObject.AddComponent<TSF_HybridCamera>();
            var so = new SerializedObject(hybrid);
            so.FindProperty("look").objectReferenceValue = look;
            so.FindProperty("motor").objectReferenceValue = player.GetComponent<TSF_PlayerMotor>();
            so.FindProperty("headCamera").objectReferenceValue = look.CameraTransform != null ? look.CameraTransform.GetComponent<Camera>() : null;
            so.FindProperty("body").objectReferenceValue = elias.transform;
            so.FindProperty("startView").enumValueIndex = (int)TSF_HybridCamera.View.ThirdPerson;   // H4: outdoors starts over the shoulder
            so.ApplyModifiedPropertiesWithoutUndo();

            // First person shows no arms (Aritra's choice): the arms object stays in the scene but switched off, so
            // interactions happen at once, the flashlight shines from the view and the fuse box cover opens itself.
            int armsOff = 0;
            if (look.CameraTransform != null)
                foreach (Transform t in look.CameraTransform.GetComponentsInChildren<Transform>(true))
                    if (t.name == "TSF_FP_Arms" && t.gameObject.activeSelf) { t.gameObject.SetActive(false); armsOff++; }
            var torch = look.CameraTransform != null ? look.CameraTransform.GetComponent<TSF_Flashlight>() : null;
            if (torch != null && torch.LightSource != null && torch.LightSource.transform.parent != look.CameraTransform
                && !torch.LightSource.transform.IsChildOf(look.CameraTransform))
                Debug.LogWarning("[TSF H2] The flashlight beam is not under the head camera — check it shines in Play mode.");
            Debug.Log("[TSF H2] First-person arms " + (armsOff > 0 ? "switched off." : "already off."));

            Debug.Log("[TSF H2] Hybrid camera on " + player.name + ": Elias under the player, head camera "
                      + (look.CameraTransform != null ? look.CameraTransform.name : "MISSING") + ". Press V in Play mode to switch views.");
            return true;
        }

        [MenuItem("TSF/H2/Add Hybrid Camera To Open Scene")]
        public static void Apply()
        {
            if (EditorApplication.isPlaying) { Debug.LogWarning("[TSF H2] Stop Play mode first."); return; }
            if (!AddToOpenScene()) return;
            var scene = EditorSceneManager.GetActiveScene();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }
    }
}
