using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using TSF.Player;

namespace TSF.Editor
{
    /// <summary>
    /// H1 — Elias Ward, the playable character for the hybrid camera. Mixamo "Remy" (character + 8 in-place animations
    /// in Assets/Art/Characters/Elias) becomes a Humanoid with realistic URP materials (textures converted from Mixamo's
    /// specular/gloss set), an animator (standing 2D locomotion: idle / walk / run / back / strafes; crouch idle / walk)
    /// and the prefab TSF_Elias.prefab, scaled to 1.78 m. Nothing in the game scene changes in this step.
    /// </summary>
    public static class TSF_H1_EliasBuilder
    {
        private const string Dir = "Assets/Art/Characters/Elias/";
        private const string Tex = Dir + "Textures/";
        private const string MatDir = Dir + "Materials/";
        private const string Model = Dir + "Remy.fbx";
        private const string ControllerPath = Dir + "TSF_Elias.controller";
        private const string PrefabPath = Dir + "TSF_Elias.prefab";
        private const float Height = 1.78f;

        // clip name (= Mixamo file suffix)
        private static readonly string[] Clips =
        {
            "Idle", "Walking", "Running", "Walking Backwards", "Left Strafe Walking", "Right Strafe Walking", "Crouch Idle", "Crouched Walking",
        };

        // player motor speeds (TSF_PlayerMotor): walk 1.8, sprint 3.6, crouch 1.0 m/s
        private const float Walk = 1.8f, Run = 3.6f, CrouchWalk = 1.0f;

        // ------------------------------------------------------------------ import settings

        private static Avatar ConfigureModel()
        {
            var mi = (ModelImporter)AssetImporter.GetAtPath(Model);
            if (mi == null) { Debug.LogError("[TSF H1] " + Model + " not found."); return null; }
            bool dirty = mi.animationType != ModelImporterAnimationType.Human || mi.avatarSetup != ModelImporterAvatarSetup.CreateFromThisModel
                         || mi.materialImportMode != ModelImporterMaterialImportMode.None || mi.importAnimation;
            if (dirty)
            {
                mi.animationType = ModelImporterAnimationType.Human;
                mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                mi.materialImportMode = ModelImporterMaterialImportMode.None;   // our own URP materials below
                mi.importAnimation = false;
                mi.importBlendShapes = false;
                mi.SaveAndReimport();
            }
            Avatar avatar = AssetDatabase.LoadAllAssetsAtPath(Model).OfType<Avatar>().FirstOrDefault();
            if (avatar == null || !avatar.isValid || !avatar.isHuman) Debug.LogError("[TSF H1] Remy's Humanoid avatar is not valid — check the Rig tab of Remy.fbx.");
            return avatar;
        }

        private static Dictionary<string, AnimationClip> ConfigureClips(Avatar avatar)
        {
            var result = new Dictionary<string, AnimationClip>();
            foreach (string name in Clips)
            {
                string path = Dir + "Remy@" + name + ".fbx";
                var mi = (ModelImporter)AssetImporter.GetAtPath(path);
                if (mi == null) { Debug.LogWarning("[TSF H1] missing " + path); continue; }
                mi.animationType = ModelImporterAnimationType.Human;
                mi.avatarSetup = ModelImporterAvatarSetup.CopyFromOther;
                mi.sourceAvatar = avatar;
                mi.materialImportMode = ModelImporterMaterialImportMode.None;   // these files carry Remy's body too: motion only
                mi.importBlendShapes = false;
                mi.importAnimation = true;
                var clips = mi.defaultClipAnimations;
                if (clips.Length == 0) { Debug.LogWarning("[TSF H1] no animation in " + path); continue; }
                var c = clips[0];
                c.name = name;
                c.loopTime = true; c.loopPose = true;
                // in place: the motor moves the body, the animation never drifts or turns it
                c.lockRootRotation = true; c.keepOriginalOrientation = true;
                c.lockRootHeightY = true; c.keepOriginalPositionY = true;
                c.lockRootPositionXZ = true; c.keepOriginalPositionXZ = true;
                mi.clipAnimations = new[] { c };
                mi.SaveAndReimport();
                var clip = AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>().FirstOrDefault(a => !a.name.StartsWith("__preview__"));
                if (clip != null) result[name] = clip;
            }
            return result;
        }

        private static void ConfigureTextures()
        {
            foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { Tex.TrimEnd('/') }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var ti = (TextureImporter)AssetImporter.GetAtPath(path);
                if (ti == null) continue;
                string n = Path.GetFileNameWithoutExtension(path);
                bool normal = n.EndsWith("_Normal"), mask = n.EndsWith("_Mask");
                var type = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
                bool srgb = !normal && !mask;
                int max = n.StartsWith("Elias_Body") ? 2048 : 1024;
                bool alpha = n.StartsWith("Elias_Hair_Base") || n.StartsWith("Elias_Lash_Base");
                if (ti.textureType == type && ti.sRGBTexture == srgb && ti.maxTextureSize == max && ti.mipMapsPreserveCoverage == alpha) continue;
                ti.textureType = type;
                ti.sRGBTexture = srgb;
                ti.maxTextureSize = max;
                ti.alphaIsTransparency = alpha;
                ti.mipMapsPreserveCoverage = alpha; ti.alphaTestReferenceValue = 0.4f;
                ti.textureCompression = TextureImporterCompression.CompressedHQ;
                ti.SaveAndReimport();
            }
        }

        // ------------------------------------------------------------------ materials

        private static Material Mat(string name, string part, float smooth, bool cutout = false, string baseOverride = null)
        {
            if (!AssetDatabase.IsValidFolder(MatDir.TrimEnd('/'))) AssetDatabase.CreateFolder(Dir.TrimEnd('/'), "Materials");
            string path = MatDir + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
            var baseMap = AssetDatabase.LoadAssetAtPath<Texture2D>(Tex + (baseOverride ?? "Elias_" + part + "_Base") + ".png");
            var normal = AssetDatabase.LoadAssetAtPath<Texture2D>(Tex + "Elias_" + part + "_Normal.png");
            var mask = AssetDatabase.LoadAssetAtPath<Texture2D>(Tex + "Elias_" + part + "_Mask.png");
            m.SetTexture("_BaseMap", baseMap); m.SetColor("_BaseColor", Color.white);
            if (normal != null) { m.SetTexture("_BumpMap", normal); m.SetFloat("_BumpScale", 1f); m.EnableKeyword("_NORMALMAP"); }
            if (mask != null) { m.SetTexture("_MetallicGlossMap", mask); m.EnableKeyword("_METALLICSPECGLOSSMAP"); }
            else m.DisableKeyword("_METALLICSPECGLOSSMAP");
            m.SetFloat("_Metallic", 0f);
            m.SetFloat("_Smoothness", smooth);              // scales the gloss map
            m.SetFloat("_SmoothnessTextureChannel", 0f);   // smoothness from the mask's alpha
            if (cutout)
            {
                m.SetFloat("_AlphaClip", 1f); m.SetFloat("_Cutoff", 0.4f); m.EnableKeyword("_ALPHATEST_ON");
                m.SetFloat("_Cull", (float)CullMode.Off);
                m.renderQueue = (int)RenderQueue.AlphaTest;
            }
            else
            {
                m.SetFloat("_AlphaClip", 0f); m.DisableKeyword("_ALPHATEST_ON");
                m.SetFloat("_Cull", (float)CullMode.Back);
                m.renderQueue = -1;
            }
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            return m;
        }

        private static Dictionary<string, Material> BuildMaterials()
        {
            var skin = Mat("Elias_Skin", "Body", 0.75f);
            return new Dictionary<string, Material>
            {
                { "Body", skin }, { "Eyes", skin },
                { "Eyelashes", Mat("Elias_Lashes", "Body", 0.3f, true, "Elias_Lash_Base") },
                { "Hair", Mat("Elias_Hair", "Hair", 0.7f, true) },
                { "Tops", Mat("Elias_Top", "Top", 0.8f) },
                { "Bottoms", Mat("Elias_Bottom", "Bottom", 0.8f) },
                { "Shoes", Mat("Elias_Shoes", "Shoes", 0.85f) },
            };
        }

        // ------------------------------------------------------------------ animator

        private static AnimatorController BuildController(Dictionary<string, AnimationClip> c)
        {
            // Rebuild in place. Deleting and re-creating the asset leaves the open scene's Elias holding a dead
            // reference (fast Enter Play Mode doesn't reload the scene), so he would stand in a T-pose.
            var ac = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            if (ac == null) ac = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
            else
            {
                var smOld = ac.layers[0].stateMachine;
                foreach (var oldState in smOld.states) smOld.RemoveState(oldState.state);
                foreach (var sub in AssetDatabase.LoadAllAssetsAtPath(ControllerPath))
                    if (sub is BlendTree) Object.DestroyImmediate(sub, true);
                while (ac.parameters.Length > 0) ac.RemoveParameter(0);
            }
            ac.AddParameter("MoveX", AnimatorControllerParameterType.Float);
            ac.AddParameter("MoveZ", AnimatorControllerParameterType.Float);
            ac.AddParameter("Speed", AnimatorControllerParameterType.Float);
            ac.AddParameter("Crouch", AnimatorControllerParameterType.Bool);

            AnimationClip Get(string n) => c.TryGetValue(n, out var a) ? a : null;

            var stand = ac.CreateBlendTreeInController("Stand", out BlendTree st, 0);
            st.blendType = BlendTreeType.FreeformDirectional2D;
            st.blendParameter = "MoveX"; st.blendParameterY = "MoveZ";
            if (Get("Idle")) st.AddChild(Get("Idle"), Vector2.zero);
            if (Get("Walking")) st.AddChild(Get("Walking"), new Vector2(0f, Walk));
            if (Get("Running")) st.AddChild(Get("Running"), new Vector2(0f, Run));
            if (Get("Walking Backwards")) st.AddChild(Get("Walking Backwards"), new Vector2(0f, -Walk));
            if (Get("Left Strafe Walking")) st.AddChild(Get("Left Strafe Walking"), new Vector2(-Walk, 0f));
            if (Get("Right Strafe Walking")) st.AddChild(Get("Right Strafe Walking"), new Vector2(Walk, 0f));

            var crouch = ac.CreateBlendTreeInController("Crouch", out BlendTree cr, 0);
            cr.blendType = BlendTreeType.Simple1D;
            cr.blendParameter = "Speed";
            cr.useAutomaticThresholds = false;
            if (Get("Crouch Idle")) cr.AddChild(Get("Crouch Idle"), 0f);
            if (Get("Crouched Walking")) cr.AddChild(Get("Crouched Walking"), CrouchWalk);

            var sm = ac.layers[0].stateMachine;
            sm.defaultState = stand;
            var down = stand.AddTransition(crouch); down.hasExitTime = false; down.duration = 0.2f;
            down.AddCondition(AnimatorConditionMode.If, 0f, "Crouch");
            var up = crouch.AddTransition(stand); up.hasExitTime = false; up.duration = 0.25f;
            up.AddCondition(AnimatorConditionMode.IfNot, 0f, "Crouch");
            EditorUtility.SetDirty(ac);
            return ac;
        }

        // ------------------------------------------------------------------ prefab

        /// <summary>
        /// The current pose of a skinned mesh as a plain world-space mesh, skinned on the CPU from the bones' transforms.
        /// (In the editor Unity skins on the GPU once per frame, and BakeMesh returns that cached result, so a tool that
        /// poses several times in one frame has to skin by itself.)
        /// </summary>
        private static Mesh SkinToWorld(SkinnedMeshRenderer r)
        {
            Mesh src = r.sharedMesh;
            Vector3[] vs = src.vertices, ns = src.normals;
            BoneWeight[] bw = src.boneWeights;
            Transform[] bones = r.bones;
            Matrix4x4[] bind = src.bindposes;
            var ov = new Vector3[vs.Length];
            var on = new Vector3[vs.Length];
            bool skinned = bw.Length == vs.Length && bones.Length > 0 && bind.Length == bones.Length;
            if (skinned)
            {
                var m = new Matrix4x4[bones.Length];
                for (int i = 0; i < m.Length; i++) m[i] = bones[i] != null ? bones[i].localToWorldMatrix * bind[i] : r.transform.localToWorldMatrix;
                for (int i = 0; i < vs.Length; i++)
                {
                    BoneWeight w = bw[i];
                    Vector3 v = vs[i], n = ns.Length == vs.Length ? ns[i] : Vector3.up;
                    ov[i] = m[w.boneIndex0].MultiplyPoint3x4(v) * w.weight0 + m[w.boneIndex1].MultiplyPoint3x4(v) * w.weight1
                          + m[w.boneIndex2].MultiplyPoint3x4(v) * w.weight2 + m[w.boneIndex3].MultiplyPoint3x4(v) * w.weight3;
                    on[i] = (m[w.boneIndex0].MultiplyVector(n) * w.weight0 + m[w.boneIndex1].MultiplyVector(n) * w.weight1
                           + m[w.boneIndex2].MultiplyVector(n) * w.weight2 + m[w.boneIndex3].MultiplyVector(n) * w.weight3).normalized;
                }
            }
            else
            {
                Matrix4x4 m = r.transform.localToWorldMatrix;
                for (int i = 0; i < vs.Length; i++) { ov[i] = m.MultiplyPoint3x4(vs[i]); on[i] = ns.Length == vs.Length ? m.MultiplyVector(ns[i]).normalized : Vector3.up; }
            }
            var mesh = new Mesh { indexFormat = src.indexFormat };
            mesh.vertices = ov; mesh.normals = on; mesh.uv = src.uv;
            mesh.subMeshCount = src.subMeshCount;
            for (int i = 0; i < src.subMeshCount; i++) mesh.SetTriangles(src.GetTriangles(i), i);
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>World-space bounds of the skinned meshes as currently posed.</summary>
        private static Bounds BakedBounds(GameObject g)
        {
            var b = new Bounds(); bool any = false;
            foreach (var r in g.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (r.sharedMesh == null) continue;
                Mesh tmp = SkinToWorld(r);
                if (!any) { b = tmp.bounds; any = true; } else b.Encapsulate(tmp.bounds);
                Object.DestroyImmediate(tmp);
            }
            return b;
        }

        private static float Measure(GameObject g) => BakedBounds(g).size.y;

        private static GameObject BuildPrefab(Avatar avatar, AnimatorController ac, Dictionary<string, Material> mats)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(Model);
            var root = new GameObject("TSF_Elias");
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(model);
            PrefabUtility.UnpackPrefabInstance(inst, PrefabUnpackMode.OutermostRoot, InteractionMode.AutomatedAction);
            inst.name = "Model";
            inst.transform.SetParent(root.transform, false);

            var anim = inst.GetComponent<Animator>();
            if (anim == null) anim = inst.AddComponent<Animator>();
            anim.avatar = avatar;
            anim.runtimeAnimatorController = ac;
            anim.applyRootMotion = false;
            anim.cullingMode = AnimatorCullingMode.CullUpdateTransforms;

            int set = 0;
            foreach (var r in inst.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (!mats.TryGetValue(r.name, out Material m)) { Debug.LogWarning("[TSF H1] no material for " + r.name); continue; }
                var ms = new Material[r.sharedMaterials.Length];
                for (int i = 0; i < ms.Length; i++) ms[i] = m;
                r.sharedMaterials = ms;
                r.shadowCastingMode = r.name == "Eyelashes" || r.name == "Eyes" ? ShadowCastingMode.Off : ShadowCastingMode.On;
                r.lightProbeUsage = LightProbeUsage.BlendProbes;
                r.reflectionProbeUsage = ReflectionProbeUsage.BlendProbes;
                r.updateWhenOffscreen = false;
                r.skinnedMotionVectors = false;
                set++;
            }

            float h = Measure(inst);
            float s = h > 0.1f ? Height / h : 1f;
            inst.transform.localScale = Vector3.one * s;

            float check = Measure(inst);
            var drv = root.AddComponent<TSF_CharacterAnimator>();
            var so = new SerializedObject(drv);
            so.FindProperty("animator").objectReferenceValue = anim;
            so.ApplyModifiedPropertiesWithoutUndo();

            var prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            Object.DestroyImmediate(root);
            Debug.Log($"[TSF H1] Elias built: {set} skinned meshes with realistic materials, imported height {h:0.00} m → scaled ×{s:0.000}, now {check:0.00} m.");
            return prefab;
        }

        [MenuItem("TSF/H1/Build Elias Character")]
        public static void Build()
        {
            if (EditorApplication.isPlaying) { Debug.LogWarning("[TSF H1] Stop Play mode first."); return; }
            ConfigureTextures();
            Avatar avatar = ConfigureModel();
            if (avatar == null) return;
            var clips = ConfigureClips(avatar);
            var mats = BuildMaterials();
            var ac = BuildController(clips);
            BuildPrefab(avatar, ac, mats);
            AssetDatabase.SaveAssets();
            Debug.Log($"[TSF H1] Animator: {clips.Count}/{Clips.Length} clips ({string.Join(", ", clips.Keys)}). Prefab: {PrefabPath}");
        }

        // ------------------------------------------------------------------ review sheet (renders poses to <project>/Review/elias_sheet.png)

        [MenuItem("TSF/H1/Capture Elias Review Sheet")]
        public static void Capture()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (prefab == null) { Debug.LogError("[TSF H1] Build Elias first."); return; }
            var clips = new Dictionary<string, AnimationClip>();
            foreach (string n in Clips)
            {
                var a = AssetDatabase.LoadAllAssetsAtPath(Dir + "Remy@" + n + ".fbx").OfType<AnimationClip>().FirstOrDefault(x => !x.name.StartsWith("__preview__"));
                if (a != null) clips[n] = a;
            }

            Scene scene = EditorSceneManager.NewPreviewScene();
            var objs = new List<GameObject>();
            GameObject Add(GameObject g) { SceneManager.MoveGameObjectToScene(g, scene); objs.Add(g); return g; }

            var elias = Add((GameObject)Object.Instantiate(prefab));
            var anim = elias.GetComponentInChildren<Animator>();
            anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;   // the review scene is never "on screen" for culling
            anim.Rebind();
            Transform head = anim.GetBoneTransform(HumanBodyBones.Head);
            Vector3 restHead = head != null ? head.position : Vector3.zero;
            var report = new System.Text.StringBuilder();

            var floor = Add(GameObject.CreatePrimitive(PrimitiveType.Plane));
            floor.transform.localScale = Vector3.one * 2f;
            var fm = new Material(Shader.Find("Universal Render Pipeline/Lit")); fm.SetColor("_BaseColor", new Color(0.32f, 0.32f, 0.33f)); fm.SetFloat("_Smoothness", 0.2f);
            floor.GetComponent<Renderer>().sharedMaterial = fm;
            Light L(string n, Vector3 euler, float i, Color c, bool shadows)
            {
                var g = Add(new GameObject(n)); g.transform.rotation = Quaternion.Euler(euler);
                var l = g.AddComponent<Light>(); l.type = LightType.Directional; l.intensity = i; l.color = c;
                l.shadows = shadows ? LightShadows.Soft : LightShadows.None; return l;
            }
            L("key", new Vector3(35f, 150f, 0f), 1.6f, new Color(1f, 0.95f, 0.88f), true);
            L("fill", new Vector3(20f, -60f, 0f), 0.55f, new Color(0.75f, 0.82f, 1f), false);
            L("rim", new Vector3(25f, 20f, 0f), 0.9f, Color.white, false);

            var camGo = Add(new GameObject("cam"));
            var cam = camGo.AddComponent<Camera>();
            cam.scene = scene; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.18f, 0.19f, 0.21f);
            cam.nearClipPlane = 0.02f; cam.farClipPlane = 50f;

            // label, clip, normalized time, camera yaw (0 = front), distance, focus height, fov
            var shots = new (string label, string clip, float t, float yaw, float dist, float focus, float fov)[]
            {
                ("rest", null, 0f, 0f, 3.4f, 0.95f, 35f),
                ("idle", "Idle", 0.3f, 35f, 3.4f, 0.95f, 35f),
                ("walk", "Walking", 0.25f, 90f, 3.4f, 0.95f, 35f),
                ("run", "Running", 0.25f, 90f, 3.4f, 0.95f, 35f),
                ("back", "Walking Backwards", 0.3f, 40f, 3.4f, 0.95f, 35f),
                ("strafeL", "Left Strafe Walking", 0.3f, 0f, 3.4f, 0.95f, 35f),
                ("crouch", "Crouch Idle", 0.3f, 40f, 3.4f, 0.7f, 35f),
                ("crouchWalk", "Crouched Walking", 0.25f, 90f, 3.4f, 0.7f, 35f),
                ("face", "Idle", 0.3f, 20f, 0.9f, 1.62f, 30f),
                ("hair", "Idle", 0.3f, 160f, 0.9f, 1.62f, 30f),
                ("behind", "Idle", 0.3f, 180f, 3.4f, 0.95f, 35f),
                ("run3q", "Running", 0.7f, 45f, 3.4f, 0.95f, 35f),
            };
            const int W = 480, H = 600, Cols = 4, Rows = 3;
            var sheet = new Texture2D(W * Cols, H * Rows, TextureFormat.RGB24, false);
            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            for (int i = 0; i < shots.Length; i++)
            {
                var s = shots[i];
                PlayableGraph graph = default;
                if (s.clip != null && clips.TryGetValue(s.clip, out var clip))
                {
                    anim.Rebind();
                    graph = PlayableGraph.Create("elias_review");
                    graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
                    var output = AnimationPlayableOutput.Create(graph, "out", anim);
                    var cp = AnimationClipPlayable.Create(graph, clip);
                    cp.SetApplyFootIK(true);
                    output.SetSourcePlayable(cp);
                    graph.Play();
                    cp.SetTime(clip.length * s.t);
                    graph.Evaluate(0f);
                    if (head != null) report.Append($"{s.label} {Vector3.Distance(head.position, restHead) * 100f:0}cm  ");
                }
                else if (anim != null) { anim.Rebind(); }
                // Unity skins once per editor frame, so bake this pose into plain meshes for the render
                var baked = new List<GameObject>();
                foreach (var smr in elias.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    if (smr.sharedMesh == null) continue;
                    var mesh = SkinToWorld(smr);   // world space
                    var bg = new GameObject("baked_" + smr.name);
                    SceneManager.MoveGameObjectToScene(bg, scene);
                    bg.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var mr = bg.AddComponent<MeshRenderer>(); mr.sharedMaterials = smr.sharedMaterials; mr.shadowCastingMode = smr.shadowCastingMode;
                    baked.Add(bg);
                }
                foreach (var smr in elias.GetComponentsInChildren<SkinnedMeshRenderer>(true)) smr.enabled = false;
                Vector3 focus = new Vector3(0f, s.focus, 0f);
                camGo.transform.position = focus + Quaternion.Euler(0f, s.yaw, 0f) * new Vector3(0f, 0.12f * s.dist, s.dist);
                camGo.transform.LookAt(focus);
                cam.fieldOfView = s.fov;
                cam.targetTexture = rt; cam.Render();
                RenderTexture.active = rt;
                sheet.ReadPixels(new Rect(0, 0, W, H), (i % Cols) * W, (Rows - 1 - i / Cols) * H);
                RenderTexture.active = null; cam.targetTexture = null;
                if (graph.IsValid()) graph.Destroy();
                foreach (var bg in baked) { Object.DestroyImmediate(bg.GetComponent<MeshFilter>().sharedMesh); Object.DestroyImmediate(bg); }
                foreach (var smr in elias.GetComponentsInChildren<SkinnedMeshRenderer>(true)) smr.enabled = true;
            }
            sheet.Apply();
            string outDir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Review");
            Directory.CreateDirectory(outDir);
            File.WriteAllBytes(Path.Combine(outDir, "elias_sheet.png"), sheet.EncodeToPNG());
            foreach (var g in objs) if (g != null) Object.DestroyImmediate(g);
            EditorSceneManager.ClosePreviewScene(scene);
            Object.DestroyImmediate(rt); Object.DestroyImmediate(sheet); Object.DestroyImmediate(fm);
            Debug.Log("[TSF H1] Head moved from the rest pose: " + report);
            Debug.Log("[TSF H1] Review sheet: " + Path.Combine(outDir, "elias_sheet.png") + "  (rest, idle, walk, run, back, strafe L, crouch, crouch walk, face, hair, behind, run 3/4)");
        }
    }
}
