using UnityEditor;
using UnityEngine;

namespace TSF.Editor
{
    /// <summary>
    /// Chapter 2: the stairs from the exchange's ground floor to the top floor. The blockout had a bare sloped slab
    /// there (BLK_Ex_StairsUp), flush against the side wall, with its foot jammed into the end wall. This replaces it
    /// with a cast-concrete flight like the basement one: it stands off the side wall, stops 5 m short of the end wall
    /// (Aritra's mark) so there is room to walk round onto the bottom step, and climbs to a new top edge cut further
    /// into the upper floor. Railings run up both sides, with guard rails round the opening upstairs.
    /// Runs in the blockout stage (before the NavMesh bake), right after the ground-floor cuts.
    /// </summary>
    public static class TSF_C2_StairsUpBuilder
    {
        public const float FootGap = 5f;          // clear floor between the bottom step and the end wall
        public const float FlightWidth = 2.4f;
        public const float TreadDepth = 0.28f, TargetRiser = 0.18f;
        public static Vector3 UpTop, UpFoot, UpDir;                                   // for the review shots

        public static void Build()
        {
            UpDir = Vector3.zero;
            var old = GameObject.Find("TSF_C2_StairsUp");
            if (old != null) Object.DestroyImmediate(old);
            GameObject ramp = GameObject.Find("BLK_Ex_StairsUp");
            GameObject f2 = GameObject.Find("BLK_Ex_Floor2_B");
            if (ramp == null || ramp.GetComponent<MeshFilter>() == null || f2 == null || f2.GetComponent<Renderer>() == null)
            { Debug.LogError("[TSF C2] Upstairs ramp or upper floor missing: stairs to the top floor not built."); return; }

            // the old slab: which way it climbs, where it stands
            Vector3[] v = System.Array.ConvertAll(ramp.GetComponent<MeshFilter>().sharedMesh.vertices, p => ramp.transform.TransformPoint(p));
            float minY = float.MaxValue, maxY = float.MinValue;
            foreach (Vector3 p in v) { minY = Mathf.Min(minY, p.y); maxY = Mathf.Max(maxY, p.y); }
            Vector3 top = Vector3.zero, bottom = Vector3.zero; int nt = 0, nb = 0;
            foreach (Vector3 p in v) { if (p.y > maxY - 0.3f) { top += p; nt++; } if (p.y < minY + 0.3f) { bottom += p; nb++; } }
            top /= Mathf.Max(1, nt); bottom /= Mathf.Max(1, nb);
            Vector3 dir = bottom - top; dir.y = 0f;                                     // downhill
            if (dir.sqrMagnitude < 1f) { Debug.LogError("[TSF C2] Upstairs ramp has no slope."); return; }
            dir = Mathf.Abs(dir.x) > Mathf.Abs(dir.z) ? new Vector3(Mathf.Sign(dir.x), 0f, 0f) : new Vector3(0f, 0f, Mathf.Sign(dir.z));
            Vector3 across = Vector3.Cross(Vector3.up, dir);
            Vector3 mid = (top + bottom) * 0.5f;

            // put the slab away (kept in the scene, hidden) so the rays below see the real floors and walls
            if (ramp.GetComponent<Collider>() != null) ramp.GetComponent<Collider>().enabled = false;
            if (ramp.GetComponent<Renderer>() != null) ramp.GetComponent<Renderer>().enabled = false;
            Physics.SyncTransforms();

            Bounds fb = f2.GetComponent<Renderer>().bounds;
            float topY = fb.max.y;
            float footY = minY;
            if (Physics.Raycast(new Vector3(bottom.x, minY + 1.5f, bottom.z) - dir * 1.5f, Vector3.down, out RaycastHit fl, 4f, ~0, QueryTriggerInteraction.Ignore)) footY = fl.point.y;
            // the end wall the slab ran into
            Vector3 wallPt = bottom;
            if (Physics.Raycast(new Vector3(mid.x, footY + 1.2f, mid.z), dir, out RaycastHit ew, 30f, ~0, QueryTriggerInteraction.Ignore)) wallPt = ew.point;
            float rise = topY - footY;
            int steps = Mathf.Max(6, Mathf.RoundToInt(rise / TargetRiser));
            float sr = TreadDepth, rs = rise / steps, run = (steps - 1) * sr;            // top nosing to bottom riser

            // the side wall: the flight stands off it (centred where the slab was, so the gap is the slab's old margin + the narrower flight)
            float wallSide = 0f, wallDist = 99f;
            Vector3 probe = new Vector3(mid.x, footY + 1.2f, mid.z);
            foreach (float s in new[] { 1f, -1f })
                if (Physics.Raycast(probe, across * s, out RaycastHit wh, 6f, ~0, QueryTriggerInteraction.Ignore) && wh.collider.name.Contains("Wall") && wh.distance < wallDist)
                { wallSide = s; wallDist = wh.distance; }
            Vector3 footCentre = new Vector3(wallPt.x, footY, wallPt.z) - dir * FootGap;
            footCentre += across * Vector3.Dot(mid - footCentre, across);                // across: where the slab was
            Vector3 topCentre = footCentre - dir * run; topCentre.y = topY;

            UpTop = topCentre; UpFoot = footCentre; UpDir = dir;
            var root = new GameObject("TSF_C2_StairsUp");
            Material tread = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Ch2/Weather/TSF_C2_WetSidewalk.mat");
            Material body = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Ch2/Weather/TSF_C2_Concrete.mat");
            Material yellow = TSF_C2_InteriorLightsBuilder.Flat("TSF_C2_HazardYellow", new Color(0.85f, 0.65f, 0.08f));
            Material black = TSF_C2_InteriorLightsBuilder.Flat("TSF_C2_HazardBlack", new Color(0.05f, 0.05f, 0.05f));
            Material steel = TSF_C2_InteriorLightsBuilder.Flat("TSF_C2_RailSteel", new Color(0.62f, 0.47f, 0.1f));
            if (tread == null) tread = TSF_C2_InteriorLightsBuilder.Flat("TSF_C2_StairTread", new Color(0.5f, 0.5f, 0.48f));
            if (body == null) body = TSF_C2_InteriorLightsBuilder.Flat("TSF_C2_StairBody", new Color(0.36f, 0.36f, 0.35f));
            float w = FlightWidth;

            // walkable surface: one smooth slope through the treads, thick enough to be a solid underside from below
            {
                Vector3 a = topCentre + Vector3.down * (rs * 0.5f), b = a + dir * run + Vector3.down * (rise - rs);
                Vector3 slope = (b - a).normalized;
                Vector3 nrm = Vector3.Cross(slope, Vector3.Cross(Vector3.up, slope)).normalized; if (nrm.y < 0f) nrm = -nrm;
                var col = new GameObject("BLK_Ex_StairsUp_Collider");
                col.transform.SetParent(root.transform, false);
                col.transform.SetPositionAndRotation((a + b) * 0.5f + slope * 0.3f - nrm * 0.2f, Quaternion.LookRotation(slope, nrm));
                col.AddComponent<BoxCollider>().size = new Vector3(w - 0.1f, 0.4f, (b - a).magnitude + 0.6f);
            }

            var flight = new GameObject("UpFlight");
            flight.transform.SetParent(root.transform, false);
            flight.transform.SetPositionAndRotation(topCentre, Quaternion.LookRotation(dir));
            flight.AddComponent<MeshFilter>().sharedMesh = TSF_C2_InteriorLightsBuilder.FlightMesh(w, sr, rs, steps, rise, run);
            flight.AddComponent<MeshRenderer>().sharedMaterials = new[] { tread, body, yellow };
            GameObjectUtility.SetStaticEditorFlags(flight, StaticEditorFlags.BatchingStatic);

            // cut the upper floor back so the flight has headroom all the way up and lands on a real edge
            float edge = Vector3.Dot(topCentre, -dir);                                   // the top nosing, measured uphill
            {
                Vector3 mn = fb.min, mx = fb.max;
                bool uphillPositive = Vector3.Dot(-dir, Vector3.one) > 0f;
                bool alongZ = Mathf.Abs(dir.z) > 0.5f;
                float lo = alongZ ? mn.z : mn.x, hi = alongZ ? mx.z : mx.x;
                float cut = uphillPositive ? edge : -edge;
                if (cut > lo + 0.05f && cut < hi - 0.05f)
                {
                    if (uphillPositive) { if (alongZ) mn.z = cut; else mn.x = cut; }
                    else { if (alongZ) mx.z = cut; else mx.x = cut; }
                    f2.name = "BLK_Ex_Floor2_B_Uncut"; f2.SetActive(false);
                    TSF_C2_BasementEntranceBuilder.MetreBox(f2.transform.parent, "BLK_Ex_Floor2_B", mn, mx);
                }
            }

            // the roof-access ladder was fixed to the end wall right over this opening: its foot hung in mid-air above the
            // stairs and nobody could get on it. Slide it along the wall onto solid upper floor, just past the guard rail.
            {
                GameObject lad = GameObject.Find("LADDER_RoofAccess");
                if (lad != null && lad.GetComponent<Renderer>() != null)
                {
                    float a0 = Vector3.Dot(fb.min - topCentre, across), a1 = Vector3.Dot(fb.max - topCentre, across);
                    float wx = wallSide != 0f ? wallSide * wallDist : (a0 + a1) * 0.5f;
                    float open = Mathf.Abs(a0 - wx) > Mathf.Abs(a1 - wx) ? a0 : a1;          // the open edge, away from the side wall
                    float cx = Vector3.Dot(lad.GetComponent<Renderer>().bounds.center - topCentre, across);
                    float holeLo = Mathf.Min(open, wx), holeHi = Mathf.Max(open, wx);
                    if (cx > holeLo - 0.3f && cx < holeHi + 0.3f)
                    {
                        float target = open + Mathf.Sign(open - wx) * 1.9f;
                        lad.transform.position += across * (target - cx);
                        Physics.SyncTransforms();
                        Debug.Log("[TSF C2] Roof-access ladder moved " + Mathf.Abs(target - cx).ToString("0.0") + " m along the wall, off the stairwell opening.");
                    }
                }
            }

            // handrails up both sides, each with a guard so nobody steps off mid-flight
            float RailBase(float z) => z >= sr * (steps - 1) ? -rise : -(Mathf.Floor(z / sr) + 1) * rs;
            float railEnd = sr * (steps - 1) - 0.15f;
            var rail = new GameObject("Handrail");
            rail.transform.SetParent(root.transform, false);
            rail.transform.SetPositionAndRotation(topCentre, Quaternion.LookRotation(dir));
            int posts = Mathf.Max(2, Mathf.CeilToInt(railEnd / 1.25f) + 1);
            foreach (float ex in new[] { -w * 0.5f, w * 0.5f })
            {
                float rx = ex - Mathf.Sign(ex) * 0.07f;
                for (int k = 0; k < posts; k++)
                {
                    float z = Mathf.Lerp(-0.6f, railEnd, k / (float)(posts - 1));
                    float y = z < 0f ? 0f : RailBase(z);
                    TSF_C2_InteriorLightsBuilder.Tube(rail.transform, new Vector3(rx, y, z), new Vector3(rx, y + 1f, z), 0.045f, steel);
                }
                Vector3 r0 = new Vector3(rx, 1f, -0.6f), r1 = new Vector3(rx, RailBase(railEnd) + 1f, railEnd);
                Vector3 rTop = new Vector3(rx, RailBase(0.15f) + 1f, 0.15f);
                TSF_C2_InteriorLightsBuilder.Tube(rail.transform, r0, new Vector3(rx, 1f, 0.15f), 0.05f, steel);   // level bit on the landing
                TSF_C2_InteriorLightsBuilder.Tube(rail.transform, new Vector3(rx, 1f, 0.15f), r1, 0.05f, steel);
                TSF_C2_InteriorLightsBuilder.Tube(rail.transform, rTop + Vector3.down * 0.5f, r1 + Vector3.down * 0.5f, 0.03f, steel);
                var guard = new GameObject("HandrailGuard");
                guard.transform.SetParent(rail.transform, false);
                Vector3 m0 = new Vector3(rx, 0.5f, -0.6f), m1 = r1 + Vector3.down * 0.5f;
                guard.transform.localPosition = (m0 + m1) * 0.5f;
                guard.transform.localRotation = Quaternion.LookRotation(m1 - m0);
                guard.AddComponent<BoxCollider>().size = new Vector3(0.12f, 1.6f, (m1 - m0).magnitude);
            }

            // guard rails round the opening upstairs: along the open side (to the end wall) and across the slivers beside the top step
            void GuardRun(Vector3 p, Vector3 q)
            {
                float len = Vector3.Distance(p, q);
                if (len < 0.15f) return;
                int n = Mathf.Max(2, Mathf.CeilToInt(len / 0.9f) + 1);
                for (int k = 0; k < n; k++)
                {
                    Vector3 x = Vector3.Lerp(p, q, k / (float)(n - 1));
                    TSF_C2_InteriorLightsBuilder.Tube(rail.transform, x, x + Vector3.up * 1.05f, 0.04f, steel);
                }
                TSF_C2_InteriorLightsBuilder.Tube(rail.transform, p + Vector3.up * 1.05f, q + Vector3.up * 1.05f, 0.05f, steel);
                TSF_C2_InteriorLightsBuilder.Tube(rail.transform, p + Vector3.up * 0.55f, q + Vector3.up * 0.55f, 0.03f, steel);
                var g = new GameObject("WellGuard");
                g.transform.SetParent(rail.transform, false);
                g.transform.localPosition = (p + q) * 0.5f + Vector3.up * 0.7f;
                g.transform.localRotation = Quaternion.LookRotation(q - p);
                g.AddComponent<BoxCollider>().size = new Vector3(0.15f, 1.4f, len + 0.1f);
            }
            {
                // in the rail's local frame: x across (+x = across), z downhill from the top nosing
                float wallX = wallSide != 0f ? wallSide * (wallDist) - Vector3.Dot(probe - footCentre, across) : w * 0.5f + 0.6f;
                float lo = Mathf.Min(Vector3.Dot(fb.min - topCentre, across), Vector3.Dot(fb.max - topCentre, across));
                float hi = Mathf.Max(Vector3.Dot(fb.min - topCentre, across), Vector3.Dot(fb.max - topCentre, across));
                float openX = wallSide > 0f ? lo : wallSide < 0f ? hi : lo;                 // the upper floor's open edge, opposite the wall
                float endZ = Vector3.Dot(new Vector3(wallPt.x, topY, wallPt.z) - topCentre, dir) - 0.15f;
                float ox = openX - Mathf.Sign(openX) * 0.08f;
                GuardRun(new Vector3(ox, 0f, -0.08f), new Vector3(ox, 0f, endZ));
                float zt = -0.08f;
                GuardRun(new Vector3(ox, 0f, zt), new Vector3(Mathf.Sign(openX) * (w * 0.5f), 0f, zt));
                GuardRun(new Vector3(-Mathf.Sign(openX) * (w * 0.5f), 0f, zt), new Vector3(wallX - Mathf.Sign(wallX) * 0.05f, 0f, zt));
            }

            // hazard stripes along the top step
            for (int i = 0; i < 10; i++)
            {
                var s = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Object.DestroyImmediate(s.GetComponent<Collider>());
                s.transform.SetParent(root.transform, false);
                s.transform.SetPositionAndRotation(topCentre - dir * 0.18f + across * ((i + 0.5f) / 10f - 0.5f) * w + Vector3.up * 0.006f, Quaternion.LookRotation(dir));
                s.transform.localScale = new Vector3(w / 10f, 0.012f, 0.3f);
                s.GetComponent<MeshRenderer>().sharedMaterial = i % 2 == 0 ? yellow : black;
            }

            // caged lamps on the side wall: half way up, and over the top
            if (wallSide != 0f)
            {
                Material bulb = TSF_C2_InteriorLightsBuilder.BulbMat();
                var rng = new System.Random(31);
                foreach (float f in new[] { 0.5f, 0f })
                {
                    Vector3 s0 = topCentre + dir * (run * f) + Vector3.down * (rise * f) + Vector3.up * 2.1f;
                    if (Physics.Raycast(s0, across * wallSide, out RaycastHit h, 6f, ~0, QueryTriggerInteraction.Ignore))
                        TSF_C2_InteriorLightsBuilder.WallLamp(root.transform, h.point, h.normal, bulb, 1.8f, 8f, f > 0.3f ? rng : null);
                }
            }
            Debug.Log("[TSF C2] Stairs to the top floor: " + steps + " steps, " + run.ToString("0.0") + " m long, foot " + FootGap + " m off the end wall, side gap " +
                      (wallSide != 0f ? (wallDist - Vector3.Dot(probe - footCentre, across) * wallSide - w * 0.5f).ToString("0.00") : "?") + " m.");
        }
    }
}
