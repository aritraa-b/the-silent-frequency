using TSF.Gameplay;
using TSF.Listener;
using UnityEditor;
using UnityEngine;

namespace TSF.Editor
{
    /// <summary>
    /// Chapter 2, step 6: the puzzles. 6a, the direction finder: three repeater beacons left by the Sector Four crew
    /// on crates at MARK_Beacon1_Hardware (Okafor), MARK_Beacon2_TopFloor (Marsh) and MARK_Beacon3_Basement (Lin),
    /// the handheld direction finder on TSF_GameSystems, walk-in triggers at the exchange that switch it on, and a
    /// checkpoint each time a beacon is found. (The patch panel and the mast climb follow in 6b and 6c.)
    /// </summary>
    public static class TSF_C2_PuzzleBuilder
    {
        private const string ArtFolder = "Assets/Art/Ch2/Puzzles";
        private const string AudioFolder = "Assets/Audio/Ch2/Puzzles/";

        public static void AddToOpenScene()
        {
            if (!AssetDatabase.IsValidFolder(ArtFolder)) AssetDatabase.CreateFolder("Assets/Art/Ch2", "Puzzles");
            var old = GameObject.Find("TSF_C2_Puzzles");
            if (old != null) Object.DestroyImmediate(old);
            var root = new GameObject("TSF_C2_Puzzles");

            Material crate = Mat("TSF_C2_Crate", new Color(0.24f, 0.17f, 0.11f), 0.25f, 0f);
            Material metal = Mat("TSF_C2_BeaconCase", new Color(0.13f, 0.14f, 0.15f), 0.55f, 0.6f);
            Material ledMat = Mat("TSF_C2_BeaconLed", new Color(0.4f, 0.02f, 0.02f), 0.8f, 0f);
            AudioClip chirp = AssetDatabase.LoadAssetAtPath<AudioClip>(AudioFolder + "TSF_C2_Beacon_Chirp.wav");

            string[] markers = { "MARK_Beacon1_Hardware", "MARK_Beacon2_TopFloor", "MARK_Beacon3_Basement" };
            string[] places = { "the hardware store", "the exchange's top floor", "the flooded basement" };
            string[] crew = { "Okafor", "Marsh", "Lin" };
            int placed = 0;
            for (int i = 0; i < markers.Length; i++)
            {
                GameObject m = GameObject.Find(markers[i]);
                if (m == null) { Debug.LogWarning("[TSF C2] Missing " + markers[i]); continue; }
                MakeBeacon(root.transform, i, m.transform.position, places[i], crew[i], crate, metal, ledMat, chirp);
                placed++;
            }

            // the handheld's direction finder, switched on at the exchange
            GameObject systems = GameObject.Find("TSF_GameSystems");
            if (systems != null)
            {
                var df = systems.GetComponent<TSF_DirectionFinder>();
                if (df == null) df = systems.AddComponent<TSF_DirectionFinder>();
                df.Configure(AssetDatabase.LoadAssetAtPath<AudioClip>(AudioFolder + "TSF_C2_DF_Ping.wav"));
                if (systems.GetComponent<TSF_BeaconCheckpoints>() == null) systems.AddComponent<TSF_BeaconCheckpoints>();
                EditorUtility.SetDirty(df);
            }
            foreach (string marker in new[] { "MARK_Ex_FrontDoor", "MARK_FenceClimb" })
            {
                GameObject m = GameObject.Find(marker);
                if (m == null) continue;
                var t = new GameObject("TSF_C2_DFActivator_" + marker.Replace("MARK_", ""));
                t.transform.SetParent(root.transform, false);
                t.transform.position = m.transform.position;
                var box = t.AddComponent<BoxCollider>();
                box.isTrigger = true; box.size = new Vector3(8f, 3f, 8f); box.center = new Vector3(0f, 1.5f, 0f);
                t.AddComponent<TSF_DFActivator>();
            }
            // 6b: the patch panel on the relay room wall
            GameObject panelMark = GameObject.Find("MARK_PatchPanel");
            bool panel = panelMark != null && MakePanel(root.transform, panelMark.transform.position, metal, crate, ledMat);
            // 6c: the roof ladder, the three mast ladders, the dish crank and the Watcher on the mast
            SetupClimbAnimation();
            string mast = MakeMast(root.transform, metal, crate);
            Debug.Log("[TSF C2] Mast (6c): " + mast);
            Debug.Log("[TSF C2] Puzzles: " + placed + " repeater beacons + direction finder (6a), patch panel " + (panel ? "on the relay room wall" : "MISSING") + " (6b).");
        }

        private static void MakeBeacon(Transform parent, int index, Vector3 marker, string place, string crewName,
            Material crateMat, Material metal, Material ledMat, AudioClip chirp)
        {
            // the floor under the marker (the basement one stands in water)
            Physics.SyncTransforms();
            float floorY = marker.y;
            if (Physics.Raycast(marker + Vector3.up * 0.5f, Vector3.down, out RaycastHit hit, 3f, ~0, QueryTriggerInteraction.Ignore)) floorY = hit.point.y;

            var holder = new GameObject("TSF_C2_Beacon_" + (index + 1));
            holder.transform.SetParent(parent, false);
            holder.transform.SetPositionAndRotation(new Vector3(marker.x, floorY, marker.z), Quaternion.Euler(0f, index * 70f + 20f, 0f));

            // a crate to stand it on, clear of the water
            float crateH = index == 2 ? 1.0f : 0.7f;
            var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = "Crate"; box.transform.SetParent(holder.transform, false);
            box.transform.localPosition = new Vector3(0f, crateH * 0.5f, 0f);
            box.transform.localScale = new Vector3(0.75f, crateH, 0.6f);
            box.GetComponent<MeshRenderer>().sharedMaterial = crateMat;
            var obstacle = box.AddComponent<UnityEngine.AI.NavMeshObstacle>();   // creatures walk round it
            obstacle.carving = true; obstacle.shape = UnityEngine.AI.NavMeshObstacleShape.Box; obstacle.size = Vector3.one;

            // the beacon: case, antenna, LED, a small red light; the interactable sits on top
            var device = new GameObject("Beacon");
            device.transform.SetParent(holder.transform, false);
            device.transform.localPosition = new Vector3(0f, crateH + 0.09f, 0f);
            int layer = LayerMask.NameToLayer("Interactable");
            if (layer >= 0) device.layer = layer;
            var col = device.AddComponent<BoxCollider>();
            col.size = new Vector3(0.6f, 0.5f, 0.6f); col.center = new Vector3(0f, 0.15f, 0f);

            Part(device.transform, PrimitiveType.Cube, "Case", new Vector3(0f, 0f, 0f), new Vector3(0.34f, 0.17f, 0.24f), metal);
            Part(device.transform, PrimitiveType.Cylinder, "Antenna", new Vector3(0.12f, 0.3f, 0.07f), new Vector3(0.015f, 0.22f, 0.015f), metal);
            Part(device.transform, PrimitiveType.Cube, "Dial", new Vector3(-0.07f, 0.03f, -0.122f), new Vector3(0.12f, 0.08f, 0.01f), crateMat);
            Renderer glow = Part(device.transform, PrimitiveType.Sphere, "Led", new Vector3(0.11f, 0.1f, -0.1f), Vector3.one * 0.035f, ledMat);
            var light = new GameObject("LedLight").AddComponent<Light>();
            light.transform.SetParent(device.transform, false); light.transform.localPosition = new Vector3(0.11f, 0.16f, -0.12f);
            light.type = LightType.Point; light.color = new Color(1f, 0.1f, 0.06f); light.range = 3.5f; light.intensity = 1.6f; light.shadows = LightShadows.None;

            var beacon = device.AddComponent<TSF_RelayBeacon>();
            beacon.Configure(index, place, crewName, light, glow, chirp);
            beacon.ConfigureSound(true, TSF.Audio.TSF_SoundCategory.Object, 0.15f, 3f);
            EditorUtility.SetDirty(beacon);
        }

        private static bool MakePanel(Transform parent, Vector3 marker, Material metal, Material dark, Material ledMat)
        {
            // the nearest wall to the marker
            Physics.SyncTransforms();
            Vector3 normal = Vector3.forward; Vector3 point = marker; float best = float.MaxValue;
            foreach (Vector3 dir in new[] { Vector3.forward, Vector3.back, Vector3.left, Vector3.right })
                if (Physics.Raycast(marker, dir, out RaycastHit h, 3f, ~0, QueryTriggerInteraction.Ignore) && h.distance < best)
                { best = h.distance; normal = h.normal; point = h.point; }
            if (best == float.MaxValue) { Debug.LogWarning("[TSF C2] No wall near MARK_PatchPanel; the panel faces north."); point = marker; }
            normal.y = 0f; normal.Normalize();

            var go = new GameObject("TSF_C2_PatchPanel");
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(new Vector3(point.x, marker.y, point.z) + normal * 0.06f, Quaternion.LookRotation(normal));
            int layer = LayerMask.NameToLayer("Interactable");
            if (layer >= 0) go.layer = layer;
            var col = go.AddComponent<BoxCollider>();
            col.size = new Vector3(1.5f, 1.1f, 0.3f); col.center = new Vector3(0f, 0f, 0.1f);

            Part(go.transform, PrimitiveType.Cube, "Board", Vector3.zero, new Vector3(1.4f, 1.0f, 0.08f), metal);
            for (int i = 0; i < 6; i++)
            {
                float y = 0.36f - i * 0.14f;
                foreach (float x in new[] { -0.45f, 0.45f })
                {
                    Renderer j = Part(go.transform, PrimitiveType.Cylinder, "Jack", new Vector3(x, y, 0.05f), new Vector3(0.05f, 0.012f, 0.05f), dark);
                    j.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                }
            }
            // a few dead cables left hanging by the crew
            for (int k = 0; k < 3; k++)
            {
                Renderer c = Part(go.transform, PrimitiveType.Cylinder, "Cable", new Vector3(-0.2f + k * 0.18f, -0.25f, 0.08f), new Vector3(0.015f, 0.35f, 0.015f), dark);
                c.transform.localRotation = Quaternion.Euler(0f, 0f, -20f + k * 18f);
            }
            Part(go.transform, PrimitiveType.Sphere, "StatusLamp", new Vector3(0f, 0.43f, 0.06f), Vector3.one * 0.05f, ledMat);
            var light = new GameObject("StatusLight").AddComponent<Light>();
            light.transform.SetParent(go.transform, false); light.transform.localPosition = new Vector3(0f, 0.43f, 0.25f);
            light.type = LightType.Point; light.range = 3f; light.intensity = 1.2f; light.shadows = LightShadows.None;

            var panel = go.AddComponent<TSF_PatchPanel>();
            panel.Configure(AssetDatabase.LoadAssetAtPath<AudioClip>(AudioFolder + "TSF_C2_Panel_Plug.wav"),
                AssetDatabase.LoadAssetAtPath<AudioClip>(AudioFolder + "TSF_C2_Panel_Squeal.wav"),
                AssetDatabase.LoadAssetAtPath<AudioClip>(AudioFolder + "TSF_C2_Panel_Success.wav"), light);
            panel.ConfigureSound(false, TSF.Audio.TSF_SoundCategory.Object, 0f, 0f);
            EditorUtility.SetDirty(panel);
            return true;
        }

        // ---- 6c: the mast ------------------------------------------------------------------------------------------

        private static Bounds B(string name)
        {
            GameObject g = GameObject.Find(name);
            return g != null && g.GetComponent<Renderer>() != null ? g.GetComponent<Renderer>().bounds : new Bounds();
        }

        private static float Along(Bounds b, Vector3 axis) => Mathf.Abs(axis.x) * b.extents.x + Mathf.Abs(axis.z) * b.extents.z;

        private static string MakeMast(Transform parent, Material metal, Material dark)
        {
            Bounds column = B("BLK_Mast_Column"), ladder = B("LADDER_Mast"), roof = B("BLK_Ex_Roof");
            if (column.size == Vector3.zero || ladder.size == Vector3.zero || roof.size == Vector3.zero) return "missing mast, ladder or roof";
            var plats = new Bounds[3];
            for (int i = 0; i < 3; i++) { plats[i] = B("BLK_Mast_Platform_" + i); if (plats[i].size == Vector3.zero) return "missing platform " + i; }

            var root = new GameObject("TSF_C2_Mast");
            root.transform.SetParent(parent, false);

            Vector3 outward = ladder.center - column.center; outward.y = 0f; outward.Normalize();      // from the column to the rungs
            Vector3 perp = Vector3.Cross(Vector3.up, outward).normalized;
            Vector3 stand = new Vector3(ladder.center.x, 0f, ladder.center.z) + outward * 0.45f;    // the climber, in front of the rungs
            float roofTop = roof.max.y;
            float[] levels = { roofTop, plats[0].max.y, plats[1].max.y, plats[2].max.y };
            Vector3 Strip(int p, float side)
            {
                float c = Along(column, perp), pl = Along(plats[p], perp);
                Vector3 xz = new Vector3(column.center.x, 0f, column.center.z) + perp * side * (c + (pl - c) * 0.5f);
                return new Vector3(xz.x, levels[p + 1] + 0.05f, xz.z);
            }

            // one ladder from the roof straight to the top platform (Aritra's call: no stops on the way). It runs up through
            // the hatches in the lower platforms; the climb is quicker than a short ladder's so it isn't a slog.
            {
                Vector3 bottom = new Vector3(stand.x, levels[0] + 0.02f, stand.z), top = new Vector3(stand.x, levels[3] + 0.02f, stand.z);
                Vector3 bottomExit = new Vector3(stand.x, roofTop + 0.05f, stand.z) + outward * 0.6f;
                TSF_Ladder mastLadder = MakeLadder(root.transform, "Ladder_Mast", bottom, top, bottomExit, Strip(2, 1f), -outward, "mast ladder");
                var so = new SerializedObject(mastLadder);
                so.FindProperty("climbSpeed").floatValue = 2.4f;
                so.ApplyModifiedPropertiesWithoutUndo();
            }

            Rect roofHole = Rect.MinMaxRect(0, 0, 0, 0); Vector3 roofHinge = Vector3.forward;
            // the roof access ladder from the top floor
            Bounds access = B("LADDER_RoofAccess");
            if (access.size != Vector3.zero)
            {
                Vector3 thin = access.size.x < access.size.z ? Vector3.right : Vector3.forward;
                Vector3 c = access.center;
                Physics.SyncTransforms();
                float dPos = Physics.Raycast(c, thin, out RaycastHit h1, 3f, ~0, QueryTriggerInteraction.Ignore) ? h1.distance : 99f;
                float dNeg = Physics.Raycast(c, -thin, out RaycastHit h2, 3f, ~0, QueryTriggerInteraction.Ignore) ? h2.distance : 99f;
                Vector3 away = dPos < dNeg ? -thin : thin;                     // away from the wall it is fixed to
                Vector3 st = new Vector3(c.x, 0f, c.z) + away * 0.45f;
                MakeLadder(root.transform, "Ladder_RoofAccess", new Vector3(st.x, access.min.y + 0.02f, st.z), new Vector3(st.x, roofTop + 0.02f, st.z),
                    new Vector3(st.x, access.min.y + 0.05f, st.z) + away * 0.5f, new Vector3(st.x, roofTop + 0.05f, st.z) + away * 1.3f, -away, "roof ladder");
                roofHole = Rect.MinMaxRect(0, 0, 0, 0);
                {
                    Vector3 sideAx = Vector3.Cross(Vector3.up, away);
                    Vector3[] q = { c - away * 0.2f - sideAx * 0.55f, c - away * 0.2f + sideAx * 0.55f, c + away * 0.95f - sideAx * 0.55f, c + away * 0.95f + sideAx * 0.55f };
                    float qx0 = Mathf.Min(q[0].x, q[1].x, q[2].x, q[3].x), qx1 = Mathf.Max(q[0].x, q[1].x, q[2].x, q[3].x);
                    float qz0 = Mathf.Min(q[0].z, q[1].z, q[2].z, q[3].z), qz1 = Mathf.Max(q[0].z, q[1].z, q[2].z, q[3].z);
                    roofHole = Rect.MinMaxRect(qx0, qz0, qx1, qz1);
                    roofHinge = -away;
                }
            }

            // ---- dressing: the blockout panels become a real tower, platforms, ladders, hatch and dish
            {
                void Hide(string n, bool keepCollider)
                {
                    GameObject g = GameObject.Find(n);
                    if (g == null) return;
                    if (g.GetComponent<Renderer>() != null) g.GetComponent<Renderer>().enabled = false;
                    if (!keepCollider) foreach (Collider cl in g.GetComponents<Collider>()) cl.enabled = false;
                }
                Hide("LADDER_Mast", false); Hide("LADDER_RoofAccess", false); Hide("BLK_Mast_Column", true);
                TSF_C2_MastDressBuilder.Lattice(root.transform, column);
                Material grate = TSF_C2_MastDressBuilder.Grating();
                for (int p = 0; p < 3; p++)
                {
                    GameObject pg = GameObject.Find("BLK_Mast_Platform_" + p);
                    if (pg == null) continue;
                    // the blockout deck left a 0.7 m ledge between the tower and the rail (you got wedged there): the
                    // decks are now 1 m wider all round, the hatch runs out to the edge, with a rail down each side of it
                    const float grow = 1f;
                    float reach = Along(plats[p], outward) + grow - Vector3.Dot(ladder.center - plats[p].center, outward) + 0.05f;
                    Vector3[] q = { ladder.center - outward * 0.16f - perp * 0.5f, ladder.center - outward * 0.16f + perp * 0.5f,
                                    ladder.center + outward * reach - perp * 0.5f, ladder.center + outward * reach + perp * 0.5f };
                    float qx0 = Mathf.Min(q[0].x, q[1].x, q[2].x, q[3].x), qx1 = Mathf.Max(q[0].x, q[1].x, q[2].x, q[3].x);
                    float qz0 = Mathf.Min(q[0].z, q[1].z, q[2].z, q[3].z), qz1 = Mathf.Max(q[0].z, q[1].z, q[2].z, q[3].z);
                    TSF_C2_MastDressBuilder.HoleSlab(pg, qx0, qx1, qz0, qz1, grow);
                    if (pg.GetComponent<Renderer>() != null) pg.GetComponent<Renderer>().sharedMaterial = grate;
                    Bounds deck = plats[p]; deck.Expand(new Vector3(grow * 2f, 0f, grow * 2f));
                    TSF_C2_MastDressBuilder.PlatformRails(root.transform, "PlatformRails_" + p, deck, Rect.MinMaxRect(qx0, qz0, qx1, qz1));
                    float deckY = plats[p].max.y;
                    foreach (float sd in new[] { -0.56f, 0.56f })
                    {
                        Vector3 a0 = ladder.center - outward * 0.16f + perp * sd, a1 = ladder.center + outward * (reach - 0.06f) + perp * sd;
                        TSF_C2_MastDressBuilder.RailRun(root.transform, "HatchRail_" + p, new Vector3(a0.x, deckY, a0.z), new Vector3(a1.x, deckY, a1.z));
                    }
                }
                // the roof: a real parapet round the edge, and a hatch over the roof-access ladder
                TSF_C2_MastDressBuilder.ParapetRing(GameObject.Find("BLK_Ex_Parapet"), roof);
                if (roofHole.width > 0.1f)
                {
                    GameObject rg = GameObject.Find("BLK_Ex_Roof");
                    if (rg != null) TSF_C2_MastDressBuilder.HoleSlab(rg, roofHole.xMin, roofHole.xMax, roofHole.yMin, roofHole.yMax);
                    TSF_C2_MastDressBuilder.RoofHatch(root.transform, roofHole, roofTop, roofHinge);
                    // no ceiling lamp left hanging over the new hole
                    GameObject il = GameObject.Find("TSF_C2_InteriorLights");
                    if (il != null)
                    {
                        var kill = new System.Collections.Generic.List<GameObject>();
                        foreach (Transform ch in il.transform)
                            foreach (Renderer rr in ch.GetComponentsInChildren<Renderer>())
                            {
                                Bounds lb = rr.bounds;
                                if (lb.max.x > roofHole.xMin - 0.6f && lb.min.x < roofHole.xMax + 0.6f && lb.max.z > roofHole.yMin - 0.6f && lb.min.z < roofHole.yMax + 0.6f && lb.min.y > roof.min.y - 4.4f && lb.max.y < roofTop + 0.1f)
                                { kill.Add(ch.gameObject); break; }
                            }
                        foreach (GameObject k in kill) Object.DestroyImmediate(k);
                    }
                }
                Physics.SyncTransforms();
            }

            // the dish: freed from static batching so the crank can swing it
            GameObject dishGo = GameObject.Find("BLK_Mast_Dish");
            Bounds dish = dishGo != null && dishGo.GetComponent<Renderer>() != null ? dishGo.GetComponent<Renderer>().bounds : new Bounds(column.center - perp, Vector3.one);
            Vector3 toDish = dish.center - column.center; toDish.y = 0f; toDish.Normalize();
            if (dishGo != null) { if (dishGo.GetComponent<Renderer>() != null) dishGo.GetComponent<Renderer>().enabled = false; foreach (Collider cl in dishGo.GetComponents<Collider>()) cl.enabled = false; }
            Transform turntable = TSF_C2_MastDressBuilder.Dish(root.transform, new Vector3(column.center.x, plats[2].max.y, column.center.z), toDish, out Light _);
            Vector3 crankPos = Strip(2, 1f) + perp * 0.6f + toDish * 0.9f;        // clear of where the ladder sets you down
            var crank = new GameObject("DishCrank");
            crank.transform.SetParent(root.transform, false);
            crank.transform.SetPositionAndRotation(crankPos, Quaternion.LookRotation(toDish));
            int layer = LayerMask.NameToLayer("Interactable");
            if (layer >= 0) crank.layer = layer;
            var col = crank.AddComponent<BoxCollider>(); col.size = new Vector3(0.6f, 1.2f, 0.6f); col.center = new Vector3(0f, 0.6f, 0f);
            Part(crank.transform, PrimitiveType.Cylinder, "Post", new Vector3(0f, 0.45f, 0f), new Vector3(0.12f, 0.45f, 0.12f), metal);
            Renderer wheel = Part(crank.transform, PrimitiveType.Cylinder, "Wheel", new Vector3(0f, 0.95f, 0.08f), new Vector3(0.35f, 0.02f, 0.35f), dark);
            wheel.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            Part(crank.transform, PrimitiveType.Cube, "Handle", new Vector3(0.13f, 1.05f, 0.13f), new Vector3(0.04f, 0.04f, 0.14f), metal);
            {
                var wl = new GameObject("CrankLamp"); wl.transform.SetParent(crank.transform, false); wl.transform.localPosition = new Vector3(0f, 2.2f, -0.3f);
                var cl = wl.AddComponent<Light>(); cl.type = LightType.Point; cl.color = new Color(1f, 0.78f, 0.5f); cl.intensity = 2.2f; cl.range = 5f; cl.shadows = LightShadows.None;
                Renderer bulbR = Part(wl.transform, PrimitiveType.Sphere, "Bulb", Vector3.zero, Vector3.one * 0.12f, Mat("TSF_C2_CrankBulb", new Color(1f, 0.85f, 0.6f), 0.5f, 0f));
                bulbR.sharedMaterial.EnableKeyword("_EMISSION"); bulbR.sharedMaterial.SetColor("_EmissionColor", new Color(1f, 0.65f, 0.3f) * 3f);
            }
            var dc = crank.AddComponent<TSF_DishCrank>();
            dc.Configure(turntable,
                AssetDatabase.LoadAssetAtPath<AudioClip>(AudioFolder + "TSF_C2_Crank_Loop.wav"), AssetDatabase.LoadAssetAtPath<AudioClip>(AudioFolder + "TSF_C2_Crank_Done.wav"));
            dc.ConfigureSound(false, TSF.Audio.TSF_SoundCategory.Object, 0f, 0f);
            EditorUtility.SetDirty(dc);

            // (no Watcher on the mast any more, Aritra's call: the top is the reward, not a second chase)

            // testing shortcut F2: on the roof at the foot of the mast ladder (the relay counts as patched)
            var jumps = Object.FindAnyObjectByType<TSF_DevJump>();
            if (jumps != null)
            {
                var j = new GameObject("Jump_MastFoot").transform;
                j.SetParent(jumps.transform, false);
                j.SetPositionAndRotation(new Vector3(stand.x, roofTop + 0.05f, stand.z) + outward * 1.2f, Quaternion.LookRotation(-outward));
                jumps.AddPoint(j); EditorUtility.SetDirty(jumps);
            }
            return "4 steel ladders, lattice tower, grated platforms, roof hatch, relay dish and crank (no mast Watcher)";
        }

        /// <summary>
        /// Elias's ladder climb: Remy@Climbing Ladder.fbx as a Humanoid clip (in place, body placed from the feet), and a
        /// "Climb" state in TSF_Elias.controller entered from any state while the bool "Climbing" is on, its speed driven
        /// by "ClimbSpeed" (negative climbs down, 0 holds still). Chapter 1 never sets them, so it is unaffected.
        /// </summary>
        private static void SetupClimbAnimation()
        {
            const string dir = "Assets/Art/Characters/Elias/";
            string clipPath = dir + "Remy@Climbing Ladder.fbx";
            var mi = AssetImporter.GetAtPath(clipPath) as ModelImporter;
            var controller = AssetDatabase.LoadAssetAtPath<UnityEditor.Animations.AnimatorController>(dir + "TSF_Elias.controller");
            Avatar avatar = System.Linq.Enumerable.FirstOrDefault(System.Linq.Enumerable.OfType<Avatar>(AssetDatabase.LoadAllAssetsAtPath(dir + "Remy.fbx")));
            if (mi == null || controller == null || avatar == null) { Debug.LogWarning("[TSF C2] Climb animation skipped (clip, controller or avatar missing)."); return; }

            mi.animationType = ModelImporterAnimationType.Human;
            mi.avatarSetup = ModelImporterAvatarSetup.CopyFromOther;
            mi.sourceAvatar = avatar;
            mi.materialImportMode = ModelImporterMaterialImportMode.None;
            mi.importBlendShapes = false; mi.importAnimation = true;
            var clips = mi.defaultClipAnimations;
            if (clips.Length == 0) { Debug.LogWarning("[TSF C2] No animation in " + clipPath); return; }
            var c = clips[0];
            c.name = "Climb"; c.loopTime = true; c.loopPose = true;
            c.lockRootRotation = true; c.keepOriginalOrientation = false;                         // face where the body faces, not where Mixamo's ladder did
            c.lockRootHeightY = true; c.keepOriginalPositionY = false; c.heightFromFeet = true;     // Mixamo's ladder sits 3.6 m up: place the body from its feet
            c.lockRootPositionXZ = true; c.keepOriginalPositionXZ = false;
            mi.clipAnimations = new[] { c };
            mi.SaveAndReimport();
            AnimationClip clip = System.Linq.Enumerable.FirstOrDefault(System.Linq.Enumerable.OfType<AnimationClip>(AssetDatabase.LoadAllAssetsAtPath(clipPath)), a => !a.name.StartsWith("__preview"));
            if (clip == null) return;

            bool has(string n) { foreach (var p in controller.parameters) if (p.name == n) return true; return false; }
            if (!has("Climbing")) controller.AddParameter("Climbing", AnimatorControllerParameterType.Bool);
            if (!has("ClimbSpeed")) controller.AddParameter("ClimbSpeed", AnimatorControllerParameterType.Float);

            var sm = controller.layers[0].stateMachine;
            UnityEditor.Animations.AnimatorState climb = null;
            foreach (var cs in sm.states) if (cs.state.name == "Climb") climb = cs.state;
            if (climb == null)
            {
                climb = sm.AddState("Climb", new Vector3(300f, 260f, 0f));
                var enter = sm.AddAnyStateTransition(climb);
                enter.AddCondition(UnityEditor.Animations.AnimatorConditionMode.If, 0f, "Climbing");
                enter.hasExitTime = false; enter.duration = 0.15f; enter.canTransitionToSelf = false;
                var leave = climb.AddTransition(sm.defaultState);
                leave.AddCondition(UnityEditor.Animations.AnimatorConditionMode.IfNot, 0f, "Climbing");
                leave.hasExitTime = false; leave.duration = 0.2f;
            }
            climb.motion = clip;
            climb.speedParameter = "ClimbSpeed"; climb.speedParameterActive = true;
            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();
        }

        private static TSF_Ladder MakeLadder(Transform parent, string name, Vector3 bottom, Vector3 top, Vector3 bottomExit, Vector3 topExit, Vector3 towardsRungs, string label)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = (bottom + top) * 0.5f + Vector3.up * 0.9f;
            go.transform.rotation = Quaternion.LookRotation(towardsRungs);
            int layer = LayerMask.NameToLayer("Interactable");
            if (layer >= 0) go.layer = layer;
            var box = go.AddComponent<BoxCollider>();
            box.size = new Vector3(0.8f, Mathf.Abs(top.y - bottom.y) + 1.6f, 0.2f);   // flat against the rungs, out of the way
            box.center = new Vector3(0f, 0f, 0.42f);
            var ladder = go.AddComponent<TSF_Ladder>();
            ladder.Configure(bottom, top, bottomExit, topExit, towardsRungs, label);
            TSF_C2_MastDressBuilder.Ladder(parent, name + "_Steel", bottom, top, towardsRungs, label == "mast ladder");
            ladder.ConfigureSound(true, TSF.Audio.TSF_SoundCategory.Object, 0.2f, 4f);
            EditorUtility.SetDirty(ladder);
            return ladder;
        }

        private static Renderer Part(Transform parent, PrimitiveType type, string name, Vector3 pos, Vector3 scale, Material mat)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.layer = parent.gameObject.layer;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos; go.transform.localScale = scale;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            return r;
        }

        private static Material Mat(string name, Color c, float smooth, float metallic)
        {
            string path = ArtFolder + "/" + name + ".mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null) { mat = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(mat, path); }
            mat.SetColor("_BaseColor", c); mat.SetFloat("_Smoothness", smooth); mat.SetFloat("_Metallic", metallic);
            EditorUtility.SetDirty(mat);
            return mat;
        }
    }
}
