using System.Collections.Generic;
using System.IO;
using TSF.Listener;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

namespace TSF.Editor
{
    /// <summary>
    /// L1: the Listener gets a realistic body: Mixamo's "Parasite" (Listener@Idle.fbx with skin, plus Walk / Run /
    /// Listen / Scream without skin), scaled to 2.4 m. The clips are imported as Legacy animations with the same names
    /// the old Blender rig used, so TSF_ListenerAnimator (footsteps, breathing, scream, escape cinematic) is unchanged.
    /// </summary>
    public static class TSF_L1_ListenerSwapBuilder
    {
        private const string Dir = "Assets/Art/Characters/Listener/Mixamo/";
        private const string TexDir = "Assets/Art/Characters/Listener/Mixamo/Textures";
        private const string ListenerAudio = "Assets/Audio/Listener";
        private static readonly string[] Clips = { "Idle", "Walk", "Run", "Listen", "Scream" };
        public const float TargetHeight = 2.4f;

        private static string PathOf(string clip) => Dir + "Listener@" + clip + ".fbx";

        private static bool ConfigureImport(string clip)
        {
            var imp = AssetImporter.GetAtPath(PathOf(clip)) as ModelImporter;
            if (imp == null) { Debug.LogError("[TSF L1] Missing " + PathOf(clip)); return false; }
            bool changed = false;
            if (imp.animationType != ModelImporterAnimationType.Legacy) { imp.animationType = ModelImporterAnimationType.Legacy; changed = true; }
            if (!imp.importAnimation) { imp.importAnimation = true; changed = true; }
            if (clip != "Idle" && imp.materialImportMode != ModelImporterMaterialImportMode.None) { imp.materialImportMode = ModelImporterMaterialImportMode.None; changed = true; }
            if (changed) imp.SaveAndReimport();

            ModelImporterClipAnimation[] defs = imp.defaultClipAnimations;
            if (defs == null || defs.Length == 0) { Debug.LogError("[TSF L1] No animation in " + PathOf(clip)); return false; }
            ModelImporterClipAnimation c = defs[0];
            bool loop = clip != "Scream";
            var current = imp.clipAnimations;
            if (current == null || current.Length != 1 || current[0].name != clip || current[0].loopTime != loop)
            {
                c.name = clip; c.loopTime = loop; c.wrapMode = loop ? WrapMode.Loop : WrapMode.ClampForever;
                imp.clipAnimations = new[] { c };
                imp.SaveAndReimport();
            }
            return true;
        }

        private static void ExtractTextures()
        {
            var imp = AssetImporter.GetAtPath(PathOf("Idle")) as ModelImporter;
            if (imp == null) return;
            if (!AssetDatabase.IsValidFolder(TexDir)) AssetDatabase.CreateFolder("Assets/Art/Characters/Listener/Mixamo", "Textures");
            if (Directory.GetFiles(TexDir).Length > 0) return;
            if (imp.ExtractTextures(TexDir))
            {
                AssetDatabase.Refresh();
                imp.SaveAndReimport();
                // normal maps must be flagged as such
                foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { TexDir }))
                {
                    string p = AssetDatabase.GUIDToAssetPath(guid);
                    var ti = AssetImporter.GetAtPath(p) as TextureImporter;
                    if (ti != null && p.ToLowerInvariant().Contains("normal") && ti.textureType != TextureImporterType.NormalMap)
                    { ti.textureType = TextureImporterType.NormalMap; ti.SaveAndReimport(); }
                }
            }
        }

        private static Bounds RenderBounds(GameObject go)
        {
            var rs = go.GetComponentsInChildren<Renderer>();
            Bounds b = rs.Length > 0 ? rs[0].bounds : new Bounds(go.transform.position, Vector3.zero);
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return b;
        }

        public static void AddToOpenScene()
        {
            foreach (string c in Clips) if (!ConfigureImport(c)) return;
            ExtractTextures();

            var listener = GameObject.Find("TSF_Listener");
            if (listener == null) { Debug.LogError("[TSF L1] TSF_Listener not in the scene (run the U5a Listener builder first)."); return; }
            var brain = listener.GetComponent<TSF_ListenerBrain>();
            var agent = listener.GetComponent<NavMeshAgent>();

            foreach (Transform child in listener.transform)
                if (child.name.StartsWith("Visual_")) { Object.DestroyImmediate(child.gameObject); break; }
            for (int i = listener.transform.childCount - 1; i >= 0; i--)
                if (listener.transform.GetChild(i).name.StartsWith("Visual_")) Object.DestroyImmediate(listener.transform.GetChild(i).gameObject);

            var model = AssetDatabase.LoadAssetAtPath<GameObject>(PathOf("Idle"));
            var body = (GameObject)PrefabUtility.InstantiatePrefab(model);
            PrefabUtility.UnpackPrefabInstance(body, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            body.name = "Visual_Parasite";
            body.transform.SetParent(listener.transform, false);
            body.transform.localPosition = Vector3.zero;
            body.transform.localRotation = Quaternion.identity;
            foreach (var col in body.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(col);
            var animator = body.GetComponent<Animator>(); if (animator != null) Object.DestroyImmediate(animator);

            // scale to a 2.4 m creature, feet on the agent's base
            Bounds b = RenderBounds(body);
            float h = b.size.y > 0.01f ? b.size.y : 1.8f;
            body.transform.localScale = Vector3.one * (TargetHeight / h);
            b = RenderBounds(body);
            body.transform.position += Vector3.up * (listener.transform.position.y - b.min.y);

            foreach (var r in body.GetComponentsInChildren<Renderer>())
            {
                if (r is SkinnedMeshRenderer sk) { sk.updateWhenOffscreen = true; sk.skinnedMotionVectors = true; }
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            }

            // a Legacy-imported model already carries an Animation component: reuse it, with only our 5 named clips
            var animation = body.GetComponent<Animation>();
            if (animation == null) animation = body.AddComponent<Animation>();
            foreach (AnimationClip old in AnimationUtility.GetAnimationClips(body)) if (old != null) animation.RemoveClip(old);
            animation.clip = null;
            foreach (string c in Clips)
                foreach (Object asset in AssetDatabase.LoadAllAssetsAtPath(PathOf(c)))
                    if (asset is AnimationClip clip && !clip.name.StartsWith("__preview")) { animation.AddClip(clip, c); break; }
            animation.playAutomatically = false;
            animation.cullingType = AnimationCullingType.AlwaysAnimate;

            var steps = new List<AudioClip>();
            for (int i = 1; i <= 6; i++)
            {
                var a = AssetDatabase.LoadAssetAtPath<AudioClip>(ListenerAudio + "/TSF_Listener_Step_" + i + ".wav");
                if (a != null) steps.Add(a);
            }
            var anim = listener.GetComponent<TSF_ListenerAnimator>();
            if (anim == null) anim = listener.AddComponent<TSF_ListenerAnimator>();
            anim.Configure(animation, brain, agent, steps.ToArray(),
                AssetDatabase.LoadAssetAtPath<AudioClip>(ListenerAudio + "/TSF_Listener_Breath_Calm.wav"),
                AssetDatabase.LoadAssetAtPath<AudioClip>(ListenerAudio + "/TSF_Listener_Breath_Hunt.wav"));
            EditorUtility.SetDirty(anim);
            if (agent != null) { agent.height = TargetHeight; agent.radius = 0.4f; EditorUtility.SetDirty(agent); }

            Debug.Log("[TSF L1] The Listener is now the Parasite: " + animation.GetClipCount() + " of 5 animations, " +
                      (TargetHeight).ToString("F1") + " m tall (model was " + h.ToString("F2") + " m), " + steps.Count + " footstep sounds.");
        }

        [MenuItem("TSF/L1/Swap Listener To Parasite In Open Scene")]
        public static void Apply()
        {
            if (EditorApplication.isPlaying) { Debug.LogWarning("[TSF L1] Stop Play mode first."); return; }
            AddToOpenScene();
            var scene = EditorSceneManager.GetActiveScene();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }

        [MenuItem("TSF/L1/Capture Listener Review")]
        public static void Capture()
        {
            var body = GameObject.Find("Visual_Parasite");
            if (body == null) { Debug.LogError("[TSF L1] Swap the Listener first."); return; }
            Directory.CreateDirectory("Review");
            var anim = body.GetComponent<Animation>();
            string[] poses = { "Idle", "Walk", "Scream" };
            for (int p = 0; p < poses.Length; p++)
            {
                AnimationClip clip = anim != null ? anim.GetClip(poses[p]) : null;
                if (clip != null) clip.SampleAnimation(body, clip.length * 0.35f);
                // bake the skinned pose into plain meshes (editor skinning is not reliable for a one-off render)
                var temps = new List<GameObject>();
                var skins = body.GetComponentsInChildren<SkinnedMeshRenderer>();
                foreach (var sk in skins)
                {
                    var baked = new Mesh(); sk.BakeMesh(baked, true);
                    var t = new GameObject("TSF_L1_Baked");
                    t.transform.SetPositionAndRotation(sk.transform.position, sk.transform.rotation);
                    t.AddComponent<MeshFilter>().sharedMesh = baked;
                    t.AddComponent<MeshRenderer>().sharedMaterials = sk.sharedMaterials;
                    temps.Add(t); sk.enabled = false;
                }
                Vector3 c = body.transform.position + Vector3.up * (TargetHeight * 0.55f);
                Vector3 fwd = body.transform.forward;
                var camGo = new GameObject("TSF_L1_ReviewCam");
                var cam = camGo.AddComponent<Camera>();
                camGo.transform.position = c + fwd * 3.6f + body.transform.right * 1.4f + Vector3.up * 0.2f;
                camGo.transform.LookAt(c);
                cam.fieldOfView = 45f; cam.backgroundColor = new Color(0.12f, 0.12f, 0.14f); cam.clearFlags = CameraClearFlags.SolidColor;
                var lightGo = new GameObject("TSF_L1_ReviewLight");
                var l = lightGo.AddComponent<Light>(); l.type = LightType.Directional; l.intensity = 1.6f;
                lightGo.transform.rotation = Quaternion.LookRotation(-fwd + Vector3.down * 0.6f + body.transform.right * 0.4f);
                var rt = new RenderTexture(900, 1100, 24);
                cam.targetTexture = rt; cam.Render(); RenderTexture.active = rt;
                var tex = new Texture2D(900, 1100, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, 900, 1100), 0, 0); tex.Apply();
                File.WriteAllBytes("Review/L1_Listener_" + poses[p] + ".png", tex.EncodeToPNG());
                RenderTexture.active = null; cam.targetTexture = null;
                Object.DestroyImmediate(rt); Object.DestroyImmediate(tex); Object.DestroyImmediate(camGo); Object.DestroyImmediate(lightGo);
                foreach (var t in temps) Object.DestroyImmediate(t);
                foreach (var sk in skins) sk.enabled = true;
            }
            Debug.Log("[TSF L1] Review shots written to Review/ (Idle, Walk, Scream).");
        }
    }
}
