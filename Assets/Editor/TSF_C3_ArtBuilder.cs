using System.Collections.Generic;
using UnityEditor;
using TSF.Gameplay;
using UnityEngine;

namespace TSF.Editor
{
    /// <summary>
    /// Chapter 3 art pass: turns the blockout buildings into believable Cold War structures without moving any wall,
    /// floor or interactable. Roofs with overhangs and snow, door frames, windows, corner posts, lamps and stencilled
    /// signs outside; painted dado bands, ceiling ribs, pipes and cable trays, real furniture and radio racks inside;
    /// pump motors, transmitter rings and a roof mast on the hall. Runs after Puzzles() and before Creatures(), so the
    /// NavMesh bakes around the new furniture. Decorative trim has no colliders; furniture against walls does.
    /// Signs are textures in Assets/Art/Ch3/Signs (made with Pillow, DIN Condensed).
    /// </summary>
    public static partial class TSF_C3_Builder
    {
        private const string SignDir = "Assets/Art/Ch3/Signs/";
        private const string FurnFbx = "Assets/Art/Real/interior_furniture/interior_furniture.fbx";
        private const string CabsFbx = "Assets/Art/Models/Rooms/TSF_Real_Cabinets.fbx";
        private const string GearFbx = "Assets/Art/Real/radio_gear/radio_gear.fbx";
        private const string PropsFbx = "Assets/Art/Real/station_props/station_props.fbx";

        private static readonly List<Vector3> ArtKeep = new List<Vector3>();
        private static int _artParts, _artPieces;

        private static Material ArtMat(string name) => AssetDatabase.LoadAssetAtPath<Material>(MatDir + "/" + name + ".mat");

        private static void Art()
        {
            _artParts = 0; _artPieces = 0;
            ArtKeep.Clear();
            foreach (Collider c in Object.FindObjectsByType<Collider>())
                if (c.gameObject.layer == InteractLayer) ArtKeep.Add(c.bounds.center);
            foreach (Transform t in Object.FindObjectsByType<Transform>())
                if (t.name.StartsWith("MARK_")) ArtKeep.Add(t.position);
            ArtKeep.Add(Rb("BLK_C3_PumpPlatform").center + new Vector3(-2f, 0.6f, 1.5f));   // battery 4

            var root = new GameObject("TSF_C3_Art").transform;
            Exterior(root);
            Interior(root);
            Debug.Log("[TSF C3] Art pass: " + _artPieces + " trim pieces, " + _artParts + " real models.");
        }

        private static bool ArtClear(Vector3 p, float r)
        {
            foreach (Vector3 k in ArtKeep) { Vector3 d = k - p; d.y *= 0.5f; if (d.magnitude < r) return false; }
            return true;
        }

        // ------------------------------------------------------------------------------------------- helpers

        /// <summary>A trim box with world-metre UVs, no collider unless asked.</summary>
        private static GameObject Trim(Transform parent, string name, Vector3 centre, Vector3 size, Material m, bool collider = false)
        {
            var g = Box(parent, name, centre, size, m, collider);
            BoxUV(g.GetComponent<MeshFilter>());
            GameObjectUtility.SetStaticEditorFlags(g, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic);
            _artPieces++;
            return g;
        }

        /// <summary>A flat textured quad on a wall; <paramref name="normal"/> is the side it is seen from.</summary>
        private static void Plate(Transform parent, string name, Vector3 centre, Vector3 normal, float w, float h, Material m)
        {
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Object.DestroyImmediate(q.GetComponent<Collider>());
            q.name = name; q.transform.SetParent(parent, false);
            q.transform.SetPositionAndRotation(centre + normal * 0.015f, Quaternion.LookRotation(-normal, Vector3.up));
            q.transform.localScale = new Vector3(w, h, 1f);
            q.GetComponent<MeshRenderer>().sharedMaterial = m;
            q.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _artPieces++;
        }

        private static readonly Dictionary<string, Material> SignCache = new Dictionary<string, Material>();

        private static Material SignMat(string file, float repeatX = 1f)
        {
            string key = file + "_" + repeatX;
            if (SignCache.TryGetValue(key, out Material cached) && cached != null) return cached;
            string path = SignDir + file + ".png";
            var ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (ti != null && (ti.wrapMode != TextureWrapMode.Repeat || ti.anisoLevel < 4 || ti.maxTextureSize > 1024))
            { ti.wrapMode = TextureWrapMode.Repeat; ti.anisoLevel = 4; ti.maxTextureSize = 1024; ti.SaveAndReimport(); }
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (tex == null) Debug.LogWarning("[TSF C3] Missing sign texture " + path);
            var m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            m.SetColor("_BaseColor", new Color(0.85f, 0.85f, 0.85f)); m.SetFloat("_Smoothness", 0.22f); m.SetFloat("_Metallic", 0f);
            if (tex != null)
            {
                m.SetTexture("_BaseMap", tex);
                // signs are painted with a little reflective paint: readable in torchlight and faintly in the dark
                m.EnableKeyword("_EMISSION"); m.SetTexture("_EmissionMap", tex); m.SetColor("_EmissionColor", new Color(0.12f, 0.12f, 0.12f));
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            }
            m.SetTextureScale("_BaseMap", new Vector2(repeatX, 1f)); m.mainTextureScale = new Vector2(repeatX, 1f);
            Material saved = SaveMat(m, "TSF_C3_" + file.Replace("TSF_C3_", "") + (repeatX != 1f ? "_x" + Mathf.RoundToInt(repeatX) : ""));
            SignCache[key] = saved;
            return saved;
        }

        /// <summary>
        /// A copy of one named part of a real model, its pivot at the middle of its base, scaled to <paramref name="fit"/>:
        /// height only (uniform) when fit.x and fit.z are 0, a box otherwise. The model's front (+z) turns to <paramref name="yaw"/>.
        /// </summary>
        private static Transform Part(Transform parent, string model, string part, Vector3 baseCentre, float yaw, Vector3 fit, bool collide)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(model);
            if (asset == null) { Debug.LogWarning("[TSF C3] Art model missing: " + model); return null; }
            Transform src = null;
            foreach (Transform t in asset.GetComponentsInChildren<Transform>(true))
                if (t.name == part && t.GetComponentInChildren<MeshRenderer>(true) != null) { src = t; break; }
            if (src == null) { Debug.LogWarning("[TSF C3] Art part missing: " + part + " in " + model); return null; }

            var holder = new GameObject("TSF_C3_" + part).transform;
            holder.SetParent(parent, false);
            var go = Object.Instantiate(src.gameObject, holder);
            go.name = part;
            go.transform.localPosition = Vector3.zero; go.transform.localRotation = src.rotation; go.transform.localScale = src.lossyScale;
            Bounds b = new Bounds(); bool any = false;
            foreach (Renderer r in go.GetComponentsInChildren<Renderer>())
            {
                if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
            }
            if (!any || b.size.y < 0.001f) { Object.DestroyImmediate(holder.gameObject); return null; }
            go.transform.localPosition = -new Vector3(b.center.x, b.min.y, b.center.z);
            Vector3 s;
            if (fit.y <= 0f) s = Vector3.one * Mathf.Min(fit.x / Mathf.Max(0.01f, b.size.x), fit.z / Mathf.Max(0.01f, b.size.z));   // footprint, uniform
            else if (fit.x > 0f && fit.z > 0f) s = new Vector3(fit.x / Mathf.Max(0.01f, b.size.x), fit.y / b.size.y, fit.z / Mathf.Max(0.01f, b.size.z));
            else s = Vector3.one * (fit.y / b.size.y);
            holder.localScale = s;
            holder.SetPositionAndRotation(baseCentre, Quaternion.Euler(0f, yaw, 0f));
            foreach (Collider c in go.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
            if (collide)
            {
                var bc = holder.gameObject.AddComponent<BoxCollider>();
                bc.center = new Vector3(0f, b.size.y * 0.5f, 0f); bc.size = b.size;
            }
            foreach (Transform t in holder.GetComponentsInChildren<Transform>()) GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic);
            _artParts++;
            return holder;
        }

        private static Vector3 Outward(string side) =>
            side == "S" ? Vector3.forward : side == "N" ? Vector3.back : side == "W" ? Vector3.right : Vector3.left;

        /// <summary>The door gap in a wall: the lintel piece (Wall?_L0) marks it.</summary>
        private static bool DoorGap(string prefix, out Bounds lintel, out string side)
        {
            foreach (string s in new[] { "S", "N", "W", "E" })
            {
                var g = GameObject.Find(prefix + "_Wall" + s + "_L0");
                if (g != null) { lintel = g.GetComponent<Renderer>().bounds; side = s; return true; }
            }
            lintel = new Bounds(); side = "S"; return false;
        }

        private static void DoorFrame(Transform parent, Bounds lintel, string side, float floorY, Material m, float depth = 0.36f)
        {
            bool alongX = side == "S" || side == "N";
            float a0 = alongX ? lintel.min.x : lintel.min.z, a1 = alongX ? lintel.max.x : lintel.max.z;
            float wall = alongX ? lintel.center.z : lintel.center.x;
            float top = lintel.min.y;
            foreach (float a in new[] { a0 - 0.06f, a1 + 0.06f })
            {
                Vector3 c = alongX ? new Vector3(a, (floorY + top) * 0.5f, wall) : new Vector3(wall, (floorY + top) * 0.5f, a);
                Vector3 sz = alongX ? new Vector3(0.12f, top - floorY, depth + 0.12f) : new Vector3(depth + 0.12f, top - floorY, 0.12f);
                Trim(parent, "DoorJamb", c, sz, m);
            }
            Vector3 hc = alongX ? new Vector3((a0 + a1) * 0.5f, top + 0.06f, wall) : new Vector3(wall, top + 0.06f, (a0 + a1) * 0.5f);
            Vector3 hs = alongX ? new Vector3(a1 - a0 + 0.36f, 0.14f, depth + 0.12f) : new Vector3(depth + 0.12f, 0.14f, a1 - a0 + 0.36f);
            Trim(parent, "DoorHead", hc, hs, m);
        }

        /// <summary>A window frame and pane on one face of a wall, seen from <paramref name="normal"/>'s side.</summary>
        private static void Window(Transform parent, Vector3 faceCentre, Vector3 normal, float w, float h, Material frame, Material glass)
        {
            Vector3 right = Vector3.Cross(Vector3.up, normal).normalized;
            Vector3 c = faceCentre + normal * 0.03f;
            Vector3 thick = new Vector3(Mathf.Abs(normal.x), 0f, Mathf.Abs(normal.z)) * 0.08f;
            Vector3 along = new Vector3(Mathf.Abs(right.x), 0f, Mathf.Abs(right.z));
            Trim(parent, "WinPane", c - normal * 0.01f, along * w + Vector3.up * h + thick * 0.5f, glass);
            Trim(parent, "WinSill", c + Vector3.down * (h * 0.5f + 0.05f) + normal * 0.04f, along * (w + 0.3f) + Vector3.up * 0.08f + thick * 2f, frame);
            Trim(parent, "WinHead", c + Vector3.up * (h * 0.5f + 0.04f), along * (w + 0.16f) + Vector3.up * 0.08f + thick, frame);
            foreach (float k in new[] { -1f, 1f })
                Trim(parent, "WinSide", c + right * k * (w * 0.5f + 0.04f), along * 0.08f + Vector3.up * h + thick, frame);
            Trim(parent, "WinBar", c + normal * 0.01f, along * 0.05f + Vector3.up * h + thick, frame);
        }

        private static void WallLampOut(Transform parent, Vector3 at, Vector3 normal, Material housing, Material glow, Color c, float intensity)
        {
            Trim(parent, "LampArm", at + normal * 0.15f, new Vector3(Mathf.Abs(normal.x) * 0.3f + 0.06f, 0.06f, Mathf.Abs(normal.z) * 0.3f + 0.06f), housing);
            Trim(parent, "LampShade", at + normal * 0.32f + Vector3.up * 0.02f, new Vector3(0.34f, 0.1f, 0.34f), housing);
            Trim(parent, "LampBulb", at + normal * 0.32f + Vector3.down * 0.06f, new Vector3(0.16f, 0.08f, 0.16f), glow);
            PointLight(parent, "WallLamp", at + normal * 0.4f + Vector3.down * 0.2f, c, intensity, 7f);
        }

        /// <summary>Roof slab with an overhang, snow on top and corner posts, over a box building.</summary>
        private static void RoofAndCorners(Transform parent, Bounds ceiling, float floorY, float overhang, Material roof, Material snow, Material post)
        {
            Trim(parent, "Roof", new Vector3(ceiling.center.x, ceiling.max.y + 0.08f, ceiling.center.z),
                new Vector3(ceiling.size.x + overhang * 2f, 0.16f, ceiling.size.z + overhang * 2f), roof);
            Trim(parent, "Fascia", new Vector3(ceiling.center.x, ceiling.max.y - 0.02f, ceiling.center.z),
                new Vector3(ceiling.size.x + overhang * 2f + 0.06f, 0.22f, ceiling.size.z + overhang * 2f + 0.06f), post);
            Trim(parent, "RoofSnow", new Vector3(ceiling.center.x, ceiling.max.y + 0.22f, ceiling.center.z),
                new Vector3(ceiling.size.x + overhang * 2f - 0.12f, 0.14f, ceiling.size.z + overhang * 2f - 0.12f), snow);
            float h = ceiling.max.y - floorY;
            foreach (float sx in new[] { -1f, 1f })
                foreach (float sz in new[] { -1f, 1f })
                    Trim(parent, "CornerPost", new Vector3(ceiling.center.x + sx * (ceiling.extents.x + 0.2f), floorY + h * 0.5f, ceiling.center.z + sz * (ceiling.extents.z + 0.2f)),
                        new Vector3(0.16f, h, 0.16f), post);
        }

        // ------------------------------------------------------------------------------------------- outside

        private static void Exterior(Transform root)
        {
            var ext = new GameObject("Exterior").transform; ext.SetParent(root, false);
            Material concrete = ArtMat("TSF_C3_Concrete"), snow = ArtMat("TSF_C3_Snow"), iron = ArtMat("TSF_C3_Corrugated");
            Material rusty = ArtMat("TSF_C3_RustySteel"), plate = ArtMat("TSF_C3_SteelPlate"), wood = ArtMat("TSF_C3_Wood");
            Material housing = ArtMat("TSF_C3_LampHousing"), sodium = ArtMat("TSF_C3_Sodium");
            Material darkWood = Pbr("TSF_C3_WoodDark", "Assets/Art/Ch2/Textures", "weathered_planks", 1.5f, new Color(0.32f, 0.3f, 0.29f), 0.2f);
            Material coldGlass = Lit("TSF_C3_GlassCold", new Color(0.04f, 0.05f, 0.07f), 0.92f, 0f, new Color(0.04f, 0.06f, 0.09f));
            Material warmGlass = Lit("TSF_C3_GlassWarm", new Color(0.1f, 0.07f, 0.04f), 0.92f, 0f, new Color(0.9f, 0.55f, 0.2f));
            Material hutGlass = Lit("TSF_C3_GlassHut", new Color(0.05f, 0.06f, 0.08f), 0.92f, 0f, new Color(0.25f, 0.32f, 0.45f));

            // ---- the six huts ----
            for (int i = 0; i < 6; i++)
            {
                string p = "BLK_C3_Hut" + i;
                Bounds c = Rb(p + "_Ceiling"), f = Rb(p + "_Floor");
                if (c.size == Vector3.zero) continue;
                var hut = new GameObject("Hut" + i).transform; hut.SetParent(ext, false);
                RoofAndCorners(hut, c, 0f, 0.35f, iron, snow, rusty);
                if (DoorGap(p, out Bounds lb, out string side))
                {
                    DoorFrame(hut, lb, side, f.max.y, rusty);
                    Vector3 n = Outward(side);
                    Vector3 face = lb.center + n * (side == "S" || side == "N" ? lb.extents.z : lb.extents.x);
                    WallLampOut(hut, new Vector3(face.x, 2.55f, face.z), n, housing, sodium, new Color(1f, 0.74f, 0.45f), 1.1f);
                    Vector3 right = Vector3.Cross(Vector3.up, n).normalized;
                    Plate(hut, "HutNumber", new Vector3(face.x, 1.6f, face.z) + right * 1.05f, n, 0.5f, 0.5f, SignMat("TSF_C3_Stencil_H" + (i + 1)));
                    // a window in the wall opposite the door, seen inside and out
                    string opp = side == "S" ? "N" : side == "N" ? "S" : side == "W" ? "E" : "W";
                    var og = GameObject.Find(p + "_Wall" + opp + "_0");
                    if (og != null)
                    {
                        Bounds ob = og.GetComponent<Renderer>().bounds;
                        Vector3 on = Outward(opp);
                        float half = opp == "S" || opp == "N" ? ob.extents.z : ob.extents.x;
                        Vector3 wc = new Vector3(ob.center.x, 1.55f, ob.center.z);
                        Window(hut, wc + on * half, on, 0.9f, 0.6f, rusty, hutGlass);
                        Window(hut, wc - on * half, -on, 0.9f, 0.6f, rusty, hutGlass);
                    }
                }
                // a crate stack or a rack in the corner furthest from the door and the locker
                Vector3 best = Vector3.zero; float bestScore = -1f;
                foreach (float sx in new[] { -1f, 1f })
                    foreach (float sz in new[] { -1f, 1f })
                    {
                        Vector3 corner = new Vector3(c.center.x + sx * (c.extents.x - 0.55f), f.max.y, c.center.z + sz * (c.extents.z - 0.55f));
                        if (!ArtClear(corner, 1.3f)) continue;
                        float score = (corner - lb.center).sqrMagnitude;
                        var locker = GameObject.Find("Locker_" + i);
                        if (locker != null && Vector3.Distance(locker.transform.position, corner) < 1.3f) continue;
                        if (score > bestScore) { bestScore = score; best = corner; }
                    }
                if (bestScore > 0f)
                {
                    if (i % 2 == 0) Part(hut, FurnFbx, "Furn_Crate", best, i * 31f, new Vector3(0f, 0.65f, 0f), true);
                    else Part(hut, FurnFbx, "Furn_Rack", best, (best.x > c.center.x ? -90f : 90f), new Vector3(0f, 1.9f, 0f), true);
                }
            }

            // ---- the guardhouse ----
            {
                var gh = new GameObject("Guardhouse").transform; gh.SetParent(ext, false);
                Bounds c = Rb("BLK_C3_Guardhouse_Ceiling");
                RoofAndCorners(gh, c, 0f, 0.55f, iron, snow, darkWood);
                foreach (string side in new[] { "N", "S" })
                {
                    var l = GameObject.Find("BLK_C3_Guardhouse_Wall" + side + "_L0");
                    if (l != null) DoorFrame(gh, l.GetComponent<Renderer>().bounds, side, 0f, darkWood);
                }
                foreach (float x in new[] { c.min.x - 0.2f, c.max.x + 0.2f })
                    foreach (float z in new[] { -21.6f, -18.4f })
                    {
                        Vector3 n = x < c.center.x ? Vector3.left : Vector3.right;
                        Window(gh, new Vector3(x, 1.65f, z), n, 1.3f, 0.85f, darkWood, warmGlass);
                        Window(gh, new Vector3(x, 1.65f, z) - n * 0.4f, -n, 1.3f, 0.85f, darkWood, coldGlass);
                    }
                Plate(gh, "SecuritySign", new Vector3(2.9f, 2.25f, c.max.z + 0.2f), Vector3.forward, 1.6f, 0.8f, SignMat("TSF_C3_Sign_Security"));
                WallLampOut(gh, new Vector3(-1.3f, 2.75f, c.max.z + 0.2f), Vector3.forward, housing, sodium, new Color(1f, 0.74f, 0.45f), 1.4f);
                WallLampOut(gh, new Vector3(1.3f, 2.75f, c.min.z - 0.2f), Vector3.back, housing, sodium, new Color(1f, 0.74f, 0.45f), 1.2f);
                // a chimney stack for the stove
                Trim(gh, "Chimney", new Vector3(-4.3f, c.max.y + 0.9f, -16.8f), new Vector3(0.5f, 1.8f, 0.5f), rusty);
            }

            // ---- the guard booth and the gate ----
            {
                var gb = new GameObject("GuardBooth").transform; gb.SetParent(ext, false);
                Bounds b = Rb("BLK_C3_GuardBooth");
                Bounds top = new Bounds(new Vector3(b.center.x, b.max.y - 0.15f, b.center.z), new Vector3(b.size.x, 0.3f, b.size.z));
                Trim(gb, "BoothRoof", new Vector3(b.center.x, b.max.y + 0.08f, b.center.z), new Vector3(b.size.x + 0.5f, 0.16f, b.size.z + 0.5f), iron);
                Trim(gb, "BoothSnow", new Vector3(b.center.x, b.max.y + 0.22f, b.center.z), new Vector3(b.size.x + 0.35f, 0.12f, b.size.z + 0.35f), snow);
                foreach (Vector3 n in new[] { Vector3.left, Vector3.right, Vector3.back })
                {
                    float half = Mathf.Abs(n.x) > 0f ? b.extents.x : b.extents.z;
                    Window(gb, new Vector3(b.center.x, 1.95f, b.center.z) + n * half, n, 1.5f, 0.7f, darkWood, warmGlass);
                }
                Bounds gate = Rb("BLK_C3_GateBarrier");
                foreach (Vector3 n in new[] { Vector3.forward, Vector3.back })
                {
                    Vector3 face = new Vector3(gate.center.x, 0f, gate.center.z) + n * gate.extents.z;
                    Plate(gb, "GateStripes", face + Vector3.up * 0.25f, n, gate.size.x, 0.5f, SignMat("TSF_C3_Hazard", gate.size.x / 0.5f));
                }
                Plate(gb, "GateSign", new Vector3(gate.center.x, 1.9f, gate.max.z), Vector3.forward, 2.2f, 1.1f, SignMat("TSF_C3_Sign_Restricted"));
            }

            // ---- the bunker portal: a concrete headwall in the hill's face ----
            {
                var pt = new GameObject("Portal").transform; pt.SetParent(ext, false);
                Bounds frame = Rb("BLK_C3_BlastDoorFrame");
                float face = -159.6f;
                foreach (float sx in new[] { -1f, 1f })
                {
                    Trim(pt, "Pilaster", new Vector3(sx * 4.25f, 3.7f, face - 0.5f), new Vector3(3.5f, 7.4f, 1f), concrete, true);
                    Plate(pt, "PilasterStripes", new Vector3(sx * 4.25f, 0.5f, face), Vector3.forward, 3.5f, 1f, SignMat("TSF_C3_Hazard", 3.5f));
                    Trim(pt, "NotchLining", new Vector3(sx * 2.67f, 3.5f, -162.4f), new Vector3(0.44f, 7f, 5.2f), concrete);
                }
                Trim(pt, "Lintel", new Vector3(0f, 6.9f, face - 0.5f), new Vector3(12f, 1f, 1f), concrete, true);
                Trim(pt, "Coping", new Vector3(0f, 7.5f, face - 0.4f), new Vector3(12.4f, 0.2f, 1.3f), snow);
                Trim(pt, "Facing", new Vector3(0f, 5.1f, frame.min.z + 0.1f), new Vector3(5f, 3.8f, 0.2f), concrete);
                Plate(pt, "BunkerSign", new Vector3(0f, 4.5f, frame.min.z + 0.2f), Vector3.forward, 2.6f, 1.3f, SignMat("TSF_C3_Sign_Bunker"));
                Plate(pt, "FrameStripes", new Vector3(0f, frame.center.y, frame.max.z), Vector3.forward, frame.size.x, frame.size.y, SignMat("TSF_C3_Hazard", frame.size.x / frame.size.y));
                WallLampOut(pt, new Vector3(0f, 3.75f, frame.min.z + 0.2f), Vector3.forward, housing, sodium, new Color(1f, 0.72f, 0.42f), 2.2f);
            }

            // ---- the transmitter hall from outside: pilasters, parapet, slit windows, a roof mast and dish ----
            {
                var hall = new GameObject("HallExterior").transform; hall.SetParent(ext, false);
                Bounds roof = Rb("BLK_C3_Hall_Roof");
                float x0 = roof.min.x, x1 = roof.max.x, z0 = roof.min.z, z1 = roof.max.z, top = roof.max.y;
                for (float x = x0 + 2.5f; x < x1 - 1f; x += 5f)
                    foreach (float z in new[] { z0, z1 })
                        Trim(hall, "Pilaster", new Vector3(x, (top - 0.5f) * 0.5f, z + (z == z0 ? -0.25f : 0.25f)), new Vector3(0.8f, top + 0.5f, 0.5f), concrete);
                for (float z = z0 + 2.5f; z < z1 - 1f; z += 5f)
                    foreach (float x in new[] { x0, x1 })
                        Trim(hall, "Pilaster", new Vector3(x + (x == x0 ? -0.25f : 0.25f), (top - 0.5f) * 0.5f, z), new Vector3(0.5f, top + 0.5f, 0.8f), concrete);
                Trim(hall, "ParapetN", new Vector3(roof.center.x, top + 0.5f, z0 + 0.2f), new Vector3(roof.size.x, 1f, 0.4f), concrete);
                Trim(hall, "ParapetS", new Vector3(roof.center.x, top + 0.5f, z1 - 0.2f), new Vector3(roof.size.x, 1f, 0.4f), concrete);
                Trim(hall, "ParapetE", new Vector3(x0 + 0.2f, top + 0.5f, roof.center.z), new Vector3(0.4f, 1f, roof.size.z), concrete);
                Trim(hall, "ParapetW", new Vector3(x1 - 0.2f, top + 0.5f, roof.center.z), new Vector3(0.4f, 1f, roof.size.z), concrete);
                Trim(hall, "RoofSnow", new Vector3(roof.center.x, top + 0.07f, roof.center.z), new Vector3(roof.size.x - 0.8f, 0.14f, roof.size.z - 0.8f), snow);
                for (int k = 0; k < 4; k++)
                {
                    Vector3 v = new Vector3(-12f + k * 8f, top + 0.8f, roof.center.z + (k % 2 == 0 ? 9f : -11f));
                    Trim(hall, "RoofVent", v, new Vector3(1.6f, 1.6f, 1.6f), rusty);
                    Trim(hall, "VentCap", v + Vector3.up * 0.95f, new Vector3(2f, 0.15f, 2f), plate);
                }
                Material slit = Lit("TSF_C3_GlassHall", new Color(0.06f, 0.05f, 0.05f), 0.9f, 0f, new Color(0.35f, 0.08f, 0.05f));
                for (float x = x0 + 5f; x < x1 - 2f; x += 5f)
                {
                    Trim(hall, "SlitN", new Vector3(x, 11.5f, z0 - 0.02f), new Vector3(2.4f, 0.8f, 0.06f), slit);
                    Trim(hall, "SlitS", new Vector3(x, 11.5f, z1 + 0.02f), new Vector3(2.4f, 0.8f, 0.06f), slit);
                }
                var mastHolder = new GameObject("RoofMast").transform; mastHolder.SetParent(hall, false);
                TSF_C2_MastDressBuilder.Lattice(mastHolder, new Bounds(new Vector3(10f, top + 7f, roof.center.z - 8f), new Vector3(1.6f, 14f, 1.6f)));
                TSF_C2_MastDressBuilder.Dish(mastHolder, new Vector3(-8f, top, roof.center.z - 6f), Vector3.back, out Light beacon);
                Material redGlow = ArtMat("TSF_C3_RedGlow");
                var bulb = Trim(hall, "RoofMastLamp", new Vector3(10f, top + 14.3f, roof.center.z - 8f), Vector3.one * 0.35f, redGlow);
                var lamp = PointLight(hall, "RoofMastLight", new Vector3(10f, top + 14.8f, roof.center.z - 8f), new Color(1f, 0.12f, 0.08f), 4f, 30f);
                lamp.gameObject.AddComponent<TSF_C3_Blink>().Configure(bulb.GetComponent<Renderer>(), 2.4f, 4f);
                // the exit: a concrete canopy, a lamp and the warning sign
                Trim(hall, "ExitCanopy", new Vector3(0f, 3.0f, z0 - 0.75f), new Vector3(4.8f, 0.25f, 1.5f), concrete);
                Trim(hall, "ExitCanopySnow", new Vector3(0f, 3.17f, z0 - 0.75f), new Vector3(4.6f, 0.1f, 1.4f), snow);
                Plate(hall, "ExitSign", new Vector3(4.7f, 1.7f, z0), Vector3.back, 1.6f, 0.8f, SignMat("TSF_C3_Sign_Voltage"));
                PointLight(hall, "ExitLamp", new Vector3(0f, 2.7f, z0 - 0.9f), new Color(1f, 0.74f, 0.45f), 1.6f, 8f);
                Trim(hall, "ExitLampBulb", new Vector3(0f, 2.85f, z0 - 0.9f), new Vector3(0.3f, 0.06f, 0.3f), sodium);
            }
        }

        // ------------------------------------------------------------------------------------------- inside

        private static void Interior(Transform root)
        {
            var inn = new GameObject("Interior").transform; inn.SetParent(root, false);
            Material paint = Pbr("TSF_C3_PaintDado", "Assets/Art/Ch2/Textures", "painted_plaster_wall", 2f, new Color(0.34f, 0.43f, 0.38f), 0.28f);
            Material stripe = Lit("TSF_C3_PaintStripe", new Color(0.42f, 0.11f, 0.07f), 0.3f);
            Material rusty = ArtMat("TSF_C3_RustySteel"), plate = ArtMat("TSF_C3_SteelPlate"), concrete = ArtMat("TSF_C3_Concrete");
            Material cable = Lit("TSF_C3_Cable", new Color(0.05f, 0.05f, 0.05f), 0.35f);
            Material pipe = Lit("TSF_C3_PipePaint", new Color(0.32f, 0.36f, 0.3f), 0.35f, 0.3f);
            Material ceramic = Lit("TSF_C3_Ceramic", new Color(0.72f, 0.68f, 0.6f), 0.65f);
            Material grate = Lit("TSF_C3_Grate", new Color(0.06f, 0.06f, 0.06f), 0.08f, 0f);

            // ---- painted dado band and a red line on every bunker wall (both faces in one slightly larger box) ----
            int bands = 0;
            foreach (MeshRenderer r in Object.FindObjectsByType<MeshRenderer>())
            {
                string n = r.name;
                if (!n.StartsWith("BLK_C3_") || !n.Contains("_Wall") || n.EndsWith("_C3")) continue;
                if (n.Contains("_L") && n.Substring(n.LastIndexOf('_')).StartsWith("_L")) continue;
                if (n.Contains("DoorAbove") || n.Contains("Portal")) continue;
                bool bunker = n.Contains("Corridor") || n.Contains("Comms") || n.Contains("Archive") || n.Contains("Branch") || n.Contains("Stair") || n.Contains("PumpHall") || n.Contains("Hall_");
                if (!bunker || !r.enabled) continue;
                Bounds b = r.bounds;
                bool thinX = b.size.x < b.size.z;
                float y0 = b.min.y;
                if (n.Contains("Stair")) y0 = -16f;
                Vector3 size = thinX ? new Vector3(b.size.x + 0.03f, 1.3f, b.size.z) : new Vector3(b.size.x, 1.3f, b.size.z + 0.03f);
                Trim(inn, "Dado", new Vector3(b.center.x, y0 + 0.65f, b.center.z), size, paint);
                size.y = 0.07f; if (thinX) size.x += 0.005f; else size.z += 0.005f;
                Trim(inn, "DadoLine", new Vector3(b.center.x, y0 + 1.335f, b.center.z), size, stripe);
                bands++;
            }

            // ---- the main corridor: ceiling ribs, two pipes, a cable tray, a floor drain, stencilled directions ----
            Bounds cor = Rb("BLK_C3_Corridor_Ceiling");
            var c = new GameObject("Corridor").transform; c.SetParent(inn, false);
            float ceil = cor.min.y;
            var lampZ = new List<float>();
            foreach (Light l in Object.FindObjectsByType<Light>())
            {
                Vector3 lp = l.transform.position;
                if (Mathf.Abs(lp.x) < 2.6f && lp.y > ceil - 2f && lp.z < cor.max.z && lp.z > cor.min.z) lampZ.Add(lp.z);
            }
            for (float z = cor.max.z - 3f; z > cor.min.z + 1f; z -= 6f)
                if (!lampZ.Exists(lz => Mathf.Abs(lz - z) < 0.8f)) Trim(c, "Rib", new Vector3(0f, ceil - 0.15f, z), new Vector3(cor.size.x, 0.3f, 0.45f), concrete);
            TSF_C2_InteriorLightsBuilder.Tube(c, new Vector3(1.95f, ceil - 0.55f, cor.max.z - 0.5f), new Vector3(1.95f, ceil - 0.55f, cor.min.z + 0.3f), 0.1f, pipe);
            TSF_C2_InteriorLightsBuilder.Tube(c, new Vector3(1.65f, ceil - 0.5f, cor.max.z - 0.5f), new Vector3(1.65f, ceil - 0.5f, cor.min.z + 0.3f), 0.06f, rusty);
            for (float z = cor.max.z - 1.5f; z > cor.min.z + 1f; z -= 3f)
                Trim(c, "PipeHanger", new Vector3(1.8f, ceil - 0.24f, z), new Vector3(0.6f, 0.48f, 0.05f), rusty);
            Trim(c, "CableTray", new Vector3(-1.9f, ceil - 0.45f, cor.center.z), new Vector3(0.42f, 0.05f, cor.size.z - 0.8f), plate);
            for (int k = 0; k < 3; k++)
                TSF_C2_InteriorLightsBuilder.Tube(c, new Vector3(-2.02f + k * 0.12f, ceil - 0.39f, cor.max.z - 0.5f), new Vector3(-2.02f + k * 0.12f, ceil - 0.39f, cor.min.z + 0.3f), 0.03f, cable);
            Trim(c, "Drain", new Vector3(0f, Rb("BLK_C3_Corridor_Floor").max.y + 0.01f, cor.center.z), new Vector3(0.32f, 0.02f, cor.size.z - 0.6f), grate);
            float wy = -6.1f;
            Plate(c, "Stencil_Comms", new Vector3(2.3f, wy, -186.9f), Vector3.left, 1.6f, 0.4f, SignMat("TSF_C3_Stencil_COMMS"));
            Plate(c, "Stencil_Archive", new Vector3(-2.3f, wy, -211.9f), Vector3.right, 1.6f, 0.4f, SignMat("TSF_C3_Stencil_ARCHIVE"));
            Plate(c, "Stencil_Pump", new Vector3(-2.3f, wy, -231.9f), Vector3.right, 1.6f, 0.4f, SignMat("TSF_C3_Stencil_PUMPHALL"));
            Plate(c, "Stencil_Transmitter", new Vector3(2.3f, wy, -251.5f), Vector3.left, 1.6f, 0.4f, SignMat("TSF_C3_Stencil_TRANSMITTER"));
            Plate(c, "Stencil_Transmitter2", new Vector3(-2.3f, wy, -251.5f), Vector3.right, 1.6f, 0.4f, SignMat("TSF_C3_Stencil_TRANSMITTER"));
            // the way to the breakers (Dec 18 2026: players got lost in the dark): yellow signs under the stencils, a sign at
            // the top of the pump hall stairs, and an emergency plan of the bunker on the wall at the foot of the ramp
            float by = -6.8f;
            Plate(c, "Sign_Breaker1", new Vector3(2.3f, by, -186.9f), Vector3.left, 1.6f, 0.6f, SignMat("TSF_C3_Sign_Breaker1"));
            Plate(c, "Sign_Breaker2", new Vector3(-2.3f, by, -211.9f), Vector3.right, 1.6f, 0.6f, SignMat("TSF_C3_Sign_Breaker2"));
            Plate(c, "Sign_Breaker3", new Vector3(-2.3f, by, -231.9f), Vector3.right, 1.6f, 0.6f, SignMat("TSF_C3_Sign_Breaker3"));
            Plate(c, "Sign_Breaker3_Stairs", new Vector3(-29.8f, -6.4f, -235f), Vector3.right, 1.6f, 0.6f, SignMat("TSF_C3_Sign_Breaker3b"));
            Plate(c, "BunkerMap", new Vector3(2.3f, -6.2f, -179.6f), Vector3.left, 2.4f, 1.6f, SignMat("TSF_C3_BunkerMap"));
            Trim(c, "BunkerMapFrame", new Vector3(2.31f, -6.2f, -179.6f), new Vector3(0.03f, 1.75f, 2.55f), plate);
            {
                var ml = new GameObject("BunkerMapLamp").AddComponent<Light>();
                ml.transform.SetParent(c, false); ml.transform.position = new Vector3(1.2f, -5.0f, -179.6f);
                ml.type = LightType.Point; ml.color = new Color(1f, 0.86f, 0.66f); ml.intensity = 2.2f; ml.range = 4f; ml.shadows = LightShadows.None;
                Trim(c, "BunkerMapLampHood", new Vector3(2.2f, -5.25f, -179.6f), new Vector3(0.35f, 0.08f, 0.6f), plate);
            }

            // ---- the comms room: radio racks on the south wall, sets on the console, chairs, a desk ----
            {
                var cm = new GameObject("Comms").transform; cm.SetParent(inn, false);
                Bounds con = Rb("BLK_C3_Comms_Console");
                float fy = Rb("BLK_C3_Comms_Floor").max.y;
                string[] racks = { "Gear_RackSeismo", "Gear_RackFax", "Gear_RackSeismo", "Gear_RackFax" };
                for (int k = 0; k < racks.Length; k++)
                {
                    Vector3 at = new Vector3(5.2f + k * 2.2f, fy, -182.65f);
                    if (ArtClear(at, 1.2f)) Part(cm, GearFbx, racks[k], at, 180f, new Vector3(0f, 1.85f, 0f), true);
                }
                foreach (float z in new[] { con.max.z - 1.4f, con.center.z, con.min.z + 1.4f })
                {
                    Vector3 at = new Vector3(con.center.x, con.max.y, z);
                    if (ArtClear(at, 0.8f)) Part(cm, GearFbx, "Gear_Radio", at, -90f, new Vector3(0f, 0.34f, 0f), false);
                }
                foreach (float z in new[] { con.center.z - 2.4f, con.center.z + 2.4f })
                    Part(cm, FurnFbx, "Furn_Chair", new Vector3(con.min.x - 0.75f, fy, z), z < con.center.z ? -78f : -101f, new Vector3(0f, 0.86f, 0f), false);
                Vector3 desk = new Vector3(5.6f, fy, -195.15f);
                if (ArtClear(desk, 1.4f))
                {
                    var d = Part(cm, FurnFbx, "Furn_Desk", desk, 0f, new Vector3(0f, 0.76f, 0f), true);
                    if (d != null) Part(cm, FurnFbx, "Furn_DeskLamp", desk + new Vector3(0.45f, 0.76f, 0.1f), 160f, new Vector3(0f, 0.42f, 0f), false);
                }
                Part(cm, FurnFbx, "Furn_Extinguisher", new Vector3(3.1f, fy, -182.5f), 180f, new Vector3(0f, 0.55f, 0f), false);
            }

            // ---- the guardhouse: two real desks over the blockout desk, radio, chair, cabinets, a rack ----
            {
                var gi = new GameObject("GuardhouseInside").transform; gi.SetParent(inn, false);
                var dg = GameObject.Find("BLK_C3_Guardhouse_Desk");
                if (dg != null)
                {
                    Bounds db = dg.GetComponent<Renderer>().bounds;
                    dg.GetComponent<MeshRenderer>().enabled = false;   // the blockout keeps its collider; the key sits on the real top
                    float half = db.size.x * 0.5f, dz = db.size.z * 0.5f;
                    foreach (float k in new[] { -0.5f, 0.5f })
                        foreach (float j in new[] { -0.5f, 0.5f })
                            Part(gi, FurnFbx, "Furn_Desk", new Vector3(db.center.x + k * half, db.min.y, db.center.z + j * dz), j < 0f ? 0f : 180f, new Vector3(half, db.size.y, dz), false);
                    Part(gi, GearFbx, "Gear_Radio", new Vector3(db.min.x + 0.4f, db.max.y, db.min.z + 0.4f), 180f, new Vector3(0f, 0.3f, 0f), false);
                    Part(gi, FurnFbx, "Furn_Chair", new Vector3(db.center.x + 0.3f, 0f, db.max.z + 0.75f), 195f, new Vector3(0f, 0.86f, 0f), true);
                }
                foreach (float z in new[] { -23.4f, -22.6f })
                {
                    Vector3 at = new Vector3(4.45f, 0f, z);
                    if (ArtClear(at, 1f)) Part(gi, CabsFbx, "Furn_FileCab4", at, -90f, new Vector3(0f, 1.3f, 0f), true);
                }
                Vector3 rack = new Vector3(-4.5f, 0f, -18.2f);
                if (ArtClear(rack, 1.2f)) Part(gi, FurnFbx, "Furn_Rack", rack, 90f, new Vector3(0f, 1.9f, 0f), true);
                Vector3 stove = new Vector3(-4.3f, 0f, -16.8f);
                if (ArtClear(stove, 0.9f))
                {
                    Trim(gi, "Stove", stove + Vector3.up * 0.4f, new Vector3(0.6f, 0.8f, 0.6f), rusty, true);
                    TSF_C2_InteriorLightsBuilder.Tube(gi, stove + Vector3.up * 0.8f, stove + Vector3.up * 3.3f, 0.08f, rusty);
                    PointLight(gi, "StoveEmber", stove + new Vector3(0f, 0.35f, 0.4f), new Color(1f, 0.4f, 0.12f), 0.6f, 2.5f);
                }
            }

            // ---- the archive: steel racks over the shelf blocks, box stacks ----
            {
                var ar = new GameObject("Archive").transform; ar.SetParent(inn, false);
                for (int i = 0; i < 4; i++)
                {
                    var sg = GameObject.Find("BLK_C3_Archive_Shelf_" + i);
                    if (sg == null) continue;
                    Bounds b = sg.GetComponent<Renderer>().bounds;
                    sg.GetComponent<MeshRenderer>().enabled = false;   // the collider stays
                    const int n = 5;
                    float w = b.size.x / n;
                    for (int k = 0; k < n; k++)
                        Part(ar, FurnFbx, "Furn_Rack", new Vector3(b.min.x + w * (k + 0.5f), b.min.y, b.center.z), 0f, new Vector3(w, b.size.y, b.size.z), false);
                }
                float fy = Rb("BLK_C3_Archive_Floor").max.y;
                foreach (Vector3 p in new[] { new Vector3(-18.9f, fy, -207.2f), new Vector3(-18.9f, fy, -220.7f), new Vector3(-6.4f, fy, -221.1f) })
                    if (ArtClear(p, 1.2f)) Part(ar, FurnFbx, "Furn_Crate", p, p.z * 11f, new Vector3(0f, 0.7f, 0f), true);
            }

            // ---- the pump hall: motors over the pump blocks, risers into a header pipe ----
            {
                var ph = new GameObject("PumpHall").transform; ph.SetParent(inn, false);
                Bounds hallCeil = Rb("BLK_C3_PumpHall_Ceiling");
                var risers = new List<Vector3>();
                for (int i = 0; i < 4; i++)
                {
                    var pg = GameObject.Find("BLK_C3_Pump_" + i);
                    if (pg == null) continue;
                    Bounds b = pg.GetComponent<Renderer>().bounds;
                    pg.GetComponent<MeshRenderer>().enabled = false;
                    Part(ph, PropsFbx, "Generator", new Vector3(b.center.x, b.min.y, b.center.z), i * 90f, new Vector3(b.size.x, 0f, b.size.z), false);
                    Trim(ph, "PumpPlinth", new Vector3(b.center.x, b.min.y + 0.1f, b.center.z), new Vector3(b.size.x + 0.3f, 0.2f, b.size.z + 0.3f), concrete);
                    Vector3 r0 = new Vector3(b.center.x, b.min.y + b.size.y * 0.75f, b.center.z);
                    Vector3 r1 = new Vector3(b.center.x, hallCeil.min.y - 0.45f, b.center.z);
                    TSF_C2_InteriorLightsBuilder.Tube(ph, r0, r1, 0.2f, pipe);
                    risers.Add(r1);
                }
                if (risers.Count > 1)
                {
                    risers.Sort((a, b) => a.x.CompareTo(b.x));
                    float hz = -258f;
                    foreach (Vector3 r in risers) TSF_C2_InteriorLightsBuilder.Tube(ph, r, new Vector3(r.x, r.y, hz), 0.2f, pipe);
                    TSF_C2_InteriorLightsBuilder.Tube(ph, new Vector3(-45.8f, risers[0].y, hz), new Vector3(-22.2f, risers[0].y, hz), 0.28f, pipe);
                }
            }

            // ---- the transmitter: ribbed core, insulator, feed cables to the walls; a warning sign by the console ----
            {
                var tx = new GameObject("Transmitter").transform; tx.SetParent(inn, false);
                Bounds core = Rb("BLK_C3_TransmitterCore");
                for (float y = core.min.y + 2.5f; y < core.max.y - 0.5f; y += 2.5f)
                    Trim(tx, "CoreRing", new Vector3(core.center.x, y, core.center.z), new Vector3(core.size.x + 0.35f, 0.22f, core.size.z + 0.35f), plate);
                foreach (float sx in new[] { -1f, 1f })
                    foreach (float sz in new[] { -1f, 1f })
                        Trim(tx, "CoreFin", new Vector3(core.center.x + sx * (core.extents.x + 0.1f), core.center.y, core.center.z + sz * (core.extents.z + 0.1f)),
                            new Vector3(0.3f, core.size.y, 0.3f), rusty);
                Vector3 insBase = new Vector3(core.center.x, core.max.y, core.center.z);
                TSF_C2_InteriorLightsBuilder.Tube(tx, insBase, insBase + Vector3.up * 2.6f, 0.32f, ceramic);
                for (int k = 0; k < 5; k++)
                    TSF_C2_InteriorLightsBuilder.Tube(tx, insBase + Vector3.up * (0.35f + k * 0.45f), insBase + Vector3.up * (0.47f + k * 0.45f), 0.62f, ceramic);
                Vector3 feed = insBase + Vector3.up * 2.4f;
                foreach (Vector3 wall in new[] { new Vector3(19.6f, 12.5f, -268f), new Vector3(-19.6f, 12.5f, -282f), new Vector3(8f, 12.5f, -294.6f), new Vector3(-8f, 12.5f, -255.4f) })
                {
                    TSF_C2_InteriorLightsBuilder.Tube(tx, feed, wall, 0.09f, cable);
                    Trim(tx, "WallInsulator", wall, new Vector3(0.5f, 0.5f, 0.5f), ceramic);
                }
                Plate(tx, "HallVoltageSign", new Vector3(-19.8f, 2.2f, -270.5f), Vector3.right, 1.6f, 0.8f, SignMat("TSF_C3_Sign_Voltage"));
            }

            Debug.Log("[TSF C3] Art: " + bands + " painted wall bands.");
        }
    }
}
