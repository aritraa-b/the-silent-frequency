using System.Collections.Generic;
using System.IO;
using System.Linq;
using TSF.Gameplay;
using TSF.Interaction;
using TSF.Listener;
using TSF.Player;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;

namespace TSF.Editor
{
    public static partial class TSF_C3_Builder
    {
        private const string NavMeshPath = "Assets/Data/Ch3/TSF_C3_NavMesh.asset";
        private const string DrownedDir = "Assets/Art/Characters/Drowned/Mixamo";
        private const string WatcherDir = "Assets/Art/Characters/Watcher/Mixamo";
        private const string CrawlerDir = "Assets/Art/Characters/Crawler/Mixamo";
        private const string ListenerDir = "Assets/Art/Characters/Listener/Mixamo";

        // =========================================================================================== creatures

        private static void BakeNavMesh(Transform player)
        {
            var navGo = new GameObject("TSF_C3_NavMeshSurface");
            var surface = navGo.AddComponent<NavMeshSurface>();
            surface.collectObjects = CollectObjects.All;
            surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
            int mask = ~0;
            foreach (string n in new[] { "Player", "Interactable", "Ignore Raycast", "UI" })
            {
                int layer = LayerMask.NameToLayer(n);
                if (layer >= 0) mask &= ~(1 << layer);
            }
            surface.layerMask = mask;
            foreach (Collider c in Object.FindObjectsByType<Collider>(FindObjectsInactive.Include))
                if (c.isTrigger && c.GetComponent<NavMeshModifier>() == null) c.gameObject.AddComponent<NavMeshModifier>().ignoreFromBuild = true;
            if (player != null && player.GetComponent<NavMeshModifier>() == null) player.gameObject.AddComponent<NavMeshModifier>().ignoreFromBuild = true;
            Physics.SyncTransforms();
            surface.BuildNavMesh();
            EnsureFolder("Assets", "Data"); EnsureFolder("Assets/Data", "Ch3");
            if (AssetDatabase.LoadAssetAtPath<NavMeshData>(NavMeshPath) != null) AssetDatabase.DeleteAsset(NavMeshPath);
            if (surface.navMeshData != null) AssetDatabase.CreateAsset(surface.navMeshData, NavMeshPath);
            EditorUtility.SetDirty(surface);
        }

        private static List<Vector3> Grid(Bounds area, float y, float step, float tolerance = 0.7f)
        {
            var pts = new List<Vector3>();
            for (float x = area.min.x + step * 0.5f; x < area.max.x; x += step)
                for (float z = area.min.z + step * 0.5f; z < area.max.z; z += step)
                    if (NavMesh.SamplePosition(new Vector3(x, y, z), out NavMeshHit hit, step * 0.5f, NavMesh.AllAreas) && Mathf.Abs(hit.position.y - y) < tolerance)
                        pts.Add(hit.position);
            return pts;
        }

        private static Vector3 OnNav(Vector3 p, float r = 4f) => NavMesh.SamplePosition(p, out NavMeshHit h, r, NavMesh.AllAreas) ? h.position : p;

        private static NavMeshAgent Agent(GameObject go, float radius, float height, float accel)
        {
            var a = go.AddComponent<NavMeshAgent>();
            a.radius = radius; a.height = height; a.speed = 1f; a.acceleration = accel; a.angularSpeed = 360f;
            a.stoppingDistance = 0.3f; a.obstacleAvoidanceType = ObstacleAvoidanceType.LowQualityObstacleAvoidance;
            return a;
        }

        /// <summary>A Mixamo body under the creature, legacy clips by name; materials through the Chapter 2 wet-skin pipeline.</summary>
        private static Animation Body(GameObject go, string modelPath, (string name, string path)[] clips, System.Func<Material, Material> mat, float scale = 1f)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
            if (model == null) { Debug.LogWarning("[TSF C3] Missing model " + modelPath); return null; }
            var body = (GameObject)PrefabUtility.InstantiatePrefab(model);
            PrefabUtility.UnpackPrefabInstance(body, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            body.name = "Body"; body.transform.SetParent(go.transform, false); body.transform.localScale = Vector3.one * scale;
            foreach (var col in body.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(col);
            var animator = body.GetComponent<Animator>(); if (animator != null) Object.DestroyImmediate(animator);
            var anim = body.GetComponent<Animation>();
            if (anim == null) anim = body.AddComponent<Animation>();
            foreach (AnimationClip old in AnimationUtility.GetAnimationClips(body)) if (old != null) anim.RemoveClip(old);
            foreach (var (name, path) in clips) TSF_C2_DrownedBuilder.AddClip(anim, path, name);
            anim.clip = anim.GetClip("Idle");
            foreach (Renderer r in body.GetComponentsInChildren<Renderer>())
            {
                if (r is SkinnedMeshRenderer sk) sk.updateWhenOffscreen = true;
                Material[] mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++) mats[i] = mat(mats[i]);
                r.sharedMaterials = mats;
            }
            return anim;
        }

        /// <summary>A Chapter 3 copy of a Chapter 2 creature material (the Chapter 2 asset is fetched with its own tint, untouched).</summary>
        private static Material Frost(Material wet, string name, Color tint, float smooth)
        {
            if (wet == null) return null;
            string path = MatDir + "/" + name + "_" + wet.name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(wet); AssetDatabase.CreateAsset(m, path); } else { m.CopyPropertiesFromMaterial(wet); m.shaderKeywords = wet.shaderKeywords; }
            Color c = wet.GetColor("_BaseColor");
            m.SetColor("_BaseColor", new Color(Mathf.Clamp01(c.r * tint.r), Mathf.Clamp01(c.g * tint.g), Mathf.Clamp01(c.b * tint.b), 1f));
            m.SetFloat("_Smoothness", smooth);
            EditorUtility.SetDirty(m);
            return m;
        }

        private static AudioClip C2(string path) => AssetDatabase.LoadAssetAtPath<AudioClip>(path);

        private static void Creatures(Transform player)
        {
            BakeNavMesh(player);
            TSF_C2_DrownedBuilder.ImportModels();
            if (AssetDatabase.IsValidFolder(WatcherDir)) TSF_C2_DrownedBuilder.ImportLegacyFolder(WatcherDir, "Idle");
            if (AssetDatabase.IsValidFolder(CrawlerDir)) TSF_C2_DrownedBuilder.ImportLegacyFolder(CrawlerDir, "Walk");
            var root = new GameObject("TSF_C3_Creatures").transform;
            AudioClip[] dSteps = Enumerable.Range(1, 6).Select(i => C2("Assets/Audio/Ch2/Drowned/TSF_Drowned_Step_" + i + ".wav")).Where(c => c != null).ToArray();
            AudioClip[] lSteps = Enumerable.Range(1, 6).Select(i => C2("Assets/Audio/Listener/TSF_Listener_Step_" + i + ".wav")).Where(c => c != null).ToArray();
            AudioClip lCalm = C2("Assets/Audio/Listener/TSF_Listener_Breath_Calm.wav"), lHunt = C2("Assets/Audio/Listener/TSF_Listener_Breath_Hunt.wav");
            var drownedClips = new[] { ("Idle", DrownedDir + "/Drowned@Idle.fbx"), ("Walk", DrownedDir + "/Drowned@Walk.fbx"), ("Run", DrownedDir + "/Drowned@Run.fbx"),
                                       ("Scream", DrownedDir + "/Drowned@Scream.fbx"), ("Rise", DrownedDir + "/Drowned@Rise.fbx"), ("Attack", DrownedDir + "/Drowned@Attack.fbx") };
            int count = 0;

            // ---- the mast field: Watchers on the snow; they move only when no light is on them ----
            Bounds field = new Bounds(B(0f, 100f, 0f), new Vector3(140f, 6f, 130f));
            AudioClip gasp = C2("Assets/Audio/Stealth/TSF_SFX_Gasp.wav");
            for (int i = 0; i < 5; i++)
            {
                Transform m = Find("MARK_Watcher_" + i);
                if (m == null) continue;
                Vector3 post = OnNav(m.position);
                var go = new GameObject("Watcher_" + (i + 1)); go.transform.SetParent(root, false);
                go.transform.SetPositionAndRotation(post, Quaternion.LookRotation(-North));      // facing the way Elias comes
                var ag = Agent(go, 0.35f, 2f, 40f); ag.speed = 3f; ag.angularSpeed = 720f; ag.autoBraking = false; ag.stoppingDistance = 0.2f;
                var w = go.AddComponent<TSF_Watcher>();
                w.Configure(post, go.transform.eulerAngles.y, gasp);
                Animation anim = Body(go, WatcherDir + "/Watcher.fbx",
                    new[] { ("Idle", WatcherDir + "/Watcher.fbx"), ("Walk", WatcherDir + "/Watcher@Walk.fbx"), ("Run", WatcherDir + "/Watcher@Run.fbx"), ("Attack", DrownedDir + "/Drowned@Attack.fbx") },
                    src => Frost(TSF_C2_DrownedBuilder.WetMaterial(src, "Watcher", "Assets/Art/Characters/Watcher/Materials", new Color(0.82f, 0.84f, 0.88f)), "C3Watcher", new Color(0.92f, 0.97f, 1.08f), 0.35f));
                var an = go.AddComponent<TSF_CreatureAnimator>();
                an.Configure(anim, anim == null ? TSF_C2_DrownedBuilder.StandIn(go.transform, TSF_C2_DrownedBuilder.StandInMaterial()) : null, w, new AudioClip[0], null, null, null, null, 1.3f, 3.6f);
                an.ConfigureLocomotion(1f, 2.4f, 0.8f, 1.3f);
                EditorUtility.SetDirty(w); EditorUtility.SetDirty(an);
                count++;
            }

            // ---- the Choir: North-9's crew, frozen white, singing back what they hear ----
            AudioClip[] mimic = { Voice("c3_mimic_1"), Voice("c3_mimic_2"), Voice("c3_mimic_3"), Voice("c3_mimic_4") };
            var fieldPts = Grid(field, 0f, 9f, 1.2f);
            var hallPts = Grid(Rb("BLK_C3_Hall_Floor"), Rb("BLK_C3_Hall_Floor").max.y, 4f);
            var galleryPts = new List<Vector3>();
            foreach (string g in new[] { "BLK_C3_Gallery_N", "BLK_C3_Gallery_W", "BLK_C3_Gallery_E", "BLK_C3_Gallery_S" }) { Bounds gb = Rb(g); galleryPts.AddRange(Grid(gb, gb.max.y, 3f)); }
            for (int i = 0; i < 5; i++)
            {
                Transform m = Find("MARK_Choir_" + i);
                if (m == null) continue;
                List<Vector3> patrol = i < 2 ? fieldPts.Where(p => Vector3.Distance(p, m.position) < 38f).ToList() : i < 4 ? hallPts : galleryPts;
                if (patrol.Count < 3) patrol = new List<Vector3> { OnNav(m.position) };
                var go = new GameObject("Choir_" + (i + 1)); go.transform.SetParent(root, false);
                go.transform.SetPositionAndRotation(OnNav(m.position), Quaternion.Euler(0f, i * 71f, 0f));
                var ag = Agent(go, 0.35f, 1.9f, 14f);
                var ch = go.AddComponent<TSF_Choir>();
                ch.Configure(patrol.ToArray(), mimic, Snd("TSF_C3_Choir_Loop.wav", true), Snd("TSF_C3_Choir_Scream.wav"));
                string model = i % 2 == 0 ? "Drowned_A" : "Drowned_B";
                Animation anim = Body(go, DrownedDir + "/" + model + ".fbx", drownedClips,
                    src => Frost(TSF_C2_DrownedBuilder.WetMaterial(src, model), "Choir", new Color(1.7f, 1.75f, 1.85f), 0.25f), 1.08f);
                var glow = PointLight(go.transform, "ColdBreath", go.transform.position + Vector3.up * 1.7f, new Color(0.6f, 0.75f, 1f), 0.35f, 2.5f);
                var an = go.AddComponent<TSF_CreatureAnimator>();
                an.Configure(anim, anim == null ? TSF_C2_DrownedBuilder.StandIn(go.transform, TSF_C2_DrownedBuilder.StandInMaterial()) : null, ch, dSteps, null, null, null, null, 0.9f, 2.8f);
                EditorUtility.SetDirty(ch); EditorUtility.SetDirty(an);
                count++;
            }

            // ---- the bunker's Listeners: they walk the dark corridors and rooms, hunting by sound ----
            Bounds bunker = new Bounds(B(6f, 216f, -7f), new Vector3(52f, 6f, 82f));
            var bunkerPts = Grid(bunker, -8f, 4f, 0.6f);
            for (int i = 0; i < 3; i++)
            {
                Transform m = Find("MARK_Listener_" + i);
                if (m == null || bunkerPts.Count < 4) continue;
                var near = bunkerPts.Where(p => Vector3.Distance(p, m.position) < 26f).ToArray();
                var go = new GameObject("Listener_" + (i + 1)); go.transform.SetParent(root, false);
                Vector3 rest = OnNav(m.position);
                go.transform.SetPositionAndRotation(rest, Quaternion.Euler(0f, i * 97f, 0f));
                Agent(go, 0.4f, 2.3f, 12f);
                var d = go.AddComponent<TSF_Drowned>();
                d.Configure(bunker, rest, go.transform.eulerAngles.y, near.Length >= 3 ? near : bunkerPts.ToArray(), false, 1f);
                d.ConfigureBase(near.Length >= 3 ? near : bunkerPts.ToArray(), "IT HEARD YOU", "Down here the walls carry every step. Wait for it to pass.");
                Animation anim = Body(go, ListenerDir + "/Listener@Idle.fbx",
                    new[] { ("Idle", ListenerDir + "/Listener@Idle.fbx"), ("Walk", ListenerDir + "/Listener@Walk.fbx"), ("Run", ListenerDir + "/Listener@Run.fbx"),
                            ("Scream", ListenerDir + "/Listener@Scream.fbx"), ("Attack", DrownedDir + "/Drowned@Attack.fbx") },
                    src => src, 1f);
                if (anim != null) FitHeight(anim.transform, go.transform, 2.3f);
                var an = go.AddComponent<TSF_CreatureAnimator>();
                an.Configure(anim, anim == null ? TSF_C2_DrownedBuilder.StandIn(go.transform, TSF_C2_DrownedBuilder.StandInMaterial()) : null, d, lSteps, lCalm, lHunt,
                    C2("Assets/Audio/Ch2/Drowned/TSF_Drowned_Scream.wav"), null, 1f, 2.6f);
                EditorUtility.SetDirty(d); EditorUtility.SetDirty(an);
                count++;
            }

            // ---- the pump hall: two Drowned lying in the black water, and a Crawler ----
            Bounds pool = Rb("WATER_C3_PumpHall");
            pool.Expand(new Vector3(0f, 6f, 0f));
            float pumpFloor = Rb("BLK_C3_PumpHall_Floor").max.y;
            var poolPts = Grid(pool, pumpFloor, 3f, 0.5f);
            if (poolPts.Count >= 4)
            {
                for (int i = 0; i < 2; i++)
                {
                    Vector3 rest = OnNav(Mark("MARK_Drowned_" + i), 3f);
                    var go = new GameObject("Drowned_" + (i + 1)); go.transform.SetParent(root, false);
                    go.transform.SetPositionAndRotation(rest, Quaternion.Euler(0f, 40f + i * 150f, 0f));
                    Agent(go, 0.35f, 1.8f, 10f);
                    var d = go.AddComponent<TSF_Drowned>();
                    d.Configure(pool, rest, go.transform.eulerAngles.y, poolPts.ToArray(), true, 1.8f);
                    string model = i == 0 ? "Drowned_B" : "Drowned_A";
                    Animation anim = Body(go, DrownedDir + "/" + model + ".fbx", drownedClips, src => TSF_C2_DrownedBuilder.WetMaterial(src, model));
                    var an = go.AddComponent<TSF_CreatureAnimator>();
                    an.Configure(anim, null, d, dSteps, C2("Assets/Audio/Ch2/Drowned/TSF_Drowned_Breath_Calm.wav"), C2("Assets/Audio/Ch2/Drowned/TSF_Drowned_Breath_Hunt.wav"),
                        C2("Assets/Audio/Ch2/Drowned/TSF_Drowned_Scream.wav"), C2("Assets/Audio/Ch2/Drowned/TSF_Drowned_Rise.wav"), 1.0f, 3.0f);
                    EditorUtility.SetDirty(d); EditorUtility.SetDirty(an);
                    count++;
                }
                Vector3 cStart = OnNav(Mark("MARK_Crawler"), 3f);
                Vector3 retreat = poolPts.OrderByDescending(p => (p - cStart).sqrMagnitude).First();
                var cg = new GameObject("Crawler"); cg.transform.SetParent(root, false);
                cg.transform.SetPositionAndRotation(cStart, Quaternion.LookRotation(retreat - cStart == Vector3.zero ? Vector3.forward : new Vector3((retreat - cStart).x, 0f, (retreat - cStart).z)));
                var ca = Agent(cg, 0.45f, 0.9f, 30f); ca.angularSpeed = 400f;
                var crawler = cg.AddComponent<TSF_Crawler>();
                Bounds carea = pool; carea.center = new Vector3(pool.center.x, pumpFloor + 1.5f, pool.center.z); carea.size = new Vector3(pool.size.x, 4f, pool.size.z);
                crawler.Configure(carea, pumpFloor, poolPts.ToArray(), retreat);
                Animation canim = Body(cg, CrawlerDir + "/Crawler.fbx",
                    new[] { ("Walk", CrawlerDir + "/Crawler.fbx"), ("Run", CrawlerDir + "/Crawler@Run.fbx"), ("Scream", CrawlerDir + "/Crawler@Scream.fbx"), ("Attack", CrawlerDir + "/Crawler@Attack.fbx") },
                    src => TSF_C2_DrownedBuilder.WetMaterial(src, "Crawler", "Assets/Art/Characters/Crawler/Materials", new Color(1.15f, 1.15f, 1.2f)));
                if (canim != null)
                {
                    canim.transform.localPosition = new Vector3(0f, 0.4f, 0f);
                    var idle = AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/Art/Characters/Crawler/Crawler_Idle.anim");
                    if (idle != null) { canim.AddClip(idle, "Idle"); canim.clip = idle; }
                }
                var can = cg.AddComponent<TSF_CreatureAnimator>();
                AudioClip[] cSteps = Enumerable.Range(1, 6).Select(i => C2("Assets/Audio/Ch2/Crawler/TSF_Crawler_Step_" + i + ".wav")).Where(c => c != null).ToArray();
                can.Configure(canim, null, crawler, cSteps, C2("Assets/Audio/Ch2/Crawler/TSF_Crawler_Breath_Calm.wav"), C2("Assets/Audio/Ch2/Crawler/TSF_Crawler_Breath_Hunt.wav"),
                    C2("Assets/Audio/Ch2/Crawler/TSF_Crawler_Scream.wav"), null, 0.6f, 4.0f);
                can.ConfigureLocomotion(0.06f, 3.0f, 0.45f, 1.0f);
                EditorUtility.SetDirty(crawler); EditorUtility.SetDirty(can);
                count++;
            }
            else Debug.LogWarning("[TSF C3] Only " + poolPts.Count + " pump hall points on the NavMesh: no Drowned or Crawler placed.");
            Debug.Log("[TSF C3] Creatures placed: " + count + " (5 Watchers, 5 Choir, 3 Listeners, 2 Drowned, 1 Crawler). Field points " + fieldPts.Count + ", hall " + hallPts.Count + ", bunker " + bunkerPts.Count + ", pool " + poolPts.Count + ".");
        }

        private static void FitHeight(Transform body, Transform owner, float height)
        {
            var rs = body.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return;
            Bounds b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
            if (b.size.y > 0.01f) body.localScale *= height / b.size.y;
            b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
            body.position += Vector3.up * (owner.position.y - b.min.y);
        }

        // =========================================================================================== story

        private static void Story()
        {
            var root = new GameObject("TSF_C3_Story").transform;
            Material plastic = Lit("TSF_C3_TapePlastic", new Color(0.08f, 0.08f, 0.09f), 0.6f);
            Material label = Lit("TSF_C3_TapeLabel", new Color(0.85f, 0.8f, 0.65f), 0.2f);
            Material paper = Lit("TSF_C3_Paper", new Color(0.86f, 0.84f, 0.76f), 0.1f);
            Material crate = AssetDatabase.LoadAssetAtPath<Material>(MatDir + "/TSF_C3_Wood.mat");
            Material battMat = Lit("TSF_C3_Battery", new Color(0.12f, 0.12f, 0.12f), 0.5f, 0.3f);
            Material battCap = Lit("TSF_C3_BatteryCap", new Color(0.8f, 0.55f, 0.1f), 0.6f, 0.8f);

            // ---- six tapes; all six open the hidden ending ----
            (string mark, Vector3? fix, string id, string title, string summary, string[] lines)[] tapes =
            {
                ("MARK_Tape_0", null, "c3_pruitt", "Pruitt: gate log", "Pruitt, night shift at the gate: Vance has not come up from the hall in three days, but he still radios every hour, the same words each time.", new[] { "pruitt_1", "pruitt_2" }),
                ("MARK_Tape_1", null, "c3_dorsey", "Dorsey: mast crew", "Dorsey: no power to the array, and the masts sing anyway. Something on the southern relays sings back. Keep the handset off out here.", new[] { "dorsey_1", "dorsey_2" }),
                ("MARK_Tape_2", B(12f, 214f, -7.2f), "c3_vance_a", "Vance: the carrier", "Operator Vance: if the carrier comes back, cancel it with its own shape, inverted. Three pieces: Station Nine, Relay Twelve and North-9. Line them up until the trace goes flat.", new[] { "vance_1", "vance_2" }),
                ("MARK_Tape_3", null, "c3_vance_b", "Vance: what it learned", "Vance: silence is the only thing it cannot repeat. It learned his voice from the night line, and asks for the relays to be fixed one at a time.", new[] { "vance_3", "vance_4" }),
                ("MARK_Tape_4", null, "c3_vance_c", "Vance: last entry", "Vance's last tape: he was going to send the silence. If you are hearing it, it didn't work.", new[] { "vance_5", "vance_6" }),
                ("MARK_Tape_5", null, "c3_memo", "County memo", "A County memo to all units: North-9 is closed, and any voice on the night line calling itself County Dispatch is not them. Do not respond.", new[] { "liaison_1" }),
            };
            foreach (var t in tapes)
            {
                Vector3 at = t.fix ?? Mark(t.mark);
                if (t.mark == "MARK_Tape_3") at = Rb("BLK_C3_PumpPlatform").center + Vector3.up * 0.6f;
                Vector3 floor = FloorAt(at, 1.2f, 3f);
                bool onTop = floor.y > at.y - 1.3f && floor.y > at.y - 0.3f;      // on a desk or a console already
                var holder = new GameObject("Tape_" + t.id).transform; holder.SetParent(root, false);
                holder.position = floor;
                float h = 0f;
                if (!onTop) { h = 0.75f; Box(holder, "Crate", floor + Vector3.up * 0.375f, new Vector3(0.6f, 0.75f, 0.5f), crate); }
                var item = new GameObject("Tape"); item.transform.SetParent(holder, false); item.transform.position = floor + Vector3.up * (h + 0.02f);
                if (InteractLayer >= 0) item.layer = InteractLayer;
                var col = item.AddComponent<BoxCollider>(); col.isTrigger = true; col.size = new Vector3(0.4f, 0.25f, 0.35f); col.center = new Vector3(0f, 0.06f, 0f);
                Box(item.transform, "Cassette", item.transform.position + Vector3.up * 0.008f, new Vector3(0.1f, 0.016f, 0.064f), plastic, false, Quaternion.Euler(0f, 20f, 0f));
                Box(item.transform, "Label", item.transform.position + Vector3.up * 0.009f, new Vector3(0.08f, 0.017f, 0.03f), label, false, Quaternion.Euler(0f, 20f, 0f));
                PointLight(item.transform, "TapeGlint", item.transform.position + new Vector3(0f, 0.45f, 0.2f), new Color(1f, 0.85f, 0.65f), 0.35f, 1.6f);
                var tape = item.AddComponent<TSF_CrewTape>();
                tape.Configure(t.id, t.title, t.summary, t.lines);
                tape.ConfigureSound(true, TSF.Audio.TSF_SoundCategory.Object, 0.1f, 2f);
                EditorUtility.SetDirty(tape);
            }

            // ---- notes ----
            Note(root, B(-3.2f, 22.4f, 0f), "Duty roster, North-9 gate",
                "Gate: Pruitt (nights)\nMast crew: Dorsey, Hale (relief)\nTransmitter hall: Vance (no relief)\n\nKeys to the north door stay in the booth.\nHandsets OFF in the mast field. That is an order now, not advice.", paper, true);
            Note(root, Rb("BLK_C3_Scope_Console").center + new Vector3(-0.15f, 0.7f, 1.4f), "Phase console, operating card",
                "1, 2, 3 - choose a tone.\nA / D - turn its phase. SHIFT for fine.\nA tone is cancelled when its copy runs exactly opposite it: its bar goes green.\nAll three green: the line is flat. Hold ENTER to transmit.\n\nThe console is loud while it is open. Do not stand at it longer than you must.", paper, true);
            Note(root, Rb("BLK_C3_Comms_Console").center + Vector3.up * 0.6f, "Comms log, last page",
                "02:10  Relay Twelve live again. Nobody here turned it on.\n02:31  Carrier on 311. Same as the Station Nine file.\n02:40  Vance: 'It is asking for the relays, one at a time.'\n03:05  Pruitt says the masts are singing. They have no power.\n03:06  Handsets off. All of them.", paper, true);

            // ---- spare batteries ----
            for (int i = 0; i < 5; i++)
            {
                Vector3 at = Mark("MARK_Battery_" + i);
                if (i == 4) at = Rb("BLK_C3_PumpPlatform").center + new Vector3(-2f, 0.6f, 1.5f);
                Vector3 floor = FloorAt(at, 1f, 3f);
                var go = new GameObject("TSF_C3_Battery_" + i); go.transform.SetParent(root, false); go.transform.position = floor;
                if (InteractLayer >= 0) go.layer = InteractLayer;
                var col = go.AddComponent<BoxCollider>(); col.isTrigger = true; col.size = new Vector3(0.45f, 0.35f, 0.45f); col.center = new Vector3(0f, 0.12f, 0f);
                Box(go.transform, "Cell", floor + Vector3.up * 0.05f, new Vector3(0.06f, 0.1f, 0.06f), battMat, false);
                Box(go.transform, "Cap", floor + Vector3.up * 0.105f, new Vector3(0.062f, 0.012f, 0.062f), battCap, false);
                PointLight(go.transform, "BatteryGlint", floor + new Vector3(0f, 0.4f, 0.2f), new Color(1f, 0.9f, 0.6f), 0.3f, 1.4f);
                var b = go.AddComponent<TSF_C3_BatteryPickup>();
                b.ConfigureSound(true, TSF.Audio.TSF_SoundCategory.Object, 0.1f, 2f);
                EditorUtility.SetDirty(b);
            }

            // ---- zones ----
            void Zone(string id, Vector3 c, Vector3 size)
            {
                var z = new GameObject("Zone_" + id); z.transform.SetParent(root, false); z.transform.position = c;
                var box = z.AddComponent<BoxCollider>(); box.isTrigger = true; box.size = size;
                z.AddComponent<TSF_C3_Zone>().Configure(id);
            }
            Bounds gh = Rb("BLK_C3_Guardhouse_Floor");
            Zone("guardhouse", new Vector3(gh.center.x, gh.max.y + 1.2f, gh.center.z), new Vector3(gh.size.x - 0.6f, 2.4f, gh.size.z - 0.6f));
            Zone("field", B(0f, 32f, 1.5f), new Vector3(130f, 5f, 6f));
            Zone("field_mid", B(0f, 88f, 1.5f), new Vector3(140f, 5f, 8f));
            Zone("portal", B(0f, 157f, 1.5f), new Vector3(24f, 6f, 6f));
            Zone("bunker", B(0f, 181f, -6.5f), new Vector3(5f, 3f, 4f));
            Zone("archive", B(11f, 214f, -6.5f), new Vector3(16f, 3f, 15f));
            Zone("hall", B(0f, 259f, -6.5f), new Vector3(38f, 4f, 6f));
            Zone("ending", B(0f, 306f, 1.5f), new Vector3(40f, 5f, 12f));

            // ---- the director ----
            var go2 = new GameObject("TSF_C3_Director");
            var story = go2.AddComponent<TSF_C3_Story>();
            Transform key = Find("TSF_C3_GuardKey"), crank = Find("TSF_C3_Crank");
            TSF_C3_Story.Guide G(string k, Transform t, string l) => new TSF_C3_Story.Guide { key = k, target = t, label = l };
            Transform eye = new GameObject("EndEye").transform; eye.SetParent(go2.transform, false); eye.position = new Vector3(-38f, 21f, -338f);     // high, north-east of the hall, looking back over its roof at the masts
            Transform target = new GameObject("EndTarget").transform; target.SetParent(go2.transform, false); target.position = new Vector3(6f, 9f, -205f);
            story.Configure(new[]
            {
                G("gatehouse", Find("MARK_GuardDoorN"), "GUARDHOUSE"), G("key", key, "KEY"), G("portal", Find("MARK_BlastDoor"), "BUNKER"),
                G("crank", crank, "CRANK"), G("bunker", Find("CHK_Bunker"), "BUNKER"), G("hall", Find("CHK_Hall"), "TRANSMITTER HALL"),
                G("scope", Find("MARK_Scope"), "DISPATCH"), G("exit", Find("MARK_ExitDoor"), "EXIT"),
            }, eye, target);
            EditorUtility.SetDirty(story);

            // ---- dev jumps (editor and development builds): F6 gate, F7 bunker, F8 hall, F2 blast door; F4 the Crawler ----
            var dev = new GameObject("TSF_DevJumps");
            Transform J(string n, Vector3 p, Vector3 look)
            {
                var t = new GameObject(n).transform; t.SetParent(dev.transform, false);
                t.SetPositionAndRotation(OnNav(p) + Vector3.up * 0.1f, Quaternion.LookRotation(look)); return t;
            }
            dev.AddComponent<TSF_DevJump>().Configure(new[]
            {
                J("Jump_Gate", Mark("CHK_Gate"), North), J("Jump_Bunker", Mark("CHK_Bunker"), North),
                J("Jump_Hall", Mark("CHK_Hall") + North * 5f, North), J("Jump_BlastDoor", Mark("MARK_BlastDoor") - North * 4f, North),
            });
            Debug.Log("[TSF C3] Story: 6 tapes, 3 notes, 5 batteries, 8 zones, the director, dev jumps.");
        }

        private static void Note(Transform parent, Vector3 at, string title, string body, Material paper, bool onSurface)
        {
            Vector3 floor = FloorAt(at, 1.2f, 3f);
            var item = new GameObject("Note_" + title.Split(',')[0]); item.transform.SetParent(parent, false);
            item.transform.SetPositionAndRotation(floor + Vector3.up * 0.01f, Quaternion.Euler(0f, 15f, 0f));
            if (InteractLayer >= 0) item.layer = InteractLayer;
            var col = item.AddComponent<BoxCollider>(); col.isTrigger = true; col.size = new Vector3(0.45f, 0.25f, 0.4f); col.center = new Vector3(0f, 0.08f, 0f);
            Box(item.transform, "Pages", item.transform.position + Vector3.up * 0.012f, new Vector3(0.22f, 0.02f, 0.3f), paper, false, item.transform.rotation);
            var note = item.AddComponent<TSF_ReadableNote>();
            note.ConfigureNote(title, body, "Read");
            EditorUtility.SetDirty(note);
        }

        // =========================================================================================== review stills

        private static void ReviewStills()
        {
            string dir = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Review");
            Directory.CreateDirectory(dir);
            (string name, Vector3 eye, Vector3 at)[] shots =
            {
                ("C3_Start", B(0f, -14f, 1.7f), B(0f, 20f, 1.5f)),
                ("C3_Gate", B(4f, 10f, 2.2f), B(0f, 24f, 1.2f)),
                ("C3_Field", B(-6f, 40f, 4f), B(10f, 110f, 10f)),
                ("C3_Portal", B(0f, 148f, 2.5f), B(0f, 166f, -1f)),
                ("C3_Corridor", B(0f, 182f, -6.4f), B(0f, 230f, -6.4f)),
                ("C3_PumpHall", B(28f, 255f, -13f), B(40f, 270f, -15f)),
                ("C3_Hall", B(-15f, 258f, -5f), B(10f, 290f, 0f)),
                ("C3_Console", B(14f, 272f, 1.7f), B(18.2f, 275f, 1.2f)),
                ("C3_Guardhouse", new Vector3(7f, 2.3f, -7.5f), new Vector3(0f, 1.6f, -18f)),
                ("C3_Hut", new Vector3(24.5f, 2f, -43.5f), new Vector3(20f, 1.4f, -52f)),
                ("C3_Comms", new Vector3(3.6f, -6.3f, -183.2f), new Vector3(14f, -7.2f, -192f)),
                ("C3_Archive", new Vector3(-3.3f, -6.2f, -207.2f), new Vector3(-15f, -7.2f, -217f)),
                ("C3_BunkerMap", new Vector3(-1.2f, -6.3f, -179.6f), new Vector3(2.3f, -6.3f, -179.6f)),
                ("C3_BreakerSigns", new Vector3(-1.6f, -6.4f, -182f), new Vector3(2.3f, -6.6f, -189f)),
                ("C3_HallOutside", new Vector3(-38f, 21f, -338f), new Vector3(0f, 7f, -275f)),
                ("C3_Overview", B(-80f, -20f, 70f), B(0f, 130f, 0f)),
            };
            var go = new GameObject("ReviewCam"); var cam = go.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = FogColor; cam.fieldOfView = 62f; cam.farClipPlane = 600f;
            var data = go.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>(); data.renderPostProcessing = true;
            var rt = new RenderTexture(1280, 720, 24);
            cam.targetTexture = rt;
            foreach (var (name, eye, at) in shots)
            {
                go.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(at - eye));
                cam.Render();
                RenderTexture.active = rt;
                var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); tex.Apply();
                File.WriteAllBytes(Path.Combine(dir, name + ".jpg"), tex.EncodeToJPG(88));
                if (name == "C3_Field")
                {
                    EnsureFolder("Assets", "Resources");
                    File.WriteAllBytes("Assets/Resources/TSF_MenuBackdrop_Ch3.png", tex.EncodeToPNG());
                }
                Object.DestroyImmediate(tex);
            }
            RenderTexture.active = null; cam.targetTexture = null; Object.DestroyImmediate(rt); Object.DestroyImmediate(go);
            AssetDatabase.ImportAsset("Assets/Resources/TSF_MenuBackdrop_Ch3.png");
            Debug.Log("[TSF C3] Review stills saved to Review/C3_*.jpg");
        }
    }
}
