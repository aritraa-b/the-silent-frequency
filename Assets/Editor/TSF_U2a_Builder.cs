using System;
using System.IO;
using System.Linq;
using System.Text;
using TSF.Player;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace TSF.Editor
{
    /// <summary>
    /// Builds Assets/Prefabs/TSF_Player.prefab and Assets/Scenes/TSF_U2a_PlayerTest.unity
    /// as a copy of TSF_U1f_WorldTest.unity with TSF_PlayerRig / TSF_TempWalker removed.
    /// </summary>
    public static class TSF_U2a_Builder
    {
        private const string InputActionsPath = "Assets/Settings/TSF_PlayerInput.inputactions";
        private const string PrefabPath = "Assets/Prefabs/TSF_Player.prefab";
        private const string SourceScenePath = "Assets/Scenes/TSF_U1f_WorldTest.unity";
        private const string TargetScenePath = "Assets/Scenes/TSF_U2a_PlayerTest.unity";
        private const string ReportPath = "/tmp/tsf_u2a_editor_report.txt";

        [MenuItem("TSF/U2a/Build Player Prefab & Test Scene")]
        public static void RunSetupAndBuildScene()
        {
            var sb = new StringBuilder();
            sb.AppendLine("=== TSF U2a EDITOR SETUP ===");

            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            InputActionAsset inputAsset = AssetDatabase.LoadAssetAtPath<InputActionAsset>(InputActionsPath);
            if (inputAsset == null)
            {
                throw new InvalidOperationException("Failed to load InputActionAsset at " + InputActionsPath);
            }
            sb.AppendLine($"Loaded InputActionAsset: {InputActionsPath} (maps={inputAsset.actionMaps.Count})");

            if (!AssetDatabase.IsValidFolder("Assets/Prefabs"))
            {
                AssetDatabase.CreateFolder("Assets", "Prefabs");
            }

            // Build TSF_Player prefab root
            var playerRoot = new GameObject("TSF_Player");
            var cc = playerRoot.AddComponent<CharacterController>();
            cc.radius = 0.35f;
            cc.height = 1.80f;
            cc.center = new Vector3(0f, 0.90f, 0f);
            cc.stepOffset = 0.30f;
            cc.slopeLimit = 45.0f;
            cc.skinWidth = 0.08f;

            var camGo = new GameObject("PlayerCamera");
            camGo.transform.SetParent(playerRoot.transform, false);
            camGo.transform.localPosition = new Vector3(0f, 1.62f, 0f);
            camGo.transform.localRotation = Quaternion.identity;
            camGo.tag = "MainCamera";

            var cam = camGo.AddComponent<Camera>();
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 250f;
            cam.fieldOfView = 62f;
            cam.allowHDR = true;
            var uacd = camGo.AddComponent<UniversalAdditionalCameraData>();
            uacd.renderShadows = true;

            var inputSys = playerRoot.AddComponent<TSF_InputSystemPlayerInput>();
            inputSys.AssignActionsAsset(inputAsset);

            playerRoot.AddComponent<TSF_CursorLock>();

            var motor = playerRoot.AddComponent<TSF_PlayerMotor>();
            motor.SetCameraTransform(camGo.transform);

            var look = playerRoot.AddComponent<TSF_PlayerLook>();
            look.SetCameraTransform(camGo.transform);

            playerRoot.AddComponent<TSF_PlayerNoise>();

            // Ensure serialized private fields (actionsAsset, cameraTransform) are persisted via SerializedObject
            var soInput = new SerializedObject(inputSys);
            soInput.FindProperty("actionsAsset").objectReferenceValue = inputAsset;
            soInput.ApplyModifiedPropertiesWithoutUndo();

            var soMotor = new SerializedObject(motor);
            soMotor.FindProperty("cameraTransform").objectReferenceValue = camGo.transform;
            soMotor.ApplyModifiedPropertiesWithoutUndo();

            var soLook = new SerializedObject(look);
            soLook.FindProperty("cameraTransform").objectReferenceValue = camGo.transform;
            soLook.ApplyModifiedPropertiesWithoutUndo();

            GameObject savedPrefab = PrefabUtility.SaveAsPrefabAsset(playerRoot, PrefabPath);
            UnityEngine.Object.DestroyImmediate(playerRoot);
            if (savedPrefab == null)
            {
                throw new InvalidOperationException("Failed saving prefab at " + PrefabPath);
            }
            sb.AppendLine($"Saved Prefab: {PrefabPath}");

            // Open TSF_U1f_WorldTest.unity and save copy as TSF_U2a_PlayerTest.unity
            if (!File.Exists(SourceScenePath))
            {
                throw new FileNotFoundException("Missing source scene " + SourceScenePath);
            }
            Scene scene = EditorSceneManager.OpenScene(SourceScenePath, OpenSceneMode.Single);

            int removedRigs = 0;
            var oldRig = GameObject.Find("TSF_PlayerRig");
            if (oldRig != null)
            {
                UnityEngine.Object.DestroyImmediate(oldRig);
                removedRigs++;
            }
            foreach (var mb in UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include).ToArray())
            {
                if (mb != null && mb.GetType().Name == "TSF_TempWalker")
                {
                    UnityEngine.Object.DestroyImmediate(mb);
                    removedRigs++;
                }
            }
            sb.AppendLine($"Removed old temporary rig/walker instances from scene copy: {removedRigs}");

            // Place TSF_Player on entrance path ~6m south of porch (Z = +6.50, X = +0.94), facing North (-Z = yaw 180)
            float spawnX = 0.94f;
            float spawnZ = 6.50f;
            float groundY = 0f;
            if (Physics.Raycast(new Vector3(spawnX, 20f, spawnZ), Vector3.down, out RaycastHit hit, 50f, ~0, QueryTriggerInteraction.Ignore))
            {
                groundY = hit.point.y;
            }
            GameObject playerInst = (GameObject)PrefabUtility.InstantiatePrefab(savedPrefab, scene);
            playerInst.transform.SetPositionAndRotation(new Vector3(spawnX, groundY + 0.02f, spawnZ), Quaternion.Euler(0f, 180f, 0f));
            sb.AppendLine($"Placed TSF_Player at ({spawnX:F2}, {groundY + 0.02f:F4}, {spawnZ:F2}), yaw=180 (facing North/-Z)");

            var lights = UnityEngine.Object.FindObjectsByType<Light>(FindObjectsInactive.Include);
            sb.AppendLine($"Lights in TSF_U2a_PlayerTest: {lights.Length}");

            bool saved = EditorSceneManager.SaveScene(scene, TargetScenePath);
            if (!saved) throw new InvalidOperationException("Failed saving scene " + TargetScenePath);
            AssetDatabase.SaveAssets();
            sb.AppendLine($"Saved Scene: {TargetScenePath}");

            File.WriteAllText(ReportPath, sb.ToString(), Encoding.UTF8);
            Debug.Log(sb.ToString());
        }
    }
}
