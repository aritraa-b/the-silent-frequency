using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace TSF.Editor
{
    /// <summary>
    /// R3 — realistic vegetation. Every low-poly tree, dead tree, bush and rock of TSF_Env_Forest (U7a) gets a realistic
    /// replacement at the same spot and size (pines with 4 LODs + billboard, spruce / fir, bare pine snags, Poly Haven
    /// shrubs, ferns and mossy rocks). The old objects keep their colliders (routes, hiding, NavMesh unchanged) and only
    /// lose their renderers. The forest floor is then dressed from the terrain splat map: ferns, saplings, fallen logs,
    /// stumps and dry branches — only on forest floor / moss, never on the road or the station gravel.
    /// Prefabs are written to Assets/Art/Real/Prefabs/Vegetation.
    /// </summary>
    public static class TSF_R3_VegetationBuilder
    {
        public const string RootName = "TSF_Real_Vegetation";
        private const string Real = "Assets/Art/Real/";
        private const string PrefabDir = Real + "Prefabs/Vegetation/";

        private static readonly string[] Pines = { "Pine_large_1", "Pine_large_2", "Pine_large_3", "Pine_big_1", "Pine_big_2", "Pine_big_3" };
        private static readonly string[] PinesMid = { "Pine_medium_1", "Pine_medium_2", "Pine_medium_3" };
        private static readonly string[] PinesSmall = { "Pine_small_1", "Pine_small_2", "Pine_small_3", "Pine_sapling_1", "Pine_sapling_2", "Pine_sapling_3" };
        private static readonly string[] Conifers = { "Spruce_1", "Fir_1" };

        private class Proto { public GameObject prefab; public float height; public Vector3 size; }
        private static readonly Dictionary<string, Proto> Protos = new Dictionary<string, Proto>();

        // ---------------------------------------------------------------- prefabs

        private static void EnsureFolder(string path)
        {
            string[] parts = path.TrimEnd('/').Split('/');
            string cur = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = cur + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(cur, parts[i]);
                cur = next;
            }
        }

        private static Transform FindDeep(Transform t, string name)
        {
            if (t.name == name) return t;
            foreach (Transform c in t) { var r = FindDeep(c, name); if (r != null) return r; }
            return null;
        }

        /// <summary>Copy a sub-object of an imported model into a clean prefab; LODs from *_LODn children.</summary>
        private static Proto MakePrefab(string fbx, string child, string prefabName, float[] lodHeights, bool billboardLast, bool barkOnly = false, bool shadows = true)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(Real + fbx);
            if (model == null) { Debug.LogError("[TSF R3] Missing model " + Real + fbx + " (run TSF > Real > Reimport All Real Assets)"); return null; }
            Transform src = FindDeep(model.transform, child);
            if (src == null) { Debug.LogError("[TSF R3] " + child + " not found in " + fbx); return null; }

            var go = new GameObject(prefabName);
            var lodRenderers = new List<Renderer>[4];
            for (int i = 0; i < 4; i++) lodRenderers[i] = new List<Renderer>();
            var parts = new List<Transform>();
            if (src.GetComponent<MeshFilter>() != null) parts.Add(src);
            foreach (Transform c in src) if (c.GetComponent<MeshFilter>() != null) parts.Add(c);

            foreach (Transform p in parts)
            {
                int lod = 0;
                int k = p.name.LastIndexOf("_LOD");
                if (k >= 0 && k + 4 < p.name.Length) int.TryParse(p.name.Substring(k + 4, 1), out lod);
                if (lod >= lodHeights.Length) continue;
                if (barkOnly && billboardLast && lod == lodHeights.Length - 1) continue;
                var mf = p.GetComponent<MeshFilter>(); var mr = p.GetComponent<MeshRenderer>();
                var part = new GameObject(p.name);
                part.transform.SetParent(go.transform, false);
                Matrix4x4 m = p.localToWorldMatrix;   // relative to the model asset root, axis conversion included
                part.transform.localPosition = (Vector3)m.GetColumn(3) - src.position;
                part.transform.localRotation = m.rotation;
                part.transform.localScale = m.lossyScale;
                Mesh mesh = mf.sharedMesh;
                Material[] mats = mr.sharedMaterials;
                if (barkOnly) { mesh = BarkMesh(mesh, mats, prefabName + "_LOD" + lod); mats = new[] { System.Array.Find(mats, x => x != null && x.name.StartsWith("Bark")) }; }
                part.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = part.AddComponent<MeshRenderer>();
                r.sharedMaterials = mats;
                bool bb = billboardLast && lod == lodHeights.Length - 1;
                r.shadowCastingMode = bb || !shadows ? ShadowCastingMode.Off : ShadowCastingMode.On;
                r.receiveShadows = !bb;
                r.lightProbeUsage = LightProbeUsage.BlendProbes;
                lodRenderers[lod].Add(r);
            }

            var lg = go.AddComponent<LODGroup>();
            var lods = new List<LOD>();
            for (int i = 0; i < lodHeights.Length; i++)
                if (lodRenderers[i].Count > 0) lods.Add(new LOD(lodHeights[i], lodRenderers[i].ToArray()));
            lg.SetLODs(lods.ToArray());
            lg.fadeMode = LODFadeMode.None;
            lg.RecalculateBounds();

            Bounds b = new Bounds(go.transform.position, Vector3.zero); bool first = true;
            foreach (var r in go.GetComponentsInChildren<MeshRenderer>())
            {
                if (!lodRenderers[0].Contains(r)) continue;
                if (first) { b = r.bounds; first = false; } else b.Encapsulate(r.bounds);
            }
            string path = PrefabDir + prefabName + ".prefab";
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, path);
            Object.DestroyImmediate(go);
            return new Proto { prefab = prefab, height = Mathf.Max(0.05f, b.max.y), size = b.size };
        }

        /// <summary>The bark submesh only — a bare, dead pine.</summary>
        private static Mesh BarkMesh(Mesh src, Material[] mats, string name)
        {
            string path = PrefabDir + "Meshes/" + name + ".asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            int sub = System.Array.FindIndex(mats, x => x != null && x.name.StartsWith("Bark"));
            if (sub < 0) sub = 0;
            var m2 = existing != null ? existing : new Mesh();
            m2.Clear();
            m2.name = name;
            m2.indexFormat = src.indexFormat;
            m2.vertices = src.vertices; m2.normals = src.normals; m2.tangents = src.tangents; m2.uv = src.uv;
            m2.subMeshCount = 1;
            m2.SetTriangles(src.GetTriangles(sub), 0);
            m2.RecalculateBounds();
            if (existing == null) AssetDatabase.CreateAsset(m2, path); else EditorUtility.SetDirty(m2);
            return m2;
        }

        private static void BuildPrefabs()
        {
            EnsureFolder(PrefabDir + "Meshes");
            Protos.Clear();
            // pines: LOD0 > 35 %, LOD1 > 16 %, LOD2 > 6 %, billboard > 0.6 %
            float[] pineLods = { 0.35f, 0.16f, 0.06f, 0.006f };
            foreach (string v in Pines) Add(v, MakePrefab("pine_pack/pine_pack.fbx", v, "TSF_" + v, pineLods, true));
            foreach (string v in PinesMid) Add(v, MakePrefab("pine_pack/pine_pack.fbx", v, "TSF_" + v, pineLods, true));
            foreach (string v in PinesSmall) Add(v, MakePrefab("pine_pack/pine_pack.fbx", v, "TSF_" + v, new[] { 0.3f, 0.12f, 0.05f, 0.02f }, true));
            foreach (string v in Conifers) Add(v, MakePrefab("conifers/conifers.fbx", v, "TSF_" + v, new[] { 0.015f }, false));
            // bare snags from the pine trunks
            foreach (string v in new[] { "Pine_large_1", "Pine_large_3", "Pine_big_3" })
                Add("Snag_" + v, MakePrefab("pine_pack/pine_pack.fbx", v, "TSF_Snag_" + v, new[] { 0.3f, 0.12f, 0.012f, 0.012f }, true, true));
            // floor dressing (single LOD, culled when small on screen)
            foreach (string r in new[] { "rock_moss_set_01_rock01", "rock_moss_set_01_rock02", "rock_moss_set_01_rock03", "rock_moss_set_01_rock04",
                                         "rock_moss_set_01_rock05", "rock_moss_set_01_rock06", "boulder_01" })
                Add(r, MakePrefab("forest_rocks/forest_rocks.fbx", r, "TSF_" + r, new[] { 0.012f }, false));
            foreach (string r in new[] { "rock_moss_set_02_rock07", "rock_moss_set_02_rock08", "rock_moss_set_02_rock09", "rock_moss_set_02_rock10",
                                         "rock_moss_set_02_rock11", "rock_moss_set_02_rock12", "rock_moss_set_02_rock13" })
                Add(r, MakePrefab("forest_rocks/forest_rocks.fbx", r, "TSF_" + r, new[] { 0.02f }, false));
            foreach (string w in new[] { "dead_tree_trunk_02", "dead_tree_trunk", "tree_stump_01", "tree_stump_02" })
                Add(w, MakePrefab("forest_wood/forest_wood.fbx", w, "TSF_" + w, new[] { 0.02f }, false));
            foreach (string w in new[] { "dry_branches_medium_01_a", "dry_branches_medium_01_b", "dry_branches_medium_01_c" })
                Add(w, MakePrefab("forest_wood/forest_wood.fbx", w, "TSF_" + w, new[] { 0.04f }, false, false, false));
            foreach (string p in new[] { "fern_02_a", "fern_02_b", "fern_02_c", "fern_02_d" })
                Add(p, MakePrefab("forest_plants/forest_plants.fbx", p, "TSF_" + p, new[] { 0.035f }, false, false, false));
            foreach (string p in new[] { "shrub_02_a", "shrub_02_b", "shrub_02_c", "shrub_02_d" })
                Add(p, MakePrefab("forest_plants/forest_plants.fbx", p, "TSF_" + p, new[] { 0.03f }, false));
            AssetDatabase.SaveAssets();
        }

        private static void Add(string key, Proto p) { if (p != null) Protos[key] = p; }

        // ---------------------------------------------------------------- placement

        private static Terrain terrain;
        private static float[,,] alpha;
        private static int alphaRes;

        private static float GroundY(Vector3 p, float fallback)
        {
            if (terrain == null) return fallback;
            Vector3 tp = terrain.transform.position, ts = terrain.terrainData.size;
            if (p.x < tp.x || p.z < tp.z || p.x > tp.x + ts.x || p.z > tp.z + ts.z) return fallback;
            return terrain.SampleHeight(p) + tp.y;
        }

        /// <summary>splat weights at a world point: forest floor, road, gravel, moss.</summary>
        private static Vector4 Splat(Vector3 p)
        {
            if (terrain == null || alpha == null) return new Vector4(1, 0, 0, 0);
            Vector3 tp = terrain.transform.position, ts = terrain.terrainData.size;
            int x = Mathf.Clamp(Mathf.RoundToInt((p.x - tp.x) / ts.x * (alphaRes - 1)), 0, alphaRes - 1);
            int z = Mathf.Clamp(Mathf.RoundToInt((p.z - tp.z) / ts.z * (alphaRes - 1)), 0, alphaRes - 1);
            return new Vector4(alpha[z, x, 0], alpha[z, x, 1], alpha[z, x, 2], alpha[z, x, 3]);
        }

        private static GameObject Place(string key, Transform parent, Vector3 pos, float yaw, float scale, float sink)
        {
            if (!Protos.TryGetValue(key, out Proto p)) return null;
            var go = (GameObject)PrefabUtility.InstantiatePrefab(p.prefab, parent);
            go.transform.position = pos - new Vector3(0f, sink * scale, 0f);
            go.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            go.transform.localScale = Vector3.one * scale;
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.OccludeeStatic);
            foreach (Transform c in go.transform)
                GameObjectUtility.SetStaticEditorFlags(c.gameObject, StaticEditorFlags.OccludeeStatic | StaticEditorFlags.ReflectionProbeStatic);
            return go;
        }

        /// <summary>World bounds from the mesh (a disabled renderer reports empty bounds).</summary>
        private static Bounds WorldBounds(MeshRenderer r)
        {
            var mf = r.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) return r.bounds;
            Bounds lb = mf.sharedMesh.bounds; Matrix4x4 m = r.transform.localToWorldMatrix;
            var wb = new Bounds(m.MultiplyPoint3x4(lb.center), Vector3.zero);
            for (int i = 0; i < 8; i++)
                wb.Encapsulate(m.MultiplyPoint3x4(lb.center + Vector3.Scale(lb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1))));
            return wb;
        }

        /// <summary>
        /// Solid trunk fitted to the tree's own bark: the bark vertices 0.2-1.3 m above the ground give the trunk's
        /// centre and its radius there (flared roots included), so a body can't sink into it in third person.
        /// </summary>
        private static void Trunk(GameObject tree, float scale)
        {
            if (tree == null) return;
            foreach (var old in tree.GetComponents<CapsuleCollider>()) Object.DestroyImmediate(old);
            float ls = Mathf.Max(0.05f, tree.transform.lossyScale.y);
            Vector3 basePos = tree.transform.position;

            var pts = new List<Vector2>();
            Renderer[] rs = null;
            var lod = tree.GetComponent<LODGroup>();
            if (lod != null && lod.GetLODs().Length > 0) rs = lod.GetLODs()[0].renderers;
            if (rs == null || rs.Length == 0) rs = tree.GetComponentsInChildren<MeshRenderer>(true);
            foreach (Renderer r in rs)
            {
                var mf = r != null ? r.GetComponent<MeshFilter>() : null;
                if (mf == null || mf.sharedMesh == null) continue;
                Mesh m = mf.sharedMesh;
                Vector3[] vs = m.vertices;
                Matrix4x4 w = r.transform.localToWorldMatrix;
                var mats = r.sharedMaterials;
                for (int sm = 0; sm < m.subMeshCount; sm++)
                {
                    string mn = sm < mats.Length && mats[sm] != null ? mats[sm].name.ToLowerInvariant() : "";
                    if (!mn.Contains("bark") && !mn.Contains("trunk")) continue;
                    foreach (int i in m.GetTriangles(sm))
                    {
                        Vector3 p = w.MultiplyPoint3x4(vs[i]);
                        float h = p.y - basePos.y;
                        if (h > 0.2f && h < 1.3f) pts.Add(new Vector2(p.x, p.z));
                    }
                }
            }

            Vector2 centre = new Vector2(basePos.x, basePos.z);
            float radius = 0.35f * Mathf.Max(0.3f, scale);              // fallback when no bark is found
            if (pts.Count >= 12)
            {
                Vector2 sum = Vector2.zero; foreach (var q in pts) sum += q;
                centre = sum / pts.Count;
                var d = new List<float>(pts.Count);
                foreach (var q in pts) d.Add(Vector2.Distance(q, centre));
                d.Sort();
                radius = d[Mathf.Clamp(Mathf.RoundToInt(d.Count * 0.85f), 0, d.Count - 1)];
            }
            radius = Mathf.Clamp(radius, 0.12f, 1.1f);

            var cap = tree.AddComponent<CapsuleCollider>();
            cap.direction = 1;
            Vector3 localCentre = tree.transform.InverseTransformPoint(new Vector3(centre.x, basePos.y + 3f, centre.y));
            cap.center = localCentre;
            cap.radius = radius / ls;
            cap.height = 6f / ls;
        }

        /// <summary>Mesh collider from the rock's own mesh (static, so not convex).</summary>
        private static void RockCollider(GameObject rock)
        {
            var mf = rock.GetComponentInChildren<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) return;
            var mc = mf.gameObject.AddComponent<MeshCollider>();
            mc.sharedMesh = mf.sharedMesh;
            mc.convex = false;                 // static rocks: a plain mesh collider (convex hulls over 256 faces only warned and got clipped)
        }

        private static string Pick(System.Random rng, string[] keys) => keys[rng.Next(keys.Length)];

        public static void AddToOpenScene()
        {
            BuildPrefabs();
            if (Protos.Count == 0) return;

            GameObject old = GameObject.Find(RootName);
            if (old != null) Object.DestroyImmediate(old);
            var root = new GameObject(RootName).transform;
            var tTrees = new GameObject("Trees").transform; tTrees.SetParent(root, false);
            var tFar = new GameObject("FarRing").transform; tFar.SetParent(root, false);
            var tUnder = new GameObject("Undergrowth").transform; tUnder.SetParent(root, false);
            var tRocks = new GameObject("Rocks").transform; tRocks.SetParent(root, false);
            var tWood = new GameObject("DeadWood").transform; tWood.SetParent(root, false);

            terrain = null;
            var tgo = GameObject.Find("TSF_Terrain_Real");
            if (tgo != null) terrain = tgo.GetComponent<Terrain>();
            if (terrain != null)
            {
                alphaRes = terrain.terrainData.alphamapResolution;
                alpha = terrain.terrainData.GetAlphamaps(0, 0, alphaRes, alphaRes);
            }
            else Debug.LogWarning("[TSF R3] TSF_Terrain_Real not found — run R2 first; using old ground heights.");

            var rng = new System.Random(7101);
            int trees = 0, snags = 0, bushes = 0, rocks = 0, hidden = 0;
            var occupied = new List<Vector4>(); // x, z, radius

            GameObject forest = GameObject.Find(TSF_U7a_EnvironmentBuilder.RootName);
            if (forest == null) { Debug.LogError("[TSF R3] " + TSF_U7a_EnvironmentBuilder.RootName + " not found (U7a forest)."); return; }

            foreach (MeshRenderer r in forest.GetComponentsInChildren<MeshRenderer>(true))
            {
                string n = r.gameObject.name;
                Bounds b = WorldBounds(r);
                Vector3 c = b.center;
                bool tree = n.StartsWith("TSF_Env_ReplPine") || n.StartsWith("TSF_Env_TreeX") || n.StartsWith("TSF_Env_FarTree")
                            || n.StartsWith("TSF_Env_PineA") || n.StartsWith("TSF_Env_PineB") || n.StartsWith("TSF_Env_PineC");
                bool dead = n.StartsWith("TSF_Env_ReplDead") || n.StartsWith("TSF_Env_DeadTree");
                bool bush = n.StartsWith("TSF_Env_ReplBush") || n.StartsWith("TSF_Env_Bush");
                bool rock = n.StartsWith("TSF_Env_ReplRock") || n.StartsWith("TSF_Env_RockX") || n.StartsWith("TSF_Env_Rock");
                if (!(tree || dead || bush || rock)) continue;
                if (b.center.y < -500f) { r.enabled = false; continue; } // prototype parked under the world
                float yaw = (float)rng.NextDouble() * 360f;
                Vector3 g = new Vector3(c.x, GroundY(c, b.min.y), c.z);
                float h = b.size.y;

                if (tree)
                {
                    bool far = n.StartsWith("TSF_Env_FarTree");
                    // play area: about half spruce/fir, half tall pines; far ring: mostly pines (billboard LODs keep it cheap)
                    double roll = rng.NextDouble();
                    string key = roll < (far ? 0.3 : 0.5) ? Pick(rng, Conifers) : (h < 14f ? Pick(rng, PinesMid) : Pick(rng, Pines));
                    float s = Mathf.Clamp(h / Protos[key].height, 0.8f, 1.3f) * (0.92f + 0.16f * (float)rng.NextDouble());
                    Trunk(Place(key, far ? tFar : tTrees, g, yaw, s, 0.15f), s);
                    occupied.Add(new Vector4(c.x, c.z, 1.6f, 0));
                    trees++;
                }
                else if (dead)
                {
                    string key = "Snag_" + Pick(rng, new[] { "Pine_large_1", "Pine_large_3", "Pine_big_3" });
                    float s = Mathf.Clamp(h / Protos[key].height, 0.5f, 1.1f);
                    Trunk(Place(key, tTrees, g, yaw, s, 0.15f), s);
                    // a fallen trunk or stump beside some of them
                    if (rng.NextDouble() < 0.6)
                    {
                        Vector3 o = Quaternion.Euler(0, yaw, 0) * new Vector3(2.2f, 0, 0.5f);
                        Vector3 q = c + o; q.y = GroundY(q, g.y);
                        Place(rng.NextDouble() < 0.5 ? "tree_stump_01" : "dead_tree_trunk", tWood, q, yaw + 70f, 0.9f + 0.3f * (float)rng.NextDouble(), 0.05f);
                    }
                    occupied.Add(new Vector4(c.x, c.z, 2.5f, 0));
                    snags++;
                }
                else if (bush)
                {
                    // a shrub with ferns at its feet
                    string key = "shrub_02_" + "abcd"[rng.Next(4)];
                    float s = Mathf.Clamp(Mathf.Max(b.size.x, b.size.z) / Mathf.Max(0.5f, Mathf.Max(Protos[key].size.x, Protos[key].size.z)), 0.8f, 1.6f);
                    Place(key, tUnder, g, yaw, s, 0.03f);
                    for (int i = 0; i < 2; i++)
                    {
                        Vector3 o = Quaternion.Euler(0, yaw + 150f * i, 0) * new Vector3(0.7f * s, 0, 0.2f);
                        Vector3 q = c + o; q.y = GroundY(q, g.y);
                        Place("fern_02_" + "abcd"[rng.Next(4)], tUnder, q, yaw + 90f * i, 0.9f + 0.4f * (float)rng.NextDouble(), 0.02f);
                    }
                    occupied.Add(new Vector4(c.x, c.z, 1.2f, 0));
                    bushes++;
                }
                else
                {
                    bool small = n.StartsWith("TSF_Env_ReplRockS") || n.StartsWith("TSF_Env_RockSmall") || Mathf.Max(b.size.x, b.size.z) < 0.9f;
                    string key = small ? "rock_moss_set_02_rock" + (7 + rng.Next(7)).ToString("00")
                                       : (rng.NextDouble() < 0.25 ? "boulder_01" : "rock_moss_set_01_rock0" + (1 + rng.Next(6)));
                    // match the footprint of the old rock so its collider still fits
                    float foot = Mathf.Max(b.size.x, b.size.z), pf = Mathf.Max(Protos[key].size.x, Protos[key].size.z);
                    float s = Mathf.Clamp(foot / Mathf.Max(0.1f, pf) * 1.05f, 0.15f, 2.5f);
                    var rockGo = Place(key, tRocks, g, yaw, s, 0.12f);
                    if (rockGo != null && foot > 0.6f) RockCollider(rockGo);
                    occupied.Add(new Vector4(c.x, c.z, foot * 0.6f, 0));
                    rocks++;
                }
                r.enabled = false; hidden++;
            }

            // ------------------------------------------------ forest floor dressing from the splat map
            int ferns = 0, saplings = 0, logs = 0, branches = 0;
            if (terrain != null)
            {
                Physics.SyncTransforms();
                Vector3 tp = terrain.transform.position, ts = terrain.terrainData.size;
                string[] logKeys = { "dead_tree_trunk_02", "dead_tree_trunk", "tree_stump_01", "tree_stump_02" };
                for (int i = 0; i < 9000; i++)
                {
                    float x = tp.x + 6f + (float)rng.NextDouble() * (ts.x - 12f);
                    float z = tp.z + 6f + (float)rng.NextDouble() * (ts.z - 12f);
                    var p = new Vector3(x, 0f, z);
                    Vector4 w = Splat(p);
                    float forestW = w.x + w.w;
                    if (forestW < 0.85f || w.y > 0.05f || w.z > 0.1f) continue;   // keep off road and gravel
                    // also keep a margin from road / gravel edges
                    bool nearOpen = false;
                    for (int k = 0; k < 4 && !nearOpen; k++)
                    {
                        Vector3 q = p + Quaternion.Euler(0, 90 * k, 0) * new Vector3(2.5f, 0, 0);
                        Vector4 wq = Splat(q); if (wq.y > 0.1f || wq.z > 0.2f) nearOpen = true;
                    }
                    if (nearOpen) continue;
                    bool clash = false;
                    foreach (var o in occupied)
                    {
                        float dx = o.x - x, dz = o.y - z;
                        if (dx * dx + dz * dz < o.z * o.z) { clash = true; break; }
                    }
                    if (clash) continue;
                    p.y = GroundY(p, 0f);
                    // stay clear of buildings and other solid things (the terrain itself is ignored)
                    bool solid = false;
                    foreach (Collider col in Physics.OverlapSphere(p + Vector3.up * 1.0f, 0.9f, ~0, QueryTriggerInteraction.Ignore))
                    {
                        if (col is TerrainCollider || col.bounds.size.x > 60f || col.bounds.size.z > 60f) continue;   // ground pieces
                        if (col is CharacterController) continue;
                        solid = true; break;
                    }
                    if (solid) continue;
                    float yaw = (float)rng.NextDouble() * 360f;
                    double roll = rng.NextDouble();
                    if (roll < 0.62 && ferns < 520)
                    {
                        Place("fern_02_" + "abcd"[rng.Next(4)], tUnder, p, yaw, 0.8f + 0.7f * (float)rng.NextDouble(), 0.02f);
                        occupied.Add(new Vector4(x, z, 0.6f, 0)); ferns++;
                    }
                    else if (roll < 0.80 && saplings < 110)
                    {
                        Place(Pick(rng, PinesSmall), tUnder, p, yaw, 0.8f + 0.5f * (float)rng.NextDouble(), 0.05f);
                        occupied.Add(new Vector4(x, z, 1.2f, 0)); saplings++;
                    }
                    else if (roll < 0.90 && branches < 140)
                    {
                        Place("dry_branches_medium_01_" + "abc"[rng.Next(3)], tWood, p, yaw, 0.9f + 0.4f * (float)rng.NextDouble(), 0.03f);
                        occupied.Add(new Vector4(x, z, 0.8f, 0)); branches++;
                    }
                    else if (logs < 46)
                    {
                        string key = logKeys[rng.Next(logKeys.Length)];
                        var go = Place(key, tWood, p, yaw, 0.85f + 0.35f * (float)rng.NextDouble(), 0.08f);
                        if (go != null)
                        {
                            // solid, so the player and the Listener walk around it
                            Bounds lb = Protos[key].size.magnitude > 0 ? new Bounds(Vector3.up * Protos[key].size.y * 0.5f, Protos[key].size) : new Bounds();
                            var bc = go.AddComponent<BoxCollider>();
                            bc.center = lb.center; bc.size = new Vector3(lb.size.x * 0.85f, lb.size.y * 0.8f, lb.size.z * 0.85f);
                        }
                        occupied.Add(new Vector4(x, z, 2.4f, 0)); logs++;
                    }
                }
            }

            Debug.Log("[TSF R3] Realistic vegetation: " + trees + " trees, " + snags + " snags, " + bushes + " shrubs, " + rocks + " rocks replaced ("
                      + hidden + " low-poly renderers hidden, colliders kept); floor: " + ferns + " ferns, " + saplings + " saplings, "
                      + branches + " branch piles, " + logs + " logs/stumps.");
        }

        [MenuItem("TSF/R3/Fit Tree And Rock Colliders In Open Scene")]
        public static void FitCollidersInOpenScene()
        {
            if (EditorApplication.isPlaying) { Debug.LogWarning("[TSF R3] Stop Play mode first."); return; }
            GameObject root = GameObject.Find(RootName);
            if (root == null) { Debug.LogError("[TSF R3] " + RootName + " not found — build the vegetation first."); return; }
            int trees = 0, rocks = 0; float rMin = 9f, rMax = 0f;
            foreach (string group in new[] { "Trees", "FarRing" })
            {
                Transform g = root.transform.Find(group);
                if (g == null) continue;
                foreach (Transform t in g)
                {
                    if (t.name.Contains("sapling")) continue;
                    Trunk(t.gameObject, t.lossyScale.y);
                    var cap = t.GetComponent<CapsuleCollider>();
                    if (cap != null) { float r = cap.radius * t.lossyScale.y; rMin = Mathf.Min(rMin, r); rMax = Mathf.Max(rMax, r); }
                    trees++;
                }
            }
            Transform rg = root.transform.Find("Rocks");
            if (rg != null)
                foreach (Transform t in rg)
                {
                    if (t.GetComponentInChildren<Collider>() != null) continue;
                    var mr = t.GetComponentInChildren<MeshRenderer>();
                    if (mr == null || Mathf.Max(mr.bounds.size.x, mr.bounds.size.z) <= 0.6f) continue;
                    RockCollider(t.gameObject); rocks++;
                }
            var scene = EditorSceneManager.GetActiveScene();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log($"[TSF R3] Colliders fitted: {trees} trunks (radius {rMin:0.00}-{rMax:0.00} m at the base), {rocks} rocks newly solid.");
        }

        [MenuItem("TSF/R3/Build Realistic Vegetation In Open Scene")]
        public static void ApplyToOpenScene()
        {
            if (EditorApplication.isPlaying) { Debug.LogWarning("[TSF R3] Stop Play mode first."); return; }
            AddToOpenScene();
            if (GameObject.Find("TSF_NavMeshSurface") != null) TSF_U5a_ListenerBuilder.BakeNavMesh();
            var scene = EditorSceneManager.GetActiveScene();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }
    }
}
