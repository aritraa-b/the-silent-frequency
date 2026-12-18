using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace TSF.Editor
{
    /// <summary>
    /// Chapter 2, round 2 of the art pass: the last blockout shapes in Harlow become real-looking architecture.
    ///  - The church: stone nave with lancet windows, gabled slate roof, a bell tower with louvred openings and a spire.
    ///  - The diner and the gas station shop: generated buildings (shopfronts, sills, parapets); the gas canopy gets a
    ///    painted fascia, steel posts and two pump islands.
    ///  - The exchange and the hardware store: their outside walls get windows with frames and sills, floor bands and
    ///    a cornice (overlaid on the solid walls, never over a doorway; the interiors are untouched).
    ///  - The rail line: a steel through-truss bridge on concrete abutments, and real track all the way (rails on
    ///    timber sleepers, a gravel ballast bed, a sloped embankment).
    ///  - The broken road bridge: concrete parapets along both halves.
    /// Blockout boxes keep their colliders (gameplay unchanged); only their renderers are hidden.
    /// Runs before the NavMesh is baked (the embankment's collider changes shape).
    /// </summary>
    public static class TSF_C2_TownDressBuilder
    {
        private const string Tex = "Assets/Art/Ch2/Textures/";

        public static void AddToOpenScene()
        {
            var old = GameObject.Find("TSF_C2_TownDress");
            if (old != null) Object.DestroyImmediate(old);
            var root = new GameObject("TSF_C2_TownDress");
            TSF_C2_CityBuilder.LoadMaterials();
            var rng = new System.Random(41);
            int n = 0;
            n += Church(root.transform) ? 1 : 0;
            n += SmallBuilding(root.transform, "BLK_Diner", 1, 2, rng) ? 1 : 0;
            n += SmallBuilding(root.transform, "BLK_GasShop", 1, 1, rng) ? 1 : 0;
            n += GasCanopy(root.transform) ? 1 : 0;
            n += Facades(root.transform, "BLK_Ex_Roof", new[] { 0f, 4.5f }, 9f, rng) ? 1 : 0;
            n += Facades(root.transform, "BLK_Hardware_Roof", new[] { 0f }, 6f, rng) ? 1 : 0;
            n += Railway(root.transform) ? 1 : 0;
            n += RoadBridge(root.transform) ? 1 : 0;
            Debug.Log("[TSF C2] Town dressing: " + n + " of 8 pieces built (church, diner, gas shop, canopy, exchange and hardware facades, railway, road bridge).");
        }

        // ------------------------------------------------------------------ helpers
        private static Bounds? B(string name)
        {
            GameObject g = GameObject.Find(name);
            if (g == null) return null;
            var r = g.GetComponent<Renderer>();
            if (r != null) return r.bounds;
            var c = g.GetComponent<Collider>();
            return c != null ? c.bounds : (Bounds?)null;
        }

        private static void Hide(string name)
        {
            GameObject g = GameObject.Find(name);
            if (g != null && g.GetComponent<Renderer>() != null) g.GetComponent<Renderer>().enabled = false;
        }

        private static Material Pbr(string name, string id, float metres, float tint, float smooth, float metal)
        {
            string dir = Tex + id + "/";
            Texture2D albedo = TexAsset(dir + id + "_Diffuse.jpg", false), normal = TexAsset(dir + id + "_nor_gl.jpg", true);
            string path = "Assets/Art/Ch2/" + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
            m.SetColor("_BaseColor", new Color(tint, tint, tint));
            m.SetFloat("_Smoothness", smooth); m.SetFloat("_Metallic", metal);
            if (albedo != null) m.SetTexture("_BaseMap", albedo);
            if (normal != null) { m.SetTexture("_BumpMap", normal); m.SetFloat("_BumpScale", 1f); m.EnableKeyword("_NORMALMAP"); }
            m.SetTextureScale("_BaseMap", Vector2.one / metres);
            EditorUtility.SetDirty(m);
            return m;
        }

        private static Texture2D TexAsset(string path, bool normal)
        {
            var ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (ti == null) { Debug.LogWarning("[TSF C2] Missing texture " + path); return null; }
            bool dirty = false;
            if (normal && ti.textureType != TextureImporterType.NormalMap) { ti.textureType = TextureImporterType.NormalMap; dirty = true; }
            if (ti.maxTextureSize > 2048) { ti.maxTextureSize = 2048; dirty = true; }
            if (ti.wrapMode != TextureWrapMode.Repeat) { ti.wrapMode = TextureWrapMode.Repeat; dirty = true; }
            if (ti.anisoLevel < 4) { ti.anisoLevel = 4; dirty = true; }
            if (dirty) ti.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        private static Material Paint(string name, Color c, float smooth, float metal = 0f) => TSF_C2_CityBuilder.Lit(name, c, smooth, metal, null);
        private static Material Load(string path) => AssetDatabase.LoadAssetAtPath<Material>(path);

        // ------------------------------------------------------------------ the church
        private static bool Church(Transform parent)
        {
            Bounds? cb = B("BLK_Church"), sb = B("BLK_ChurchSteeple");
            if (cb == null) return false;
            Bounds b = cb.Value;
            Material stone = Load("Assets/Art/Ch2/Weather/TSF_C2_WetStone.mat"), trim = Load("Assets/Art/Ch2/Weather/TSF_C2_WetSidewalk.mat");
            Material slate = Pbr("TSF_C2_Slate", "damaged_concrete_floor", 3f, 0.28f, 0.55f, 0f);
            Material wood = Load("Assets/Art/Ch2/Weather/TSF_C2_WetPlanks.mat");
            Material glass = Paint("TSF_C2_CityVoid", new Color(0.012f, 0.011f, 0.01f), 0.05f);
            Material lit = Paint("TSF_C2_ChurchCandle", new Color(0.3f, 0.18f, 0.08f), 0.5f);
            lit.EnableKeyword("_EMISSION"); lit.SetColor("_EmissionColor", new Color(1f, 0.5f, 0.2f) * 1.2f); lit.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            // subs: 0 stone, 1 trim, 2 slate, 3 dark glass, 4 candle-lit glass, 5 wood
            var mb = new TSF_C2_CityBuilder.MB();
            float x0 = b.min.x, x1 = b.max.x, z0 = b.min.z, z1 = b.max.z, eave = b.max.y, ridge = eave + (x1 - x0) * 0.22f;
            float cx = b.center.x;
            Vector3 front = sb.HasValue && Mathf.Abs(sb.Value.center.z - z1) < Mathf.Abs(sb.Value.center.z - z0) ? Vector3.forward : Vector3.back;
            // long walls (normals +-x): five bays of tall lancet windows, buttresses between
            foreach (float sx in new[] { -1f, 1f })
            {
                Vector3 nrm = new Vector3(sx, 0f, 0f), t = Vector3.Cross(Vector3.up, nrm).normalized;
                float L = z1 - z0; Vector3 o = new Vector3(sx > 0 ? x1 : x0, b.min.y, (sx > 0 ? z1 : z0));
                Vector3 P(float u, float y, float d) => o + t * u + Vector3.up * y - nrm * d;
                int bays = Mathf.Max(3, Mathf.RoundToInt(L / 4f)); float bw = L / bays;
                for (int i = 0; i < bays; i++)
                {
                    float u0 = i * bw, u1 = u0 + bw, uc = (u0 + u1) * 0.5f;
                    int pane = (i == 2 && sx > 0) ? 4 : 3;
                    TSF_C2_CityBuilder.Opening(mb, P, nrm, t, u0, u1, 0f, eave, uc - 0.55f, uc + 0.55f, 2.4f, eave - 2.6f, 0.4f, pane, true);
                    if (i > 0) mb.Box(0, P(u0 - 0.35f, 0f, -0.6f) - new Vector3(0, 0, 0), P(u0 + 0.35f, eave * 0.7f, 0f));   // buttress
                }
                // eave cornice
                TSF_C2_CityBuilder.Band(mb, P, nrm, t, L, eave - 0.3f, 0.3f, 0.2f);
            }
            // gable ends (normals +-z): wall, gable triangle, the west door and a round-headed window above
            foreach (float sz in new[] { -1f, 1f })
            {
                Vector3 nrm = new Vector3(0f, 0f, sz), t = Vector3.Cross(Vector3.up, nrm).normalized;
                float L = x1 - x0; Vector3 o = new Vector3(sz > 0 ? x0 : x1, b.min.y, sz > 0 ? z1 : z0);
                Vector3 P(float u, float y, float d) => o + t * u + Vector3.up * y - nrm * d;
                bool isFront = (sz > 0) == (front == Vector3.forward);
                float uc = L * 0.5f;
                if (isFront)
                {
                    TSF_C2_CityBuilder.Opening(mb, P, nrm, t, 0f, uc - 2.4f, 0f, eave, uc - 4.6f, uc - 3.6f, 2.6f, eave - 3f, 0.35f, 3, true);
                    TSF_C2_CityBuilder.Opening(mb, P, nrm, t, uc + 2.4f, L, 0f, eave, uc + 3.6f, uc + 4.6f, 2.6f, eave - 3f, 0.35f, 3, true);
                    mb.Quad(0, P(uc - 2.4f, 0f, 0f), P(uc + 2.4f, 0f, 0f), P(uc + 2.4f, eave, 0f), P(uc - 2.4f, eave, 0f), nrm);   // behind the tower
                }
                else TSF_C2_CityBuilder.Opening(mb, P, nrm, t, 0f, L, 0f, eave, uc - 1.4f, uc + 1.4f, 2.6f, eave - 1.6f, 0.4f, 3, true);
                mb.Tri(0, P(0f, eave, 0f), P(L, eave, 0f), P(uc, ridge, 0f), nrm);
                mb.Box(1, P(uc - 0.15f, ridge, -0.05f), P(uc + 0.15f, ridge + 1.4f, 0.25f));             // a stone cross-post on the gable
            }
            // slate roof, overhanging
            float ov = 0.5f;
            Vector3 rA = new Vector3(x0 - ov, eave - 0.2f, z0 - ov), rB = new Vector3(cx, ridge + 0.15f, z0 - ov), rC = new Vector3(cx, ridge + 0.15f, z1 + ov), rD = new Vector3(x0 - ov, eave - 0.2f, z1 + ov);
            mb.Quad(2, rA, rB, rC, rD, Vector3.Cross(rB - rA, rD - rA).y > 0 ? Vector3.Cross(rB - rA, rD - rA).normalized : -Vector3.Cross(rB - rA, rD - rA).normalized);
            Vector3 sA = new Vector3(x1 + ov, eave - 0.2f, z0 - ov), sD = new Vector3(x1 + ov, eave - 0.2f, z1 + ov);
            mb.Quad(2, sA, rB, rC, sD, Vector3.Cross(rB - sA, sD - sA).y > 0 ? Vector3.Cross(rB - sA, sD - sA).normalized : -Vector3.Cross(rB - sA, sD - sA).normalized);
            // the tower: stone shaft, door, louvred belfry, cornice, slate spire
            if (sb.HasValue)
            {
                Bounds s = sb.Value;
                float tx0 = s.min.x - 0.6f, tx1 = s.max.x + 0.6f;
                float tzIn = front == Vector3.forward ? s.min.z : s.max.z, tzOut = front == Vector3.forward ? s.max.z + 0.3f : s.min.z - 0.3f;
                float tz0 = Mathf.Min(tzIn, tzOut), tz1 = Mathf.Max(tzIn, tzOut), top = s.max.y;
                float tcx = (tx0 + tx1) * 0.5f, tcz = (tz0 + tz1) * 0.5f, hw = (tx1 - tx0) * 0.5f, hd = (tz1 - tz0) * 0.5f;
                Vector3[] ns = { Vector3.forward, Vector3.right, Vector3.back, Vector3.left };
                foreach (Vector3 nrm in ns)
                {
                    Vector3 t = Vector3.Cross(Vector3.up, nrm).normalized;
                    float half = Mathf.Abs(nrm.x) > 0.5f ? hw : hd, L = (Mathf.Abs(nrm.x) > 0.5f ? hd : hw) * 2f;
                    Vector3 o = new Vector3(tcx, b.min.y, tcz) + nrm * half - t * (L * 0.5f);
                    Vector3 P(float u, float y, float d) => o + t * u + Vector3.up * y - nrm * d;
                    float uc = L * 0.5f;
                    if (nrm == front) TSF_C2_CityBuilder.Opening(mb, P, nrm, t, 0f, L, 0f, 6f, uc - 1.2f, uc + 1.2f, 0f, 3.6f, 0.45f, 5, false);      // the door: old boards
                    else mb.Quad(0, P(0f, 0f, 0f), P(L, 0f, 0f), P(L, 6f, 0f), P(0f, 6f, 0f), nrm);
                    mb.Quad(0, P(0f, 6f, 0f), P(L, 6f, 0f), P(L, top - 5f, 0f), P(0f, top - 5f, 0f), nrm);
                    TSF_C2_CityBuilder.Opening(mb, P, nrm, t, 0f, L, top - 5f, top, uc - 0.8f, uc + 0.8f, top - 4.4f, top - 1.2f, 0.5f, 3, true);   // belfry
                    for (int k = 0; k < 5; k++) { float y = top - 4.2f + k * 0.6f; mb.Beam(5, P(uc - 0.75f, y, 0.25f), P(uc + 0.75f, y + 0.1f, 0.25f), 0.06f, 0.08f); }   // louvres
                    TSF_C2_CityBuilder.Band(mb, P, nrm, t, L, top - 0.35f, 0.35f, 0.25f);
                }
                Vector3 apex = new Vector3(tcx, top + 9f, tcz);
                Vector3 c0 = new Vector3(tx0 - 0.25f, top, tz0 - 0.25f), c1 = new Vector3(tx1 + 0.25f, top, tz0 - 0.25f), c2 = new Vector3(tx1 + 0.25f, top, tz1 + 0.25f), c3 = new Vector3(tx0 - 0.25f, top, tz1 + 0.25f);
                mb.Tri(2, c0, c1, apex, Vector3.back + Vector3.up * 0.2f); mb.Tri(2, c1, c2, apex, Vector3.right + Vector3.up * 0.2f);
                mb.Tri(2, c2, c3, apex, Vector3.forward + Vector3.up * 0.2f); mb.Tri(2, c3, c0, apex, Vector3.left + Vector3.up * 0.2f);
                mb.Beam(1, apex, apex + Vector3.up * 1.6f, 0.1f, 0.1f);
                mb.Beam(1, apex + Vector3.up * 1.1f + Vector3.left * 0.45f, apex + Vector3.up * 1.1f + Vector3.right * 0.45f, 0.1f, 0.1f);   // the cross
                Hide("BLK_ChurchSteeple");
            }
            TSF_C2_CityBuilder.Emit(parent, "Church", Vector3.zero, 0f, mb, new[] { stone, trim, slate, glass, lit, wood }, true);
            Hide("BLK_Church");
            return true;
        }

        // ------------------------------------------------------------------ diner, gas shop
        private static bool SmallBuilding(Transform parent, string block, int floors, int style, System.Random rng)
        {
            Bounds? bb = B(block);
            if (bb == null) return false;
            Bounds b = bb.Value;
            int front = Mathf.Abs(b.center.x) > Mathf.Abs(b.center.z) * 0.2f ? (b.center.x > 0 ? 3 : 1) : (b.center.z > 0 ? 2 : 0);   // facing Main Street (x = 0)
            if (block == "BLK_GasShop") front = b.center.x > 0 ? 3 : 1;
            var go = TSF_C2_CityBuilder.Build(block + "_Real", parent, new Vector3(b.center.x, b.min.y, b.center.z), b.size.x, b.size.z, 0f, floors, style, front, true, rng, b.size.y);
            if (go != null) Hide(block);
            return go != null;
        }

        private static bool GasCanopy(Transform parent)
        {
            Bounds? cb = B("BLK_GasCanopy");
            if (cb == null) return false;
            Bounds c = cb.Value;
            Material white = Paint("TSF_C2_CanopyWhite", new Color(0.72f, 0.71f, 0.68f), 0.35f, 0.2f);
            Material red = Paint("TSF_C2_CanopyRed", new Color(0.5f, 0.07f, 0.05f), 0.4f, 0.1f);
            Material steel = Paint("TSF_C2_LampMetal", new Color(0.08f, 0.08f, 0.075f), 0.35f, 0.5f);
            Material concrete = Load("Assets/Art/Ch2/Weather/TSF_C2_WetSidewalk.mat");
            Material screen = Paint("TSF_C2_CityVoid", new Color(0.012f, 0.011f, 0.01f), 0.05f);
            var mb = new TSF_C2_CityBuilder.MB();   // 0 white, 1 red, 2 steel, 3 concrete, 4 screen
            mb.Box(0, new Vector3(c.min.x, c.min.y, c.min.z), new Vector3(c.max.x, c.max.y, c.max.z));
            mb.Box(1, new Vector3(c.min.x - 0.05f, c.min.y - 0.15f, c.min.z - 0.05f), new Vector3(c.max.x + 0.05f, c.min.y + 0.3f, c.max.z + 0.05f));   // red fascia stripe
            mb.Box(0, new Vector3(c.min.x - 0.06f, c.min.y + 0.3f, c.min.z - 0.06f), new Vector3(c.max.x + 0.06f, c.max.y + 0.25f, c.max.z + 0.06f));
            foreach (Transform t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include))
                if (t.name.StartsWith("BLK_GasPillar") && t.GetComponent<Renderer>() != null)
                {
                    Bounds p = t.GetComponent<Renderer>().bounds;
                    mb.Box(0, new Vector3(p.center.x - 0.17f, p.min.y, p.center.z - 0.17f), new Vector3(p.center.x + 0.17f, p.max.y, p.center.z + 0.17f));
                    mb.Box(2, new Vector3(p.center.x - 0.22f, p.min.y, p.center.z - 0.22f), new Vector3(p.center.x + 0.22f, p.min.y + 0.5f, p.center.z + 0.22f));
                    t.GetComponent<Renderer>().enabled = false;
                }
            // two pump islands under the canopy, each with two pumps
            var pumps = new List<Bounds>();
            foreach (float fx in new[] { 0.35f, 0.65f })
            {
                float x = Mathf.Lerp(c.min.x, c.max.x, fx), zc = c.center.z;
                mb.Box(3, new Vector3(x - 0.6f, 0f, zc - 2.4f), new Vector3(x + 0.6f, 0.2f, zc + 2.4f));
                foreach (float dz in new[] { -1.2f, 1.2f })
                {
                    Vector3 mn = new Vector3(x - 0.38f, 0.2f, zc + dz - 0.24f), mx = new Vector3(x + 0.38f, 1.85f, zc + dz + 0.24f);
                    mb.Box(1, mn, mx);
                    mb.Box(4, new Vector3(x - 0.4f, 1.2f, zc + dz - 0.18f), new Vector3(x + 0.4f, 1.6f, zc + dz + 0.18f));
                    mb.Box(2, new Vector3(x - 0.42f, 0.9f, zc + dz - 0.05f), new Vector3(x + 0.42f, 1.0f, zc + dz + 0.05f));   // nozzle holsters
                    pumps.Add(new Bounds((mn + mx) * 0.5f, mx - mn));
                }
            }
            var go = TSF_C2_CityBuilder.Emit(parent, "GasCanopy", Vector3.zero, 0f, mb, new[] { white, red, steel, concrete, screen }, true);
            if (go != null) foreach (Bounds p in pumps) { var bc = go.AddComponent<BoxCollider>(); bc.center = p.center; bc.size = p.size; }
            Hide("BLK_GasCanopy");
            return go != null;
        }

        // ------------------------------------------------------------------ windows on the enterable buildings
        /// <summary>Windows, sills, floor bands and a cornice laid over the outside of a building whose walls stay
        /// solid. Each window is only placed where the wall is really there at its centre and all four corners.</summary>
        private static bool Facades(Transform parent, string roofName, float[] floorYs, float wallTop, System.Random rng)
        {
            Bounds? rb = B(roofName);
            if (rb == null) return false;
            Bounds r = rb.Value;
            var mb = new TSF_C2_CityBuilder.MB();
            Vector3[] ns = { Vector3.forward, Vector3.right, Vector3.back, Vector3.left };
            float baseY = r.min.y - wallTop;
            int placed = 0;
            foreach (Vector3 nrm in ns)
            {
                Vector3 t = Vector3.Cross(Vector3.up, nrm).normalized;
                float half = Mathf.Abs(nrm.x) > 0.5f ? r.extents.x : r.extents.z, L = (Mathf.Abs(nrm.x) > 0.5f ? r.extents.z : r.extents.x) * 2f;
                Vector3 o = new Vector3(r.center.x, baseY, r.center.z) + nrm * half - t * (L * 0.5f);
                Vector3 P(float u, float y, float d) => o + t * u + Vector3.up * y - nrm * d;
                bool Wall(float u, float y)
                {
                    Vector3 from = P(u, y, -0.6f);
                    return Physics.Raycast(from, -nrm, out RaycastHit h, 1.0f, ~0, QueryTriggerInteraction.Ignore) && h.collider.name.StartsWith("BLK_");
                }
                int bays = Mathf.Max(1, Mathf.FloorToInt(L / 3.2f)); float bw = L / bays;
                for (int f = 0; f < floorYs.Length; f++)
                {
                    float y0 = floorYs[f], wy0 = y0 + (f == 0 ? 1.1f : 0.95f), wy1 = wy0 + (f == 0 ? 1.7f : 1.6f);
                    for (int i = 0; i < bays; i++)
                    {
                        float uc = (i + 0.5f) * bw, ww = Mathf.Clamp(bw * 0.45f, 0.9f, 1.5f);
                        float a = uc - ww * 0.5f, c = uc + ww * 0.5f;
                        if (!Wall(uc, (wy0 + wy1) * 0.5f) || !Wall(a - 0.3f, wy0 - 0.3f) || !Wall(c + 0.3f, wy0 - 0.3f) || !Wall(a - 0.3f, wy1 + 0.3f) || !Wall(c + 0.3f, wy1 + 0.3f)) continue;
                        double pr = rng.NextDouble();
                        int pane = pr < 0.35 ? 6 : pr < 0.6 ? 3 : 2;                                       // boarded, dark, or dirty glass
                        const float d = -0.06f;                                                            // laid on the wall face
                        mb.Quad(pane, P(a, wy0, d), P(c, wy0, d), P(c, wy1, d), P(a, wy1, d), nrm);
                        mb.Beam(1, P(a - 0.06f, wy0 - 0.06f, d - 0.04f), P(a - 0.06f, wy1 + 0.06f, d - 0.04f), 0.12f, 0.1f);
                        mb.Beam(1, P(c + 0.06f, wy0 - 0.06f, d - 0.04f), P(c + 0.06f, wy1 + 0.06f, d - 0.04f), 0.12f, 0.1f);
                        mb.Beam(1, P(a - 0.12f, wy1 + 0.06f, d - 0.04f), P(c + 0.12f, wy1 + 0.06f, d - 0.04f), 0.14f, 0.12f);
                        mb.Beam(1, P(a - 0.15f, wy0 - 0.08f, d - 0.07f), P(c + 0.15f, wy0 - 0.08f, d - 0.07f), 0.1f, 0.2f);   // sill
                        if (pane == 2) mb.Beam(1, P(uc, wy0, d - 0.02f), P(uc, wy1, d - 0.02f), 0.05f, 0.04f);
                        placed++;
                    }
                }
                for (int f = 1; f < floorYs.Length; f++) TSF_C2_CityBuilder.Band(mb, (u, y, dd) => P(u, y, dd - 0.02f), nrm, t, L, floorYs[f] - 0.15f, 0.3f, 0.1f);
                TSF_C2_CityBuilder.Band(mb, (u, y, dd) => P(u, y, dd - 0.02f), nrm, t, L, wallTop - 0.45f, 0.45f, 0.18f);       // cornice
            }
            Material wall = Load("Assets/Art/Ch2/Weather/TSF_C2_ExchangeWall.mat");
            Material trim = Load("Assets/Art/Ch2/Weather/TSF_C2_WetSidewalk.mat");
            Material glass = Load("Assets/Art/Ch2/TSF_C2_CityGlass.mat"), dark = Load("Assets/Art/Ch2/TSF_C2_CityVoid.mat");
            Material boards = Load("Assets/Art/Ch2/Weather/TSF_C2_WetPlanks.mat");
            var go = TSF_C2_CityBuilder.Emit(parent, roofName.Replace("_Roof", "") + "_Facade", Vector3.zero, 0f, mb, new[] { wall, trim, glass, dark, glass, dark, boards }, true);
            Debug.Log("[TSF C2] " + roofName + ": " + placed + " windows on the outside walls.");
            return go != null;
        }

        // ------------------------------------------------------------------ the railway: truss bridge and real track
        private static bool Railway(Transform parent)
        {
            Bounds? r1 = B("BLK_Rail_-1"), r2 = B("BLK_Rail_1"), deck = B("BLK_RailBridge");
            if (r1 == null || r2 == null) return false;
            Material steel = Pbr("TSF_C2_BridgeSteel", "rusty_metal_03", 1.35f, 0.42f, 0.3f, 0.45f);
            Material railM = Paint("TSF_C2_RailSteel_Rust", new Color(0.24f, 0.15f, 0.1f), 0.35f, 0.6f);
            Material railTop = Paint("TSF_C2_RailHead", new Color(0.55f, 0.55f, 0.56f), 0.7f, 0.9f);
            Material sleeperM = Pbr("TSF_C2_Sleeper", "weathered_planks", 2f, 0.55f, 0.2f, 0f);
            Material ballast = Pbr("TSF_C2_Ballast", "gravel_stones", 2f, 0.7f, 0.25f, 0f);
            Material concrete = Load("Assets/Art/Ch2/Weather/TSF_C2_Concrete.mat");
            var mb = new TSF_C2_CityBuilder.MB();   // 0 steel, 1 rail web/foot, 2 rail head, 3 sleepers, 4 ballast, 5 concrete
            float xa = r1.Value.center.x, xb = r2.Value.center.x, xc = (xa + xb) * 0.5f;
            float zMin = Mathf.Min(r1.Value.min.z, r2.Value.min.z), zMax = Mathf.Max(r1.Value.max.z, r2.Value.max.z);
            float topY = r1.Value.min.y;                                          // where the sleepers sit (embankment top / deck)
            float deckZ0 = deck.HasValue ? deck.Value.min.z : 0f, deckZ1 = deck.HasValue ? deck.Value.max.z : 0f;
            // ballast bed (not on the bridge: there the sleepers sit straight on the stringers)
            foreach (var (a, b) in new[] { (zMin, deck.HasValue ? deckZ0 - 0.2f : zMax), (deck.HasValue ? deckZ1 + 0.2f : zMax, zMax) })
            {
                if (b - a < 1f) continue;
                Vector3 l0 = new Vector3(xc - 2.1f, topY - 0.15f, a), l1 = new Vector3(xc - 1.45f, topY + 0.05f, a), r0 = new Vector3(xc + 2.1f, topY - 0.15f, a), r1v = new Vector3(xc + 1.45f, topY + 0.05f, a);
                Vector3 dz = new Vector3(0f, 0f, b - a);
                mb.Quad(4, l1, r1v, r1v + dz, l1 + dz, Vector3.up);
                mb.Quad(4, l0, l1, l1 + dz, l0 + dz, new Vector3(-0.3f, 1f, 0f).normalized);
                mb.Quad(4, r1v, r0, r0 + dz, r1v + dz, new Vector3(0.3f, 1f, 0f).normalized);
            }
            // sleepers every 0.65 m
            for (float z = zMin + 0.3f; z < zMax - 0.3f; z += 0.65f)
            {
                mb.Box(3, new Vector3(xc - 1.3f, topY - 0.03f, z - 0.12f), new Vector3(xc + 1.3f, topY + 0.11f, z + 0.12f));   // half-sunk in the ballast
            }
            // the rails: foot, web, head (a real flat-bottom profile)
            foreach (float x in new[] { xa, xb })
            {
                float y = topY + 0.11f;
                mb.Box(1, new Vector3(x - 0.07f, y, zMin), new Vector3(x + 0.07f, y + 0.015f, zMax));
                mb.Box(1, new Vector3(x - 0.008f, y + 0.015f, zMin), new Vector3(x + 0.008f, y + 0.12f, zMax));
                mb.Box(2, new Vector3(x - 0.035f, y + 0.12f, zMin), new Vector3(x + 0.035f, y + 0.165f, zMax));
            }
            // the bridge: two Pratt trusses, cross girders, stringers, top bracing, portal frames, abutments
            if (deck.HasValue)
            {
                Bounds d = deck.Value;
                float y0 = d.min.y - 0.05f, h = 5.2f;
                Bounds? tL = B("BLK_RailBridgeTruss_-1"), tR = B("BLK_RailBridgeTruss_1");
                float xl = tL.HasValue ? tL.Value.center.x : d.min.x, xr = tR.HasValue ? tR.Value.center.x : d.max.x;
                int panels = Mathf.Max(4, Mathf.RoundToInt((d.max.z - d.min.z) / 2.7f)); float pw = (d.max.z - d.min.z) / panels;
                foreach (float x in new[] { xl, xr })
                {
                    Vector3 Bt(int i) => new Vector3(x, y0, d.min.z + i * pw);
                    Vector3 Tp(int i) => new Vector3(x, y0 + h, d.min.z + i * pw);
                    mb.Beam(0, Bt(0), Bt(panels), 0.35f, 0.5f);                                       // bottom chord
                    mb.Beam(0, Tp(1), Tp(panels - 1), 0.4f, 0.45f);                                   // top chord
                    mb.Beam(0, Bt(0) + Vector3.up * 0.2f, Tp(1), 0.35f, 0.4f);                        // end posts
                    mb.Beam(0, Bt(panels) + Vector3.up * 0.2f, Tp(panels - 1), 0.35f, 0.4f);
                    for (int i = 1; i < panels; i++)
                    {
                        mb.Beam(0, Bt(i), Tp(i), 0.22f, 0.28f);                                      // verticals
                        if (i < panels / 2) mb.Beam(0, Tp(i), Bt(i + 1), 0.16f, 0.2f);                // diagonals, sloping to the middle
                        else if (i > panels / 2) mb.Beam(0, Tp(i), Bt(i - 1), 0.16f, 0.2f);
                    }
                }
                for (int i = 0; i <= panels; i++)
                {
                    float z = d.min.z + i * pw;
                    mb.Beam(0, new Vector3(xl, y0 - 0.25f, z), new Vector3(xr, y0 - 0.25f, z), 0.3f, 0.45f);     // cross girders
                    if (i >= 1 && i <= panels - 1)
                    {
                        mb.Beam(0, new Vector3(xl, y0 + h, z), new Vector3(xr, y0 + h, z), 0.18f, 0.22f);       // top struts
                        if (i < panels - 1) mb.Beam(0, new Vector3(xl, y0 + h, z), new Vector3(xr, y0 + h, z + pw), 0.1f, 0.1f);   // top lateral bracing
                    }
                }
                foreach (float x in new[] { xa, xb }) mb.Beam(0, new Vector3(x, y0, d.min.z), new Vector3(x, y0, d.max.z), 0.25f, 0.4f);   // stringers under the rails
                foreach (int i in new[] { 1, panels - 1 })                                                       // portal frames
                {
                    float z = d.min.z + i * pw;
                    mb.Beam(0, new Vector3(xl, y0 + h - 1f, z), new Vector3(xr, y0 + h - 1f, z), 0.25f, 0.6f);
                }
                foreach (float z in new[] { d.min.z, d.max.z })                                                  // abutments
                {
                    float s = z == d.min.z ? -1f : 1f;
                    mb.Box(5, new Vector3(xl - 0.8f, -4f, Mathf.Min(z, z + s * 2.5f)), new Vector3(xr + 0.8f, y0 - 0.5f, Mathf.Max(z, z + s * 2.5f)));
                }
                Hide("BLK_RailBridge"); Hide("BLK_RailBridgeTruss_-1"); Hide("BLK_RailBridgeTruss_1");
            }
            Hide("BLK_Rail_-1"); Hide("BLK_Rail_1");
            TSF_C2_CityBuilder.Emit(parent, "Railway", Vector3.zero, 0f, mb, new[] { steel, railM, railTop, sleeperM, ballast, concrete }, true);
            // the embankments: a sloped earth bank instead of a box (and the same shape to walk on)
            foreach (string e in new[] { "BLK_RailEmbankment_N", "BLK_RailEmbankment_S" }) Embankment(e);
            return true;
        }

        private static void Embankment(string name)
        {
            GameObject g = GameObject.Find(name);
            if (g == null || g.GetComponent<MeshFilter>() == null || g.GetComponent<Renderer>() == null) return;
            Bounds b = g.GetComponent<Renderer>().bounds;
            var mb = new TSF_C2_CityBuilder.MB();
            float top = b.max.y, bot = b.min.y, w0 = b.min.x, w1 = b.max.x, inset = Mathf.Min(1.2f, b.size.x * 0.18f);
            Vector3 dz = new Vector3(0f, 0f, b.size.z);
            Vector3 A = new Vector3(w0, bot, b.min.z), Bv = new Vector3(w0 + inset, top, b.min.z), C = new Vector3(w1 - inset, top, b.min.z), D = new Vector3(w1, bot, b.min.z);
            mb.Quad(0, Bv, C, C + dz, Bv + dz, Vector3.up);
            mb.Quad(0, A, Bv, Bv + dz, A + dz, new Vector3(-1f, 1.2f, 0f).normalized);
            mb.Quad(0, C, D, D + dz, C + dz, new Vector3(1f, 1.2f, 0f).normalized);
            foreach (float s in new[] { 0f, 1f })
            {
                Vector3 o = dz * s, n = s == 0f ? Vector3.back : Vector3.forward;
                mb.Quad(0, A + o, Bv + o, C + o, D + o, n);
            }
            var go = TSF_C2_CityBuilder.Emit(g.transform.parent, name + "_Shape", Vector3.zero, 0f, mb, new[] { g.GetComponent<Renderer>().sharedMaterial }, true);
            if (go == null) return;
            go.name = name;                                                       // keeps the name the weather and grass builders look for
            go.AddComponent<MeshCollider>().sharedMesh = go.GetComponent<MeshFilter>().sharedMesh;
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic);
            g.SetActive(false);
            // where a ramp comes up from the river path, the bank's slope left a ditch between the ramp's top and the
            // track: fill it with a level landing (walkable), so you can step straight across
            foreach (string rn in new[] { "BLK_RailRamp_N", "BLK_RailRamp_S" })
            {
                Bounds? rbn = B(rn);
                if (rbn == null) continue;
                Bounds rb = rbn.Value;
                if (rb.max.z < b.min.z - 1f || rb.min.z > b.max.z + 1f) continue;
                bool west = rb.center.x < b.center.x;
                if (west ? Mathf.Abs(rb.max.x - w0) > 1.5f : Mathf.Abs(rb.min.x - w1) > 1.5f) continue;
                float lx0 = west ? Mathf.Min(rb.max.x, w0) - 0.1f : w1 - inset - 0.2f, lx1 = west ? w0 + inset + 0.2f : Mathf.Max(rb.min.x, w1) + 0.1f;
                var land = new TSF_C2_CityBuilder.MB();
                land.Box(0, new Vector3(lx0, bot, Mathf.Max(rb.min.z, b.min.z)), new Vector3(lx1, top, Mathf.Min(rb.max.z, b.max.z)));
                var lg = TSF_C2_CityBuilder.Emit(g.transform.parent, rn + "_Landing", Vector3.zero, 0f, land, new[] { g.GetComponent<Renderer>().sharedMaterial }, true);
                if (lg != null)
                {
                    lg.AddComponent<MeshCollider>().sharedMesh = lg.GetComponent<MeshFilter>().sharedMesh;
                    GameObjectUtility.SetStaticEditorFlags(lg, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic);
                }
            }
        }

        // ------------------------------------------------------------------ the broken road bridge
        private static bool RoadBridge(Transform parent)
        {
            Material concrete = Load("Assets/Art/Ch2/Weather/TSF_C2_Concrete.mat"), steel = Paint("TSF_C2_LampMetal", new Color(0.08f, 0.08f, 0.075f), 0.35f, 0.5f);
            var mb = new TSF_C2_CityBuilder.MB();
            int done = 0;
            foreach (string s in new[] { "BLK_Bridge_N", "BLK_Bridge_S" })
            {
                Bounds? bb = B(s);
                if (bb == null) continue;
                Bounds b = bb.Value;
                foreach (float x in new[] { b.min.x + 0.15f, b.max.x - 0.15f })
                {
                    mb.Box(0, new Vector3(x - 0.15f, b.max.y, b.min.z), new Vector3(x + 0.15f, b.max.y + 0.55f, b.max.z));       // parapet kerb
                    for (float z = b.min.z + 0.3f; z < b.max.z; z += 1.5f)
                        mb.Box(0, new Vector3(x - 0.12f, b.max.y + 0.55f, z - 0.12f), new Vector3(x + 0.12f, b.max.y + 1.1f, z + 0.12f));   // balusters
                    mb.Box(1, new Vector3(x - 0.05f, b.max.y + 1.05f, b.min.z), new Vector3(x + 0.05f, b.max.y + 1.12f, b.max.z));  // handrail
                }
                mb.Box(0, new Vector3(b.min.x, b.min.y - 0.6f, b.min.z), new Vector3(b.max.x, b.min.y, b.max.z));                     // deep deck edge
                done++;
            }
            if (done == 0) return false;
            TSF_C2_CityBuilder.Emit(parent, "RoadBridgeParapets", Vector3.zero, 0f, mb, new[] { concrete, steel }, true);
            return true;
        }
    }
}
