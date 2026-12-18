using System.Collections.Generic;
using TSF.Gameplay;
using TSF.Interaction;
using TSF.Player;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace TSF.Editor
{
    /// <summary>
    /// F2 — stealth tools. Adds TSF_Hiding, TSF_ThrowHand and TSF_RadioDetector to the player; hiding spots under every
    /// desk/table in the station and in the storage shed; bottles and cans on furniture in each room and around the
    /// station outside.
    /// </summary>
    public static class TSF_F2_StealthBuilder
    {
        private const string Audio = "Assets/Audio/Stealth/";
        private const string ThrowModel = "Assets/Art/Models/Environment/TSF_Throwables.fbx";
        private const string Mats = "Assets/Art/Materials/";
        private static readonly string[] NotFurniture = { "_NC", "Clutter", "Papers", "Items", "Lamp", "Side", "Tools", "Chair", "Light" };

        private static AudioClip Clip(string path)
        {
            var c = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
            if (c == null) Debug.LogError("[TSF F2] Missing sound: " + path);
            return c;
        }

        public static void AddToOpenScene()
        {
            if (!AddPlayerParts()) return;

            GameObject old = GameObject.Find("TSF_Stealth");
            if (old != null) Object.DestroyImmediate(old);
            var root = new GameObject("TSF_Stealth");
            int layer = LayerMask.NameToLayer("Interactable");

            // floors (to know which room a desk is in)
            var floors = new List<Bounds>();
            foreach (Renderer r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude))
                if (r.name.StartsWith("TSF_Int_Floor_")) floors.Add(r.bounds);

            // hiding spots under desks and tables
            int spots = 0;
            var used = new List<Vector3>();
            foreach (Renderer r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude))
            {
                string n = r.name;
                if (!(n.Contains("Desk") || n.Contains("Table") || n.Contains("Workbench"))) continue;
                bool skip = false;
                foreach (string k in NotFurniture) if (n.Contains(k)) { skip = true; break; }
                if (skip) continue;
                Bounds b = r.bounds;
                if (b.size.y < 0.6f || b.size.y > 1.15f || Mathf.Max(b.size.x, b.size.z) < 0.9f) continue;
                Vector3 c = b.center;
                bool near = false;
                foreach (Vector3 u in used) if ((u - c).sqrMagnitude < 1f) near = true;
                if (near) continue;
                used.Add(c);
                Vector3 roomCenter = c;
                foreach (Bounds f in floors) if (f.min.x <= c.x && c.x <= f.max.x && f.min.z <= c.z && c.z <= f.max.z) roomCenter = f.center;
                Vector3 outDir = roomCenter - c; outDir.y = 0f;
                if (outDir.sqrMagnitude < 0.01f) outDir = Vector3.back;
                float yaw = Mathf.Atan2(outDir.x, outDir.z) * Mathf.Rad2Deg;
                MakeSpot(root, layer, "TSF_HideSpot_" + n, b, new Vector3(c.x, b.min.y + 0.42f, c.z), yaw, n.Contains("Table") ? "Hide under the table" : "Hide under the desk", false);
                spots++;
            }
            // the storage shed
            GameObject shed = GameObject.Find("TSF_StorageShed_Structure");
            if (shed != null && shed.GetComponent<Renderer>() != null)
            {
                Bounds b = shed.GetComponent<Renderer>().bounds;
                Vector3 toStation = new Vector3(0f, 0f, -6f) - b.center; toStation.y = 0f;
                float yaw = Mathf.Atan2(toStation.x, toStation.z) * Mathf.Rad2Deg;
                MakeSpot(root, layer, "TSF_HideSpot_Shed", b, new Vector3(b.center.x, b.min.y + 1.05f, b.center.z), yaw, "Hide in the shed", true);
                spots++;
            }

            // throwables: two per room, a few outside
            int items = 0;
            Mesh bottle = null, can = null;
            foreach (Object a in AssetDatabase.LoadAllAssetsAtPath(ThrowModel))
            {
                if (a is Mesh m && m.name.Contains("Bottle")) bottle = m;
                if (a is Mesh m2 && m2.name.Contains("Can")) can = m2;
            }
            if (bottle == null || can == null) Debug.LogError("[TSF F2] Throwable meshes not found in " + ThrowModel);
            Material glass = AssetDatabase.LoadAssetAtPath<Material>(Mats + "TSF_Mat_Glass_Dark.mat");
            Material steel = AssetDatabase.LoadAssetAtPath<Material>(Mats + "TSF_Mat_Metal_DarkSteel.mat");
            Material rust = AssetDatabase.LoadAssetAtPath<Material>(Mats + "TSF_Mat_Metal_Rusted.mat");
            AudioClip shatter = Clip(Audio + "TSF_SFX_BottleShatter.wav"), clatter = Clip(Audio + "TSF_SFX_CanClatter.wav");
            int mask = ~((1 << layer) | (1 << 2));
            Physics.SyncTransforms();
            int k2 = 0;
            foreach (Bounds f in floors)
            {
                Vector3 e = f.extents;
                foreach (Vector3 o in new[] { new Vector3(0.3f * e.x, 0f, -0.25f * e.z), new Vector3(-0.35f * e.x, 0f, 0.3f * e.z) })
                {
                    Vector3 from = new Vector3(f.center.x + o.x, f.max.y + 1.9f, f.center.z + o.z);
                    if (!Physics.Raycast(from, Vector3.down, out RaycastHit hit, 3f, mask, QueryTriggerInteraction.Ignore) || hit.normal.y < 0.85f) continue;
                    bool isBottle = (k2++ % 2) == 0;
                    MakeThrowable(root, layer, isBottle, hit.point, isBottle ? bottle : can, isBottle ? new[] { glass, steel } : new[] { steel, rust }, isBottle ? shatter : clatter);
                    items++;
                }
            }
            foreach (Vector2 p in new[] { new Vector2(2.6f, 2.4f), new Vector2(-12.6f, 4.6f), new Vector2(12.0f, -2.6f), new Vector2(-3.8f, 9.6f) })
            {
                if (!Physics.Raycast(new Vector3(p.x, 40f, p.y), Vector3.down, out RaycastHit hit, 80f, mask, QueryTriggerInteraction.Ignore)) continue;
                bool isBottle = (k2++ % 2) == 0;
                MakeThrowable(root, layer, isBottle, hit.point, isBottle ? bottle : can, isBottle ? new[] { glass, steel } : new[] { steel, rust }, isBottle ? shatter : clatter);
                items++;
            }
            Debug.Log("[TSF F2] Stealth: " + spots + " hiding spots, " + items + " throwables, hiding/throwing/radio detector on the player.");
        }

        /// <summary>Hiding, the throwing hand and the radio detector on the player (scene-independent: Chapter 2 uses it too).</summary>
        public static bool AddPlayerParts()
        {
            var motor = Object.FindAnyObjectByType<TSF_PlayerMotor>();
            var look = Object.FindAnyObjectByType<TSF_PlayerLook>();
            var ray = Object.FindAnyObjectByType<TSF_InteractionRaycaster>();
            var cursor = Object.FindAnyObjectByType<TSF_CursorLock>();
            var hud = Object.FindAnyObjectByType<TSF_GameHud>();
            if (motor == null || look == null) { Debug.LogError("[TSF F2] Player not found."); return false; }
            GameObject player = motor.gameObject;
            var hiding = player.GetComponent<TSF_Hiding>();
            if (hiding == null) hiding = player.AddComponent<TSF_Hiding>();
            hiding.Configure(motor, look, ray, Clip(Audio + "TSF_SFX_Breath.wav"), Clip(Audio + "TSF_SFX_BreathRelease.wav"),
                Clip(Audio + "TSF_SFX_Gasp.wav"), Clip("Assets/Audio/Escape/TSF_SFX_Heartbeat.wav"));
            var hand = player.GetComponent<TSF_ThrowHand>();
            if (hand == null) hand = player.AddComponent<TSF_ThrowHand>();
            hand.Configure(look, cursor, hud, Clip(Audio + "TSF_SFX_Throw.wav"), Clip(Audio + "TSF_SFX_Pickup.wav"));
            var radio = player.GetComponent<TSF_RadioDetector>();
            if (radio == null) radio = player.AddComponent<TSF_RadioDetector>();
            radio.Configure(Clip(Audio + "TSF_SFX_RadioInterference.wav"), hud);
            EditorUtility.SetDirty(hiding); EditorUtility.SetDirty(hand); EditorUtility.SetDirty(radio);

            return true;
        }

        public static void MakeSpot(GameObject root, int layer, string name, Bounds b, Vector3 eye, float yaw, string label, bool slats)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root.transform, false);
            go.transform.position = b.center;
            if (layer >= 0) go.layer = layer;
            var box = go.AddComponent<BoxCollider>();
            box.size = b.size * 1.04f;
            var spot = go.AddComponent<TSF_HidingSpot>();
            spot.Configure(eye, yaw, label, slats);
        }

        public static void MakeThrowable(GameObject root, int layer, bool bottle, Vector3 at, Mesh mesh, Material[] mats, AudioClip impact)
        {
            var go = new GameObject(bottle ? "TSF_Throwable_Bottle" : "TSF_Throwable_Can");
            go.transform.SetParent(root.transform, false);
            go.transform.position = at + Vector3.up * 0.005f;
            go.transform.rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
            if (layer >= 0) go.layer = layer;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterials = mats;
            var cap = go.AddComponent<CapsuleCollider>();
            cap.direction = 1;
            cap.radius = bottle ? 0.042f : 0.037f;
            cap.height = bottle ? 0.28f : 0.125f;
            cap.center = new Vector3(0f, cap.height * 0.5f, 0f);
            var rb = go.AddComponent<Rigidbody>();
            rb.mass = bottle ? 0.45f : 0.2f;
            rb.isKinematic = true;
            var t = go.AddComponent<TSF_Throwable>();
            t.Configure(bottle ? TSF_Throwable.Kind.Bottle : TSF_Throwable.Kind.Can, impact);
        }

        [MenuItem("TSF/F2/Apply Stealth Tools To Open Scene")]
        public static void ApplyToOpenScene()
        {
            if (EditorApplication.isPlaying) { Debug.LogWarning("[TSF F2] Stop Play mode first."); return; }
            AddToOpenScene();
            var scene = EditorSceneManager.GetActiveScene();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }
    }
}
