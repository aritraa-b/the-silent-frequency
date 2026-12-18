using System.Collections.Generic;
using System.Linq;
using TSF.Gameplay;
using TSF.Listener;
using TSF.Player;
using TSF.Radio;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;

namespace TSF.Editor
{
    public static partial class TSF_C3_Builder
    {
        private static T GetOrAdd<T>(GameObject go) where T : Component { T c = go.GetComponent<T>(); return c != null ? c : go.AddComponent<T>(); }
        private static int InteractLayer => LayerMask.NameToLayer("Interactable");

        /// <summary>Lights each breaker brings up (index 0–2) and the emergency lamps it puts out.</summary>
        private static readonly List<Light>[] WorkLights = { new List<Light>(), new List<Light>(), new List<Light>() };
        private static readonly List<Light>[] RedLights = { new List<Light>(), new List<Light>(), new List<Light>() };

        private static Bounds Rb(string name)
        {
            var g = GameObject.Find(name);
            var r = g != null ? g.GetComponent<Renderer>() : null;
            if (r == null) { Debug.LogWarning("[TSF C3] Missing piece " + name); return new Bounds(); }
            return r.bounds;
        }

        private static Vector3 FloorAt(Vector3 p, float above = 1.5f, float depth = 6f)
        {
            if (Physics.Raycast(p + Vector3.up * above, Vector3.down, out RaycastHit hit, depth, ~0, QueryTriggerInteraction.Ignore)) return hit.point;
            return p;
        }

        private static GameObject Box(Transform parent, string name, Vector3 pos, Vector3 size, Material m, bool collider = true, Quaternion? rot = null)
        {
            var g = GameObject.CreatePrimitive(PrimitiveType.Cube);
            g.name = name; g.transform.SetParent(parent, false);
            g.transform.SetPositionAndRotation(pos, rot ?? Quaternion.identity); g.transform.localScale = size;
            g.GetComponent<MeshRenderer>().sharedMaterial = m;
            if (!collider) Object.DestroyImmediate(g.GetComponent<Collider>());
            return g;
        }

        private static Light PointLight(Transform parent, string name, Vector3 pos, Color c, float intensity, float range, bool shadows = false)
        {
            var l = new GameObject(name).AddComponent<Light>();
            l.transform.SetParent(parent, false); l.transform.position = pos;
            l.type = LightType.Point; l.color = c; l.intensity = intensity; l.range = range;
            l.shadows = shadows ? LightShadows.Soft : LightShadows.None;
            return l;
        }

        // =========================================================================================== systems

        private static void Systems()
        {
            var motor = Object.FindAnyObjectByType<TSF_PlayerMotor>();
            var look = motor != null ? motor.GetComponent<TSF_PlayerLook>() : null;
            if (motor == null || look == null || look.CameraTransform == null) { Debug.LogError("[TSF C3] Player not found."); return; }

            var systems = new GameObject("TSF_GameSystems");
            var hud = GetOrAdd<TSF_GameHud>(systems);
            GetOrAdd<TSF_Inventory>(systems);
            GetOrAdd<TSF_ClueLog>(systems);
            var receiver = systems.GetComponent<TSF_RadioReceiver>();
            if (receiver != null)
            {
                var so = new SerializedObject(receiver);
                so.FindProperty("showDebugReadout").boolValue = false;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
            GetOrAdd<TSF_GameOverScreen>(systems);
            GetOrAdd<TSF_PauseMenu>(systems).Configure(null, 3);
            const string Fonts = "Assets/Art/Fonts/";
            GetOrAdd<TSF_UIFonts>(systems).Configure(AssetDatabase.LoadAssetAtPath<Font>(Fonts + "Anton-Regular.ttf"),
                AssetDatabase.LoadAssetAtPath<Font>(Fonts + "AnonymousPro-Regular.ttf"),
                AssetDatabase.LoadAssetAtPath<Font>(Fonts + "AnonymousPro-Bold.ttf"),
                AssetDatabase.LoadAssetAtPath<Font>(Fonts + "FiraSans-Regular.ttf"));
            TSF_U5i_VoiceBuilder.AddToOpenScene();      // rebuilds the voice bank from TSF_VoiceLines.json (Chapter 3's lines included)

            {
                // Chapter 3's torch is stronger than the default (3.5 / 14 m): the bunker is lit only by emergency lamps
                var torch = new SerializedObject(GetOrAdd<TSF_Flashlight>(look.CameraTransform.gameObject));
                torch.FindProperty("intensity").floatValue = 5.5f; torch.FindProperty("range").floatValue = 20f;
                torch.ApplyModifiedPropertiesWithoutUndo();
            }
            GetOrAdd<TSF_C3_Battery>(look.CameraTransform.gameObject);
            TSF_H2_HybridCameraBuilder.AddToOpenScene();
            TSF_U5e_PlayerFeelBuilder.AddFootsteps(motor);
            TSF_F3a_FootstepsBuilder.AddToOpenScene();
            TSF_F2_StealthBuilder.AddPlayerParts();
            foreach (var det in Object.FindObjectsByType<TSF_RadioDetector>(FindObjectsInactive.Include)) Object.DestroyImmediate(det);

            var radio = GetOrAdd<TSF_C3_Radio>(systems);
            radio.Configure(Snd("TSF_C3_RadioStatic.wav", true), Snd("TSF_C3_RadioClick.wav"));
            EditorUtility.SetDirty(radio);

            // walk-in checkpoints
            var cps = new GameObject("TSF_C3_Checkpoints");
            (string mark, string label)[] list =
            {
                ("CHK_Gate", "Through the gate"), ("CHK_MastField", "The mast field"), ("CHK_Bunker", "The bunker"),
                ("CHK_Archive", "The Archive"), ("CHK_PumpHall", "The pump hall stairs"), ("CHK_Hall", "The transmitter hall"),
            };
            foreach (var (mark, label) in list)
            {
                Transform m = Find(mark);
                if (m == null) continue;
                var go = new GameObject("Checkpoint_" + mark.Replace("CHK_", ""));
                go.transform.SetParent(cps.transform, false);
                go.transform.SetPositionAndRotation(m.position + Vector3.up * 0.1f, Quaternion.LookRotation(mark == "CHK_PumpHall" ? North : North));
                var box = go.AddComponent<BoxCollider>(); box.isTrigger = true; box.size = new Vector3(5f, 3f, 4f); box.center = new Vector3(0f, 1.5f, 0f);
                go.AddComponent<TSF_CheckpointTrigger>().Configure(label, go.transform);
            }
            hud.Objective = "";
            EditorUtility.SetDirty(hud);
            Debug.Log("[TSF C3] Systems: HUD, journal, voice, pause, game over, full player, handheld radio (R), flashlight battery, 6 checkpoints.");
        }

        // =========================================================================================== dressing

        /// <summary>A steep snow bank across x0..x1 from the field edge (z -160) to the hill's back (z -182), 7 m high.</summary>
        private static void Ridge(Transform parent, string name, float x0, float x1, Material snow)
        {
            const float zf = -160f, zt = -164.5f, zb = -182f, h = 7.5f;
            var mesh = new Mesh { name = "TSF_C3_" + name };
            Vector3[] v =
            {
                new Vector3(x0, -0.3f, zf), new Vector3(x1, -0.3f, zf), new Vector3(x1, h, zt), new Vector3(x0, h, zt),   // front slope
                new Vector3(x0, h, zt), new Vector3(x1, h, zt), new Vector3(x1, h, zb), new Vector3(x0, h, zb),           // top
                new Vector3(x0, -0.3f, zf), new Vector3(x0, h, zt), new Vector3(x0, h, zb), new Vector3(x0, -0.3f, zb),   // end x0
                new Vector3(x1, -0.3f, zf), new Vector3(x1, -0.3f, zb), new Vector3(x1, h, zb), new Vector3(x1, h, zt),   // end x1
                new Vector3(x0, -0.3f, zb), new Vector3(x0, h, zb), new Vector3(x1, h, zb), new Vector3(x1, -0.3f, zb),   // back
            };
            var tris = new List<int>();
            for (int q = 0; q < 5; q++) { int b = q * 4; tris.AddRange(new[] { b, b + 2, b + 1, b, b + 3, b + 2 }); }
            var uv = new Vector2[v.Length];
            for (int i = 0; i < v.Length; i++) uv[i] = new Vector2(v[i].x / 7f, (v[i].z + v[i].y) / 7f);
            mesh.vertices = v; mesh.triangles = tris.ToArray(); mesh.uv = uv; mesh.RecalculateNormals(); mesh.RecalculateTangents(); mesh.RecalculateBounds();
            // make sure every face points outwards (winding depends on the side)
            var n = mesh.normals;
            if (Vector3.Dot(n[0], new Vector3(0f, 0f, 1f)) < 0f) { var t = mesh.triangles; for (int i = 0; i < t.Length; i += 3) { int a = t[i + 1]; t[i + 1] = t[i + 2]; t[i + 2] = a; } mesh.triangles = t; mesh.RecalculateNormals(); mesh.RecalculateTangents(); }
            EnsureFolder("Assets/Art/Ch3", "Meshes");
            string path = "Assets/Art/Ch3/Meshes/TSF_C3_" + name + ".asset";
            if (AssetDatabase.LoadAssetAtPath<Mesh>(path) != null) AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(mesh, path);
            var go = new GameObject("BLK_C3_" + name); go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = snow;
            go.AddComponent<MeshCollider>().sharedMesh = mesh;
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic);
        }

        private static void Dress(GameObject site)
        {
            foreach (var l in WorkLights) l.Clear();
            foreach (var l in RedLights) l.Clear();
            var root = new GameObject("TSF_C3_Dressing").transform;
            Material steel = TSF_C2_MastDressBuilder.Steel();
            Material redGlow = Lit("TSF_C3_RedGlow", new Color(1f, 0.15f, 0.1f), 0.5f, 0f, new Color(4f, 0.4f, 0.25f));
            Material whiteGlow = Lit("TSF_C3_WhiteGlow", new Color(0.95f, 0.97f, 1f), 0.5f, 0f, new Color(2.2f, 2.3f, 2.5f));
            Material sodium = Lit("TSF_C3_Sodium", new Color(1f, 0.8f, 0.5f), 0.5f, 0f, new Color(3f, 1.8f, 0.7f));
            Material housing = Lit("TSF_C3_LampHousing", new Color(0.12f, 0.12f, 0.13f), 0.4f, 0.5f);
            Material crateMat = AssetDatabase.LoadAssetAtPath<Material>(MatDir + "/TSF_C3_Wood.mat");
            Material plate = AssetDatabase.LoadAssetAtPath<Material>(MatDir + "/TSF_C3_SteelPlate.mat");

            // ---- the site's boundary: the bunker hill runs the full width, and the gate fence meets the side cliffs ----
            // (without these the surface had a walk round the fence and over the hill to the exit)
            Material snowMat = AssetDatabase.LoadAssetAtPath<Material>(MatDir + "/TSF_C3_Snow.mat");
            var bounds = new GameObject("TSF_C3_Boundary").transform; bounds.SetParent(root, false);
            Ridge(bounds, "Hill_W", 24f, 70f, snowMat);
            Ridge(bounds, "Hill_E", -70f, -24f, snowMat);
            Box(bounds, "BLK_C3_Fence_GateEdgeW", new Vector3(65f, 1.6f, -20f), new Vector3(10f, 3.2f, 0.2f), plate);
            Box(bounds, "BLK_C3_Fence_GateEdgeE", new Vector3(-65f, 1.6f, -20f), new Vector3(10f, 3.2f, 0.2f), plate);

            // ---- the masts: lattices, guy wires, aviation lamps, three dishes facing south ----
            var masts = new GameObject("Masts").transform; masts.SetParent(root, false);
            for (int i = 0; i < 7; i++)
            {
                var go = GameObject.Find("BLK_C3_Mast_" + i);
                if (go == null) continue;
                Bounds b = go.GetComponent<Renderer>().bounds;
                go.GetComponent<MeshRenderer>().enabled = false;
                var holder = new GameObject("Mast_" + i).transform; holder.SetParent(masts, false);
                TSF_C2_MastDressBuilder.Lattice(holder, b);
                Vector3 top = new Vector3(b.center.x, b.max.y, b.center.z);
                for (int k = 0; k < 3; k++)
                {
                    float a = (k * 120f + i * 37f) * Mathf.Deg2Rad;
                    Vector3 anchor = FloorAt(new Vector3(b.center.x + Mathf.Cos(a) * 24f, 0f, b.center.z + Mathf.Sin(a) * 24f), 30f, 40f);
                    TSF_C2_InteriorLightsBuilder.Tube(holder, top + Vector3.down * 4f, anchor, 0.018f, steel);
                    Box(holder, "Anchor", anchor + Vector3.up * 0.2f, new Vector3(0.8f, 0.4f, 0.8f), steel, true);
                }
                var bulb = Box(holder, "AviationLamp", top + Vector3.up * 0.3f, Vector3.one * 0.45f, redGlow, false);
                var lamp = PointLight(holder, "AviationLight", top + Vector3.up * 0.8f, new Color(1f, 0.12f, 0.08f), 6f, 45f);
                lamp.gameObject.AddComponent<TSF_C3_Blink>().Configure(bulb.GetComponent<Renderer>(), 2f + i * 0.17f, 6f);
                if (i == 1 || i == 3 || i == 4)
                    TSF_C2_MastDressBuilder.Dish(holder, new Vector3(b.center.x, b.min.y + 36f, b.max.z + 0.2f), Vector3.forward, out Light beacon);
            }

            // ---- the gate: two sodium floodlights on poles, the guardhouse lamp, the booth ----
            foreach (float bx in new[] { -8f, 7f })
            {
                Vector3 foot = FloorAt(B(bx, 17.5f, 0f));
                Box(root, "FloodPole", foot + Vector3.up * 4f, new Vector3(0.22f, 8f, 0.22f), steel);
                Box(root, "FloodHead", foot + new Vector3(0f, 8f, 0.3f), new Vector3(0.9f, 0.5f, 0.4f), housing, false);
                Box(root, "FloodGlass", foot + new Vector3(0f, 7.9f, 0.52f), new Vector3(0.75f, 0.35f, 0.05f), sodium, false);
                var s = new GameObject("Floodlight").AddComponent<Light>();
                s.transform.SetParent(root, false); s.transform.position = foot + new Vector3(0f, 7.8f, 0.6f);
                s.transform.rotation = Quaternion.LookRotation(new Vector3(0f, -1f, 0.9f));
                s.type = LightType.Spot; s.color = new Color(1f, 0.72f, 0.42f); s.intensity = 7f; s.range = 34f; s.spotAngle = 85f; s.innerSpotAngle = 50f;
                s.shadows = bx < 0f ? LightShadows.Soft : LightShadows.None;
            }
            Bounds gh = Rb("BLK_C3_Guardhouse_Ceiling");
            PointLight(root, "GuardhouseLamp", new Vector3(gh.center.x, gh.min.y - 0.3f, gh.center.z), new Color(1f, 0.78f, 0.5f), 1.6f, 7f, true);
            Box(root, "GuardhouseBulb", new Vector3(gh.center.x, gh.min.y - 0.15f, gh.center.z), Vector3.one * 0.15f, sodium, false);

            // ---- huts: a cold lamp each, a locker to hide in, barrels and crates outside ----
            for (int i = 0; i < 6; i++)
            {
                Bounds c = Rb("BLK_C3_Hut" + i + "_Ceiling");
                Bounds f = Rb("BLK_C3_Hut" + i + "_Floor");
                if (c.size == Vector3.zero) continue;
                Light hl = PointLight(root, "HutLamp_" + i, new Vector3(c.center.x, c.min.y - 0.3f, c.center.z), new Color(0.7f, 0.82f, 1f), i % 2 == 0 ? 0.9f : 0.5f, 6f);
                Box(root, "HutLampFitting", new Vector3(c.center.x, c.min.y - 0.08f, c.center.z), new Vector3(0.5f, 0.12f, 0.2f), whiteGlow, false);
                if (i % 2 == 0)
                {
                    // a steel locker against the hut's north wall (Unity -z), door facing south
                    float floorY = f.max.y;
                    Vector3 lc = new Vector3(c.center.x + (i == 2 ? 1.2f : -1.2f), floorY + 1f, f.min.z + 0.55f);
                    var locker = Box(root, "Locker_" + i, lc, new Vector3(0.8f, 2f, 0.6f), plate);
                    TSF_F2_StealthBuilder.MakeSpot(root.gameObject, InteractLayer, "HideLocker_" + i, locker.GetComponent<Renderer>().bounds,
                        lc + new Vector3(0f, 0.65f, 0.05f), 0f, "Hide in the locker", true);
                }
                Vector3 outside = FloorAt(new Vector3(c.max.x + 1.2f, 0f, c.center.z + 1.5f), 5f, 10f);
                Box(root, "Crate", outside + Vector3.up * 0.4f, Vector3.one * 0.8f, crateMat, true, Quaternion.Euler(0f, i * 23f, 0f));
                Box(root, "Crate", outside + new Vector3(0.1f, 1.1f, 0.1f), Vector3.one * 0.6f, crateMat, true, Quaternion.Euler(0f, i * 51f, 0f));
            }
            var barrels = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/Ch2/Props/TSF_Barrels.fbx");
            if (barrels != null)
                foreach (Vector3 bp in new[] { B(-22f, 49f, 0f), B(28f, 81f, 0f), B(-3f, 140f, 0f), B(-6f, 154f, 0f), B(38f, 258f, -16f) })
                {
                    var g = (GameObject)PrefabUtility.InstantiatePrefab(barrels);
                    g.transform.SetParent(root, false); g.transform.position = FloorAt(bp, 2f, 6f);
                    g.transform.rotation = Quaternion.Euler(0f, bp.x * 13f, 0f);
                    foreach (var mf in g.GetComponentsInChildren<MeshFilter>()) mf.gameObject.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh;
                }
            Material lampGlow = Lit("TSF_C3_HeadlampGlow", new Color(1f, 0.95f, 0.8f), 0.6f, 0f, new Color(3f, 2.8f, 2.2f));
            // ---- Elias's pickup (the Chapter 1 Sketchfab truck), parked where the road ends, engine running ----
            Transform tm = Find("MARK_Truck");
            var props = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/Real/station_props/station_props.fbx");
            Transform pickupSrc = null;
            if (props != null) foreach (Transform t in props.GetComponentsInChildren<Transform>(true)) if (t.name == "Pickup" && t.GetComponent<MeshFilter>() != null) { pickupSrc = t; break; }
            if (tm != null)
            {
                var g = new GameObject("TSF_C3_Truck"); g.transform.SetParent(root, false);
                g.transform.SetPositionAndRotation(FloorAt(tm.position), Quaternion.LookRotation(North + Vector3.right * 0.25f));
                if (pickupSrc != null)
                {
                    var vis = new GameObject("Pickup"); vis.transform.SetParent(g.transform, false);
                    Matrix4x4 m = pickupSrc.localToWorldMatrix;
                    vis.transform.localPosition = (Vector3)m.GetColumn(3) - pickupSrc.position;
                    vis.transform.localRotation = m.rotation; vis.transform.localScale = m.lossyScale;
                    vis.AddComponent<MeshFilter>().sharedMesh = pickupSrc.GetComponent<MeshFilter>().sharedMesh;
                    vis.AddComponent<MeshRenderer>().sharedMaterials = pickupSrc.GetComponent<MeshRenderer>().sharedMaterials;
                    Bounds vb = vis.GetComponent<MeshRenderer>().bounds;
                    var col = g.AddComponent<BoxCollider>();
                    col.center = g.transform.InverseTransformPoint(vb.center); col.size = new Vector3(1.9f, vb.size.y, 4.8f);
                }
                else
                {
                    var old = AssetDatabase.LoadAssetAtPath<GameObject>(TSF_U7b_EscapeBuilder.TruckModel);
                    if (old != null) { var o = (GameObject)PrefabUtility.InstantiatePrefab(old); o.transform.SetParent(g.transform, false); }
                }
                var hl = new GameObject("Headlights").AddComponent<Light>();
                hl.transform.SetParent(g.transform, false); hl.transform.localPosition = new Vector3(0f, 0.9f, 2.5f);
                hl.transform.rotation = Quaternion.LookRotation(North + Vector3.down * 0.12f + Vector3.right * 0.25f);
                hl.type = LightType.Spot; hl.color = new Color(1f, 0.92f, 0.75f); hl.intensity = 9f; hl.range = 45f; hl.spotAngle = 60f; hl.shadows = LightShadows.Soft;
                foreach (float x in new[] { -0.62f, 0.62f })
                    Box(g.transform, "HeadlampGlow", g.transform.TransformPoint(new Vector3(x, 0.85f, 2.42f)), new Vector3(0.22f, 0.14f, 0.04f), lampGlow, false, g.transform.rotation);
            }

            // ---- chain-link fence (Chapter 2's Sketchfab fence) on every fence run; the blockout box keeps its collider ----
            var fenceModel = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/Ch2/Props/TSF_Fence.fbx");
            Material fMesh = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Ch2/Props/TSF_C2_FenceMesh.mat");
            Material fPipe = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Ch2/Props/TSF_C2_FencePipe.mat");
            int fenceRuns = 0;
            if (fenceModel != null)
            {
                var fences = new GameObject("Fences").transform; fences.SetParent(root, false);
                foreach (MeshRenderer r in Object.FindObjectsByType<MeshRenderer>())
                {
                    if (!r.name.StartsWith("BLK_C3_Fence_") || r.name.EndsWith("_C3")) continue;
                    Bounds b = r.bounds;
                    bool alongZ = b.size.z >= b.size.x;
                    float len = alongZ ? b.size.z : b.size.x;
                    int n = Mathf.Max(1, Mathf.RoundToInt(len / 5f));
                    float seg = len / n;
                    Vector3 start = alongZ ? new Vector3(b.center.x, b.min.y, b.min.z) : new Vector3(b.min.x, b.min.y, b.center.z);
                    Vector3 step = (alongZ ? Vector3.forward : Vector3.right) * seg;
                    for (int i = 0; i < n; i++)
                    {
                        var panel = (GameObject)PrefabUtility.InstantiatePrefab(fenceModel);
                        PrefabUtility.UnpackPrefabInstance(panel, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                        panel.transform.SetParent(fences, false);
                        panel.transform.SetPositionAndRotation(start + step * (i + 0.5f), Quaternion.LookRotation(step));
                        panel.transform.localScale = new Vector3(1f, Mathf.Max(1.8f, b.size.y) / 1.85f, seg / 5f);
                        foreach (Renderer pr in panel.GetComponentsInChildren<Renderer>())
                        {
                            Material[] ms = pr.sharedMaterials;
                            for (int k = 0; k < ms.Length; k++) if (ms[k] != null) ms[k] = ms[k].name.ToLowerInvariant().Contains("siatka") ? fMesh : fPipe;
                            pr.sharedMaterials = ms;
                        }
                    }
                    r.enabled = false; fenceRuns++;
                }
            }

            // ---- the bunker: red emergency lamps everywhere, white work lamps waiting on the breakers ----
            (string room, int breaker, float spacing)[] rooms =
            {
                ("Corridor", 0, 9f), ("Comms", 0, 6f), ("Archive", 1, 6f), ("Branch", 2, 7f), ("Stair", 2, 8f), ("PumpHall", 2, 8f),
            };
            var bunker = new GameObject("BunkerLamps").transform; bunker.SetParent(root, false);
            foreach (var (room, roomBreaker, spacing) in rooms)
            {
                Bounds c = Rb("BLK_C3_" + room + "_Ceiling");
                if (c.size == Vector3.zero) continue;
                bool alongZ = c.size.z >= c.size.x;
                float len = alongZ ? c.size.z : c.size.x;
                int n = Mathf.Max(1, Mathf.RoundToInt(len / spacing));
                // the pump hall is 20 m deep: two rows of fittings (one left most of it in the dark)
                float[] rowOffsets = room == "PumpHall" ? new[] { -5f, 5f } : new[] { 0f };
                foreach (float rowOff in rowOffsets)
                for (int k = 0; k < n; k++)
                {
                    float t = (k + 0.5f) / n;
                    Vector3 p = alongZ ? new Vector3(c.center.x + rowOff, c.min.y - 0.12f, Mathf.Lerp(c.min.z, c.max.z, t)) : new Vector3(Mathf.Lerp(c.min.x, c.max.x, t), c.min.y - 0.12f, c.center.z + rowOff);
                    if (room == "Stair") p.y = Mathf.Lerp(c.max.y, c.min.y, t) - 0.3f;
                    int breaker = room == "Corridor" && t > 0.5f ? 1 : roomBreaker;                       // the corridor's north half is on the Archive breaker
                    Box(bunker, room + "_Fitting", p + Vector3.up * 0.05f, new Vector3(alongZ ? 0.25f : 1.1f, 0.1f, alongZ ? 1.1f : 0.25f), housing, false);
                    var tube = Box(bunker, room + "_Tube", p, new Vector3(alongZ ? 0.1f : 0.95f, 0.05f, alongZ ? 0.95f : 0.1f), whiteGlow, false);
                    Light w = PointLight(bunker, room + "_Work_" + k, p + Vector3.down * 0.3f, new Color(0.88f, 0.93f, 1f), 2.4f, 9f, k % 3 == 0);
                    WorkLights[breaker].Add(w);
                    tube.GetComponent<Renderer>().enabled = false;
                    var tl = tube.AddComponent<TSF_C3_LampTube>(); tl.Configure(w);
                    // an emergency lamp at every fitting (raised twice on Dec 18 2026: 1.5 / 8 m, then 3.2 / 11 m, were still too dark to find the way)
                    {
                        Light r = PointLight(bunker, room + "_Emergency_" + k, p + Vector3.down * 0.25f + (alongZ ? Vector3.right : Vector3.forward) * 0.4f, new Color(1f, 0.32f, 0.2f), 6f, 12f);
                        Box(bunker, room + "_RedBulb", r.transform.position + Vector3.up * 0.15f, Vector3.one * 0.12f, redGlow, false);
                        RedLights[breaker].Add(r);
                        // a soft amber fill under it, so walls and furniture read in the dark (off with the breaker, like the red)
                        Light fill = PointLight(bunker, room + "_EmergencyFill_" + k, p + Vector3.down * 1.4f, new Color(1f, 0.62f, 0.42f), 2.8f, 10f);
                        RedLights[breaker].Add(fill);
                    }
                }
            }
            // ---- a lamp over each side doorway: amber while that section's breaker is off, green once it is on ----
            (Vector3 pos, int brk)[] doorLamps =
            {
                (new Vector3(2.1f, -5.25f, -189f), 0),      // communications (west wall)
                (new Vector3(-2.1f, -5.25f, -214f), 1),     // the Archive (east wall)
                (new Vector3(-2.1f, -5.0f, -235f), 2),      // the branch to the pump hall stairs (east wall)
                (new Vector3(-28f, -5.0f, -236.5f), 2),     // the top of the pump hall stairs
            };
            foreach (var (pos, brk) in doorLamps)
            {
                var amber = PointLight(bunker, "DoorLamp_Off_" + brk, pos, new Color(1f, 0.55f, 0.12f), 4f, 7f);
                Box(bunker, "DoorBulb", pos + Vector3.up * 0.12f, new Vector3(0.22f, 0.14f, 0.22f), sodium, false);
                RedLights[brk].Add(amber);
                var green = PointLight(bunker, "DoorLamp_On_" + brk, pos, new Color(0.35f, 1f, 0.45f), 3f, 7f);
                WorkLights[brk].Add(green);
            }

            // the blast door's warning lamp
            Vector3 bd = Mark("MARK_BlastDoor");
            var warn = PointLight(root, "BlastDoorWarning", bd + Vector3.up * 1.2f + Vector3.forward * 1.2f, new Color(1f, 0.35f, 0.08f), 4f, 12f);
            var wb = Box(root, "BlastDoorBeacon", bd + Vector3.up * 1.6f + Vector3.forward * 0.6f, Vector3.one * 0.3f, sodium, false);
            warn.gameObject.AddComponent<TSF_C3_Blink>().Configure(wb.GetComponent<Renderer>(), 1.1f, 4f);

            // ---- the transmitter hall: cold lamps high up, the core's pulse, the console screen ----
            Bounds hall = Rb("BLK_C3_Hall_Roof");
            Bounds core = Rb("BLK_C3_TransmitterCore");
            int h = 0;
            for (int ix = 0; ix < 3; ix++)
                for (int iz = 0; iz < 2; iz++)
                {
                    Vector3 p = new Vector3(Mathf.Lerp(hall.min.x + 7f, hall.max.x - 7f, ix / 2f), hall.min.y - 1.2f, Mathf.Lerp(hall.min.z + 9f, hall.max.z - 9f, iz));
                    Light l = PointLight(root, "TSF_C3_HallLight_" + h++, p, new Color(0.78f, 0.88f, 1f), 4f, 22f, h % 3 == 1);
                    Box(root, "HallLampFitting", p + Vector3.up * 0.2f, new Vector3(0.9f, 0.2f, 0.9f), whiteGlow, false);
                    TSF_C2_InteriorLightsBuilder.Tube(root, p + Vector3.up * 0.3f, new Vector3(p.x, hall.min.y, p.z), 0.02f, steel);
                }
            if (core.size != Vector3.zero)
            {
                Light pulse = PointLight(root, "CorePulse", new Vector3(core.center.x, core.max.y + 0.8f, core.center.z), new Color(1f, 0.15f, 0.1f), 8f, 26f);
                var cb = Box(root, "CoreBeacon", new Vector3(core.center.x, core.max.y + 0.2f, core.center.z), new Vector3(1.2f, 0.4f, 1.2f), redGlow, false);
                pulse.gameObject.AddComponent<TSF_C3_Blink>().Configure(cb.GetComponent<Renderer>(), 1.4f, 8f);
                for (int k = 0; k < 4; k++)       // feeder cables from the core up into the roof
                {
                    Vector3 corner = new Vector3(k < 2 ? core.min.x + 0.4f : core.max.x - 0.4f, core.max.y, k % 2 == 0 ? core.min.z + 0.4f : core.max.z - 0.4f);
                    TSF_C2_InteriorLightsBuilder.Tube(root, corner, new Vector3(corner.x * 1.6f, hall.min.y, corner.z + (k % 2 == 0 ? -3f : 3f)), 0.09f, housing);
                }
            }
            Debug.Log("[TSF C3] Dressing: " + fenceRuns + " chain-link fence runs, the pickup, 7 lattice masts with guy wires and aviation lamps, 3 dishes, gate floodlights, hut lamps and lockers, bunker lamps (" +
                (WorkLights[0].Count + WorkLights[1].Count + WorkLights[2].Count) + " on breakers), hall lamps and the core's pulse.");
        }

        // =========================================================================================== puzzles

        private static TSF_C3_Door Door(Transform parent, string name, Vector3 floorPt, float width, Vector3 widthAxis, float maxH,
            TSF_C3_Door.Lock lk, string item, string label, Vector3 openOffsetWorld, float seconds, Material mat, float noise)
        {
            float h = maxH;
            if (Physics.Raycast(floorPt + Vector3.up * 0.3f, Vector3.up, out RaycastHit hit, maxH, ~0, QueryTriggerInteraction.Ignore)) h = hit.distance + 0.3f;
            var root = new GameObject(name).transform; root.SetParent(parent, false);
            root.SetPositionAndRotation(floorPt, Quaternion.LookRotation(Vector3.Cross(widthAxis.normalized, Vector3.up)));
            var leaf = Box(root, "Leaf", floorPt + Vector3.up * h * 0.5f, new Vector3(width + 0.12f, h, 0.2f), mat, true, root.rotation);
            var obs = leaf.AddComponent<NavMeshObstacle>(); obs.carving = true; obs.size = Vector3.one; obs.center = Vector3.zero;
            leaf.AddComponent<NavMeshModifier>().ignoreFromBuild = true;
            var handle = new GameObject("Handle");
            handle.transform.SetParent(leaf.transform, false);
            if (InteractLayer >= 0) handle.layer = InteractLayer;
            var tc = handle.AddComponent<BoxCollider>(); tc.isTrigger = true; tc.size = new Vector3(1.02f, 1.02f, 2.5f);
            var door = handle.AddComponent<TSF_C3_Door>();
            door.Configure(lk, item, label, leaf.transform, root.InverseTransformVector(openOffsetWorld), seconds, Snd("TSF_C3_DoorBoom.wav"), noise);
            door.ConfigureSound(false, TSF.Audio.TSF_SoundCategory.Door, 0f, 0f);
            EditorUtility.SetDirty(door);
            return door;
        }

        private static void Puzzles()
        {
            var root = new GameObject("TSF_C3_Puzzles").transform;
            Material plate = AssetDatabase.LoadAssetAtPath<Material>(MatDir + "/TSF_C3_SteelPlate.mat");
            Material rust = AssetDatabase.LoadAssetAtPath<Material>(MatDir + "/TSF_C3_RustySteel.mat");
            Material wood = AssetDatabase.LoadAssetAtPath<Material>(MatDir + "/TSF_C3_Wood.mat");
            Material brass = Lit("TSF_C3_Brass", new Color(0.75f, 0.58f, 0.25f), 0.7f, 0.9f);
            Material green = Lit("TSF_C3_ScreenGreen", new Color(0.1f, 0.4f, 0.15f), 0.8f, 0f, new Color(0.3f, 1.6f, 0.45f));
            Material lampOff = Lit("TSF_C3_LampOff", new Color(0.25f, 0.06f, 0.05f), 0.6f);
            Material lampOn = Lit("TSF_C3_LampOn", new Color(0.3f, 1f, 0.4f), 0.6f, 0f, new Color(0.4f, 2.5f, 0.6f));
            var inv = Object.FindAnyObjectByType<TSF_Inventory>();
            var hud = Object.FindAnyObjectByType<TSF_GameHud>();

            // 1. the guards' key, on a shelf on the booth's south face; the guardhouse's north door wants it
            Bounds booth = Rb("BLK_C3_GuardBooth");
            Vector3 shelf = new Vector3(booth.center.x, 0f, booth.max.z + 0.25f);
            shelf.y = FloorAt(shelf, 2f, 4f).y + 1.0f;
            Box(root, "BoothShelf", shelf + Vector3.down * 0.03f, new Vector3(0.9f, 0.05f, 0.45f), wood);
            var keyGo = new GameObject("TSF_C3_GuardKey");
            keyGo.transform.SetParent(root, false); keyGo.transform.position = shelf + Vector3.up * 0.02f;
            if (InteractLayer >= 0) keyGo.layer = InteractLayer;
            var kc = keyGo.AddComponent<BoxCollider>(); kc.isTrigger = true; kc.size = new Vector3(0.4f, 0.2f, 0.35f); kc.center = new Vector3(0f, 0.05f, 0f);
            Box(keyGo.transform, "Key", shelf + Vector3.up * 0.03f, new Vector3(0.09f, 0.012f, 0.03f), brass, false, Quaternion.Euler(0f, 30f, 0f));
            Box(keyGo.transform, "Tag", shelf + new Vector3(0.07f, 0.03f, 0.03f), new Vector3(0.06f, 0.005f, 0.035f), Lit("TSF_C3_RedTag", new Color(0.6f, 0.08f, 0.06f), 0.3f), false, Quaternion.Euler(0f, 30f, 0f));
            var light = PointLight(keyGo.transform, "KeyGlint", shelf + new Vector3(0f, 0.5f, 0.3f), new Color(1f, 0.85f, 0.6f), 0.6f, 2f);
            var pick = keyGo.AddComponent<TSF_PickupItem>();
            pick.Configure(inv, hud, "c3_guard_key", "the guardhouse key");
            EditorUtility.SetDirty(pick);

            Door(root, "TSF_C3_Door_GuardhouseN", FloorAt(Mark("MARK_GuardDoorN"), 1f, 3f), 1.6f, Vector3.right, 2.6f,
                TSF_C3_Door.Lock.Item, "c3_guard_key", "guardhouse door", Vector3.right * 1.7f, 1.4f, wood, 10f);

            // 2. the blast door, and its crank on the ramp's west wall just south of it
            Vector3 bd = FloorAt(Mark("MARK_BlastDoor"), 0.5f, 6f);
            var blast = Door(root, "TSF_C3_Door_Blast", bd, 5.0f, Vector3.right, 4f, TSF_C3_Door.Lock.Script, "", "blast door", Vector3.up * 3.6f, 7f, rust, 30f);
            Vector3 crankFoot = FloorAt(bd + Vector3.forward * 2.4f + Vector3.right * 2.1f, 2f, 5f);
            var crankBase = Box(root, "CrankHousing", crankFoot + new Vector3(0.1f, 1.0f, 0f), new Vector3(0.25f, 0.6f, 0.6f), rust);
            var wheel = new GameObject("CrankWheel").transform; wheel.SetParent(root, false);
            wheel.SetPositionAndRotation(crankFoot + new Vector3(-0.1f, 1.05f, 0f), Quaternion.LookRotation(Vector3.left));
            Box(wheel, "Spoke", wheel.position, new Vector3(0.7f, 0.06f, 0.06f), plate, false, wheel.rotation);
            Box(wheel, "Spoke", wheel.position, new Vector3(0.06f, 0.7f, 0.06f), plate, false, wheel.rotation);
            Box(wheel, "Handle", wheel.TransformPoint(new Vector3(0.32f, 0f, 0.12f)), new Vector3(0.05f, 0.05f, 0.2f), plate, false, wheel.rotation);
            var crankGo = new GameObject("TSF_C3_Crank"); crankGo.transform.SetParent(root, false);
            crankGo.transform.position = crankFoot + Vector3.up * 1.05f;
            if (InteractLayer >= 0) crankGo.layer = InteractLayer;
            var cc = crankGo.AddComponent<BoxCollider>(); cc.isTrigger = true; cc.size = new Vector3(0.8f, 0.9f, 0.9f);
            var crank = crankGo.AddComponent<TSF_C3_Crank>();
            crank.Configure(blast, wheel, Snd("TSF_C3_CrankRatchet.wav", true));
            crank.ConfigureSound(false, TSF.Audio.TSF_SoundCategory.Object, 0f, 0f);
            EditorUtility.SetDirty(crank);

            // 3. the breakers: a grey box on the nearest wall, a lever and a lamp
            string[] sections = { "communications", "Archive", "pump hall" };
            for (int i = 0; i < 3; i++)
            {
                Vector3 m = Mark("MARK_Breaker" + (i + 1));
                if (i == 0)
                {
                    // the mark sits behind the comms console: move it along the north wall, clear of the console
                    Bounds commsDesk = Rb("BLK_C3_Comms_Console"), room = Rb("BLK_C3_Comms_Floor");
                    if (commsDesk.size != Vector3.zero && room.size != Vector3.zero) m = new Vector3(commsDesk.min.x - 2.2f, m.y, room.min.z + 0.9f);
                }
                Vector3 normal = Vector3.forward; float best = 99f; Vector3 wall = m;
                foreach (Vector3 d in new[] { Vector3.forward, Vector3.back, Vector3.left, Vector3.right })
                    if (Physics.Raycast(m, d, out RaycastHit hh, 3f, ~0, QueryTriggerInteraction.Ignore) && hh.distance < best) { best = hh.distance; normal = hh.normal; wall = hh.point; }
                Quaternion face = Quaternion.LookRotation(normal);
                Vector3 c = wall + normal * 0.12f;
                var box = Box(root, "BreakerBox_" + i, c, new Vector3(0.6f, 0.8f, 0.22f), plate, true, face);
                var lamp = Box(root, "BreakerLamp_" + i, c + face * new Vector3(0.2f, 0.3f, 0.12f), Vector3.one * 0.06f, lampOff, false, face);
                var lever = new GameObject("Lever").transform; lever.SetParent(root, false);
                lever.SetPositionAndRotation(c + face * new Vector3(-0.05f, -0.05f, 0.13f), face * Quaternion.Euler(35f, 0f, 0f));
                Box(lever, "Arm", lever.TransformPoint(new Vector3(0f, 0.12f, 0f)), new Vector3(0.05f, 0.25f, 0.05f), rust, false, lever.rotation);
                Box(lever, "Grip", lever.TransformPoint(new Vector3(0f, 0.26f, 0f)), new Vector3(0.12f, 0.05f, 0.05f), Lit("TSF_C3_RedGrip", new Color(0.55f, 0.05f, 0.04f), 0.4f), false, lever.rotation);
                var go = new GameObject("TSF_C3_Breaker_" + i); go.transform.SetParent(root, false);
                go.transform.SetPositionAndRotation(c + normal * 0.2f, face);
                if (InteractLayer >= 0) go.layer = InteractLayer;
                var tc = go.AddComponent<BoxCollider>(); tc.isTrigger = true; tc.size = new Vector3(0.8f, 1f, 0.5f);
                var br = go.AddComponent<TSF_C3_Breaker>();
                // a bright amber beacon on the box until it is thrown (seen from the doorway), green once it is on
                RedLights[i].Add(PointLight(go.transform, "BreakerGlow", c + normal * 0.6f + Vector3.up * 0.5f, new Color(1f, 0.5f, 0.1f), 3.5f, 6f));
                WorkLights[i].Add(PointLight(go.transform, "BreakerGlowOn", c + normal * 0.6f + Vector3.up * 0.5f, new Color(0.35f, 1f, 0.45f), 1.1f, 4f));
                Box(root, "BreakerBeacon_" + i, c + face * new Vector3(0f, 0.55f, 0.08f), new Vector3(0.16f, 0.16f, 0.16f), AssetDatabase.LoadAssetAtPath<Material>(MatDir + "/TSF_C3_Sodium.mat"), false, face);
                br.Configure(i, sections[i], WorkLights[i].ToArray(), RedLights[i].ToArray(), lamp.GetComponent<Renderer>(), lampOn, lever, Snd("TSF_C3_Breaker.wav"), Snd("TSF_C3_PowerHum.wav", true));
                br.ConfigureSound(false, TSF.Audio.TSF_SoundCategory.Object, 0f, 0f);
                
                EditorUtility.SetDirty(br);
            }

            // 4. the transmitter hall's door (power), 5. the exit at gallery level (after the silence is sent)
            Vector3 hallDoor = FloorAt(B(0f, 255f, -8f), 1f, 3f);
            Door(root, "TSF_C3_Door_Hall", hallDoor, 5f, Vector3.right, 4f, TSF_C3_Door.Lock.Power, "", "transmitter hall door", Vector3.up * 3.4f, 4f, rust, 22f);
            Vector3 exitDoor = FloorAt(Mark("MARK_ExitDoor"), 0.6f, 3f);
            Door(root, "TSF_C3_Door_Exit", exitDoor, 3f, Vector3.right, 3f, TSF_C3_Door.Lock.Transmit, "", "north door", Vector3.left * 3.1f, 3f, rust, 20f);

            // 6. the phase console on the east gallery
            Vector3 sc = Mark("MARK_Scope");
            // the blockout console filled the gallery (0.7 m left to stand in): rebuilt against the wall, 2 m of walkway in front
            var oldConsole = Find("BLK_C3_Scope_Console");
            Bounds ob = Rb("BLK_C3_Scope_Console");
            if (oldConsole != null)
            {
                oldConsole.name = "BLK_C3_Scope_Console_Uncut";
                foreach (var c in oldConsole.GetComponents<Collider>()) c.enabled = false;
                foreach (var r in oldConsole.GetComponents<Renderer>()) r.enabled = false;
                oldConsole.gameObject.SetActive(false);
            }
            Bounds galleryE = Rb("BLK_C3_Gallery_E");
            float wallX = galleryE.size == Vector3.zero ? ob.min.x - 0.6f : galleryE.min.x;     // the hall's east wall side
            Material consoleMat = AssetDatabase.LoadAssetAtPath<Material>(MatDir + "/TSF_C3_RustySteel.mat");
            var newConsole = Box(root, "BLK_C3_Scope_Console", new Vector3(wallX + 0.6f, ob.min.y + 0.55f, ob.center.z), new Vector3(1.2f, 1.1f, ob.size.z), consoleMat, true);
            Bounds console = newConsole.GetComponent<Renderer>().bounds;
            // the screen faces the walkway (+x), tilted back a little; the hood sits behind it against the wall
            var screen = Box(root, "ScopeScreen", new Vector3(console.max.x - 0.35f, console.max.y + 0.32f, console.center.z), new Vector3(0.08f, 0.5f, 1.1f), green, false, Quaternion.Euler(0f, 0f, 8f));
            Box(root, "ScopeHood", screen.transform.position + new Vector3(-0.13f, 0f, 0f), new Vector3(0.2f, 0.62f, 1.25f), plate, true);
            PointLight(root, "ScopeGlow", screen.transform.position + new Vector3(0.7f, 0.1f, 0f), new Color(0.4f, 1f, 0.5f), 1.2f, 4f);
            var scopeGo = new GameObject("TSF_C3_Scope"); scopeGo.transform.SetParent(root, false);
            scopeGo.transform.position = new Vector3(console.max.x - 0.2f, console.max.y + 0.3f, console.center.z);
            if (InteractLayer >= 0) scopeGo.layer = InteractLayer;
            var stc = scopeGo.AddComponent<BoxCollider>(); stc.isTrigger = true; stc.size = new Vector3(1.6f, 1f, console.size.z);
            var scope = scopeGo.AddComponent<TSF_C3_Scope>();
            scope.Configure(Snd("TSF_C3_ScopeTick.wav"), Snd("TSF_C3_Carrier_Loop.wav", true));
            scope.ConfigureSound(false, TSF.Audio.TSF_SoundCategory.Object, 0f, 0f);
            EditorUtility.SetDirty(scope);
            Debug.Log("[TSF C3] Puzzles: guardhouse key and door, blast door crank, 3 breakers, hall door (power), exit (after the silence), phase console.");
        }
    }
}
