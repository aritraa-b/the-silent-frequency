using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;

namespace TSF.Editor
{
    /// <summary>
    /// Chapter 2: furniture in the buildings you can walk into (the telephone exchange's two floors, the hardware
    /// store), using the realistic Poly Haven (CC0) pieces from Chapter 1: desks with chairs and lamps, filing cabinets,
    /// bookshelves, sideboards, metal racks, crates, box stacks, fire extinguishers, barrels, jerrycans. A placer puts
    /// pieces only against solid stretches of wall (never beside a doorway), keeps clear floor in front of every
    /// piece, and stays well away from everything you interact with (beacons, panel, notes, tapes, ladders, doors,
    /// stairs). The hardware store's blockout shelves become rows of racks; junk floats in the flooded basement.
    /// Runs last in the scene build.
    /// </summary>
    public static class TSF_C2_FurnitureBuilder
    {
        private const string Furn = "Assets/Art/Real/interior_furniture/interior_furniture.fbx";
        private const string Cabs = "Assets/Art/Models/Rooms/TSF_Real_Cabinets.fbx";
        private const string Station = "Assets/Art/Real/station_props/station_props.fbx";

        private struct Piece { public string model, part; public float weight; public Piece(string m, string p, float w) { model = m; part = p; weight = w; } }

        private static readonly Piece[] OfficeWall =
        {
            new Piece(Furn, "Furn_Bookshelf", 2f), new Piece(Cabs, "Furn_FileCab3", 2f), new Piece(Cabs, "Furn_FileCab4", 1.5f),
            new Piece(Cabs, "Furn_FileLateral", 1.5f), new Piece(Furn, "Furn_Sideboard", 1.5f), new Piece(Furn, "Furn_Rack", 1f),
            new Piece(Furn, "Furn_Crate", 0.6f), new Piece(Furn, "BOXES", 1.2f), new Piece(Furn, "Furn_Extinguisher", 0.4f),
        };
        private static readonly Piece[] StoreWall =
        {
            new Piece(Furn, "Furn_Rack", 4f), new Piece(Furn, "Furn_Crate", 1f), new Piece(Furn, "BOXES", 1.5f),
            new Piece(Station, "Barrel", 1f), new Piece(Station, "Jerrycan", 0.6f), new Piece(Furn, "Furn_Extinguisher", 0.3f),
        };

        private static readonly List<Vector3> Keep = new List<Vector3>();
        private static readonly List<Bounds> KeepBoxes = new List<Bounds>();
        private static System.Random _rng;
        private static int _placed;

        public static void AddToOpenScene()
        {
            var old = GameObject.Find("TSF_C2_Furniture");
            if (old != null) Object.DestroyImmediate(old);
            var root = new GameObject("TSF_C2_Furniture");
            _rng = new System.Random(23);
            _placed = 0;
            Physics.SyncTransforms();
            CollectKeepAways();

            HardwareShelves(root.transform);
            foreach (string f in new[] { "BLK_Ex_Floor1_A", "BLK_Ex_Floor1_A2", "BLK_Ex_Floor1_B", "BLK_Ex_Floor2_A", "BLK_Ex_Floor2_B" })
            {
                WallPieces(root.transform, f, OfficeWall, 0.5f);
                Desks(root.transform, f);
                Clutter(root.transform, f, 5);
            }
            WallPieces(root.transform, "BLK_Hardware_Floor", StoreWall, 0.55f);
            Clutter(root.transform, "BLK_Hardware_Floor", 6);
            BasementJunk(root.transform);
            Debug.Log("[TSF C2] Furniture: " + _placed + " pieces in the exchange and the hardware store.");
        }

        // ------------------------------------------------------------------ what to keep clear
        private static void CollectKeepAways()
        {
            Keep.Clear(); KeepBoxes.Clear();
            string[] keys = { "Beacon", "PatchPanel", "ReadableNote", "CrewTape", "Ladder", "DishCrank", "DFActivator", "DirectionFinder", "Door", "Pickup", "Checkpoint", "Generator", "Fuse", "Interact" };
            foreach (MonoBehaviour mb in Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include))
            {
                if (mb == null) continue;
                System.Type t = mb.GetType();
                if (t.Namespace == null || !t.Namespace.StartsWith("TSF")) continue;
                foreach (string k in keys) if (t.Name.Contains(k)) { Keep.Add(mb.transform.position); break; }
            }
            foreach (Transform t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include))
            {
                string n = t.name;
                if (n.StartsWith("MARK_") || n.StartsWith("SPAWN_")) Keep.Add(t.position);
                if (n == "BLK_Ex_StairsUp" || n == "TSF_C2_StairsUp" || n == "TSF_C2_BasementEntrance" || n == "TSF_C2_BasementStairs" || n.StartsWith("BLK_Hardware_Counter"))
                {
                    Bounds b = new Bounds(t.position, Vector3.zero); bool any = false;
                    foreach (Renderer r in t.GetComponentsInChildren<Renderer>(true)) { if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds); }
                    foreach (Collider c in t.GetComponentsInChildren<Collider>(true)) { if (!any) { b = c.bounds; any = true; } else b.Encapsulate(c.bounds); }
                    if (any) { b.Expand(new Vector3(3f, 2f, 3f)); KeepBoxes.Add(b); }
                }
            }
        }

        private static bool Clear(Vector3 p, float r = 2.2f)
        {
            foreach (Vector3 k in Keep) if ((new Vector2(k.x - p.x, k.z - p.z)).sqrMagnitude < r * r && Mathf.Abs(k.y - p.y) < 3f) return false;
            foreach (Bounds b in KeepBoxes) if (b.Contains(p)) return false;
            return true;
        }

        // nothing solid in this box but the floor itself
        private static bool Empty(Vector3 centre, Vector3 half, Quaternion rot, Collider floor)
        {
            foreach (Collider c in Physics.OverlapBox(centre, half, rot, ~0, QueryTriggerInteraction.Ignore))
                if (c != floor) return false;
            return true;
        }

        private static bool IsWall(Collider c)
        {
            if (c == null) return false;
            string n = c.name;
            if (n.StartsWith("TSF_Furn") || n.Contains("Ramp") || n.Contains("Stairs") || n.Contains("Rail") || n.Contains("Floor") || n.Contains("Counter") || n.Contains("Shelf") || n.Contains("Door")) return false;
            return n.StartsWith("BLK_");
        }

        // ------------------------------------------------------------------ against the walls
        private static void WallPieces(Transform parent, string floorName, Piece[] set, float skip)
        {
            GameObject floor = GameObject.Find(floorName);
            if (floor == null || floor.GetComponent<Collider>() == null || floor.GetComponent<Renderer>() == null) return;
            Collider fc = floor.GetComponent<Collider>();
            Bounds fb = floor.GetComponent<Renderer>().bounds;
            float y0 = fb.max.y;
            var slots = new List<(Vector3 point, Vector3 normal)>();
            Vector3[] dirs = { Vector3.forward, Vector3.back, Vector3.left, Vector3.right };
            for (float x = fb.min.x + 0.4f; x < fb.max.x; x += 0.7f)
                for (float z = fb.min.z + 0.4f; z < fb.max.z; z += 0.7f)
                {
                    Vector3 p = new Vector3(x, y0 + 1f, z);
                    foreach (Vector3 d in dirs)
                        if (Physics.Raycast(p, d, out RaycastHit h, 0.75f, ~0, QueryTriggerInteraction.Ignore) && Mathf.Abs(h.normal.y) < 0.2f && IsWall(h.collider))
                            slots.Add((h.point, new Vector3(h.normal.x, 0f, h.normal.z).normalized));
                }
            Shuffle(slots);
            foreach (var (point, normal) in slots)
            {
                if (_rng.NextDouble() < skip) continue;
                Piece pc = Pick(set);
                GameObject go = Spawn(pc, parent, out Bounds lb);
                if (go == null) continue;
                Quaternion rot = Quaternion.LookRotation(normal);                     // fronts face +Z: into the room
                Vector3 tan = Vector3.Cross(Vector3.up, normal);
                Vector3 centre = new Vector3(point.x, y0, point.z) + normal * (lb.extents.z + 0.04f);
                if (!Fits(go, lb, centre, rot, tan, normal, fc, floor)) { Object.DestroyImmediate(go); continue; }
                Commit(go, lb, centre, rot, true);
            }
        }

        private static bool Fits(GameObject go, Bounds lb, Vector3 centre, Quaternion rot, Vector3 tan, Vector3 normal, Collider fc, GameObject floor)
        {
            if (!Clear(centre)) return false;
            Vector3 mid = centre + Vector3.up * (lb.size.y * 0.5f + 0.06f);
            if (!Empty(mid, new Vector3(lb.extents.x + 0.03f, lb.extents.y - 0.04f, lb.extents.z), rot, fc)) return false;
            // standing on this floor, under a roof
            if (!Physics.Raycast(centre + Vector3.up * 0.5f, Vector3.down, out RaycastHit dn, 1.2f, ~0, QueryTriggerInteraction.Ignore) || dn.collider.gameObject != floor) return false;
            if (!Physics.Raycast(centre + Vector3.up * 0.5f, Vector3.up, 7f, ~0, QueryTriggerInteraction.Ignore)) return false;
            // the wall carries on past both ends (no doorway beside it)
            foreach (float s in new[] { -1f, 1f })
            {
                Vector3 o = centre + tan * s * (lb.extents.x + 0.55f) + Vector3.up;
                if (!Physics.Raycast(o, -normal, out RaycastHit w, lb.extents.z + 0.35f, ~0, QueryTriggerInteraction.Ignore) || !IsWall(w.collider)) return false;
            }
            // room to walk in front of it
            Vector3 front = centre + normal * (lb.extents.z + 0.7f) + Vector3.up * 0.9f;
            return Empty(front, new Vector3(lb.extents.x, 0.75f, 0.6f), rot, fc);
        }

        // ------------------------------------------------------------------ desks in the offices
        private static void Desks(Transform parent, string floorName)
        {
            GameObject floor = GameObject.Find(floorName);
            if (floor == null || floor.GetComponent<Collider>() == null) return;
            Collider fc = floor.GetComponent<Collider>();
            Bounds fb = floor.GetComponent<Renderer>().bounds;
            int max = Mathf.Max(0, Mathf.RoundToInt(fb.size.x * fb.size.z / 55f)), done = 0;
            var spots = new List<Vector3>();
            for (float x = fb.min.x + 2f; x < fb.max.x - 2f; x += 2.6f)
                for (float z = fb.min.z + 2f; z < fb.max.z - 2f; z += 2.6f)
                    spots.Add(new Vector3(x, fb.max.y, z));
            Shuffle(spots);
            foreach (Vector3 c in spots)
            {
                if (done >= max) break;
                if (!Clear(c, 2.8f)) continue;
                Quaternion rot = Quaternion.Euler(0f, _rng.Next(0, 4) * 90f + (float)(_rng.NextDouble() - 0.5) * 8f, 0f);
                // the desk, its chair and the walkway round them all need to be free
                if (!Empty(c + Vector3.up * 0.9f, new Vector3(1.0f + 1.3f, 0.75f, 0.5f + 1.5f), rot, fc)) continue;
                if (!Physics.Raycast(c + Vector3.up * 0.5f, Vector3.down, out RaycastHit dn, 1.2f, ~0, QueryTriggerInteraction.Ignore) || dn.collider.gameObject != floor) continue;
                if (!Physics.Raycast(c + Vector3.up * 0.5f, Vector3.up, 7f, ~0, QueryTriggerInteraction.Ignore)) continue;
                GameObject desk = Spawn(new Piece(Furn, "Furn_Desk", 1f), parent, out Bounds db);
                if (desk == null) return;
                Commit(desk, db, c, rot, true);
                Vector3 fwd = rot * Vector3.forward;                                    // drawers face the sitter
                if (_rng.NextDouble() < 0.85)
                {
                    GameObject chair = Spawn(new Piece(Furn, "Furn_Chair", 1f), parent, out Bounds cb);
                    if (chair != null)
                    {
                        bool knocked = _rng.NextDouble() < 0.3;
                        Vector3 cp = c + fwd * (db.extents.z + 0.45f) + rot * Vector3.right * (float)(_rng.NextDouble() - 0.5) * 0.8f;
                        Quaternion cr = Quaternion.LookRotation(-fwd) * Quaternion.Euler(0f, (float)(_rng.NextDouble() - 0.5) * 50f, 0f);
                        if (knocked) { cp += fwd * 0.5f; cr = cr * Quaternion.Euler(-90f, 0f, 0f); cp.y += cb.extents.z; }
                        Commit(chair, cb, cp, cr, false);
                    }
                }
                if (_rng.NextDouble() < 0.55)
                {
                    GameObject lamp = Spawn(new Piece(Furn, "Furn_DeskLamp", 1f), parent, out Bounds lb2);
                    if (lamp != null) Commit(lamp, lb2, c + Vector3.up * db.size.y + rot * new Vector3(db.extents.x * 0.65f, 0f, -0.1f), rot * Quaternion.Euler(0f, 150f, 0f), false);
                }
                done++;
            }
        }

        // ------------------------------------------------------------------ loose junk: box stacks, crates, a fallen chair
        private static void Clutter(Transform parent, string floorName, int count)
        {
            GameObject floor = GameObject.Find(floorName);
            if (floor == null || floor.GetComponent<Collider>() == null) return;
            Collider fc = floor.GetComponent<Collider>();
            Bounds fb = floor.GetComponent<Renderer>().bounds;
            for (int tries = 0, n = 0; tries < count * 12 && n < count; tries++)
            {
                Vector3 c = new Vector3(Mathf.Lerp(fb.min.x + 1f, fb.max.x - 1f, (float)_rng.NextDouble()), fb.max.y, Mathf.Lerp(fb.min.z + 1f, fb.max.z - 1f, (float)_rng.NextDouble()));
                if (!Clear(c, 2.4f)) continue;
                if (!Empty(c + Vector3.up * 0.8f, new Vector3(1.1f, 0.7f, 1.1f), Quaternion.identity, fc)) continue;    // in the open, with room to walk round
                if (!Physics.Raycast(c + Vector3.up * 0.5f, Vector3.down, out RaycastHit dn, 1.2f, ~0, QueryTriggerInteraction.Ignore) || dn.collider.gameObject != floor) continue;
                if (!Physics.Raycast(c + Vector3.up * 0.5f, Vector3.up, 7f, ~0, QueryTriggerInteraction.Ignore)) continue;
                double r = _rng.NextDouble();
                Piece pc = r < 0.5 ? new Piece(Furn, "BOXES", 1f) : r < 0.8 ? new Piece(Furn, "Furn_Crate", 1f) : new Piece(Furn, "Furn_Chair", 1f);
                GameObject go = Spawn(pc, parent, out Bounds lb);
                if (go == null) return;
                Quaternion rot = Quaternion.Euler(0f, (float)_rng.NextDouble() * 360f, 0f);
                if (pc.part == "Furn_Chair") { rot *= Quaternion.Euler(-90f, 0f, 0f); c.y += lb.extents.z; }
                Commit(go, lb, c, rot, pc.part != "Furn_Chair");
                n++;
            }
        }

        // ------------------------------------------------------------------ the hardware store's shelving
        private static void HardwareShelves(Transform parent)
        {
            foreach (string s in new[] { "BLK_Hardware_Shelf_0", "BLK_Hardware_Shelf_1" })
            {
                GameObject shelf = GameObject.Find(s);
                if (shelf == null || shelf.GetComponent<Renderer>() == null) continue;
                Bounds b = shelf.GetComponent<Renderer>().bounds;
                bool alongX = b.size.x >= b.size.z;
                float len = alongX ? b.size.x : b.size.z;
                int n = Mathf.FloorToInt(len / 0.95f);
                for (int i = 0; i < n; i++)
                {
                    float t = (i + 0.5f) / n - 0.5f;
                    Vector3 c = new Vector3(b.center.x + (alongX ? t * len : 0f), b.min.y, b.center.z + (alongX ? 0f : t * len));
                    foreach (float side in new[] { -1f, 1f })                                    // back to back, one facing each aisle
                    {
                        GameObject rack = Spawn(new Piece(Furn, "Furn_Rack", 1f), parent, out Bounds rb);
                        if (rack == null) return;
                        Vector3 face = (alongX ? Vector3.forward : Vector3.right) * side;
                        Vector3 rc = c + face * Mathf.Min(rb.extents.z, (alongX ? b.extents.z : b.extents.x) * 0.5f);
                        Commit(rack, rb, rc, Quaternion.LookRotation(face), false);
                        if (_rng.NextDouble() < 0.45)                                               // stock left on top
                        {
                            GameObject box = Spawn(new Piece(Furn, _rng.NextDouble() < 0.7 ? "Furn_Box" : "Furn_Crate", 1f), parent, out Bounds bb);
                            if (box != null) Commit(box, bb, rc + Vector3.up * rb.size.y, Quaternion.Euler(0f, (float)_rng.NextDouble() * 40f - 20f, 0f) * Quaternion.LookRotation(face), false);
                        }
                    }
                }
                shelf.GetComponent<Renderer>().enabled = false;                                  // its collider stays: the aisles stay the aisles
            }
        }

        // ------------------------------------------------------------------ the flooded basement: junk afloat
        private static void BasementJunk(Transform parent)
        {
            GameObject water = GameObject.Find("WATER_Basement");
            if (water == null || water.GetComponent<Renderer>() == null) return;
            Bounds wb = water.GetComponent<Renderer>().bounds;
            for (int tries = 0, n = 0; tries < 80 && n < 9; tries++)
            {
                Vector3 c = new Vector3(Mathf.Lerp(wb.min.x + 1.5f, wb.max.x - 1.5f, (float)_rng.NextDouble()), wb.max.y, Mathf.Lerp(wb.min.z + 1.5f, wb.max.z - 1.5f, (float)_rng.NextDouble()));
                if (!Clear(c, 3f)) continue;
                if (Physics.CheckSphere(c + Vector3.up * 0.7f, 0.9f, ~0, QueryTriggerInteraction.Ignore)) continue;   // clear of pillars, walls and the stairs
                double r = _rng.NextDouble();
                Piece pc = r < 0.35 ? new Piece(Station, "Barrel", 1f) : r < 0.7 ? new Piece(Furn, "Furn_Crate", 1f) : new Piece(Furn, "Furn_Box", 1f);
                GameObject go = Spawn(pc, parent, out Bounds lb);
                if (go == null) return;
                Quaternion rot = Quaternion.Euler((float)(_rng.NextDouble() - 0.5) * 30f, (float)_rng.NextDouble() * 360f, (float)(_rng.NextDouble() - 0.5) * 30f);
                if (pc.part == "Barrel" && _rng.NextDouble() < 0.6) rot *= Quaternion.Euler(90f, 0f, 0f);                // floating on its side
                c.y -= lb.size.y * 0.45f;                                                                                // mostly under
                Commit(go, lb, c, rot, false);
                n++;
            }
        }

        // ------------------------------------------------------------------ plumbing
        private static Piece Pick(Piece[] set)
        {
            float total = 0f; foreach (Piece p in set) total += p.weight;
            float r = (float)_rng.NextDouble() * total;
            foreach (Piece p in set) { r -= p.weight; if (r <= 0f) return p; }
            return set[set.Length - 1];
        }

        private static void Shuffle<T>(List<T> l)
        {
            for (int i = l.Count - 1; i > 0; i--) { int j = _rng.Next(i + 1); T t = l[i]; l[i] = l[j]; l[j] = t; }
        }

        private static void Commit(GameObject go, Bounds lb, Vector3 baseCentre, Quaternion rot, bool collide)
        {
            go.transform.SetPositionAndRotation(baseCentre, rot);
            if (collide)
            {
                var bc = go.AddComponent<BoxCollider>();
                bc.center = new Vector3(0f, lb.extents.y, 0f); bc.size = new Vector3(lb.size.x, lb.size.y, lb.size.z);
                if (lb.size.x * lb.size.z > 0.4f)
                {
                    var ob = go.AddComponent<NavMeshObstacle>();
                    ob.shape = NavMeshObstacleShape.Box; ob.center = bc.center; ob.size = bc.size; ob.carving = true;
                }
            }
            Physics.SyncTransforms();
            _placed++;
        }

        /// <summary>A copy of one model part with its own materials, its pivot at the middle of its base. "BOXES" makes a small stack.</summary>
        private static GameObject Spawn(Piece pc, Transform parent, out Bounds local)
        {
            local = new Bounds();
            if (pc.part == "BOXES")
            {
                var stack = new GameObject("TSF_Furn_BoxStack");
                stack.transform.SetParent(parent, false);
                int n = _rng.Next(1, 4); float y = 0f; Bounds all = new Bounds(Vector3.zero, Vector3.zero);
                for (int i = 0; i < n; i++)
                {
                    GameObject b = Spawn(new Piece(Furn, "Furn_Box", 1f), stack.transform, out Bounds bb);
                    if (b == null) break;
                    b.transform.localPosition = new Vector3((float)(_rng.NextDouble() - 0.5) * 0.08f, y, (float)(_rng.NextDouble() - 0.5) * 0.08f);
                    b.transform.localRotation = Quaternion.Euler(0f, (float)(_rng.NextDouble() - 0.5) * 30f, 0f);
                    y += bb.size.y;
                    all.Encapsulate(new Bounds(new Vector3(0f, y - bb.extents.y, 0f), bb.size * 1.1f));
                }
                local = all;
                return stack;
            }
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(pc.model);
            if (model == null) { Debug.LogWarning("[TSF C2] Furniture model missing: " + pc.model); return null; }
            Transform src = null;
            foreach (Transform t in model.GetComponentsInChildren<Transform>(true)) if (t.name == pc.part) { src = t; break; }
            if (src == null || src.GetComponent<MeshFilter>() == null) { Debug.LogWarning("[TSF C2] Furniture part missing: " + pc.part); return null; }
            var go = new GameObject("TSF_Furn_" + pc.part);
            go.transform.SetParent(parent, false);
            var vis = new GameObject(pc.part);
            vis.transform.SetParent(go.transform, false);
            Matrix4x4 m = src.localToWorldMatrix;
            Mesh mesh = src.GetComponent<MeshFilter>().sharedMesh;
            Matrix4x4 vm = Matrix4x4.TRS(Vector3.zero, m.rotation, m.lossyScale);
            Bounds mb = mesh.bounds;
            Bounds lb = new Bounds(vm.MultiplyPoint3x4(mb.center), Vector3.zero);
            for (int i = 0; i < 8; i++)
                lb.Encapsulate(vm.MultiplyPoint3x4(mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1))));
            // pivot: middle of the base
            vis.transform.localPosition = new Vector3(-lb.center.x, -lb.min.y, -lb.center.z);
            vis.transform.localRotation = m.rotation;
            vis.transform.localScale = m.lossyScale;
            vis.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = vis.AddComponent<MeshRenderer>();
            r.sharedMaterials = src.GetComponent<MeshRenderer>().sharedMaterials;
            r.shadowCastingMode = ShadowCastingMode.On;
            GameObjectUtility.SetStaticEditorFlags(vis, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic);
            if (pc.model == Cabs) TSF_R5_FurnitureBuilder.PaintCabinet(go);   // the FBX's own materials are flat beige
            local = new Bounds(new Vector3(0f, lb.extents.y, 0f), lb.size);
            return go;
        }
    }
}
