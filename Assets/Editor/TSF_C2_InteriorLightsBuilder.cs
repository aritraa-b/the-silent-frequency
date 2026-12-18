using TSF.Gameplay;
using UnityEditor;
using UnityEngine;

namespace TSF.Editor
{
    /// <summary>
    /// Chapter 2: warm work lights left burning inside the buildings (the generator is still running somewhere): bare
    /// bulbs under the ceilings of the exchange's two floors and the hardware store, dimmer ones in the flooded basement.
    /// About half of them flicker and stutter. Placed on a grid over each floor wherever there is a ceiling overhead.
    /// </summary>
    public static class TSF_C2_InteriorLightsBuilder
    {
        public static void AddToOpenScene()
        {
            var old = GameObject.Find("TSF_C2_InteriorLights");
            if (old != null) Object.DestroyImmediate(old);
            var root = new GameObject("TSF_C2_InteriorLights");
            var rng = new System.Random(9);
            Material bulbMat = BulbMat();
            StairWidth = 0f;                                                    // set again by BasementStairs below
            GameObject rampZone = GameObject.Find("BLK_Ex_B_Ramp");
            _stairZone = rampZone != null && rampZone.GetComponent<Renderer>() != null ? rampZone.GetComponent<Renderer>().bounds : new Bounds(Vector3.one * 9999f, Vector3.zero);
            _stairZone.Expand(new Vector3(15f, 20f, 8f));                       // no hanging lamps in or beside the stairwell
            Physics.SyncTransforms();

            int n = 0;
            n += Floor(root.transform, "BLK_Ex_Floor1_A", 6.5f, 1.7f, 7.5f, rng, bulbMat, 0.45f);
            n += Floor(root.transform, "BLK_Ex_Floor1_B", 6.5f, 1.7f, 7.5f, rng, bulbMat, 0.45f);
            n += Floor(root.transform, "BLK_Ex_Floor2_A", 6.5f, 1.6f, 7.5f, rng, bulbMat, 0.5f);
            n += Floor(root.transform, "BLK_Ex_Floor2_B", 6.5f, 1.6f, 7.5f, rng, bulbMat, 0.5f);
            n += Floor(root.transform, "BLK_Hardware_Floor", 7f, 1.6f, 8f, rng, bulbMat, 0.4f);
            n += Floor(root.transform, "BLK_Ex_B_Floor", 7f, 2.2f, 10f, rng, bulbMat, 0.35f);      // the basement: fewer, dimmer, mostly failing
            bool stairs = BasementStairs(root.transform, rng, bulbMat);
            Debug.Log("[TSF C2] Interior lights: " + n + " warm pendant lamps (about half flickering); basement stairs " + (stairs ? "dressed" : "MISSING") + ".");
        }

        private static Bounds _stairZone;
        public const float StairGap = 5f, StairFlightWidth = 2.4f, StairTopExtend = 2f, StairLanding = 3.5f;   // landing at the foot: 3.5 m (Aritra's mark); the flight starts 2 m further into the room to keep its slope          // a 5 m light-well between the flight and the east wall (Aritra's call)
        public static Vector3 StairTop; public static float StairWidth; public static Vector3 StairDir, StairFoot, StairInto;

        private static int Floor(Transform parent, string floorName, float spacing, float intensity, float range, System.Random rng, Material bulbMat, float flickerChance)
        {
            GameObject floor = GameObject.Find(floorName);
            if (floor == null || floor.GetComponent<Renderer>() == null) return 0;
            Bounds b = floor.GetComponent<Renderer>().bounds;
            int placed = 0;
            for (float x = b.min.x + spacing * 0.5f; x < b.max.x; x += spacing)
                for (float z = b.min.z + spacing * 0.5f; z < b.max.z; z += spacing)
                {
                    Vector3 p = new Vector3(x + (float)(rng.NextDouble() - 0.5) * 1.5f, b.max.y + 0.3f, z + (float)(rng.NextDouble() - 0.5) * 1.5f);
                    // on this floor (nothing solid in the way), and a ceiling within reach above
                    if (!Physics.Raycast(p + Vector3.up * 0.5f, Vector3.down, out RaycastHit down, 1.5f, ~0, QueryTriggerInteraction.Ignore) || down.collider.gameObject != floor) continue;
                    if (!Physics.Raycast(p, Vector3.up, out RaycastHit up, 7f, ~0, QueryTriggerInteraction.Ignore)) continue;
                    if (up.distance < 2.8f || up.normal.y > -0.9f || up.collider.name.StartsWith("BLK_Ex_B_Ramp") || up.collider.name.StartsWith("BLK_Ex_StairsUp")) continue;   // a real, flat, high-enough ceiling only
                    if (_stairZone.Contains(new Vector3(p.x, _stairZone.center.y, p.z))) continue;   // the stairwell has its own wall lamps
                    if (rng.NextDouble() < 0.12) continue;                                  // a few dead sockets
                    if (!Pendant(parent, up.point, rng, bulbMat, out GameObject go, out Renderer br)) continue;
                    var light = go.AddComponent<Light>();
                    light.type = LightType.Point;
                    light.color = new Color(1f, 0.7f, 0.42f);
                    light.intensity = intensity * (float)(0.8 + rng.NextDouble() * 0.4);
                    light.range = range;
                    light.shadows = LightShadows.None;
                    if (rng.NextDouble() < flickerChance)
                        go.AddComponent<TSF_LightFlicker>().Configure(TSF_LightFlicker.Mode.Flicker, light, br, new Color(1f, 0.62f, 0.3f), 3f);
                    placed++;
                }
            return placed;
        }

        /// <summary>An industrial caged pendant (Sketchfab, CC BY) hanging from a ceiling point, a glowing bulb inside its shade.</summary>
        private static bool Pendant(Transform parent, Vector3 ceiling, System.Random rng, Material bulbMat, out GameObject lightHolder, out Renderer glow)
        {
            lightHolder = null; glow = null;
            string model = rng.NextDouble() < 0.7 ? "TSF_PendantLamp_Black" : "TSF_PendantLamp_Red";
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/Ch2/Props/" + model + ".fbx");
            if (asset == null) return false;
            var lamp = (GameObject)PrefabUtility.InstantiatePrefab(asset);
            PrefabUtility.UnpackPrefabInstance(lamp, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            lamp.transform.SetParent(parent, false);
            lamp.transform.SetPositionAndRotation(ceiling, Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f));
            float s = 0.85f;
            lamp.transform.localScale = Vector3.one * s;
            foreach (Renderer r in lamp.GetComponentsInChildren<Renderer>())
            {
                Material[] ms = r.sharedMaterials;
                for (int i = 0; i < ms.Length; i++) ms[i] = LampMat(ms[i]);
                r.sharedMaterials = ms; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            // the bulb inside the shade, and the light just below it
            var bulb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Object.DestroyImmediate(bulb.GetComponent<Collider>());
            bulb.name = "Bulb"; bulb.transform.SetParent(lamp.transform, false);
            bulb.transform.localPosition = new Vector3(0f, -1.5f, 0f); bulb.transform.localScale = Vector3.one * 0.12f;
            glow = bulb.GetComponent<MeshRenderer>(); glow.sharedMaterial = bulbMat; glow.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lightHolder = new GameObject("WarmLight");
            lightHolder.transform.SetParent(lamp.transform, false);
            lightHolder.transform.localPosition = new Vector3(0f, -1.62f, 0f);
            return true;
        }

        private static Material LampMat(Material src)
        {
            if (src == null) return null;
            string key = System.Text.RegularExpressions.Regex.Replace(src.name.Replace(" (Instance)", ""), "[^A-Za-z0-9_]+", "_");
            string path = "Assets/Art/Ch2/Props/Mats/" + key + ".mat";
            if (!AssetDatabase.IsValidFolder("Assets/Art/Ch2/Props/Mats")) AssetDatabase.CreateFolder("Assets/Art/Ch2/Props", "Mats");
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
            var baseTex = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Art/Ch2/Props/Tex/" + key + "_base.png");
            string nPath = "Assets/Art/Ch2/Props/Tex/" + key + "_normal.png";
            var ti = AssetImporter.GetAtPath(nPath) as TextureImporter;
            if (ti != null && ti.textureType != TextureImporterType.NormalMap) { ti.textureType = TextureImporterType.NormalMap; ti.maxTextureSize = 1024; ti.SaveAndReimport(); }
            var normal = AssetDatabase.LoadAssetAtPath<Texture2D>(nPath);
            m.SetTexture("_BaseMap", baseTex); m.SetColor("_BaseColor", Color.white);
            if (normal != null) { m.SetTexture("_BumpMap", normal); m.EnableKeyword("_NORMALMAP"); }
            m.SetFloat("_Metallic", 0.5f); m.SetFloat("_Smoothness", 0.45f);
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>
        /// The way down, made unmistakable: concrete steps over the basement ramp (visual; the ramp stays the walkable
        /// surface), yellow-and-black hazard stripes along the open edge and the railing, and lamps over the top, halfway
        /// down and at the foot.
        /// </summary>
        private static bool BasementStairs(Transform parent, System.Random rng, Material bulbMat)
        {
            GameObject ramp = GameObject.Find("BLK_Ex_B_Ramp");
            if (ramp == null || ramp.GetComponent<MeshFilter>() == null) return false;
            Vector3[] v = System.Array.ConvertAll(ramp.GetComponent<MeshFilter>().sharedMesh.vertices, p => ramp.transform.TransformPoint(p));
            float minY = float.MaxValue, maxY = float.MinValue;
            foreach (Vector3 p in v) { minY = Mathf.Min(minY, p.y); maxY = Mathf.Max(maxY, p.y); }
            Vector3 top = Vector3.zero, bottom = Vector3.zero; int nt = 0, nb = 0;
            foreach (Vector3 p in v) { if (p.y > maxY - 0.3f) { top += p; nt++; } if (p.y < minY + 0.3f) { bottom += p; nb++; } }
            top /= Mathf.Max(1, nt); bottom /= Mathf.Max(1, nb);
            Vector3 flatDown = bottom - top; flatDown.y = 0f;
            float run = flatDown.magnitude; if (run < 1f) return false;
            Vector3 dir = flatDown / run;
            Bounds rb = ramp.GetComponent<Renderer>().bounds;
            float width = Mathf.Abs(dir.x) > 0.5f ? rb.size.z : rb.size.x;
            // Real stairs instead of the blockout slab, which ran straight into the south wall: you could slide down it but
            // never get off at the foot or back on from the water. The stairs now go from the floor edge down to the
            // basement floor and stop 1.5 m short of the wall, leaving a landing to step off onto and back on from.
            float topY = maxY;
            GameObject f1 = GameObject.Find("BLK_Ex_Floor1_B");
            if (f1 != null && f1.GetComponent<Collider>() != null && f1.GetComponent<Collider>().Raycast(new Ray(new Vector3(top.x, maxY + 1f, top.z) - dir * 0.6f, Vector3.down), out RaycastHit fl, 3f)) topY = fl.point.y;
            GameObject bFloor = GameObject.Find("BLK_Ex_B_Floor");
            float footY = bFloor != null && bFloor.GetComponent<Renderer>() != null ? bFloor.GetComponent<Renderer>().bounds.max.y : minY;
            float toWall = run;
            GameObject sWall = GameObject.Find("BLK_Ex_B_WallS");
            if (sWall != null && sWall.GetComponent<Collider>() != null && sWall.GetComponent<Collider>().Raycast(new Ray(new Vector3(top.x, footY + 1f, top.z), dir), out RaycastHit sw, 40f)) toWall = sw.distance;
            run = Mathf.Max(3f, toWall + StairTopExtend - StairLanding);
            float rise = topY - footY;
            if (ramp.GetComponent<Collider>() != null) ramp.GetComponent<Collider>().enabled = false;
            ramp.GetComponent<Renderer>().enabled = false;
            int steps = Mathf.Max(4, Mathf.RoundToInt(rise / 0.2f));
            float stepRun = run / steps, stepRise = rise / steps;

            var root = new GameObject("TSF_C2_BasementStairs");
            root.transform.SetParent(parent, false);
            Material tread = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Ch2/Weather/TSF_C2_WetSidewalk.mat");   // pale paving treads
            Material body = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Ch2/Weather/TSF_C2_Concrete.mat");       // cast concrete risers, sides, soffit
            Material yellow = Flat("TSF_C2_HazardYellow", new Color(0.85f, 0.65f, 0.08f)), black = Flat("TSF_C2_HazardBlack", new Color(0.05f, 0.05f, 0.05f));
            Material steel = Flat("TSF_C2_RailSteel", new Color(0.62f, 0.47f, 0.1f));
            Vector3 across = Vector3.Cross(Vector3.up, dir).normalized;

            // which side is solid wall? the flight stands a hand's width off it (a real gap, not glued to the wall)
            Vector3 rampMid = new Vector3(top.x, topY, top.z) - dir * StairTopExtend;
            Vector3 probe = rampMid + dir * (run * 0.5f) + Vector3.down * (rise * 0.5f) + Vector3.up;
            float wallSide = 0f, wallDist = width * 0.5f;
            foreach (float sgn in new[] { 1f, -1f })
                if (Physics.Raycast(probe, across * sgn, out RaycastHit wh, width * 0.5f + 1.5f, ~0, QueryTriggerInteraction.Ignore) && wh.collider.name.Contains("Wall") && (wallSide == 0f || wh.distance < wallDist))
                { wallSide = sgn; wallDist = wh.distance; }
            const float gap = StairGap;
            float wallEdge = wallSide != 0f ? wallSide * (wallDist - gap) : width * 0.5f;
            float openEdge = wallSide != 0f ? wallEdge - wallSide * StairFlightWidth : -width * 0.5f;
            Vector3 topCentre = rampMid + across * ((wallEdge + openEdge) * 0.5f);
            width = Mathf.Abs(wallEdge - openEdge);
            float openX = (openEdge - (wallEdge + openEdge) * 0.5f);                 // the open side, in the flight's own across axis
            float wallX = -openX;
            StairTop = topCentre; StairWidth = width; StairDir = dir;

            {
                // the walkable surface: one smooth slope through the middle of the treads (feet glide; the steps are what you see)
                Vector3 a = topCentre + Vector3.down * (stepRise * 0.5f), b = a + dir * run + Vector3.down * rise;
                Vector3 slope = (b - a).normalized;
                Vector3 nrm = Vector3.Cross(slope, Vector3.Cross(Vector3.up, slope)).normalized;
                if (nrm.y < 0f) nrm = -nrm;
                var colGo = new GameObject("StairCollider");
                colGo.transform.SetParent(root.transform, false);
                colGo.transform.SetPositionAndRotation((a + b) * 0.5f + slope * 0.3f - nrm * 0.15f, Quaternion.LookRotation(slope, nrm));
                colGo.AddComponent<BoxCollider>().size = new Vector3(width - 0.1f, 0.3f, (b - a).magnitude + 0.6f);
            }

            // the flight: one cast-concrete piece, treads and risers on top, a sloped soffit underneath, solid sides
            var flight = new GameObject("StairFlight");
            flight.transform.SetParent(root.transform, false);
            flight.transform.SetPositionAndRotation(topCentre, Quaternion.LookRotation(dir));
            flight.AddComponent<MeshFilter>().sharedMesh = FlightMesh(width, stepRun, stepRise, steps, rise, run);
            var fr = flight.AddComponent<MeshRenderer>();
            fr.sharedMaterials = new[] { tread, body, yellow };
            GameObjectUtility.SetStaticEditorFlags(flight, StaticEditorFlags.BatchingStatic);

            // steel handrails down both sides (posts, top rail, knee rail), each with a guard so you can't step off mid-flight
            float RailBase(float z) => z >= stepRun * (steps - 1) ? -rise : -(Mathf.Floor(z / stepRun) + 1) * stepRise;
            float railEnd = stepRun * (steps - 1) - 0.15f;
            var rail = new GameObject("Handrail");
            rail.transform.SetParent(root.transform, false);
            rail.transform.SetPositionAndRotation(topCentre, Quaternion.LookRotation(dir));
            int posts = Mathf.Max(2, Mathf.CeilToInt(railEnd / 1.25f) + 1);
            foreach (float edge in wallSide != 0f ? new[] { openX, wallX } : new[] { openX })
            {
                float rx = edge - Mathf.Sign(edge) * 0.07f;
                for (int k = 0; k < posts; k++)
                {
                    float z = Mathf.Lerp(0.15f, railEnd, k / (float)(posts - 1));
                    Tube(rail.transform, new Vector3(rx, RailBase(z), z), new Vector3(rx, RailBase(z) + 1f, z), 0.045f, steel);
                }
                Vector3 r0 = new Vector3(rx, RailBase(0.15f) + 1f, 0.15f), r1 = new Vector3(rx, RailBase(railEnd) + 1f, railEnd);
                Tube(rail.transform, r0, r1, 0.05f, steel);
                Tube(rail.transform, r0 + Vector3.down * 0.5f, r1 + Vector3.down * 0.5f, 0.03f, steel);
                var guard = new GameObject("HandrailGuard");
                guard.transform.SetParent(rail.transform, false);
                Vector3 m0 = r0 + Vector3.down * 0.5f, m1 = r1 + Vector3.down * 0.5f;
                guard.transform.localPosition = (m0 + m1) * 0.5f;
                guard.transform.localRotation = Quaternion.LookRotation(m1 - m0);
                guard.AddComponent<BoxCollider>().size = new Vector3(0.12f, 1.4f, (m1 - m0).magnitude);
            }
            // railings round the top of the light-well, so nobody walks into it: across from the flight, back along the
            // ground floor's old edge, then over to the east wall (the opening now has a step in it where the flight starts)
            if (wallSide != 0f)
            {
                void GuardRun(Vector3 p, Vector3 q)
                {
                    float len = Vector3.Distance(p, q);
                    if (len < 0.1f) return;
                    int n = Mathf.Max(2, Mathf.CeilToInt(len / 0.6f) + 1);
                    for (int k = 0; k < n; k++)
                    {
                        Vector3 x = Vector3.Lerp(p, q, k / (float)(n - 1));
                        Tube(rail.transform, x, x + Vector3.up, 0.04f, steel);
                    }
                    Tube(rail.transform, p + Vector3.up, q + Vector3.up, 0.05f, steel);
                    Tube(rail.transform, p + Vector3.up * 0.5f, q + Vector3.up * 0.5f, 0.03f, steel);
                    var g = new GameObject("WellGuard");
                    g.transform.SetParent(rail.transform, false);
                    g.transform.localPosition = (p + q) * 0.5f + Vector3.up * 0.7f;
                    g.transform.localRotation = Quaternion.LookRotation(q - p);
                    g.AddComponent<BoxCollider>().size = new Vector3(0.15f, 1.4f, len + 0.1f);
                }
                float far = wallX + Mathf.Sign(wallX) * gap, zt = -0.12f;
                float stepX = far;                                                       // where the old opening's edge (Floor1_B) starts
                GameObject fb = GameObject.Find("BLK_Ex_Floor1_B");
                if (fb != null && fb.GetComponent<Renderer>() != null)
                {
                    Bounds bb = fb.GetComponent<Renderer>().bounds;
                    foreach (float ex in new[] { bb.min.x, bb.max.x })
                    {
                        float lx = Vector3.Dot(new Vector3(ex, topCentre.y, topCentre.z) - topCentre, across);
                        if (Mathf.Sign(lx - wallX) == Mathf.Sign(wallX) && Mathf.Abs(lx - wallX) < Mathf.Abs(stepX - wallX)) stepX = lx;
                    }
                }
                if (Mathf.Abs(stepX - far) > 0.1f)
                {
                    GuardRun(new Vector3(wallX, 0f, zt), new Vector3(stepX, 0f, zt));
                    GuardRun(new Vector3(stepX, 0f, zt), new Vector3(stepX, 0f, StairTopExtend - 0.12f));
                    GuardRun(new Vector3(stepX, 0f, StairTopExtend - 0.12f), new Vector3(far, 0f, StairTopExtend - 0.12f));
                }
                else GuardRun(new Vector3(wallX, 0f, zt), new Vector3(far, 0f, zt));
            }

            // the floor's cut edge beside the flight: a guard rail along it, floor to south wall, so nobody drops onto the steps
            {
                float ex = openX + Mathf.Sign(openX) * 0.1f, endZ = Mathf.Max(1f, toWall + StairTopExtend - 0.3f);
                int n = Mathf.Max(2, Mathf.CeilToInt(endZ / 1.2f) + 1);
                for (int k = 0; k < n; k++)
                {
                    float z = Mathf.Lerp(0f, endZ, k / (float)(n - 1));
                    Tube(rail.transform, new Vector3(ex, 0f, z), new Vector3(ex, 1.05f, z), 0.045f, steel);
                }
                Tube(rail.transform, new Vector3(ex, 1.05f, 0f), new Vector3(ex, 1.05f, endZ), 0.05f, steel);
                Tube(rail.transform, new Vector3(ex, 0.55f, 0f), new Vector3(ex, 0.55f, endZ), 0.03f, steel);
                var eg = new GameObject("EdgeGuard");
                eg.transform.SetParent(rail.transform, false);
                eg.transform.localPosition = new Vector3(ex, 0.7f, endZ * 0.5f);
                eg.AddComponent<BoxCollider>().size = new Vector3(0.15f, 1.4f, endZ);
            }

            // hazard stripes along the open top edge
            for (int i = 0; i < 10; i++)
            {
                var s = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Object.DestroyImmediate(s.GetComponent<Collider>());
                s.transform.SetParent(root.transform, false);
                s.transform.SetPositionAndRotation(topCentre - dir * 0.18f + across * ((i + 0.5f) / 10f - 0.5f) * width + Vector3.up * 0.075f, Quaternion.LookRotation(dir));
                s.transform.localScale = new Vector3(width / 10f, 0.012f, 0.3f);
                s.GetComponent<MeshRenderer>().sharedMaterial = i % 2 == 0 ? yellow : black;
            }
            // (the railing side is now a stairwell wall: TSF_C2_BasementEntranceBuilder)

            // a pendant over the top of the stairs (the ceiling there is a normal height)...
            {
                Vector3 p = topCentre + Vector3.up * 0.4f;
                if (Physics.Raycast(p, Vector3.up, out RaycastHit up, 8f, ~0, QueryTriggerInteraction.Ignore) && up.distance < 6f
                    && Pendant(root.transform, up.point, rng, bulbMat, out GameObject holder, out Renderer glow))
                {
                    var l = holder.AddComponent<Light>();
                    l.type = LightType.Point; l.color = new Color(1f, 0.7f, 0.42f); l.intensity = 1.7f; l.range = 7.5f; l.shadows = LightShadows.None;
                }
            }
            // ...and caged lamps on the stairwell's solid wall going down: the shaft is two storeys tall, so anything hung
            // from its ceiling dangled on a long cord beside the railing
            Vector3 acrossDir = Vector3.Cross(Vector3.up, dir);
            foreach (float f in new[] { 0.3f, 0.65f, 1f })
            {
                Vector3 s0 = topCentre + dir * (run * f) + Vector3.down * (rise * f) + Vector3.up * 1.6f;
                RaycastHit best = default; bool got = false;
                foreach (Vector3 side in new[] { acrossDir, -acrossDir })
                    if (Physics.Raycast(s0, side, out RaycastHit h, width * 0.5f + StairGap + 0.8f, ~0, QueryTriggerInteraction.Ignore) && h.collider.name.Contains("Wall") && (!got || h.distance < best.distance)) { best = h; got = true; }
                if (!got) continue;
                WallLamp(root.transform, best.point + Vector3.up * 0.7f, best.normal, bulbMat, f > 0.9f ? 2.4f : 1.6f, f > 0.9f ? 9f : 7f, f > 0.6f && f < 0.9f ? rng : null);
            }
            // the landing: a caged work light on the end wall at the foot, and a trail of bare bulbs leading off into the
            // flooded basement, so the bottom of the stairs never looks like a dead end
            Vector3 foot = topCentre + dir * run + Vector3.down * rise;
            Vector3 intoBasement = Vector3.zero;
            foreach (Vector3 side in new[] { Vector3.Cross(Vector3.up, dir), -Vector3.Cross(Vector3.up, dir) })
                if (!Physics.Raycast(foot + Vector3.up * 1.2f + side * (width * 0.5f - 0.2f), side, 6f, ~0, QueryTriggerInteraction.Ignore)) { intoBasement = side; break; }
            StairFoot = foot; StairInto = intoBasement;
            if (Physics.Raycast(foot + Vector3.up * 2.4f, dir, out RaycastHit endWall, 4f, ~0, QueryTriggerInteraction.Ignore))
                WallLamp(root.transform, endWall.point, endWall.normal, bulbMat, 2.6f, 9f, null);
            if (intoBasement != Vector3.zero)
                for (int k = 1; k <= 3; k++)
                {
                    Vector3 q = foot + dir * 0.75f + intoBasement * (width * 0.5f + 3.5f * k) + Vector3.up * 0.6f;
                    if (!Physics.Raycast(q, Vector3.up, out RaycastHit cu, 6f, ~0, QueryTriggerInteraction.Ignore)) continue;
                    if (!Pendant(root.transform, cu.point, rng, bulbMat, out GameObject h, out Renderer g)) continue;
                    var tl = h.AddComponent<Light>();
                    tl.type = LightType.Point; tl.color = new Color(1f, 0.7f, 0.42f); tl.intensity = 1.8f; tl.range = 8f; tl.shadows = LightShadows.None;
                    if (k == 3) h.AddComponent<TSF_LightFlicker>().Configure(TSF_LightFlicker.Mode.Flicker, tl, g, new Color(1f, 0.62f, 0.3f), 3f);
                }
            return true;
        }

        /// <summary>
        /// A straight concrete stair flight in its own space (x across, y up, z downhill; origin = top nosing centre):
        /// submesh 0 treads, 1 risers / sides / soffit / ends, 2 yellow nosing strips. UVs in metres.
        /// </summary>
        internal static Mesh FlightMesh(float w, float sr, float rs, int n, float rise, float run)
        {
            var v = new System.Collections.Generic.List<Vector3>(); var uv = new System.Collections.Generic.List<Vector2>();
            var t0 = new System.Collections.Generic.List<int>(); var t1 = new System.Collections.Generic.List<int>(); var t2 = new System.Collections.Generic.List<int>();
            float hx = w * 0.5f, slope = rise / run;
            void Quad(System.Collections.Generic.List<int> tris, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 nrm)
            {
                if (Vector3.Dot(Vector3.Cross(b - a, c - a), nrm) < 0f) { Vector3 t = b; b = d; d = t; }
                int i = v.Count;
                foreach (Vector3 p in new[] { a, b, c, d })
                {
                    v.Add(p);
                    uv.Add(Mathf.Abs(nrm.y) > 0.7f ? new Vector2(p.x, p.z) : Mathf.Abs(nrm.x) > 0.7f ? new Vector2(p.z, p.y) : new Vector2(p.x, p.y + p.z * nrm.y));
                }
                tris.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
            }
            float Soffit(float z) => Mathf.Max(-rise, -z * slope - rs - 0.22f);
            for (int k = 0; k < n; k++)
            {
                float z = k * sr, yTop = -k * rs, yBot = -(k + 1) * rs;
                Quad(t1, new Vector3(-hx, yBot, z), new Vector3(hx, yBot, z), new Vector3(hx, yTop, z), new Vector3(-hx, yTop, z), Vector3.forward);   // riser
                if (k == n - 1) break;
                float z1 = (k + 1) * sr;
                Quad(t0, new Vector3(-hx, yBot, z), new Vector3(hx, yBot, z), new Vector3(hx, yBot, z1), new Vector3(-hx, yBot, z1), Vector3.up);       // tread
                Quad(t2, new Vector3(-hx, yBot + 0.004f, z1 - 0.07f), new Vector3(hx, yBot + 0.004f, z1 - 0.07f), new Vector3(hx, yBot + 0.004f, z1 - 0.01f), new Vector3(-hx, yBot + 0.004f, z1 - 0.01f), Vector3.up);
                float b0 = Soffit(z), b1 = Soffit(z1);
                foreach (float sx in new[] { -hx, hx })
                    Quad(t1, new Vector3(sx, b0, z), new Vector3(sx, b1, z1), new Vector3(sx, yBot, z1), new Vector3(sx, yBot, z), new Vector3(Mathf.Sign(sx), 0f, 0f));   // side
                Vector3 sn = Vector3.Cross(new Vector3(1f, 0f, 0f), new Vector3(0f, b1 - b0, z1 - z)).normalized; if (sn.y > 0f) sn = -sn;
                Quad(t1, new Vector3(-hx, b0, z), new Vector3(hx, b0, z), new Vector3(hx, b1, z1), new Vector3(-hx, b1, z1), sn);                    // soffit
            }
            Quad(t1, new Vector3(-hx, Soffit(0f), 0f), new Vector3(hx, Soffit(0f), 0f), new Vector3(hx, 0f, 0f), new Vector3(-hx, 0f, 0f), Vector3.back);   // top end
            var m = new Mesh { name = "TSF_BasementFlight" };
            m.SetVertices(v); m.SetUVs(0, uv); m.subMeshCount = 3;
            m.SetTriangles(t0, 0); m.SetTriangles(t1, 1); m.SetTriangles(t2, 2);
            m.RecalculateNormals(); m.RecalculateTangents(); m.RecalculateBounds();
            return m;
        }

        /// <summary>A steel tube between two local points (no collider).</summary>
        internal static void Tube(Transform parent, Vector3 a, Vector3 b, float radius, Material m)
        {
            var g = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Object.DestroyImmediate(g.GetComponent<Collider>());
            g.name = "Tube"; g.transform.SetParent(parent, false);
            g.transform.localPosition = (a + b) * 0.5f;
            g.transform.localRotation = Quaternion.FromToRotation(Vector3.up, b - a);
            g.transform.localScale = new Vector3(radius * 2f, (b - a).magnitude * 0.5f, radius * 2f);
            g.GetComponent<MeshRenderer>().sharedMaterial = m;
        }

        /// <summary>A caged bulkhead lamp screwed to a wall: back plate, bracket, glowing bulb, warm light.</summary>
        internal static void WallLamp(Transform parent, Vector3 wallPoint, Vector3 normal, Material bulbMat, float intensity, float range, System.Random flickerRng)
        {
            normal.y = 0f; if (normal.sqrMagnitude < 0.01f) return; normal.Normalize();
            var root = new GameObject("WallLamp");
            root.transform.SetParent(parent, false);
            root.transform.SetPositionAndRotation(wallPoint, Quaternion.LookRotation(normal));
            Material metal = Flat("TSF_C2_LampMetal", new Color(0.08f, 0.08f, 0.075f));
            void Part(PrimitiveType t, string n, Vector3 pos, Vector3 scale, Material m)
            {
                var g = GameObject.CreatePrimitive(t);
                Object.DestroyImmediate(g.GetComponent<Collider>());
                g.name = n; g.transform.SetParent(root.transform, false);
                g.transform.localPosition = pos; g.transform.localScale = scale;
                if (t == PrimitiveType.Cylinder) g.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                g.GetComponent<MeshRenderer>().sharedMaterial = m;
            }
            Part(PrimitiveType.Cylinder, "Plate", new Vector3(0f, 0f, 0.015f), new Vector3(0.2f, 0.015f, 0.2f), metal);
            Part(PrimitiveType.Cube, "Bracket", new Vector3(0f, 0f, 0.08f), new Vector3(0.05f, 0.05f, 0.13f), metal);
            Part(PrimitiveType.Sphere, "Bulb", new Vector3(0f, 0f, 0.19f), Vector3.one * 0.13f, bulbMat);
            for (int k = 0; k < 4; k++)                                    // the wire cage
            {
                float a = k * 90f * Mathf.Deg2Rad;
                Part(PrimitiveType.Cube, "Cage", new Vector3(Mathf.Cos(a) * 0.085f, Mathf.Sin(a) * 0.085f, 0.19f), new Vector3(0.012f, 0.012f, 0.2f), metal);
            }
            var lg = new GameObject("Light");
            lg.transform.SetParent(root.transform, false); lg.transform.localPosition = new Vector3(0f, 0f, 0.3f);
            var l = lg.AddComponent<Light>();
            l.type = LightType.Point; l.color = new Color(1f, 0.72f, 0.45f); l.intensity = intensity; l.range = range; l.shadows = LightShadows.None;
            if (flickerRng != null)
                lg.AddComponent<TSF_LightFlicker>().Configure(TSF_LightFlicker.Mode.Flicker, l, root.transform.Find("Bulb").GetComponent<Renderer>(), new Color(1f, 0.62f, 0.3f), 3f);
        }

        internal static Material Flat(string name, Color c)
        {
            string path = "Assets/Art/Ch2/" + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
            m.SetColor("_BaseColor", c); m.SetFloat("_Smoothness", 0.35f);
            EditorUtility.SetDirty(m);
            return m;
        }

        internal static Material BulbMat()
        {
            const string path = "Assets/Art/Ch2/TSF_C2_WarmBulb.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
            m.SetColor("_BaseColor", new Color(1f, 0.85f, 0.65f));
            m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", new Color(1f, 0.62f, 0.3f) * 3f);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            EditorUtility.SetDirty(m);
            return m;
        }
    }
}
