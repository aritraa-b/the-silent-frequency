using System;
using System.IO;
using System.Text;
using TSF.Audio;
using TSF.Doors;
using TSF.Interaction;
using TSF.Player;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace TSF.Editor
{
    /// <summary>
    /// Builds Assets/Prefabs/TSF_Player_U2b.prefab (Variant of TSF_Player.prefab) and
    /// Assets/Scenes/TSF_U2b_InteractTest.unity (copy of TSF_U2a_PlayerTest.unity) with all
    /// U2b interaction components wired to existing doors, console, breakers, fuse box, and notes.
    /// Never modifies TSF_Player.prefab, TSF_PlayerInput.inputactions, or any existing scene.
    /// </summary>
    public static class TSF_U2b_Builder
    {
        private const string BasePlayerPrefabPath = "Assets/Prefabs/TSF_Player.prefab";
        private const string VariantPlayerPrefabPath = "Assets/Prefabs/TSF_Player_U2b.prefab";
        private const string InputActionsPath = "Assets/Settings/TSF_U2b_PlayerInput.inputactions";
        private const string SourceScenePath = "Assets/Scenes/TSF_U2a_PlayerTest.unity";
        private const string TargetScenePath = "Assets/Scenes/TSF_U2b_InteractTest.unity";
        private const string ReportPath = "/tmp/tsf_u2b_editor_report.txt";

        [MenuItem("TSF/U2b/Build Player Variant & Interact Scene")]
        public static void RunSetupAndBuildScene()
        {
            var sb = new StringBuilder();
            sb.AppendLine("=== TSF U2b EDITOR SETUP ===");

            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            int interactLayer = LayerMask.NameToLayer("Interactable");
            if (interactLayer < 0)
            {
                throw new InvalidOperationException("Missing 'Interactable' layer in TagManager.asset");
            }
            int interactMask = 1 << interactLayer;
            int blockingMask = ~((1 << 2) | (1 << 5)); // Exclude Ignore Raycast & UI

            InputActionAsset inputAsset = AssetDatabase.LoadAssetAtPath<InputActionAsset>(InputActionsPath);
            if (inputAsset == null)
            {
                throw new InvalidOperationException("Missing InputActionAsset: " + InputActionsPath);
            }

            // 1. Create Variant Player Prefab (never touching BasePlayerPrefabPath)
            GameObject basePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(BasePlayerPrefabPath);
            if (basePrefab == null)
            {
                throw new InvalidOperationException("Missing base prefab: " + BasePlayerPrefabPath);
            }

            GameObject tempInstance = (GameObject)PrefabUtility.InstantiatePrefab(basePrefab);
            try
            {
                var inputSys = tempInstance.GetComponent<TSF_InputSystemPlayerInput>();
                if (inputSys == null) throw new InvalidOperationException("TSF_Player missing TSF_InputSystemPlayerInput");
                inputSys.AssignActionsAsset(inputAsset);
                var soInput = new SerializedObject(inputSys);
                soInput.FindProperty("actionsAsset").objectReferenceValue = inputAsset;
                soInput.ApplyModifiedPropertiesWithoutUndo();

                Transform camTf = tempInstance.transform.Find("PlayerCamera");
                if (camTf == null) throw new InvalidOperationException("TSF_Player missing PlayerCamera child");

                var raycaster = camTf.gameObject.GetComponent<TSF_InteractionRaycaster>();
                if (raycaster == null) raycaster = camTf.gameObject.AddComponent<TSF_InteractionRaycaster>();
                var cursorLock = tempInstance.GetComponent<TSF_CursorLock>();
                raycaster.ConfigureMasks(interactMask, blockingMask, cursorLock);
                var soRay = new SerializedObject(raycaster);
                soRay.FindProperty("interactableMask").intValue = interactMask;
                soRay.FindProperty("blockingMask").intValue = blockingMask;
                soRay.FindProperty("cursorLock").objectReferenceValue = cursorLock;
                soRay.ApplyModifiedPropertiesWithoutUndo();

                var prompt = tempInstance.GetComponent<TSF_InteractionPrompt>();
                if (prompt == null) prompt = tempInstance.AddComponent<TSF_InteractionPrompt>();
                prompt.SetRaycaster(raycaster);
                var soPrompt = new SerializedObject(prompt);
                soPrompt.FindProperty("raycaster").objectReferenceValue = raycaster;
                soPrompt.ApplyModifiedPropertiesWithoutUndo();

                if (File.Exists(VariantPlayerPrefabPath))
                {
                    AssetDatabase.DeleteAsset(VariantPlayerPrefabPath);
                }
                GameObject variantAsset = PrefabUtility.SaveAsPrefabAsset(tempInstance, VariantPlayerPrefabPath);
                if (variantAsset == null)
                {
                    throw new InvalidOperationException("Failed to save variant prefab: " + VariantPlayerPrefabPath);
                }
                sb.AppendLine($"Saved Prefab Variant: {VariantPlayerPrefabPath} (input={InputActionsPath}, raycaster on PlayerCamera, prompt on root)");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(tempInstance);
            }

            // 2. Open TSF_U2a_PlayerTest.unity and build NEW scene TSF_U2b_InteractTest.unity
            if (!File.Exists(SourceScenePath))
            {
                throw new FileNotFoundException("Source scene missing: " + SourceScenePath);
            }
            Scene scene = EditorSceneManager.OpenScene(SourceScenePath, OpenSceneMode.Single);

            // Swap scene player instance with TSF_Player_U2b variant preserving exact pose
            GameObject existingPlayer = GameObject.Find("TSF_Player");
            if (existingPlayer == null)
            {
                throw new InvalidOperationException("TSF_Player not found in " + SourceScenePath);
            }
            Vector3 pPos = existingPlayer.transform.position;
            Quaternion pRot = existingPlayer.transform.rotation;
            UnityEngine.Object.DestroyImmediate(existingPlayer);

            GameObject variantPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(VariantPlayerPrefabPath);
            GameObject playerInst = (GameObject)PrefabUtility.InstantiatePrefab(variantPrefab, scene);
            playerInst.name = "TSF_Player";
            playerInst.transform.SetPositionAndRotation(pPos, pRot);
            sb.AppendLine($"Replaced player instance with {VariantPlayerPrefabPath} at {VecStr(pPos)}");

            // 3. Wire Doors (Main + D1..D5; D3 has PivotL & PivotR linked)
            WireDoor("TSF_Door_Main_Pivot", "TSF_Station_Door_Main", interactLayer, sb);
            WireDoor("TSF_Door_D1_Pivot", "TSF_Prop_Door_Interior_D1_Leaf", interactLayer, sb);
            WireDoor("TSF_Door_D2_Pivot", "TSF_Prop_Door_Interior_D2_Leaf", interactLayer, sb);

            var d3L = WireDoor("TSF_Door_D3_PivotL", "TSF_Prop_Door_Interior_D3_LeafL", interactLayer, sb);
            var d3R = WireDoor("TSF_Door_D3_PivotR", "TSF_Prop_Door_Interior_D3_LeafR", interactLayer, sb);
            LinkDoorsSerialized(d3L, d3R.Door);
            LinkDoorsSerialized(d3R, d3L.Door);
            sb.AppendLine("Linked D3 double-door pair (PivotL <-> PivotR)");

            WireDoor("TSF_Door_D4_Pivot", "TSF_Prop_Door_Interior_D4_Leaf", interactLayer, sb);
            WireDoor("TSF_Door_D5_Pivot", "TSF_Prop_Door_Interior_D5_Leaf", interactLayer, sb);

            // 4. Wire Room D Breaker Levers (1..6) + TSF_BreakerBank
            var levers = new TSF_Lever[6];
            for (int i = 1; i <= 6; i++)
            {
                GameObject sw = RequireObject($"TSF_Prop_BreakerPanel_Switch_{i}");
                if (sw.layer != interactLayer)
                {
                    throw new InvalidOperationException($"{sw.name} expected on Interactable layer, found {sw.layer}");
                }
                var lever = sw.GetComponent<TSF_Lever>() ?? sw.AddComponent<TSF_Lever>();
                lever.ConfigureSound(true, TSF_SoundCategory.Object, 0.15f, 3.0f);
                levers[i - 1] = lever;
                sb.AppendLine($"Wired TSF_Lever on {sw.name}");
            }

            GameObject breakerPanel = RequireObject("TSF_Prop_BreakerPanel");
            var bank = breakerPanel.GetComponent<TSF_BreakerBank>() ?? breakerPanel.AddComponent<TSF_BreakerBank>();
            bank.ConfigureLevers(levers);
            var soBank = new SerializedObject(bank);
            SerializedProperty leversProp = soBank.FindProperty("levers");
            leversProp.arraySize = 6;
            for (int i = 0; i < 6; i++)
            {
                leversProp.GetArrayElementAtIndex(i).objectReferenceValue = levers[i];
            }
            soBank.ApplyModifiedPropertiesWithoutUndo();
            sb.AppendLine("Wired TSF_BreakerBank on TSF_Prop_BreakerPanel (6 levers)");

            // 5. Wire Room B Radio Console Dials (1..3), Buttons (1..6), PowerSwitch
            for (int i = 1; i <= 3; i++)
            {
                GameObject dialGo = RequireObject($"TSF_Prop_RadioConsole_Dial_{i}");
                var dial = dialGo.GetComponent<TSF_Dial>() ?? dialGo.AddComponent<TSF_Dial>();
                dial.ConfigureSound(true, TSF_SoundCategory.Object, 0.2f, 3.0f);
                sb.AppendLine($"Wired TSF_Dial on {dialGo.name} (layer={dialGo.layer})");
            }

            for (int i = 1; i <= 6; i++)
            {
                GameObject btnGo = RequireObject($"TSF_Prop_RadioConsole_Button_{i}");
                var btn = btnGo.GetComponent<TSF_PushButton>() ?? btnGo.AddComponent<TSF_PushButton>();
                btn.ConfigureSound(true, TSF_SoundCategory.Object, 0.25f, 4.0f);
                sb.AppendLine($"Wired TSF_PushButton on {btnGo.name} (layer={btnGo.layer})");
            }

            GameObject pswGo = RequireObject("TSF_Prop_RadioConsole_PowerSwitch");
            var tsw = pswGo.GetComponent<TSF_ToggleSwitch>() ?? pswGo.AddComponent<TSF_ToggleSwitch>();
            tsw.ConfigureSound(true, TSF_SoundCategory.Object, 0.3f, 5.0f);
            sb.AppendLine($"Wired TSF_ToggleSwitch on {pswGo.name} (layer={pswGo.layer})");

            // 6. Wire Room D FuseBox
            GameObject fuseGo = RequireObject("TSF_Prop_FuseBox");
            var fuseComp = fuseGo.GetComponent<TSF_SimpleInteractable>() ?? fuseGo.AddComponent<TSF_SimpleInteractable>();
            fuseComp.Configure("Inspect Fuse Box", TSF_SoundCategory.Object, 0.15f, 3.0f);
            var soFuse = new SerializedObject(fuseComp);
            soFuse.FindProperty("promptLabel").stringValue = "Inspect Fuse Box";
            soFuse.FindProperty("emitSoundOnInteract").boolValue = true;
            soFuse.FindProperty("soundCategory").enumValueIndex = (int)TSF_SoundCategory.Object;
            soFuse.FindProperty("soundLoudness").floatValue = 0.15f;
            soFuse.FindProperty("soundRadius").floatValue = 3.0f;
            soFuse.ApplyModifiedPropertiesWithoutUndo();
            sb.AppendLine($"Wired TSF_SimpleInteractable on {fuseGo.name} (layer={fuseGo.layer})");

            // 7. Wire Notes (Room B ClueNote needs trigger BoxCollider + Interactable layer; Room D PowerNote already has trigger BoxCollider)
            GameObject clueNote = RequireObject("TSF_Prop_ClueNote");
            GameObjectUtility.SetStaticEditorFlags(clueNote, (StaticEditorFlags)0);
            clueNote.layer = interactLayer;
            EnsurePaddedTriggerBox(clueNote);
            var clueComp = clueNote.GetComponent<TSF_ReadableNote>() ?? clueNote.AddComponent<TSF_ReadableNote>();
            ConfigureNoteSerialized(
                clueComp,
                "Handwritten Sequence Note [PLACEHOLDER]",
                "[PLACEHOLDER] Monitor frequencies and log relay sequence anomalies. Check Station Breakers in Storage / Electrical Access before engaging Console Power.",
                "Read Note");
            sb.AppendLine($"Wired TSF_ReadableNote + trigger BoxCollider on {clueNote.name} (layer={clueNote.layer})");

            GameObject powerNote = RequireObject("TSF_Prop_PowerNote");
            if (powerNote.layer != interactLayer)
            {
                throw new InvalidOperationException($"{powerNote.name} expected on Interactable layer, found {powerNote.layer}");
            }
            var powerComp = powerNote.GetComponent<TSF_ReadableNote>() ?? powerNote.AddComponent<TSF_ReadableNote>();
            ConfigureNoteSerialized(
                powerComp,
                "Maintenance Schedule Note [PLACEHOLDER]",
                "[PLACEHOLDER] Six breaker levers isolate backup relays. Verify fuse seating in the main Fuse Box before restoring power.",
                "Read Note");
            sb.AppendLine($"Wired TSF_ReadableNote on {powerNote.name} (layer={powerNote.layer})");

            // Confirm all 8 markers remain present and untouched
            string[] expectedMarkers =
            {
                "TSF_Int_Interact_Tune", "TSF_Int_Interact_Sequence", "TSF_Int_Interact_Power",
                "TSF_Int_Interact_Note", "TSF_Int_Interact_Map",
                "TSF_Int_Interact_BreakerPanel", "TSF_Int_Interact_FuseBox", "TSF_Int_Interact_PowerNote"
            };
            foreach (string mn in expectedMarkers)
            {
                GameObject mgo = RequireObject(mn);
                if (mgo.GetComponent<TSF_InteractMarker>() == null)
                {
                    throw new InvalidOperationException($"Missing TSF_InteractMarker on {mn}");
                }
            }
            sb.AppendLine($"Verified {expectedMarkers.Length} existing TSF_InteractMarker objects intact.");

            Physics.SyncTransforms();

            bool saved = EditorSceneManager.SaveScene(scene, TargetScenePath);
            if (!saved)
            {
                throw new InvalidOperationException("Failed saving scene: " + TargetScenePath);
            }
            AssetDatabase.SaveAssets();

            sb.AppendLine($"Saved Scene: {TargetScenePath}");
            File.WriteAllText(ReportPath, sb.ToString(), Encoding.UTF8);
            Debug.Log(sb.ToString());
        }

        private static TSF_DoorInteractable WireDoor(string pivotName, string leafName, int interactLayer, StringBuilder sb)
        {
            GameObject pivotGo = RequireObject(pivotName);
            TSF_Door door = pivotGo.GetComponent<TSF_Door>();
            if (door == null) throw new InvalidOperationException($"Missing TSF_Door on {pivotName}");

            GameObject leafGo = RequireObject(leafName);
            if (leafGo.GetComponent<Collider>() == null) throw new InvalidOperationException($"Missing Collider on {leafName}");
            leafGo.layer = interactLayer;

            var di = pivotGo.GetComponent<TSF_DoorInteractable>() ?? pivotGo.AddComponent<TSF_DoorInteractable>();
            di.ConfigureDoors(door);
            var so = new SerializedObject(di);
            so.FindProperty("door").objectReferenceValue = door;
            so.FindProperty("emitSoundOnInteract").boolValue = true;
            so.FindProperty("soundCategory").enumValueIndex = (int)TSF_SoundCategory.Door;
            so.FindProperty("openCloseLoudness").floatValue = 0.4f;
            so.FindProperty("openCloseRadius").floatValue = 7.0f;
            so.FindProperty("lockedLoudness").floatValue = 0.3f;
            so.FindProperty("lockedRadius").floatValue = 5.0f;
            so.ApplyModifiedPropertiesWithoutUndo();

            sb.AppendLine($"Wired TSF_DoorInteractable on {pivotName} (leaf={leafName}, layer={leafGo.layer}, locked={door.IsLocked})");
            return di;
        }

        private static void LinkDoorsSerialized(TSF_DoorInteractable host, params TSF_Door[] linked)
        {
            host.ConfigureDoors(host.Door, linked);
            var so = new SerializedObject(host);
            SerializedProperty prop = so.FindProperty("linkedDoors");
            prop.arraySize = linked.Length;
            for (int i = 0; i < linked.Length; i++)
            {
                prop.GetArrayElementAtIndex(i).objectReferenceValue = linked[i];
            }
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void EnsurePaddedTriggerBox(GameObject go)
        {
            foreach (var c in go.GetComponents<Collider>())
            {
                UnityEngine.Object.DestroyImmediate(c);
            }
            var mf = go.GetComponent<MeshFilter>();
            var trig = go.AddComponent<BoxCollider>();
            trig.isTrigger = true;
            if (mf != null && mf.sharedMesh != null)
            {
                Bounds mb = mf.sharedMesh.bounds;
                trig.center = mb.center;
                Vector3 pad = go.transform.InverseTransformVector(new Vector3(0.04f, 0.04f, 0.06f));
                trig.size = mb.size + new Vector3(Mathf.Abs(pad.x), Mathf.Abs(pad.y), Mathf.Abs(pad.z));
            }
        }

        private static void ConfigureNoteSerialized(TSF_ReadableNote note, string title, string body, string prompt)
        {
            note.ConfigureNote(title, body, prompt);
            var so = new SerializedObject(note);
            so.FindProperty("noteTitle").stringValue = title;
            so.FindProperty("noteBody").stringValue = body;
            so.FindProperty("promptLabel").stringValue = prompt;
            so.FindProperty("emitSoundOnInteract").boolValue = false;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static GameObject RequireObject(string name)
        {
            GameObject go = GameObject.Find(name);
            if (go == null) throw new InvalidOperationException("Required scene object not found: " + name);
            return go;
        }

        private static string VecStr(Vector3 v) => $"({v.x:F4}, {v.y:F4}, {v.z:F4})";
    }
}
