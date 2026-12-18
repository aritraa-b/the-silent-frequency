using System.Collections.Generic;
using TSF.Doors;
using TSF.Gameplay;
using TSF.Listener;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;

namespace TSF.Editor
{
    /// <summary>
    /// Adds the Listener to the scene being built: bakes a NavMesh, creates a placeholder body (a tall dark figure
    /// until the Blender model arrives), a NavMeshAgent, the brain and its patrol route, and the game-over screen.
    /// Called by the U3a scene builder; it does not open or save scenes itself.
    /// </summary>
    public static class TSF_U5a_ListenerBuilder
    {
        private const string DataFolder = "Assets/Data/Listener";
        private const string NavMeshPath = DataFolder + "/TSF_NavMesh.asset";
        private const string ArtFolder = "Assets/Art/Listener";
        private const string MaterialPath = ArtFolder + "/TSF_Mat_Listener_Placeholder.mat";

        // Ground positions (x, z) near the station and the tower: the route the Listener walks. They are snapped
        // to the NavMesh; any that fall off the walkable ground are skipped with a warning.
        private static readonly Vector2[] PatrolXZ =
        {
            new Vector2(-9f, -6f), new Vector2(-9f, -14f), new Vector2(0f, -14f), new Vector2(9f, -13f),
            new Vector2(10f, -5f), new Vector2(7f, -1f), new Vector2(-7f, -1f), new Vector2(0f, -6f), new Vector2(-3f, -9f),
        };

        private const string RiggedPath = "Assets/Art/Models/Listener/TSF_Listener_Rigged.fbx";
        private const string ListenerAudio = "Assets/Audio/Listener";

        /// <summary>Legacy animation; one clip per Blender action, named without the "Listener_Rig|" prefix.</summary>
        private static void ConfigureRiggedImport()
        {
            var importer = AssetImporter.GetAtPath(RiggedPath) as ModelImporter;
            if (importer == null) return;
            bool changed = importer.animationType != ModelImporterAnimationType.Legacy || !importer.importAnimation;
            importer.animationType = ModelImporterAnimationType.Legacy;
            importer.importAnimation = true;
            if (changed) importer.SaveAndReimport();
            ModelImporterClipAnimation[] clips = importer.defaultClipAnimations;
            bool rename = importer.clipAnimations == null || importer.clipAnimations.Length != clips.Length;
            foreach (ModelImporterClipAnimation c in clips)
            {
                string name = c.takeName.Contains("|") ? c.takeName.Substring(c.takeName.LastIndexOf('|') + 1) : c.takeName;
                bool loop = name != "Scream";
                c.name = name; c.loopTime = loop; c.wrapMode = loop ? WrapMode.Loop : WrapMode.ClampForever;
            }
            if (!rename) for (int i = 0; i < clips.Length; i++) if (importer.clipAnimations[i].name != clips[i].name) rename = true;
            if (rename) { importer.clipAnimations = clips; importer.SaveAndReimport(); }
        }

        private static readonly Vector2 SpawnXZ = new Vector2(-13f, -8f);

        public static void AddToOpenScene()
        {
            BakeNavMesh();

            GameObject systems = GameObject.Find("TSF_GameSystems");
            if (systems == null)
            {
                Debug.LogError("[TSF U5a] TSF_GameSystems not found (the Listener was not added).");
                return;
            }

            TSF_GameOverScreen gameOver = systems.GetComponent<TSF_GameOverScreen>();
            if (gameOver == null) gameOver = systems.AddComponent<TSF_GameOverScreen>();
            EditorUtility.SetDirty(gameOver);

            GameObject listener = GameObject.Find("TSF_Listener");
            if (listener != null) Object.DestroyImmediate(listener);
            listener = new GameObject("TSF_Listener");

            Physics.SyncTransforms();
            Vector3 spawn;
            if (!TrySnap(SpawnXZ, out spawn))
            {
                Debug.LogError("[TSF U5a] Could not place the Listener on the NavMesh near " + SpawnXZ);
                spawn = new Vector3(SpawnXZ.x, 0f, SpawnXZ.y);
            }
            listener.transform.position = spawn;

            // Visual: Blender model if present, otherwise the placeholder capsule.
            ConfigureRiggedImport();
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(RiggedPath);
            bool rigged = model != null;
            if (model == null) model = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/Models/Listener/TSF_Listener.fbx");
            GameObject visual = null;
            if (model != null)
            {
                GameObject body = (GameObject)PrefabUtility.InstantiatePrefab(model);
                PrefabUtility.UnpackPrefabInstance(body, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                visual = body;
                body.name = "Visual_Listener";
                body.transform.SetParent(listener.transform, false);
                body.transform.localPosition = Vector3.zero;
                body.transform.localRotation = Quaternion.identity;
                foreach (var c in body.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
                foreach (var r in body.GetComponentsInChildren<Renderer>())
                {
                    if (r is SkinnedMeshRenderer sk) sk.updateWhenOffscreen = true;
                    var mats = r.sharedMaterials;
                    for (int i = 0; i < mats.Length; i++)
                        if (mats[i] != null) { mats[i].SetFloat("_Smoothness", 0.25f); }
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                }
            }
            else
            {
                GameObject body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                body.name = "Visual_Placeholder";
                Object.DestroyImmediate(body.GetComponent<Collider>());
                body.transform.SetParent(listener.transform, false);
                body.transform.localPosition = new Vector3(0f, 1.2f, 0f);
                body.transform.localScale = new Vector3(0.7f, 1.2f, 0.7f);
                body.GetComponent<MeshRenderer>().sharedMaterial = EnsurePlaceholderMaterial();
            }

            var agent = listener.AddComponent<NavMeshAgent>();
            agent.radius = 0.4f;
            agent.height = 2.4f;
            agent.baseOffset = 0f;

            var points = new List<Vector3>();
            foreach (Vector2 xz in PatrolXZ)
            {
                if (TrySnap(xz, out Vector3 p)) points.Add(p);
                else Debug.LogWarning("[TSF U5a] Patrol point off the NavMesh, skipped: " + xz);
            }

            var brain = listener.AddComponent<TSF_ListenerBrain>();
            var ending = Object.FindAnyObjectByType<TSF_EndingSequence>();
            brain.Configure(points.ToArray(), gameOver, ending);

            if (rigged && visual != null)
            {
                var animator = visual.GetComponent<Animator>();
                if (animator != null) Object.DestroyImmediate(animator);
                var animation = visual.GetComponent<Animation>();
                if (animation == null) animation = visual.AddComponent<Animation>();
                foreach (Object asset in AssetDatabase.LoadAllAssetsAtPath(RiggedPath))
                    if (asset is AnimationClip clip && !clip.name.StartsWith("__preview") && animation.GetClip(clip.name) == null)
                        animation.AddClip(clip, clip.name);
                animation.playAutomatically = false;
                if (animation.GetClipCount() < 5) Debug.LogError("[TSF U5g] Expected 5 Listener animations, found " + animation.GetClipCount() + ".");

                var steps = new List<AudioClip>();
                for (int i = 1; i <= 6; i++)
                {
                    var c = AssetDatabase.LoadAssetAtPath<AudioClip>(ListenerAudio + "/TSF_Listener_Step_" + i + ".wav");
                    if (c != null) steps.Add(c);
                }
                var anim = listener.AddComponent<TSF_ListenerAnimator>();
                anim.Configure(animation, brain, listener.GetComponent<NavMeshAgent>(), steps.ToArray(),
                    AssetDatabase.LoadAssetAtPath<AudioClip>(ListenerAudio + "/TSF_Listener_Breath_Calm.wav"),
                    AssetDatabase.LoadAssetAtPath<AudioClip>(ListenerAudio + "/TSF_Listener_Breath_Hunt.wav"));
                EditorUtility.SetDirty(anim);
                Debug.Log("[TSF U5g] Listener rigged: " + animation.GetClipCount() + " animations, " + steps.Count + " footstep sounds.");
            }
            brain.SetVoices(
                AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/Listener/TSF_Listener_Chase.mp3"),
                AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/Listener/TSF_Listener_Patrol.mp3"));
            EditorUtility.SetDirty(brain);

            Debug.Log("[TSF U5a] Listener added at " + spawn + " with " + points.Count + " patrol points.");
        }

        public static void BakeNavMesh()
        {
            GameObject navGo = GameObject.Find("TSF_NavMeshSurface");
            if (navGo == null) navGo = new GameObject("TSF_NavMeshSurface");
            NavMeshSurface surface = navGo.GetComponent<NavMeshSurface>();
            if (surface == null) surface = navGo.AddComponent<NavMeshSurface>();

            surface.collectObjects = CollectObjects.All;
            surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
            surface.layerMask = LayersExcluding("Player", "Interactable", "Ignore Raycast", "UI");

            // The Listener walks through doorways: doors are left out of the bake.
            foreach (TSF_Door door in Object.FindObjectsByType<TSF_Door>(FindObjectsInactive.Include))
            {
                var modifier = door.GetComponent<NavMeshModifier>();
                if (modifier == null) modifier = door.gameObject.AddComponent<NavMeshModifier>();
                modifier.ignoreFromBuild = true;

                // Closed doors block it at runtime; it cannot open them.
                BoxCollider leaf = door.GetComponentInChildren<BoxCollider>(true);
                if (leaf != null)
                {
                    var obstacle = leaf.GetComponent<NavMeshObstacle>();
                    if (obstacle == null) obstacle = leaf.gameObject.AddComponent<NavMeshObstacle>();
                    obstacle.shape = NavMeshObstacleShape.Box;
                    obstacle.center = leaf.center;
                    obstacle.size = new Vector3(Mathf.Max(leaf.size.x, 0.2f), leaf.size.y, Mathf.Max(leaf.size.z, 0.2f));
                    obstacle.carving = true;
                    obstacle.carveOnlyStationary = false;
                    obstacle.enabled = !door.IsOpen;
                    var blocker = door.GetComponent<TSF_DoorNavBlocker>();
                    if (blocker == null) blocker = door.gameObject.AddComponent<TSF_DoorNavBlocker>();
                    blocker.Configure(obstacle);
                    EditorUtility.SetDirty(blocker);
                }
            }

            Physics.SyncTransforms();
            surface.BuildNavMesh();

            if (!AssetDatabase.IsValidFolder("Assets/Data")) AssetDatabase.CreateFolder("Assets", "Data");
            if (!AssetDatabase.IsValidFolder(DataFolder)) AssetDatabase.CreateFolder("Assets/Data", "Listener");
            if (AssetDatabase.LoadAssetAtPath<NavMeshData>(NavMeshPath) != null) AssetDatabase.DeleteAsset(NavMeshPath);
            if (surface.navMeshData != null) AssetDatabase.CreateAsset(surface.navMeshData, NavMeshPath);
            EditorUtility.SetDirty(surface);

            NavMeshTriangulation tri = NavMesh.CalculateTriangulation();
            Debug.Log("[TSF U5a] NavMesh baked: " + tri.vertices.Length + " vertices, " + (tri.indices.Length / 3) + " triangles.");
            if (tri.vertices.Length == 0) Debug.LogError("[TSF U5a] The NavMesh is empty: the Listener cannot walk.");
        }

        private static LayerMask LayersExcluding(params string[] names)
        {
            int mask = ~0;
            foreach (string n in names)
            {
                int layer = LayerMask.NameToLayer(n);
                if (layer >= 0) mask &= ~(1 << layer);
            }
            return mask;
        }

        private static bool TrySnap(Vector2 xz, out Vector3 snapped)
        {
            snapped = default;
            Vector3 origin = new Vector3(xz.x, 60f, xz.y);
            Vector3 ground = new Vector3(xz.x, 0f, xz.y);
            if (Physics.Raycast(origin, Vector3.down, out RaycastHit hit, 120f, ~0, QueryTriggerInteraction.Ignore)) ground = hit.point;

            if (!NavMesh.SamplePosition(ground, out NavMeshHit nav, 6f, NavMesh.AllAreas)) return false;
            snapped = nav.position;
            return true;
        }

        private static Material EnsurePlaceholderMaterial()
        {
            if (!AssetDatabase.IsValidFolder(ArtFolder)) AssetDatabase.CreateFolder("Assets/Art", "Listener");
            var existing = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if (existing != null) return existing;

            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            var mat = new Material(shader != null ? shader : Shader.Find("Standard"));
            mat.name = "TSF_Mat_Listener_Placeholder";
            mat.SetColor("_BaseColor", new Color(0.07f, 0.06f, 0.06f, 1f));
            mat.SetFloat("_Smoothness", 0.15f);
            AssetDatabase.CreateAsset(mat, MaterialPath);
            return mat;
        }
    }
}
