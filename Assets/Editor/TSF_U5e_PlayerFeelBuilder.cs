using System.Collections.Generic;
using TSF.Gameplay;
using TSF.Interaction;
using TSF.Player;
using UnityEditor;
using UnityEngine;

namespace TSF.Editor
{
    /// <summary>
    /// U5e: player footstep sounds, the fuse box's animated cover, and the first-person arms holding the flashlight.
    /// Called by the U3a scene builder; it does not open or save scenes itself. The player prefab asset is never
    /// changed: everything is added to the player instance in the scene.
    /// </summary>
    public static class TSF_U5e_PlayerFeelBuilder
    {
        private const string FootstepFolder = "Assets/Audio/Footsteps";
        private const string FuseAudioFolder = "Assets/Audio/FuseBox";
        private const string ArmsModelPath = "Assets/Art/Models/FirstPerson/TSF_FP_Arms_Animated.fbx";

        public static void AddToOpenScene()
        {
            TSF_PlayerMotor motor = Object.FindAnyObjectByType<TSF_PlayerMotor>();
            if (motor == null)
            {
                Debug.LogError("[TSF U5e] Player not found (footsteps and hands were not added).");
                return;
            }

            AddFootsteps(motor);
            AddFuseBoxLid();
            AddHands(motor);
        }

        // ------------------------------------------------------------------ footsteps

        public static void AddFootsteps(TSF_PlayerMotor motor)
        {
            var steps = motor.GetComponent<TSF_PlayerFootsteps>();
            if (steps == null) steps = motor.gameObject.AddComponent<TSF_PlayerFootsteps>();
            steps.Configure(LoadClips("Walk", 9), LoadClips("Run", 10));
            EditorUtility.SetDirty(steps);
        }

        private static AudioClip[] LoadClips(string kind, int count)
        {
            var clips = new List<AudioClip>();
            for (int i = 1; i <= count; i++)
            {
                var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(FootstepFolder + "/TSF_Step_" + kind + "_" + i.ToString("00") + ".wav");
                if (clip != null) clips.Add(clip);
            }
            if (clips.Count == 0) Debug.LogError("[TSF U5e] No " + kind + " footstep sounds in " + FootstepFolder + ".");
            return clips.ToArray();
        }

        // ------------------------------------------------------------------ fuse box cover

        private static void AddFuseBoxLid()
        {
            GameObject fuseBox = GameObject.Find("TSF_Prop_FuseBox");
            if (fuseBox == null)
            {
                Debug.LogError("[TSF U5e] TSF_Prop_FuseBox not found (no animated cover).");
                return;
            }
            TSF_FuseSocket socket = fuseBox.GetComponent<TSF_FuseSocket>();

            GameObject old = GameObject.Find("TSF_FuseBox_Lid");
            if (old != null) Object.DestroyImmediate(old);

            Renderer boxRenderer = fuseBox.GetComponentInChildren<Renderer>();
            if (boxRenderer == null)
            {
                Debug.LogError("[TSF U5e] The fuse box has no renderer (no animated cover).");
                return;
            }
            Bounds b = boxRenderer.bounds;              // the box faces +Z, the latch side is -X
            float width = b.size.x - 0.01f;
            float height = b.size.y - 0.02f;

            var root = new GameObject("TSF_FuseBox_Lid");
            root.transform.position = new Vector3(b.max.x - 0.005f, b.center.y, b.max.z + 0.004f);

            var hinge = new GameObject("Hinge").transform;
            hinge.SetParent(root.transform, false);

            Material rust = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Materials/TSF_Mat_Metal_Rusted.mat");
            Material red = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Materials/TSF_Mat_Warning_Red.mat");
            Material glow = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Materials/TSF_Mat_Warning_Red_Emissive.mat");
            Material steel = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Materials/TSF_Mat_Metal_DarkSteel.mat");

            Block("Door", hinge, new Vector3(-width * 0.5f, 0f, 0.0075f), new Vector3(width, height, 0.015f), rust);
            Block("Handle", hinge, new Vector3(-width + 0.028f, 0f, 0.022f), new Vector3(0.018f, 0.09f, 0.016f), red);
            Block("Label", hinge, new Vector3(-width * 0.5f, height * 0.5f - 0.05f, 0.0155f), new Vector3(width * 0.55f, 0.035f, 0.002f), red);
            Block("Hinge_Top", hinge, new Vector3(0f, height * 0.3f, 0.0075f), new Vector3(0.012f, 0.05f, 0.02f), steel);
            Block("Hinge_Bottom", hinge, new Vector3(0f, -height * 0.3f, 0.0075f), new Vector3(0.012f, 0.05f, 0.02f), steel);

            // The seated fuse, inside, hidden until it is installed.
            GameObject fuse = Block("SeatedFuse", root.transform, Vector3.zero, new Vector3(0.05f, 0.11f, 0.012f), glow);
            fuse.transform.position = new Vector3(b.center.x, b.center.y - 0.03f, b.max.z - 0.004f);

            var lid = root.AddComponent<TSF_FuseBoxLid>();
            lid.Configure(hinge, fuse, null, null,                    // no cover open / close sounds
                AssetDatabase.LoadAssetAtPath<AudioClip>(FuseAudioFolder + "/TSF_FuseBox_FuseClick.wav"));
            lid.SetWidth(width);
            EditorUtility.SetDirty(lid);

            if (socket != null)
            {
                socket.SetLid(lid);
                EditorUtility.SetDirty(socket);
            }
            else Debug.LogWarning("[TSF U5e] TSF_FuseSocket not found on the fuse box: the cover will not move.");
        }

        private static GameObject Block(string name, Transform parent, Vector3 localPos, Vector3 size, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            Object.DestroyImmediate(go.GetComponent<Collider>());     // never blocks the interaction ray
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = size;
            if (mat != null) go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            return go;
        }

        // ------------------------------------------------------------------ first-person arms

        /// <summary>Legacy animation, one clip per Blender action, named without the "FP_Rig|" prefix.</summary>
        private static void ConfigureArmsImport()
        {
            var importer = AssetImporter.GetAtPath(ArmsModelPath) as ModelImporter;
            if (importer == null) return;
            bool changed = importer.animationType != ModelImporterAnimationType.Legacy || !importer.importAnimation ||
                           importer.importCameras || importer.importLights;
            importer.animationType = ModelImporterAnimationType.Legacy;
            importer.importAnimation = true;
            importer.importCameras = false;
            importer.importLights = false;
            if (changed) importer.SaveAndReimport();

            ModelImporterClipAnimation[] clips = importer.defaultClipAnimations;
            bool rename = false;
            foreach (ModelImporterClipAnimation c in clips)
            {
                string name = c.takeName.Contains("|") ? c.takeName.Substring(c.takeName.LastIndexOf('|') + 1) : c.takeName;
                bool loop = name.EndsWith("Idle") || name.EndsWith("Walk") || name.EndsWith("Run");
                c.name = name;
                c.loopTime = loop;
                c.wrapMode = loop ? WrapMode.Loop : WrapMode.ClampForever;
            }
            var current = importer.clipAnimations;
            if (current == null || current.Length != clips.Length) rename = true;
            else for (int i = 0; i < clips.Length; i++) if (current[i].name != clips[i].name) rename = true;
            if (rename)
            {
                importer.clipAnimations = clips;
                importer.SaveAndReimport();
            }
        }

        private static void AddHands(TSF_PlayerMotor motor)
        {
            GameObject cam = GameObject.Find("PlayerCamera");
            if (cam == null)
            {
                Debug.LogError("[TSF U5e] PlayerCamera not found (no first-person arms).");
                return;
            }
            foreach (string oldName in new[] { "TSF_FP_Hands", "TSF_FP_Arms" })
            {
                Transform old = cam.transform.Find(oldName);
                if (old != null) Object.DestroyImmediate(old.gameObject);
            }

            ConfigureArmsImport();
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(ArmsModelPath);
            if (model == null)
            {
                Debug.LogError("[TSF U5e] Arms model not found: " + ArmsModelPath + " (let Unity finish importing, then rebuild).");
                return;
            }

            var arms = (GameObject)PrefabUtility.InstantiatePrefab(model, cam.transform);
            PrefabUtility.UnpackPrefabInstance(arms, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            arms.name = "TSF_FP_Arms";
            arms.transform.localPosition = Vector3.zero;
            arms.transform.localRotation = Quaternion.identity;
            arms.transform.localScale = Vector3.one;
            foreach (Collider c in arms.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
            TSF.EditorTools.TSF_U6a_FPArmsMaterial.ApplyTo(arms);
            var animator = arms.GetComponent<Animator>();
            if (animator != null) Object.DestroyImmediate(animator);

            var animation = arms.GetComponent<Animation>();
            if (animation == null) animation = arms.AddComponent<Animation>();
            foreach (Object asset in AssetDatabase.LoadAllAssetsAtPath(ArmsModelPath))
            {
                if (asset is AnimationClip clip && !clip.name.StartsWith("__preview") && animation.GetClip(clip.name) == null)
                    animation.AddClip(clip, clip.name);
            }
            animation.playAutomatically = false;
            int clipCount = animation.GetClipCount();
            if (clipCount < 19) Debug.LogError("[TSF U5e] Expected 19 arm animations, found " + clipCount + ".");

            Transform right = Find(arms.transform, "Forearm_R");
            Transform left = Find(arms.transform, "Forearm_L");
            Transform lens = Find(arms.transform, "Flashlight_LensPoint");
            Transform tail = Find(arms.transform, "Flashlight_TailPoint");
            if (right == null || left == null || lens == null) Debug.LogError("[TSF U5e] Bones or flashlight points missing in " + ArmsModelPath + ".");

            Transform torchMesh = Find(arms.transform, "Flashlight");
            var fp = arms.AddComponent<TSF_FirstPersonArms>();
            fp.Configure(animation, right, left, lens, tail, torchMesh != null ? torchMesh.GetComponent<Renderer>() : null,
                cam.GetComponent<TSF_Flashlight>(), motor,
                Object.FindAnyObjectByType<TSF_InteractionRaycaster>());
            EditorUtility.SetDirty(fp);

            var feel = cam.GetComponent<TSF_CameraFeel>();
            if (feel == null) feel = cam.AddComponent<TSF_CameraFeel>();
            feel.Configure(motor);
            EditorUtility.SetDirty(feel);

            Debug.Log("[TSF U5e] Footsteps, fuse box cover and animated first-person arms (" + clipCount + " animations) added.");
        }

        private static Transform Find(Transform root, string name)
        {
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                if (t.name == name) return t;
            return null;
        }
    }
}
