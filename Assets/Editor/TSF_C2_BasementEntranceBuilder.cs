using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace TSF.Editor
{
    /// <summary>
    /// Chapter 2: a real way down into the exchange's flooded basement. The open drop beside the stairs becomes a
    /// stairwell wall (replacing the bare railing), and the top of the stairs gets a proper doorway: a painted steel
    /// frame, a wall above it, a rusted roller shutter jammed half-open, a "BASEMENT" sign and a light on it.
    /// Runs after the interior lights, so it can sit just uphill of the lamp over the top step.
    /// </summary>
    public static class TSF_C2_BasementEntranceBuilder
    {
        private const string TexDir = "Assets/Art/Ch2/Textures/";

        public static void AddToOpenScene()
        {
            var old = GameObject.Find("TSF_C2_BasementEntrance");
            if (old != null) Object.DestroyImmediate(old);

            GameObject ramp = GameObject.Find("BLK_Ex_B_Ramp");
            if (ramp == null || ramp.GetComponent<MeshFilter>() == null) { Debug.LogError("[TSF C2] BLK_Ex_B_Ramp missing: no basement entrance."); return; }

            // the stairs: top edge, downhill direction, width (same reading as the step dressing)
            Vector3[] v = System.Array.ConvertAll(ramp.GetComponent<MeshFilter>().sharedMesh.vertices, p => ramp.transform.TransformPoint(p));
            float minY = float.MaxValue, maxY = float.MinValue;
            foreach (Vector3 p in v) { minY = Mathf.Min(minY, p.y); maxY = Mathf.Max(maxY, p.y); }
            Vector3 top = Vector3.zero, bottom = Vector3.zero; int nt = 0, nb = 0;
            foreach (Vector3 p in v) { if (p.y > maxY - 0.3f) { top += p; nt++; } if (p.y < minY + 0.3f) { bottom += p; nb++; } }
            top /= Mathf.Max(1, nt); bottom /= Mathf.Max(1, nb);
            Vector3 flat = bottom - top; flat.y = 0f;
            if (flat.magnitude < 1f) return;
            Vector3 dir = flat.normalized, across = Vector3.Cross(Vector3.up, dir).normalized;
            float aMin = float.MaxValue, aMax = float.MinValue;               // width from the mesh (its renderer is hidden now)
            foreach (Vector3 p in v) { float d = Vector3.Dot(p, across); aMin = Mathf.Min(aMin, d); aMax = Mathf.Max(aMax, d); }
            float width = aMax - aMin;
            Vector3 topC = new Vector3(top.x, maxY, top.z);
            Quaternion rot = Quaternion.LookRotation(dir);

            var root = new GameObject("TSF_C2_BasementEntrance");
            Material frame = Pbr("TSF_C2_PaintedSteel", "rusty_metal_03", 1.35f, 0.42f, 0.35f, false);
            Material shutter = Pbr("TSF_C2_RustyShutter", "rusty_corrugated_iron", 2f, 0.3f, 0.45f, true);
            Material wall = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Ch2/Weather/TSF_C2_ExchangeWall.mat");

            // the doorway frames the flight itself (it now stands 5 m off the east wall, past a railed light-well)
            if (TSF_C2_InteriorLightsBuilder.StairWidth > 0f) { topC = TSF_C2_InteriorLightsBuilder.StairTop; width = TSF_C2_InteriorLightsBuilder.StairWidth; }
            GameObject rail = GameObject.Find("BLK_Ex_HatchRail");
            if (rail != null) rail.SetActive(false);                       // it stood in the middle of the widened opening
            const float back = 0.6f;                                       // the doorway sits just uphill of the top step
            Vector3 doorC = topC - dir * back;
            float ceil = topC.y + 3.5f;
            if (Physics.Raycast(doorC + Vector3.up * 1f, Vector3.up, out RaycastHit up, 8f, ~0, QueryTriggerInteraction.Ignore)) ceil = up.point.y;
            float room = ceil - topC.y;
            float left = -width * 0.5f - 0.1f, right = width * 0.5f + 0.1f;
            float span = right - left, mid = 0f;
            float lintel = Mathf.Clamp(room - 0.75f, 2.2f, 2.6f);

            // the doorway: steel posts and lintel, the wall above
            Vector3 L(float x, float y, float z) => doorC + across * x + Vector3.up * y + dir * z;
            Box(root.transform, "DoorPost", frame, L(left + 0.09f, lintel * 0.5f, 0f), rot, new Vector3(0.18f, lintel, 0.26f), true);
            Box(root.transform, "DoorPost", frame, L(right - 0.09f, lintel * 0.5f, 0f), rot, new Vector3(0.18f, lintel, 0.26f), true);
            Box(root.transform, "DoorLintel", frame, L(mid, lintel + 0.09f, 0f), rot, new Vector3(span, 0.18f, 0.26f), true);
            float headerH = room - (lintel + 0.18f);
            if (headerH > 0.05f)
                Box(root.transform, "DoorHeader", wall, L(mid, lintel + 0.18f + headerH * 0.5f, 0f), rot, new Vector3(span, headerH, 0.22f), true);

            // a roller shutter jammed open overhead: its housing on the approach side, the bottom slats still showing
            float boxH = 0.4f;
            Box(root.transform, "ShutterBox", frame, L(mid, lintel + 0.18f + boxH * 0.5f, -0.25f), rot, new Vector3(span - 0.1f, boxH, 0.3f), false);
            float curtainBottom = Mathf.Max(lintel - 0.35f, 2.15f);
            float curtainTop = lintel + 0.2f;
            Curtain(root.transform, shutter, L(mid, (curtainBottom + curtainTop) * 0.5f, -0.2f), rot, span - 0.36f, curtainTop - curtainBottom);
            Box(root.transform, "ShutterBar", frame, L(mid, curtainBottom - 0.03f, -0.2f), rot, new Vector3(span - 0.36f, 0.06f, 0.07f), false);
            Box(root.transform, "ShutterRail", frame, L(left + 0.2f, lintel * 0.5f + 0.1f, -0.17f), rot, new Vector3(0.06f, lintel + 0.2f, 0.08f), false);
            Box(root.transform, "ShutterRail", frame, L(right - 0.2f, lintel * 0.5f + 0.1f, -0.17f), rot, new Vector3(0.06f, lintel + 0.2f, 0.08f), false);

            // the sign: above the shutter housing if there is room, otherwise on the housing itself
            float above = ceil - (topC.y + lintel + 0.18f + boxH);
            float signH, signY, signZ;
            if (above >= 0.55f) { signH = Mathf.Min(0.75f, above - 0.1f); signY = lintel + 0.18f + boxH + above * 0.5f; signZ = -0.115f; }
            else { signH = boxH - 0.06f; signY = lintel + 0.18f + boxH * 0.5f; signZ = -0.405f; }
            var sign = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Object.DestroyImmediate(sign.GetComponent<Collider>());
            sign.name = "BasementSign"; sign.transform.SetParent(root.transform, false);
            sign.transform.SetPositionAndRotation(L(mid, signY, signZ), rot);        // a quad faces -Z: towards whoever walks up
            sign.transform.localScale = new Vector3(signH * 2f, signH, 1f);
            sign.GetComponent<MeshRenderer>().sharedMaterial = SignMat();

            // a work light on the sign, so it reads from across the room
            var lamp = new GameObject("SignLight");
            lamp.transform.SetParent(root.transform, false);
            lamp.transform.position = L(mid, Mathf.Min(signY + 0.2f, room - 0.15f), -1.1f);
            var l = lamp.AddComponent<Light>();
            l.type = LightType.Point; l.color = new Color(1f, 0.72f, 0.45f); l.intensity = 1.2f; l.range = 3.2f; l.shadows = LightShadows.None;

            foreach (Transform t in root.GetComponentsInChildren<Transform>())
                GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic);
            Debug.Log("[TSF C2] Basement entrance built: doorway " + span.ToString("0.0") + " m wide, lintel " + lintel.ToString("0.00") + " m, ceiling " + room.ToString("0.00") + " m.");
        }

        /// <summary>
        /// The town's ground is one 1 m thick slab (BLK_Ground_North) whose top sits at floor level everywhere, under the
        /// exchange too: it capped the stairwell like a lid and hung a mud ceiling inside the basement. Rebuild it with
        /// an opening over the basement's footprint (same metre-based UVs as the original, so the ground texture lines up).
        /// Called right after the blockout loads, before the NavMesh is baked.
        /// </summary>
        public static void CutGroundOverBasement()
        {
            GameObject g = GameObject.Find("BLK_Ground_North"), bf = GameObject.Find("BLK_Ex_B_Floor");
            if (g == null || bf == null || g.GetComponent<MeshFilter>() == null || bf.GetComponent<Renderer>() == null)
            { Debug.LogError("[TSF C2] Ground or basement floor missing: ground not cut."); return; }
            Bounds gb = g.GetComponent<Renderer>().bounds, hb = bf.GetComponent<Renderer>().bounds;
            float x0 = gb.min.x, x1 = gb.max.x, z0 = gb.min.z, z1 = gb.max.z, y0 = gb.min.y, y1 = gb.max.y;
            float hx0 = hb.min.x, hx1 = hb.max.x, hz0 = hb.min.z, hz1 = hb.max.z;

            var verts = new List<Vector3>(); var uvs = new List<Vector2>(); var tris = new List<int>();
            void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n)
            {
                if (Vector3.Dot(Vector3.Cross(b - a, c - a), n) < 0f) { Vector3 t = b; b = d; d = t; }
                int i = verts.Count;
                foreach (Vector3 w in new[] { a, b, c, d })
                {
                    verts.Add(g.transform.InverseTransformPoint(w));
                    // the blockout's UVs: Blender X/Y in metres on top and bottom (Blender X = -Unity X, Y = -Unity Z), height on the sides
                    uvs.Add(Mathf.Abs(n.y) > 0.5f ? new Vector2(-w.x, -w.z) : Mathf.Abs(n.x) > 0.5f ? new Vector2(-w.z, w.y) : new Vector2(-w.x, w.y));
                }
                tris.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
            }
            void Rect(float ax, float bx, float az, float bz)
            {
                if (bx - ax < 0.01f || bz - az < 0.01f) return;
                Quad(new Vector3(ax, y1, az), new Vector3(bx, y1, az), new Vector3(bx, y1, bz), new Vector3(ax, y1, bz), Vector3.up);
                Quad(new Vector3(ax, y0, az), new Vector3(bx, y0, az), new Vector3(bx, y0, bz), new Vector3(ax, y0, bz), Vector3.down);
            }
            Rect(x0, hx0, z0, z1); Rect(hx1, x1, z0, z1); Rect(hx0, hx1, z0, hz0); Rect(hx0, hx1, hz1, z1);
            void Side(Vector3 p, Vector3 q, Vector3 n) => Quad(new Vector3(p.x, y0, p.z), new Vector3(q.x, y0, q.z), new Vector3(q.x, y1, q.z), new Vector3(p.x, y1, p.z), n);
            Side(new Vector3(x0, 0, z0), new Vector3(x1, 0, z0), Vector3.back); Side(new Vector3(x0, 0, z1), new Vector3(x1, 0, z1), Vector3.forward);
            Side(new Vector3(x0, 0, z0), new Vector3(x0, 0, z1), Vector3.left); Side(new Vector3(x1, 0, z0), new Vector3(x1, 0, z1), Vector3.right);
            // the opening's own walls, facing into it
            Side(new Vector3(hx0, 0, hz0), new Vector3(hx1, 0, hz0), Vector3.forward); Side(new Vector3(hx0, 0, hz1), new Vector3(hx1, 0, hz1), Vector3.back);
            Side(new Vector3(hx0, 0, hz0), new Vector3(hx0, 0, hz1), Vector3.right); Side(new Vector3(hx1, 0, hz0), new Vector3(hx1, 0, hz1), Vector3.left);

            var mesh = new Mesh { name = "BLK_Ground_North_Cut" };
            mesh.SetVertices(verts); mesh.SetUVs(0, uvs); mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals(); mesh.RecalculateTangents(); mesh.RecalculateBounds();
            g.GetComponent<MeshFilter>().sharedMesh = mesh;
            var mc = g.GetComponent<MeshCollider>();
            if (mc != null) { mc.sharedMesh = null; mc.sharedMesh = mesh; }
            Debug.Log("[TSF C2] Ground cut open over the basement (" + (hx1 - hx0).ToString("0.0") + " x " + (hz1 - hz0).ToString("0.0") + " m): the stairwell is clear.");
        }

        /// <summary>
        /// The exchange's back door (a gap in the east wall) opened straight onto the basement stairwell, two metres
        /// above the steps. Wall it up and open a new back door 3.5 m further north, onto the ground floor beside the
        /// stairwell entrance. Called right after the blockout loads, before the NavMesh is baked.
        /// </summary>
        public static void MoveBackDoor()
        {
            GameObject wb = GameObject.Find("BLK_Ex_WallE_B"), lin = GameObject.Find("BLK_Ex_WallE_Lintel");
            if (wb == null || lin == null || wb.GetComponent<Renderer>() == null || lin.GetComponent<Renderer>() == null)
            { Debug.LogError("[TSF C2] East wall pieces missing: back door not moved."); return; }
            Bounds b = wb.GetComponent<Renderer>().bounds, lb = lin.GetComponent<Renderer>().bounds;
            Transform parent = wb.transform.parent;
            float x0 = b.min.x, x1 = b.max.x, y0 = b.min.y, y1 = b.max.y, head = lb.min.y, doorW = lb.size.z;
            // the wall beside the stairs runs from z = b.max.z towards the old gap: fill the old gap
            MetreBox(parent, "BLK_Ex_WallE_Fill", new Vector3(x0, y0, lb.min.z), new Vector3(x1, head, lb.max.z));
            // the new gap, cut into the long north section
            float d1 = b.max.z - 3.5f, d0 = d1 - doorW;
            MetreBox(parent, "BLK_Ex_WallE_B1", new Vector3(x0, y0, b.min.z), new Vector3(x1, y1, d0));
            MetreBox(parent, "BLK_Ex_WallE_B2", new Vector3(x0, y0, d1), new Vector3(x1, y1, b.max.z));
            MetreBox(parent, "BLK_Ex_WallE_DoorHead", new Vector3(x0, head, d0), new Vector3(x1, y1, d1));
            wb.SetActive(false);
            Debug.Log("[TSF C2] Back door moved off the basement stairwell (now z " + d0.ToString("0.0") + " to " + d1.ToString("0.0") + ").");
        }

        /// <summary>
        /// Widen the stairwell: the ground floor slab (BLK_Ex_Floor1_A) is rebuilt with the opening carried ~3.7 m further
        /// into the south room, so the flight can stand 5 m off the east wall. The generator marker, which sat on that
        /// edge, moves to the north room. Called right after the blockout loads, before the NavMesh is baked.
        /// </summary>
        public static void CutFloorForStairs()
        {
            GameObject fa = GameObject.Find("BLK_Ex_Floor1_A"), we = GameObject.Find("BLK_Ex_WallE_A"), fb = GameObject.Find("BLK_Ex_Floor1_B");
            if (fa == null || we == null || fb == null || fa.GetComponent<Renderer>() == null || we.GetComponent<Renderer>() == null || fb.GetComponent<Renderer>() == null)
            { Debug.LogError("[TSF C2] Floor/wall pieces missing: stairwell not widened."); return; }
            Bounds a = fa.GetComponent<Renderer>().bounds, w = we.GetComponent<Renderer>().bounds, b = fb.GetComponent<Renderer>().bounds;
            // the east wall's inner face and the existing opening's north edge (where Floor1_B stops)
            float inner = Mathf.Abs(w.min.x - a.center.x) < Mathf.Abs(w.max.x - a.center.x) ? w.min.x : w.max.x;
            float towardRoom = Mathf.Sign(a.center.x - inner);
            float edge = inner + towardRoom * (TSF_C2_InteriorLightsBuilder.StairGap + TSF_C2_InteriorLightsBuilder.StairFlightWidth);
            float holeZ = Mathf.Abs(b.max.z - a.max.z) < Mathf.Abs(b.min.z - a.max.z) ? b.max.z : b.min.z;   // Floor1_B's end nearer the south wall = the opening's edge
            // which way along z the opening runs (towards the south wall, away from Floor1_B)
            float zA = a.min.z, zB = a.max.z;
            bool openTowardMax = b.center.z < holeZ;                              // Floor1_B lies on one side; the opening runs the other way
            holeZ += openTowardMax ? -TSF_C2_InteriorLightsBuilder.StairTopExtend : TSF_C2_InteriorLightsBuilder.StairTopExtend;   // the flight starts 2 m earlier
            float hz0 = openTowardMax ? holeZ : zA, hz1 = openTowardMax ? zB : holeZ;
            float hx0 = Mathf.Min(edge, towardRoom > 0 ? a.min.x : a.max.x), hx1 = Mathf.Max(edge, towardRoom > 0 ? a.min.x : a.max.x);
            hx0 = Mathf.Max(hx0, a.min.x); hx1 = Mathf.Min(hx1, a.max.x);
            Transform parent = fa.transform.parent;
            // what is left of the slab: the main part beyond the cut, and the strip beside the opening
            float y0 = a.min.y, y1 = a.max.y;
            fa.name = "BLK_Ex_Floor1_A_Uncut"; fa.SetActive(false);
            if (towardRoom > 0) MetreBox(parent, "BLK_Ex_Floor1_A", new Vector3(hx1, y0, a.min.z), new Vector3(a.max.x, y1, a.max.z));
            else MetreBox(parent, "BLK_Ex_Floor1_A", new Vector3(a.min.x, y0, a.min.z), new Vector3(hx0, y1, a.max.z));
            MetreBox(parent, "BLK_Ex_Floor1_A2", new Vector3(hx0, y0, openTowardMax ? a.min.z : hz1), new Vector3(hx1, y1, openTowardMax ? hz0 : a.max.z));
            GameObject gen = GameObject.Find("MARK_Generator");
            if (gen != null && gen.transform.position.x > hx0 - 2f && gen.transform.position.x < hx1 + 2f && gen.transform.position.z > hz0 - 2f && gen.transform.position.z < hz1 + 2f)
                gen.transform.position = new Vector3(gen.transform.position.x, gen.transform.position.y, b.center.z);      // into the north room
            Debug.Log("[TSF C2] Stairwell widened: opening now x " + hx0.ToString("0.0") + " to " + hx1.ToString("0.0") + ", z " + hz0.ToString("0.0") + " to " + hz1.ToString("0.0") + ".");
        }

        /// <summary>A solid wall block with the blockout's metre-based UVs and a collider, flagged static like the rest.</summary>
        internal static void MetreBox(Transform parent, string name, Vector3 min, Vector3 max)
        {
            var go = new GameObject(name);
            if (parent != null && parent.lossyScale == Vector3.one && parent.rotation == Quaternion.identity) go.transform.SetParent(parent, false);
            go.transform.position = Vector3.zero;
            var verts = new List<Vector3>(); var uvs = new List<Vector2>(); var tris = new List<int>();
            void Quad(Vector3 a, Vector3 bq, Vector3 c, Vector3 d, Vector3 n)
            {
                if (Vector3.Dot(Vector3.Cross(bq - a, c - a), n) < 0f) { Vector3 t = bq; bq = d; d = t; }
                int i = verts.Count;
                foreach (Vector3 w in new[] { a, bq, c, d })
                {
                    verts.Add(go.transform.InverseTransformPoint(w));
                    uvs.Add(Mathf.Abs(n.y) > 0.5f ? new Vector2(-w.x, -w.z) : Mathf.Abs(n.x) > 0.5f ? new Vector2(-w.z, w.y) : new Vector2(-w.x, w.y));
                }
                tris.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
            }
            float ax = min.x, bx = max.x, ay = min.y, by = max.y, az = min.z, bz = max.z;
            Quad(new Vector3(ax, by, az), new Vector3(bx, by, az), new Vector3(bx, by, bz), new Vector3(ax, by, bz), Vector3.up);
            Quad(new Vector3(ax, ay, az), new Vector3(bx, ay, az), new Vector3(bx, ay, bz), new Vector3(ax, ay, bz), Vector3.down);
            Quad(new Vector3(ax, ay, az), new Vector3(bx, ay, az), new Vector3(bx, by, az), new Vector3(ax, by, az), Vector3.back);
            Quad(new Vector3(ax, ay, bz), new Vector3(bx, ay, bz), new Vector3(bx, by, bz), new Vector3(ax, by, bz), Vector3.forward);
            Quad(new Vector3(ax, ay, az), new Vector3(ax, ay, bz), new Vector3(ax, by, bz), new Vector3(ax, by, az), Vector3.left);
            Quad(new Vector3(bx, ay, az), new Vector3(bx, ay, bz), new Vector3(bx, by, bz), new Vector3(bx, by, az), Vector3.right);
            var mesh = new Mesh { name = name };
            mesh.SetVertices(verts); mesh.SetUVs(0, uvs); mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals(); mesh.RecalculateTangents(); mesh.RecalculateBounds();
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>();
            go.AddComponent<MeshCollider>().sharedMesh = mesh;
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic);
        }

        private static Material Flat(string name, Color c)
        {
            string path = "Assets/Art/Ch2/" + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
            m.SetColor("_BaseColor", c); m.SetFloat("_Smoothness", 0.35f);
            EditorUtility.SetDirty(m);
            return m;
        }

        private static GameObject Box(Transform parent, string name, Material m, Vector3 pos, Quaternion rot, Vector3 size, bool collide)
        {
            var g = GameObject.CreatePrimitive(PrimitiveType.Cube);
            g.name = name; g.transform.SetParent(parent, false);
            g.transform.SetPositionAndRotation(pos, rot); g.transform.localScale = size;
            if (!collide) Object.DestroyImmediate(g.GetComponent<Collider>());
            if (m != null) g.GetComponent<MeshRenderer>().sharedMaterial = m;
            return g;
        }

        /// <summary>The shutter's slats: a two-sided panel with the corrugation running across (UVs turned 90°).</summary>
        private static void Curtain(Transform parent, Material m, Vector3 pos, Quaternion rot, float w, float h)
        {
            var g = new GameObject("ShutterSlats");
            g.transform.SetParent(parent, false); g.transform.SetPositionAndRotation(pos, rot);
            var mesh = new Mesh { name = "TSF_ShutterSlats" };
            mesh.vertices = new[] { new Vector3(-w / 2, -h / 2, 0), new Vector3(w / 2, -h / 2, 0), new Vector3(-w / 2, h / 2, 0), new Vector3(w / 2, h / 2, 0) };
            mesh.uv = new[] { new Vector2(0, 0), new Vector2(0, w / 2f), new Vector2(h / 2f, 0), new Vector2(h / 2f, w / 2f) };
            mesh.triangles = new[] { 0, 2, 1, 2, 3, 1 };
            mesh.RecalculateNormals(); mesh.RecalculateTangents(); mesh.RecalculateBounds();
            g.AddComponent<MeshFilter>().sharedMesh = mesh;
            g.AddComponent<MeshRenderer>().sharedMaterial = m;
        }

        private static Material Pbr(string name, string id, float metres, float smooth, float metal, bool twoSided)
        {
            string dir = TexDir + id + "/";
            Texture2D albedo = Tex(dir + id + "_Diffuse.jpg", false), normal = Tex(dir + id + "_nor_gl.jpg", true);
            string path = "Assets/Art/Ch2/" + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
            m.SetColor("_BaseColor", new Color(0.8f, 0.78f, 0.75f));
            m.SetFloat("_Smoothness", smooth); m.SetFloat("_Metallic", metal);
            if (albedo != null) m.SetTexture("_BaseMap", albedo);
            if (normal != null) { m.SetTexture("_BumpMap", normal); m.SetFloat("_BumpScale", 1f); m.EnableKeyword("_NORMALMAP"); }
            m.SetTextureScale("_BaseMap", Vector2.one / metres);
            m.SetFloat("_Cull", twoSided ? 0f : 2f);
            EditorUtility.SetDirty(m);
            return m;
        }

        private static Material SignMat()
        {
            Texture2D tex = Tex("Assets/Art/Ch2/Water/TSF_BasementSign.png", false);
            const string path = "Assets/Art/Ch2/TSF_C2_BasementSign.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
            m.SetColor("_BaseColor", Color.white); m.SetFloat("_Smoothness", 0.45f); m.SetFloat("_Metallic", 0.1f);
            if (tex != null) m.SetTexture("_BaseMap", tex);
            m.SetTextureScale("_BaseMap", Vector2.one);
            EditorUtility.SetDirty(m);
            return m;
        }

        private static Texture2D Tex(string path, bool normal)
        {
            var ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (ti == null) { Debug.LogWarning("[TSF C2] Missing texture " + path); return null; }
            bool dirty = false;
            if (normal && ti.textureType != TextureImporterType.NormalMap) { ti.textureType = TextureImporterType.NormalMap; dirty = true; }
            if (ti.maxTextureSize > 2048) { ti.maxTextureSize = 2048; dirty = true; }
            if (ti.anisoLevel < 4) { ti.anisoLevel = 4; dirty = true; }
            if (dirty) ti.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }
    }
}
