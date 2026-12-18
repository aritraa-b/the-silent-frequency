using System.IO;
using TSF.Listener;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;

namespace TSF.Editor
{
    /// <summary>
    /// Chapter 2, step 5c: the two Watchers. One stands in the town square in front of the church, one among the
    /// shelves of the hardware store (where the first beacon is). Both face the way the player comes. Uses the Mixamo
    /// model in Assets/Art/Characters/Watcher/Mixamo (Watcher.fbx with skin = idle, Watcher@Walk, Watcher@Run; the catch
    /// borrows the Drowned's attack clip), otherwise the stand-in body. Needs the Chapter 2 NavMesh (baked earlier).
    /// </summary>
    public static class TSF_C2_WatcherBuilder
    {
        public const string ModelFolder = "Assets/Art/Characters/Watcher/Mixamo";

        public static void AddToOpenScene()
        {
            if (AssetDatabase.IsValidFolder(ModelFolder)) TSF_C2_DrownedBuilder.ImportLegacyFolder(ModelFolder, "Idle");

            var old = GameObject.Find("TSF_C2_Watchers");
            if (old != null) Object.DestroyImmediate(old);
            var root = new GameObject("TSF_C2_Watchers");

            GameObject facing = GameObject.Find("MARK_Ex_FrontDoor");
            AudioClip gasp = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/Stealth/TSF_SFX_Gasp.wav");
            int placed = 0;
            foreach (string marker in new[] { "MARK_Church", "MARK_Beacon1_Hardware" })
            {
                GameObject m = GameObject.Find(marker);
                if (m == null) continue;
                Vector3 target = m.transform.position;
                if (marker == "MARK_Church")
                {
                    // out in the square, a few metres in front of the church door, towards the street
                    Vector3 toStreet = facing != null ? facing.transform.position - target : Vector3.back;
                    toStreet.y = 0f;
                    target += toStreet.normalized * 6f;
                }
                if (!NavMesh.SamplePosition(target, out NavMeshHit hit, 4f, NavMesh.AllAreas)) { Debug.LogWarning("[TSF C2] No NavMesh near " + marker); continue; }
                Vector3 look = facing != null ? facing.transform.position - hit.position : Vector3.back;
                look.y = 0f;
                float yaw = Quaternion.LookRotation(look.sqrMagnitude > 0.01f ? look.normalized : Vector3.back).eulerAngles.y;
                Make(root.transform, "Watcher_" + (placed + 1), hit.position, yaw, gasp);
                placed++;
            }
            // testing shortcut F8: Main Street, a little south of the square, looking at it
            var jumps = Object.FindAnyObjectByType<TSF_DevJump>();
            GameObject church = GameObject.Find("MARK_Church");
            if (jumps != null && church != null && facing != null)
            {
                Vector3 dir = facing.transform.position - church.transform.position; dir.y = 0f; dir.Normalize();
                var j = new GameObject("Jump_ChurchSquare").transform;
                j.SetParent(jumps.transform, false);
                Vector3 p = church.transform.position + dir * 40f;
                if (NavMesh.SamplePosition(p, out NavMeshHit h, 6f, NavMesh.AllAreas)) p = h.position;
                j.SetPositionAndRotation(p, Quaternion.LookRotation(-dir));
                jumps.AddPoint(j); EditorUtility.SetDirty(jumps);
            }
            Debug.Log("[TSF C2] Watchers placed: " + placed + ", model: " + (File.Exists(ModelFolder + "/Watcher.fbx") ? "Mixamo" : "stand-in") + ".");
        }

        private static void Make(Transform parent, string name, Vector3 post, float yaw, AudioClip gasp)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(post, Quaternion.Euler(0f, yaw, 0f));

            var agent = go.AddComponent<NavMeshAgent>();
            agent.radius = 0.35f; agent.height = 2.0f; agent.speed = 3f; agent.acceleration = 40f;     // starts and stops instantly
            agent.angularSpeed = 720f; agent.stoppingDistance = 0.2f; agent.autoBraking = false;
            agent.obstacleAvoidanceType = ObstacleAvoidanceType.LowQualityObstacleAvoidance;

            var watcher = go.AddComponent<TSF_Watcher>();
            watcher.Configure(post, yaw, gasp);

            Animation anim = null; Transform standIn = null;
            string modelPath = ModelFolder + "/Watcher.fbx";
            GameObject model = File.Exists(modelPath) ? AssetDatabase.LoadAssetAtPath<GameObject>(modelPath) : null;
            if (model != null)
            {
                var body = (GameObject)PrefabUtility.InstantiatePrefab(model);
                PrefabUtility.UnpackPrefabInstance(body, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                body.name = "Body"; body.transform.SetParent(go.transform, false);
                anim = body.GetComponent<Animation>();
                if (anim == null) anim = body.AddComponent<Animation>();
                TSF_C2_DrownedBuilder.AddClip(anim, modelPath, "Idle");
                TSF_C2_DrownedBuilder.AddClip(anim, ModelFolder + "/Watcher@Walk.fbx", "Walk");
                TSF_C2_DrownedBuilder.AddClip(anim, ModelFolder + "/Watcher@Run.fbx", "Run");
                TSF_C2_DrownedBuilder.AddClip(anim, TSF_C2_DrownedBuilder.ModelFolder + "/Drowned@Attack.fbx", "Attack");
                anim.clip = anim.GetClip("Idle");
                foreach (Renderer r in body.GetComponentsInChildren<Renderer>())
                {
                    Material[] mats = r.sharedMaterials;
                    for (int i = 0; i < mats.Length; i++)
                        mats[i] = TSF_C2_DrownedBuilder.WetMaterial(mats[i], "Watcher", "Assets/Art/Characters/Watcher/Materials", new Color(0.82f, 0.84f, 0.88f));
                    r.sharedMaterials = mats;
                }
            }
            else standIn = TSF_C2_DrownedBuilder.StandIn(go.transform, TSF_C2_DrownedBuilder.StandInMaterial());

            var animator = go.AddComponent<TSF_CreatureAnimator>();
            animator.Configure(anim, standIn, watcher, new AudioClip[0], null, null, null, null, 1.3f, 3.6f);
            animator.ConfigureLocomotion(1f, 2.4f, 0.8f, 1.3f);
            EditorUtility.SetDirty(watcher); EditorUtility.SetDirty(animator);
        }
    }
}
