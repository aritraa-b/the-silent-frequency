using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace TSF.Editor
{
    /// <summary>
    /// Chapter 2: the relay mast made real. The blockout pieces (a solid column, flat slabs, a box "dish", flat panels for
    /// ladders) are hidden and dressed over:
    ///  - a galvanised steel lattice tower (the old column keeps only its collider),
    ///  - grated platforms with a hatch where the ladder comes through and guard rails round the edges,
    ///  - steel ladders (rails, rungs, grab rails at the top, a safety cage on the mast),
    ///  - a roof hatch over the roof-access ladder, cut through the roof slab, with a curb and an open lid,
    ///  - the roof's parapet as a real low wall round the edge (the blockout had it as a second slab over the whole roof),
    ///  - a big parabolic relay dish on a turntable post above the top platform, turned by the crank.
    /// Called from TSF_C2_PuzzleBuilder.MakeMast.
    /// </summary>
    public static class TSF_C2_MastDressBuilder
    {
        // ---------------------------------------------------------------- materials

        public static Material Steel() => Mat("TSF_C2_MastSteel", new Color(0.46f, 0.47f, 0.48f), 0.45f, 0.75f);
        public static Material Grating() => Mat("TSF_C2_MastGrating", new Color(0.2f, 0.2f, 0.2f), 0.35f, 0.7f);
        public static Material LadderSteel() => Mat("TSF_C2_LadderSteel", new Color(0.55f, 0.42f, 0.12f), 0.4f, 0.6f);
        public static Material DishWhite() => Mat("TSF_C2_DishWhite", new Color(0.78f, 0.79f, 0.78f), 0.4f, 0.2f);

        private static Material Mat(string name, Color c, float smooth, float metal)
        {
            string path = "Assets/Art/Ch2/Puzzles/" + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
            m.SetColor("_BaseColor", c); m.SetFloat("_Smoothness", smooth); m.SetFloat("_Metallic", metal);
            EditorUtility.SetDirty(m);
            return m;
        }

        // ---------------------------------------------------------------- a bag of primitives merged into one mesh

        private sealed class Bag
        {
            private readonly List<CombineInstance> _parts = new List<CombineInstance>();
            private static Mesh _cube, _cyl;
            private static Mesh Prim(PrimitiveType t)
            {
                var g = GameObject.CreatePrimitive(t);
                Mesh m = g.GetComponent<MeshFilter>().sharedMesh;
                Object.DestroyImmediate(g);
                return m;
            }
            public void Box(Vector3 c, Quaternion r, Vector3 s)
            {
                if (_cube == null) _cube = Prim(PrimitiveType.Cube);
                _parts.Add(new CombineInstance { mesh = _cube, transform = Matrix4x4.TRS(c, r, s) });
            }
            /// <summary>A square bar between two points.</summary>
            public void Bar(Vector3 a, Vector3 b, float t)
            {
                Vector3 d = b - a; if (d.sqrMagnitude < 1e-6f) return;
                Box((a + b) * 0.5f, Quaternion.LookRotation(d, Mathf.Abs(Vector3.Dot(d.normalized, Vector3.up)) > 0.95f ? Vector3.forward : Vector3.up), new Vector3(t, t, d.magnitude));
            }
            /// <summary>A round rod between two points.</summary>
            public void Rod(Vector3 a, Vector3 b, float radius)
            {
                if (_cyl == null) _cyl = Prim(PrimitiveType.Cylinder);
                Vector3 d = b - a; if (d.sqrMagnitude < 1e-6f) return;
                _parts.Add(new CombineInstance { mesh = _cyl, transform = Matrix4x4.TRS((a + b) * 0.5f, Quaternion.FromToRotation(Vector3.up, d), new Vector3(radius * 2f, d.magnitude * 0.5f, radius * 2f)) });
            }
            public void AddMesh(Mesh m, Matrix4x4 world) { _parts.Add(new CombineInstance { mesh = m, transform = world }); }
            public GameObject Emit(Transform parent, string name, Material mat)
            {
                var go = new GameObject(name);
                go.transform.SetParent(parent, false);
                Matrix4x4 inv = go.transform.worldToLocalMatrix;
                var list = new CombineInstance[_parts.Count];
                for (int i = 0; i < list.Length; i++) { CombineInstance ci = _parts[i]; ci.transform = inv * ci.transform; list[i] = ci; }
                var mesh = new Mesh { name = name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
                mesh.CombineMeshes(list, true, true);
                mesh.RecalculateBounds();
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                go.AddComponent<MeshRenderer>().sharedMaterial = mat;
                return go;
            }
        }

        // ---------------------------------------------------------------- slabs with a hole

        /// <summary>
        /// Rebuilds a box-shaped blockout slab (keeping its name, transform and material) as the same slab with a
        /// rectangular hole (world x/z), so everything that looks the slab up by name still finds it.
        /// </summary>
        public static void HoleSlab(GameObject go, float hx0, float hx1, float hz0, float hz1, float grow = 0f)
        {
            var r = go.GetComponent<Renderer>(); if (r == null) return;
            Bounds b = r.bounds;
            b.Expand(new Vector3(grow * 2f, 0f, grow * 2f));                   // optionally a wider deck than the blockout slab
            hx0 = Mathf.Max(hx0, b.min.x); hx1 = Mathf.Min(hx1, b.max.x); hz0 = Mathf.Max(hz0, b.min.z); hz1 = Mathf.Min(hz1, b.max.z);
            if (hx1 <= hx0 || hz1 <= hz0) return;
            var boxes = new List<(Vector3, Vector3)>();
            void Add(float x0, float x1, float z0, float z1) { if (x1 - x0 > 0.01f && z1 - z0 > 0.01f) boxes.Add((new Vector3(x0, b.min.y, z0), new Vector3(x1, b.max.y, z1))); }
            Add(b.min.x, b.max.x, b.min.z, hz0);
            Add(b.min.x, b.max.x, hz1, b.max.z);
            Add(b.min.x, hx0, hz0, hz1);
            Add(hx1, b.max.x, hz0, hz1);
            go.GetComponent<MeshFilter>().sharedMesh = BoxesMesh(go.transform, boxes, go.name + "_Holed");
            var mc = go.GetComponent<MeshCollider>();
            if (mc != null) { mc.sharedMesh = null; mc.sharedMesh = go.GetComponent<MeshFilter>().sharedMesh; }
        }

        private static Mesh BoxesMesh(Transform t, List<(Vector3 min, Vector3 max)> boxes, string name)
        {
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
            void Quad(Vector3 a, Vector3 bq, Vector3 c, Vector3 d, Vector3 n)
            {
                if (Vector3.Dot(Vector3.Cross(bq - a, c - a), n) < 0f) { Vector3 tmp = bq; bq = d; d = tmp; }
                int i = v.Count;
                foreach (Vector3 w in new[] { a, bq, c, d })
                {
                    v.Add(t.InverseTransformPoint(w));
                    uv.Add(Mathf.Abs(n.y) > 0.5f ? new Vector2(-w.x, -w.z) : Mathf.Abs(n.x) > 0.5f ? new Vector2(-w.z, w.y) : new Vector2(-w.x, w.y));
                }
                tri.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
            }
            foreach (var (mn, mx) in boxes)
            {
                float ax = mn.x, bx = mx.x, ay = mn.y, by = mx.y, az = mn.z, bz = mx.z;
                Quad(new Vector3(ax, by, az), new Vector3(bx, by, az), new Vector3(bx, by, bz), new Vector3(ax, by, bz), Vector3.up);
                Quad(new Vector3(ax, ay, az), new Vector3(bx, ay, az), new Vector3(bx, ay, bz), new Vector3(ax, ay, bz), Vector3.down);
                Quad(new Vector3(ax, ay, az), new Vector3(bx, ay, az), new Vector3(bx, by, az), new Vector3(ax, by, az), Vector3.back);
                Quad(new Vector3(ax, ay, bz), new Vector3(bx, ay, bz), new Vector3(bx, by, bz), new Vector3(ax, by, bz), Vector3.forward);
                Quad(new Vector3(ax, ay, az), new Vector3(ax, ay, bz), new Vector3(ax, by, bz), new Vector3(ax, by, az), Vector3.left);
                Quad(new Vector3(bx, ay, az), new Vector3(bx, ay, bz), new Vector3(bx, by, bz), new Vector3(bx, by, az), Vector3.right);
            }
            var m = new Mesh { name = name };
            m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(tri, 0);
            m.RecalculateNormals(); m.RecalculateTangents(); m.RecalculateBounds();
            return m;
        }

        /// <summary>The blockout parapet was one more slab laid over the whole roof; make it a 1 m wall round the edge.</summary>
        public static void ParapetRing(GameObject parapet, Bounds roof)
        {
            if (parapet == null || parapet.GetComponent<MeshFilter>() == null) return;
            float y0 = roof.max.y, y1 = roof.max.y + 1f, t = 0.3f;
            var boxes = new List<(Vector3, Vector3)>
            {
                (new Vector3(roof.min.x, y0, roof.min.z), new Vector3(roof.max.x, y1, roof.min.z + t)),
                (new Vector3(roof.min.x, y0, roof.max.z - t), new Vector3(roof.max.x, y1, roof.max.z)),
                (new Vector3(roof.min.x, y0, roof.min.z + t), new Vector3(roof.min.x + t, y1, roof.max.z - t)),
                (new Vector3(roof.max.x - t, y0, roof.min.z + t), new Vector3(roof.max.x, y1, roof.max.z - t)),
            };
            parapet.GetComponent<MeshFilter>().sharedMesh = BoxesMesh(parapet.transform, boxes, "BLK_Ex_Parapet_Ring");
            var mc = parapet.GetComponent<MeshCollider>();
            if (mc != null) { mc.sharedMesh = null; mc.sharedMesh = parapet.GetComponent<MeshFilter>().sharedMesh; }
        }

        // ---------------------------------------------------------------- ladders

        /// <summary>
        /// A steel ladder: two flat rails, round rungs every 30 cm, the rails carried on 1.1 m past the top as grab
        /// rails, and (on the mast) a hooped safety cage from 2.4 m up. bottom/top are the climber's feet; the rungs are
        /// 0.45 m in front of them, towardsRungs.
        /// </summary>
        public static void Ladder(Transform parent, string name, Vector3 bottom, Vector3 top, Vector3 towardsRungs, bool cage)
        {
            towardsRungs.y = 0f; towardsRungs.Normalize();
            Vector3 side = Vector3.Cross(Vector3.up, towardsRungs).normalized;
            Vector3 line = bottom + towardsRungs * 0.45f;                       // the rung line at the climber's feet height
            float y0 = bottom.y - 0.02f, y1 = top.y + 1.1f;
            var bag = new Bag();
            foreach (float s in new[] { -0.23f, 0.23f })
            {
                Vector3 a = new Vector3(line.x, y0, line.z) + side * s, b = new Vector3(line.x, y1, line.z) + side * s;
                bag.Box((a + b) * 0.5f, Quaternion.LookRotation(towardsRungs), new Vector3(0.025f, y1 - y0, 0.07f));
                // stand-off brackets to whatever it is fixed to, every 2 m
                for (float y = y0 + 0.4f; y < y1; y += 2f)
                    bag.Bar(new Vector3(a.x, y, a.z), new Vector3(a.x, y, a.z) + towardsRungs * 0.22f, 0.04f);
            }
            for (float y = y0 + 0.3f; y <= top.y + 0.05f; y += 0.3f)
                bag.Rod(new Vector3(line.x, y, line.z) - side * 0.23f, new Vector3(line.x, y, line.z) + side * 0.23f, 0.016f);
            if (cage)
            {
                Vector3 centre = line - towardsRungs * 0.36f;                   // the hoops ring the climber's back
                const int seg = 10;
                float cageTop = y1 - 0.1f;
                for (float y = y0 + 2.4f; y <= cageTop; y += 1.1f)
                    for (int k = 0; k < seg; k++)
                    {
                        float a0 = Mathf.Lerp(-90f, 270f, k / (float)seg) * Mathf.Deg2Rad, a1 = Mathf.Lerp(-90f, 270f, (k + 1) / (float)seg) * Mathf.Deg2Rad;
                        // only the back half-plus: the hoop ends on the rails
                        if (Mathf.Cos(a0) > 0.62f && Mathf.Cos(a1) > 0.62f) continue;
                        Vector3 p0 = centre + (towardsRungs * Mathf.Cos(a0) + side * Mathf.Sin(a0)) * 0.38f, p1 = centre + (towardsRungs * Mathf.Cos(a1) + side * Mathf.Sin(a1)) * 0.38f;
                        bag.Bar(new Vector3(p0.x, y, p0.z), new Vector3(p1.x, y, p1.z), 0.03f);
                    }
                foreach (float ang in new[] { 90f, 145f, 180f, 215f, 270f })
                {
                    float a = ang * Mathf.Deg2Rad;
                    Vector3 p = centre + (towardsRungs * Mathf.Cos(a) + side * Mathf.Sin(a)) * 0.38f;
                    bag.Bar(new Vector3(p.x, y0 + 2.4f, p.z), new Vector3(p.x, cageTop, p.z), 0.025f);
                }
            }
            GameObject go = bag.Emit(parent, name, LadderSteel());
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
        }

        // ---------------------------------------------------------------- the tower

        public static void Lattice(Transform parent, Bounds column)
        {
            var bag = new Bag();
            float y0 = column.min.y, y1 = column.max.y, inset = 0.06f;
            Vector3[] c =
            {
                new Vector3(column.min.x + inset, 0f, column.min.z + inset), new Vector3(column.max.x - inset, 0f, column.min.z + inset),
                new Vector3(column.max.x - inset, 0f, column.max.z - inset), new Vector3(column.min.x + inset, 0f, column.max.z - inset),
            };
            Vector3 At(int i, float y) => new Vector3(c[i].x, y, c[i].z);
            for (int i = 0; i < 4; i++) bag.Bar(At(i, y0), At(i, y1), 0.12f);                       // the four legs
            int bays = Mathf.Max(1, Mathf.RoundToInt((y1 - y0) / 2f));
            float h = (y1 - y0) / bays;
            for (int k = 0; k <= bays; k++)
            {
                float y = y0 + k * h;
                for (int i = 0; i < 4; i++) bag.Bar(At(i, y), At((i + 1) % 4, y), 0.06f);           // horizontals
                if (k == bays) break;
                for (int i = 0; i < 4; i++)                                                         // zig-zag diagonals
                {
                    int a = i, b = (i + 1) % 4;
                    if (k % 2 == 0) bag.Bar(At(a, y), At(b, y + h), 0.045f); else bag.Bar(At(b, y), At(a, y + h), 0.045f);
                }
            }
            // a base plate on the roof and a cap on top
            bag.Box(new Vector3(column.center.x, y0 + 0.03f, column.center.z), Quaternion.identity, new Vector3(column.size.x + 0.4f, 0.06f, column.size.z + 0.4f));
            GameObject go = bag.Emit(parent, "MastLattice", Steel());
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
        }

        /// <summary>Guard rails round a platform's outer edge, with a gap over the ladder hatch (gap given in world x/z).</summary>
        public static void PlatformRails(Transform parent, string name, Bounds plat, Rect gap)
        {
            var bag = new Bag();
            var root = new GameObject(name);
            root.transform.SetParent(parent, false);
            float y = plat.max.y, e = 0.05f;
            Vector3[] c =
            {
                new Vector3(plat.min.x + e, y, plat.min.z + e), new Vector3(plat.max.x - e, y, plat.min.z + e),
                new Vector3(plat.max.x - e, y, plat.max.z - e), new Vector3(plat.min.x + e, y, plat.max.z - e),
            };
            void Run(Vector3 p, Vector3 q)
            {
                float len = Vector3.Distance(p, q); if (len < 0.1f) return;
                int n = Mathf.Max(2, Mathf.CeilToInt(len / 1.0f) + 1);
                for (int k = 0; k < n; k++) { Vector3 x = Vector3.Lerp(p, q, k / (float)(n - 1)); bag.Rod(x, x + Vector3.up * 1.1f, 0.025f); }
                bag.Rod(p + Vector3.up * 1.1f, q + Vector3.up * 1.1f, 0.03f);
                bag.Rod(p + Vector3.up * 0.55f, q + Vector3.up * 0.55f, 0.02f);
                bag.Box((p + q) * 0.5f + Vector3.up * 0.06f, Quaternion.LookRotation(q - p), new Vector3(0.01f, 0.12f, len));   // toe board
                var g = new GameObject("RailGuard");
                g.transform.SetParent(root.transform, false);
                g.transform.SetPositionAndRotation((p + q) * 0.5f + Vector3.up * 0.6f, Quaternion.LookRotation(q - p));
                g.AddComponent<BoxCollider>().size = new Vector3(0.1f, 1.2f, len);
            }
            for (int i = 0; i < 4; i++)
            {
                Vector3 p = c[i], q = c[(i + 1) % 4];
                // split this edge round the gap if the gap touches it
                bool alongX = Mathf.Abs(p.z - q.z) < 0.01f;
                float fixedCoord = alongX ? p.z : p.x;
                bool touches = alongX ? (fixedCoord >= gap.yMin - 0.2f && fixedCoord <= gap.yMax + 0.2f) : (fixedCoord >= gap.xMin - 0.2f && fixedCoord <= gap.xMax + 0.2f);
                if (!touches) { Run(p, q); continue; }
                float lo = alongX ? gap.xMin : gap.yMin, hi = alongX ? gap.xMax : gap.yMax;
                float a = alongX ? p.x : p.z, b = alongX ? q.x : q.z;
                float s0 = Mathf.Min(a, b), s1 = Mathf.Max(a, b);
                Vector3 Pt(float s) => alongX ? new Vector3(s, y, fixedCoord) : new Vector3(fixedCoord, y, s);
                if (lo > s0) Run(Pt(s0), Pt(Mathf.Min(lo, s1)));
                if (hi < s1) Run(Pt(Mathf.Max(hi, s0)), Pt(s1));
            }
            GameObject go = bag.Emit(root.transform, "Rails", Steel());
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
        }

        /// <summary>One straight guard rail (posts, top and knee rails, a collider) from p to q on the deck.</summary>
        public static void RailRun(Transform parent, string name, Vector3 p, Vector3 q)
        {
            float len = Vector3.Distance(p, q); if (len < 0.1f) return;
            var bag = new Bag();
            int n = Mathf.Max(2, Mathf.CeilToInt(len / 1.0f) + 1);
            for (int k = 0; k < n; k++) { Vector3 x = Vector3.Lerp(p, q, k / (float)(n - 1)); bag.Rod(x, x + Vector3.up * 1.1f, 0.025f); }
            bag.Rod(p + Vector3.up * 1.1f, q + Vector3.up * 1.1f, 0.03f);
            bag.Rod(p + Vector3.up * 0.55f, q + Vector3.up * 0.55f, 0.02f);
            GameObject go = bag.Emit(parent, name, Steel());
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
            var g = new GameObject(name + "_Guard");
            g.transform.SetParent(parent, false);
            g.transform.SetPositionAndRotation((p + q) * 0.5f + Vector3.up * 0.6f, Quaternion.LookRotation(q - p));
            g.AddComponent<BoxCollider>().size = new Vector3(0.1f, 1.2f, len);
        }

        // ---------------------------------------------------------------- the roof hatch

        public static void RoofHatch(Transform parent, Rect hole, float roofTop, Vector3 hingeSide)
        {
            var bag = new Bag();
            float t = 0.08f, h = 0.16f;
            float x0 = hole.xMin, x1 = hole.xMax, z0 = hole.yMin, z1 = hole.yMax, y = roofTop + h * 0.5f;
            bag.Box(new Vector3((x0 + x1) * 0.5f, y, z0 - t * 0.5f), Quaternion.identity, new Vector3(x1 - x0 + 2f * t, h, t));
            bag.Box(new Vector3((x0 + x1) * 0.5f, y, z1 + t * 0.5f), Quaternion.identity, new Vector3(x1 - x0 + 2f * t, h, t));
            bag.Box(new Vector3(x0 - t * 0.5f, y, (z0 + z1) * 0.5f), Quaternion.identity, new Vector3(t, h, z1 - z0));
            bag.Box(new Vector3(x1 + t * 0.5f, y, (z0 + z1) * 0.5f), Quaternion.identity, new Vector3(t, h, z1 - z0));
            // the lid, swung open against its hinge and leaning back a little past upright
            hingeSide.y = 0f; hingeSide.Normalize();
            Vector3 centre = new Vector3((x0 + x1) * 0.5f, roofTop + h, (z0 + z1) * 0.5f);
            float halfDepth = Mathf.Abs(Vector3.Dot(new Vector3(x1 - x0, 0f, z1 - z0) * 0.5f, hingeSide));
            float width = Mathf.Abs(Vector3.Dot(new Vector3(x1 - x0, 0f, z1 - z0), Vector3.Cross(Vector3.up, hingeSide))) + 0.16f;
            Vector3 hinge = centre + hingeSide * (halfDepth + t);
            Quaternion lidRot = Quaternion.LookRotation(hingeSide) * Quaternion.Euler(-75f, 0f, 0f);
            float lidLen = halfDepth * 2f + 0.16f;
            bag.Box(hinge + lidRot * new Vector3(0f, 0.03f, -lidLen * 0.5f) * -1f, lidRot, new Vector3(width, 0.05f, lidLen));
            GameObject go = bag.Emit(parent, "RoofHatch", Steel());
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
        }

        // ---------------------------------------------------------------- the dish

        /// <summary>
        /// The relay dish: a 2.2 m paraboloid with a rim, a feed horn on three struts and a back frame, on a yoke that
        /// stands on a turntable post above the top platform (high enough that the dish swings clear over your head).
        /// Returns the turntable, which the crank turns.
        /// </summary>
        public static Transform Dish(Transform parent, Vector3 baseCentre, Vector3 facing, out Light beacon)
        {
            facing.y = 0f; facing.Normalize();
            var pivot = new GameObject("DishTurntable").transform;
            pivot.SetParent(parent, false);
            pivot.SetPositionAndRotation(baseCentre, Quaternion.LookRotation(facing));
            const float postH = 3.0f, R = 1.1f, D = 0.38f;

            var post = new Bag();
            post.Rod(baseCentre, baseCentre + Vector3.up * 0.25f, 0.35f);                         // the turntable drum (stays put)
            post.Emit(parent, "DishBase", Steel());

            var bag = new Bag();                                                                  // everything that turns, in pivot space
            Matrix4x4 P = pivot.localToWorldMatrix;
            Vector3 L(float x, float y, float z) => P.MultiplyPoint3x4(new Vector3(x, y, z));
            bag.Rod(L(0f, 0.25f, 0f), L(0f, postH, 0f), 0.11f);
            // the yoke: a cross-arm with two arms up to the dish's sides
            Vector3 dishC = L(0f, postH + 0.15f, 0.25f);
            bag.Bar(L(-R * 0.75f, postH - 0.15f, 0.05f), L(R * 0.75f, postH - 0.15f, 0.05f), 0.1f);
            foreach (float s in new[] { -1f, 1f })
                bag.Bar(L(s * R * 0.75f, postH - 0.15f, 0.05f), L(s * R * 0.8f, postH + 0.15f, 0.2f), 0.09f);
            // the dish itself, tilted 12 degrees up, opening forwards
            Quaternion tilt = pivot.rotation * Quaternion.Euler(-12f, 0f, 0f);
            Matrix4x4 dishM = Matrix4x4.TRS(dishC, tilt, Vector3.one);
            Mesh bowl = Paraboloid(R, D, 40, 10);
            var dishBag = new Bag();
            dishBag.AddMesh(bowl, dishM);
            // rim, feed horn and struts, hub
            Vector3 Dm(float x, float y, float z) => dishM.MultiplyPoint3x4(new Vector3(x, y, z));
            for (int k = 0; k < 32; k++)
            {
                float a0 = k / 32f * Mathf.PI * 2f, a1 = (k + 1) / 32f * Mathf.PI * 2f;
                bag.Rod(Dm(Mathf.Cos(a0) * R, Mathf.Sin(a0) * R, D), Dm(Mathf.Cos(a1) * R, Mathf.Sin(a1) * R, D), 0.03f);
            }
            float focus = R * R / (4f * D);
            Vector3 feed = Dm(0f, 0f, focus);
            for (int k = 0; k < 3; k++)
            {
                float a = (90f + k * 120f) * Mathf.Deg2Rad;
                bag.Rod(Dm(Mathf.Cos(a) * R * 0.95f, Mathf.Sin(a) * R * 0.95f, D * 0.95f), feed, 0.018f);
            }
            bag.Rod(feed - (Dm(0f, 0f, 1f) - Dm(0f, 0f, 0f)) * 0.12f, feed + (Dm(0f, 0f, 1f) - Dm(0f, 0f, 0f)) * 0.1f, 0.07f);
            bag.Rod(Dm(0f, 0f, -0.18f), Dm(0f, 0f, 0.02f), 0.22f);                                // hub at the back
            for (int k = 0; k < 6; k++)                                                          // back frame ribs
            {
                float a = k / 6f * Mathf.PI * 2f;
                bag.Bar(Dm(0f, 0f, -0.12f), Dm(Mathf.Cos(a) * R * 0.9f, Mathf.Sin(a) * R * 0.9f, D * 0.81f - 0.04f), 0.04f);
            }
            // a red warning lamp on a short mast at the back
            Vector3 lampBase = L(0f, postH + 0.15f, -0.25f), lampTop = lampBase + Vector3.up * 1.5f;
            bag.Rod(lampBase, lampTop, 0.03f);

            GameObject frame = bag.Emit(pivot, "DishFrame", Steel());
            GameObject shell = dishBag.Emit(pivot, "DishShell", DishWhite());
            frame.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            shell.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.TwoSided;

            var red = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Object.DestroyImmediate(red.GetComponent<Collider>());
            red.name = "WarningLamp"; red.transform.SetParent(pivot, false);
            red.transform.position = lampTop + Vector3.up * 0.06f; red.transform.localScale = Vector3.one * 0.14f;
            var rm = Mat("TSF_C2_WarningRed", new Color(0.9f, 0.1f, 0.08f), 0.6f, 0f);
            rm.EnableKeyword("_EMISSION"); rm.SetColor("_EmissionColor", new Color(1f, 0.08f, 0.05f) * 4f);
            rm.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            red.GetComponent<MeshRenderer>().sharedMaterial = rm;
            var lg = new GameObject("WarningLight"); lg.transform.SetParent(red.transform, false);
            beacon = lg.AddComponent<Light>();
            beacon.type = LightType.Point; beacon.color = new Color(1f, 0.15f, 0.1f); beacon.intensity = 2.5f; beacon.range = 9f; beacon.shadows = LightShadows.None;
            return pivot;
        }

        /// <summary>A two-sided dish: z = depth at the rim (z = k r^2), opening towards +z, vertex at the origin.</summary>
        private static Mesh Paraboloid(float R, float D, int seg, int rings)
        {
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var front = new List<int>(); var back = new List<int>();
            float k = D / (R * R);
            for (int side = 0; side < 2; side++)
            {
                int start = v.Count;
                for (int r = 0; r <= rings; r++)
                {
                    float rr = R * r / rings;
                    for (int s = 0; s <= seg; s++)
                    {
                        float a = s / (float)seg * Mathf.PI * 2f;
                        v.Add(new Vector3(Mathf.Cos(a) * rr, Mathf.Sin(a) * rr, k * rr * rr - (side == 1 ? 0.025f : 0f)));
                        uv.Add(new Vector2(Mathf.Cos(a) * rr, Mathf.Sin(a) * rr));
                    }
                }
                for (int r = 0; r < rings; r++)
                    for (int s = 0; s < seg; s++)
                    {
                        int a = start + r * (seg + 1) + s, b = a + 1, c = a + seg + 1, d = c + 1;
                        if (side == 0) front.AddRange(new[] { a, d, b, a, c, d }); else back.AddRange(new[] { a, b, d, a, d, c });
                    }
            }
            var m = new Mesh { name = "TSF_RelayDish" };
            m.SetVertices(v); m.SetUVs(0, uv);
            var all = new List<int>(back); all.AddRange(front);
            m.SetTriangles(all, 0);
            m.RecalculateNormals(); m.RecalculateTangents(); m.RecalculateBounds();
            return m;
        }
    }
}
