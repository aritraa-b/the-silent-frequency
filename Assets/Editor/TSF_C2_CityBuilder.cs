using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace TSF.Editor
{
    /// <summary>
    /// Chapter 2: the dead city around Harlow. Procedural buildings with real depth (recessed windows, floor bands,
    /// sills, shopfronts with shutters or boards, parapets, rooftop tanks and huts) replace the low-poly brick tower,
    /// and fill streets and blocks out to 245 m in every direction. None of it can be reached: a closed ring of tall
    /// invisible walls follows the town limits (x ±70.5, z ±130.5), closing the gaps the old edge walls left.
    /// </summary>
    public static class TSF_C2_CityBuilder
    {
        // play area (Unity coordinates) and the world beyond it
        private const float PlayX = 70.5f, PlayZ = 130.5f, World = 245f;
        private const float RiverZ0 = 84f, RiverZ1 = 100f;          // the river crosses the whole map here
        private static readonly float[] StreetX = { -245f, -160f, -90f, 0f, 90f, 160f, 245f };
        private static readonly float[] StreetZ = { -245f, -175f, -20f, 30f, 165f, 245f };   // -20 and 30 carry the town's cross streets out
        private const float HalfStreet = 5f, Walk = 2.5f;

        private static Material _wallBrick, _wallPlaster, _wallPaint, _trim, _glass, _void, _lit, _shutter, _boards;

        public static void AddToOpenScene()
        {
            var old = GameObject.Find("TSF_C2_City");
            if (old != null) Object.DestroyImmediate(old);
            var root = new GameObject("TSF_C2_City");
            LoadMaterials();

            PlayBounds(root.transform);
            Ground(root.transform);
            int streets = Streets(root.transform);
            int built = Blocks(root.transform);
            Debug.Log("[TSF C2] City: " + built + " buildings on " + streets + " street pieces beyond the town limits; play area walled in.");
        }

        // ------------------------------------------------------------------ the invisible ring
        private static void PlayBounds(Transform parent)
        {
            var b = new GameObject("TSF_C2_PlayBounds");
            b.transform.SetParent(parent, false);
            void Wall(string n, Vector3 c, Vector3 size)
            {
                var g = new GameObject(n);
                g.transform.SetParent(b.transform, false);
                g.transform.position = c;
                g.AddComponent<BoxCollider>().size = size;
            }
            const float h = 60f;
            Wall("Bound_W", new Vector3(-PlayX - 0.5f, h * 0.5f - 5f, 0f), new Vector3(1f, h, PlayZ * 2f + 2f));
            Wall("Bound_E", new Vector3(PlayX + 0.5f, h * 0.5f - 5f, 0f), new Vector3(1f, h, PlayZ * 2f + 2f));
            Wall("Bound_N", new Vector3(0f, h * 0.5f - 5f, -PlayZ - 0.5f), new Vector3(PlayX * 2f + 2f, h, 1f));
            Wall("Bound_S", new Vector3(0f, h * 0.5f - 5f, PlayZ + 0.5f), new Vector3(PlayX * 2f + 2f, h, 1f));
        }

        // ------------------------------------------------------------------ ground, river and streets beyond the town
        private static void Ground(Transform parent)
        {
            Material ground = Load("Assets/Art/Ch2/Weather/TSF_C2_WetGround.mat");
            var mb = new MB();
            void G(float x0, float x1, float z0, float z1) => mb.Quad(0, new Vector3(x0, -0.03f, z0), new Vector3(x1, -0.03f, z0), new Vector3(x1, -0.03f, z1), new Vector3(x0, -0.03f, z1), Vector3.up);
            const float W = World + 15f, T = 130f;
            G(-W, -T, -W, RiverZ0); G(-W, -T, RiverZ1, W); G(T, W, -W, RiverZ0); G(T, W, RiverZ1, W);
            G(-T, T, -W, -T); G(-T, T, T, W);
            // the river runs on out of town: bed, banks and water
            foreach (float s in new[] { -1f, 1f })
            {
                float a = s < 0 ? -W : T, c = s < 0 ? -T : W;
                mb.Quad(0, new Vector3(a, -3.6f, RiverZ0), new Vector3(c, -3.6f, RiverZ0), new Vector3(c, -3.6f, RiverZ1), new Vector3(a, -3.6f, RiverZ1), Vector3.up);
                mb.Quad(0, new Vector3(a, -3.6f, RiverZ0), new Vector3(c, -3.6f, RiverZ0), new Vector3(c, -0.03f, RiverZ0), new Vector3(a, -0.03f, RiverZ0), Vector3.forward);
                mb.Quad(0, new Vector3(a, -3.6f, RiverZ1), new Vector3(c, -3.6f, RiverZ1), new Vector3(c, -0.03f, RiverZ1), new Vector3(a, -0.03f, RiverZ1), Vector3.back);
            }
            Emit(parent, "TSF_City_Ground", Vector3.zero, 0f, mb, new[] { ground }, false);

            var water = new MB();
            foreach (float s in new[] { -1f, 1f })
            {
                float a = s < 0 ? -W : T, c = s < 0 ? -T : W;
                water.Quad(0, new Vector3(a, -1.1f, RiverZ0), new Vector3(c, -1.1f, RiverZ0), new Vector3(c, -1.1f, RiverZ1), new Vector3(a, -1.1f, RiverZ1), Vector3.up);
            }
            Material flood = Load("Assets/Art/Ch2/Water/TSF_C2_FloodWater.mat");
            var w = Emit(parent, "WATER_RiverOuter", Vector3.zero, 0f, water, new[] { flood }, false);
            if (w != null) { w.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off; w.AddComponent<TSF.Gameplay.TSF_WaterSurface>(); }
        }

        private static int Streets(Transform parent)
        {
            Material road = Load("Assets/Art/Ch2/Weather/TSF_C2_WetRoad.mat"), walk = Load("Assets/Art/Ch2/Weather/TSF_C2_WetSidewalk.mat");
            var mb = new MB(); int n = 0;
            void Strip(float x0, float x1, float z0, float z1, float y, int sub)
            {
                if (x1 - x0 < 0.5f || z1 - z0 < 0.5f) return;
                mb.Quad(sub, new Vector3(x0, y, z0), new Vector3(x1, y, z0), new Vector3(x1, y, z1), new Vector3(x0, y, z1), Vector3.up);
            }
            // a street runs the whole way unless it is inside the play area or crossing the river
            void Run(bool alongZ, float c, float from, float to)
            {
                var spans = new List<(float, float)> { (from, to) };
                Cut(spans, alongZ ? RiverZ0 - 3f : -9999f, alongZ ? RiverZ1 + 3f : -9999f);
                if (alongZ ? Mathf.Abs(c) < PlayX + 8f : Mathf.Abs(c) < PlayZ + 8f) Cut(spans, -(alongZ ? PlayZ : PlayX) + 2f, (alongZ ? PlayZ : PlayX) - 2f);
                foreach (var (a, b) in spans)
                {
                    if (alongZ)
                    {
                        Strip(c - HalfStreet, c + HalfStreet, a, b, 0.02f, 0);
                        Strip(c - HalfStreet - Walk, c - HalfStreet, a, b, 0.15f, 1); Strip(c + HalfStreet, c + HalfStreet + Walk, a, b, 0.15f, 1);
                    }
                    else
                    {
                        Strip(a, b, c - HalfStreet, c + HalfStreet, 0.02f, 0);
                        Strip(a, b, c - HalfStreet - Walk, c - HalfStreet, 0.15f, 1); Strip(a, b, c + HalfStreet, c + HalfStreet + Walk, 0.15f, 1);
                    }
                    n++;
                }
            }
            foreach (float x in StreetX) Run(true, x, -World, World);
            foreach (float z in StreetZ) Run(false, z, -World, World);
            Emit(parent, "TSF_City_Streets", Vector3.zero, 0f, mb, new[] { road, walk }, false);
            return n;
        }

        private static void Cut(List<(float, float)> spans, float c0, float c1)
        {
            for (int i = spans.Count - 1; i >= 0; i--)
            {
                var (a, b) = spans[i];
                if (c1 <= a || c0 >= b) continue;
                spans.RemoveAt(i);
                if (c0 > a) spans.Add((a, c0));
                if (c1 < b) spans.Add((c1, b));
            }
        }

        // ------------------------------------------------------------------ blocks of buildings
        private static int Blocks(Transform parent)
        {
            var rng = new System.Random(77);
            var cityRoot = new GameObject("TSF_City_Buildings");
            cityRoot.transform.SetParent(parent, false);
            int built = 0;
            for (int xi = 0; xi < StreetX.Length - 1; xi++)
                for (int zi = 0; zi < StreetZ.Length - 1; zi++)
                {
                    float bx0 = StreetX[xi] + HalfStreet + Walk, bx1 = StreetX[xi + 1] - HalfStreet - Walk;
                    float bz0 = StreetZ[zi] + HalfStreet + Walk, bz1 = StreetZ[zi + 1] - HalfStreet - Walk;
                    int nx = Mathf.Max(1, Mathf.RoundToInt((bx1 - bx0) / 22f)), nz = Mathf.Max(1, Mathf.RoundToInt((bz1 - bz0) / 20f));
                    float lw = (bx1 - bx0) / nx, ld = (bz1 - bz0) / nz;
                    for (int i = 0; i < nx; i++)
                        for (int j = 0; j < nz; j++)
                        {
                            bool edge = i == 0 || j == 0 || i == nx - 1 || j == nz - 1;
                            if (!edge && rng.NextDouble() < 0.6) continue;                  // block interiors: yards, mostly
                            float x0 = bx0 + i * lw, x1 = x0 + lw, z0 = bz0 + j * ld, z1 = z0 + ld;
                            if (x1 > -PlayX - 6f && x0 < PlayX + 6f && z1 > -PlayZ - 6f && z0 < PlayZ + 6f) continue;   // the town itself
                            if (z1 > RiverZ0 - 8f && z0 < RiverZ1 + 8f) continue;                                   // river and banks
                            if (rng.NextDouble() < 0.07) continue;                                                      // a gap: a vacant lot
                            float sb = 0.4f + (float)rng.NextDouble() * 1.2f;
                            float cx = (x0 + x1) * 0.5f, cz = (z0 + z1) * 0.5f, sx = lw - sb * 2f, sz = ld - sb * 2f;
                            // distance from the play area: near ones get full detail, far ones the cheap version
                            float dx = Mathf.Max(0f, Mathf.Abs(cx) - PlayX), dz = Mathf.Max(0f, Mathf.Abs(cz) - PlayZ);
                            float dist = Mathf.Sqrt(dx * dx + dz * dz);
                            bool detailed = dist < 55f;
                            int floors = dist < 30f ? rng.Next(3, 8) : rng.Next(4, 15);
                            // shopfront on the side nearest a street
                            float dl = x0 - bx0, dr = bx1 - x1, dn = z0 - bz0, df = bz1 - z1;
                            int front = dl <= dr && dl <= dn && dl <= df ? 3 : dr <= dn && dr <= df ? 1 : dn <= df ? 2 : 0;   // 0 +z, 1 +x, 2 -z, 3 -x
                            var go = Build("Bld_" + built, cityRoot.transform, new Vector3(cx, 0f, cz), sx, sz, 0f, floors, rng.Next(0, 3), front, detailed, rng);
                            if (go != null) built++;
                        }
                }
            return built;
        }

        // ------------------------------------------------------------------ one building
        /// <summary>
        /// A rectangular block of flats/offices: sx by sz metres, ground floor 4 m, upper floors 3.2 m, parapet 1 m.
        /// style 0 brick, 1 plaster, 2 painted render. front = which side carries the shopfront (0 +z, 1 +x, 2 -z, 3 -x).
        /// </summary>
        public static GameObject Build(string name, Transform parent, Vector3 baseCentre, float sx, float sz, float yaw, int floors, int style, int front, bool detailed, System.Random rng, float roofHeight = 0f)
        {
            if (_glass == null) LoadMaterials();
            floors = Mathf.Max(1, floors);
            float gh = 4f, fh = 3.2f;                                                 // ground floor and upper floor heights
            if (roofHeight > 0f)
            {
                // fit the roof to a given height (things stand on these roofs): choose the floors, then share the height out
                float usable = roofHeight - 0.2f;
                floors = Mathf.Max(1, Mathf.RoundToInt((usable - 4f) / 3.2f) + 1);
                if (floors == 1) gh = usable;
                else
                {
                    gh = Mathf.Clamp(usable - (floors - 1) * 3.1f, 3.4f, 4.4f);
                    fh = (usable - gh) / (floors - 1);
                    if (fh < 2.8f && floors > 1) { floors--; gh = floors == 1 ? usable : Mathf.Clamp(usable - (floors - 1) * 3.1f, 3.4f, 4.4f); fh = floors > 1 ? (usable - gh) / (floors - 1) : 3.2f; }
                }
            }
            float hx = sx * 0.5f, hz = sz * 0.5f;
            float topFloor = gh + (floors - 1) * fh, roofY = topFloor + 0.2f, H = roofY + 1f;
            var mb = new MB();
            Vector3[] normals = { Vector3.forward, Vector3.right, Vector3.back, Vector3.left };
            for (int side = 0; side < 4; side++)
            {
                Vector3 n = normals[side];
                Vector3 t = Vector3.Cross(Vector3.up, n).normalized;
                float halfN = Mathf.Abs(n.x) > 0.5f ? hx : hz, L = (Mathf.Abs(n.x) > 0.5f ? hz : hx) * 2f;
                Vector3 o = n * halfN - t * (L * 0.5f);
                Vector3 P(float u, float y, float d) => o + t * u + Vector3.up * y - n * d;
                void F(int sub, float u0, float u1, float y0, float y1, float d) => mb.Quad(sub, P(u0, y0, d), P(u1, y0, d), P(u1, y1, d), P(u0, y1, d), n);

                int bays = Mathf.Max(1, Mathf.FloorToInt(L / 3.1f));
                float bw = L / bays;
                float ww = Mathf.Clamp(bw * 0.48f, 0.9f, 1.6f);

                if (!detailed)
                {
                    F(0, 0f, L, 0f, H, 0f);
                    for (int f = 0; f < floors; f++)
                        for (int b = 0; b < bays; b++)
                        {
                            float yb = f == 0 ? Mathf.Min(1.2f, gh - 2.4f) : gh + (f - 1) * fh + 0.9f, yt = yb + (f == 0 ? 1.8f : Mathf.Min(1.6f, fh - 1.1f));
                            float uc = (b + 0.5f) * bw;
                            F(Pane(rng, f), uc - ww * 0.5f, uc + ww * 0.5f, yb, yt, -0.015f);
                        }
                    continue;
                }

                // ground floor
                bool shop = side == front;
                for (int b = 0; b < bays; b++)
                {
                    float u0 = b * bw, u1 = u0 + bw;
                    if (shop) Opening(mb, P, n, t, u0, u1, 0f, gh, u0 + 0.35f, u1 - 0.35f, 0.25f, gh - 0.7f, 0.3f, Shopfront(rng), false);
                    else Opening(mb, P, n, t, u0, u1, 0f, gh, (u0 + u1) * 0.5f - ww * 0.5f, (u0 + u1) * 0.5f + ww * 0.5f, Mathf.Min(1.3f, gh - 2.1f), gh - 1f, 0.22f, rng.NextDouble() < 0.3 ? 5 : Pane(rng, 0), true);
                }
                // upper floors
                for (int f = 1; f < floors; f++)
                {
                    float y0 = gh + (f - 1) * fh, y1 = y0 + fh;
                    for (int b = 0; b < bays; b++)
                    {
                        float u0 = b * bw, u1 = u0 + bw, uc = (u0 + u1) * 0.5f;
                        Opening(mb, P, n, t, u0, u1, y0, y1, uc - ww * 0.5f, uc + ww * 0.5f, y0 + 0.9f, y0 + Mathf.Min(2.5f, fh - 0.3f), 0.22f, Pane(rng, f), true);
                    }
                }
                // parapet band above the top floor
                F(0, 0f, L, topFloor, H, 0f);
                // floor bands (and the fascia over the shopfronts)
                for (int f = 1; f < floors; f++) Band(mb, P, n, t, L, gh + (f - 1) * fh - 0.12f, 0.24f, 0.08f);
                if (shop) Band(mb, P, n, t, L, gh - 0.55f, 0.5f, 0.12f);
                Band(mb, P, n, t, L, H - 0.12f, 0.12f, 0.06f);
                // parapet: cap and inner face
                mb.Quad(1, P(0f, H, 0f), P(L, H, 0f), P(L, H, 0.3f), P(0f, H, 0.3f), Vector3.up);
                mb.Quad(0, P(0f, roofY, 0.3f), P(L, roofY, 0.3f), P(L, H, 0.3f), P(0f, H, 0.3f), -n);
            }
            // roof slab and rooftop clutter
            mb.Quad(1, new Vector3(-hx + 0.3f, roofY, -hz + 0.3f), new Vector3(hx - 0.3f, roofY, -hz + 0.3f), new Vector3(hx - 0.3f, roofY, hz - 0.3f), new Vector3(-hx + 0.3f, roofY, hz - 0.3f), Vector3.up);
            if (sx > 8f && sz > 8f)
            {
                float rx = (float)(rng.NextDouble() - 0.5) * (sx - 7f), rz = (float)(rng.NextDouble() - 0.5) * (sz - 7f);
                mb.Box(1, new Vector3(rx - 1.6f, roofY, rz - 1.4f), new Vector3(rx + 1.6f, roofY + 2.6f, rz + 1.4f));                 // stair hut
                if (rng.NextDouble() < 0.6)
                {
                    float tx = -rx * 0.6f, tz = -rz * 0.6f;
                    foreach (Vector2 leg in new[] { new Vector2(-0.9f, -0.9f), new Vector2(0.9f, -0.9f), new Vector2(-0.9f, 0.9f), new Vector2(0.9f, 0.9f) })
                        mb.Box(1, new Vector3(tx + leg.x - 0.08f, roofY, tz + leg.y - 0.08f), new Vector3(tx + leg.x + 0.08f, roofY + 1.8f, tz + leg.y + 0.08f));
                    mb.Box(5, new Vector3(tx - 1.2f, roofY + 1.8f, tz - 1.2f), new Vector3(tx + 1.2f, roofY + 4.2f, tz + 1.2f));     // water tank
                }
                for (int k = 0; k < rng.Next(0, 4); k++)
                {
                    float ax = (float)(rng.NextDouble() - 0.5) * (sx - 3f), az = (float)(rng.NextDouble() - 0.5) * (sz - 3f);
                    mb.Box(1, new Vector3(ax - 0.5f, roofY, az - 0.4f), new Vector3(ax + 0.5f, roofY + 0.8f, az + 0.4f));             // vents, plant
                }
            }
            Material wall = style == 0 ? _wallBrick : style == 1 ? _wallPlaster : _wallPaint;
            return Emit(parent, name, baseCentre, yaw, mb, new[] { wall, _trim, _glass, _void, _lit, _shutter, _boards }, true);
        }

        /// <summary>A wall cell with a recessed opening: piers, spandrels, reveals, the pane deep inside, and a sill.</summary>
        internal static void Opening(MB mb, System.Func<float, float, float, Vector3> P, Vector3 n, Vector3 t,
                                    float u0, float u1, float y0, float y1, float wx0, float wx1, float wy0, float wy1, float depth, int pane, bool sill)
        {
            void F(int sub, float a0, float a1, float b0, float b1, float d) => mb.Quad(sub, P(a0, b0, d), P(a1, b0, d), P(a1, b1, d), P(a0, b1, d), n);
            F(0, u0, wx0, y0, y1, 0f); F(0, wx1, u1, y0, y1, 0f);
            F(0, wx0, wx1, y0, wy0, 0f); F(0, wx0, wx1, wy1, y1, 0f);
            mb.Quad(0, P(wx0, wy0, 0f), P(wx0, wy0, depth), P(wx0, wy1, depth), P(wx0, wy1, 0f), t);
            mb.Quad(0, P(wx1, wy0, 0f), P(wx1, wy0, depth), P(wx1, wy1, depth), P(wx1, wy1, 0f), -t);
            mb.Quad(1, P(wx0, wy0, 0f), P(wx1, wy0, 0f), P(wx1, wy0, depth), P(wx0, wy0, depth), Vector3.up);
            mb.Quad(0, P(wx0, wy1, 0f), P(wx1, wy1, 0f), P(wx1, wy1, depth), P(wx0, wy1, depth), Vector3.down);
            F(pane, wx0, wx1, wy0, wy1, depth);
            if (pane == 2 || pane == 4)                                                          // a mullion and transom on glazed windows
            {
                float um = (wx0 + wx1) * 0.5f, yt = wy1 - (wy1 - wy0) * 0.3f;
                F(1, um - 0.03f, um + 0.03f, wy0, wy1, depth - 0.02f);
                F(1, wx0, wx1, yt - 0.03f, yt + 0.03f, depth - 0.02f);
            }
            if (!sill) return;
            float s0 = wx0 - 0.08f, s1 = wx1 + 0.08f, sy0 = wy0 - 0.07f, sy1 = wy0, so = -0.07f;
            mb.Quad(1, P(s0, sy0, so), P(s1, sy0, so), P(s1, sy1, so), P(s0, sy1, so), n);
            mb.Quad(1, P(s0, sy1, so), P(s1, sy1, so), P(s1, sy1, 0f), P(s0, sy1, 0f), Vector3.up);
            mb.Quad(1, P(s0, sy0, so), P(s1, sy0, so), P(s1, sy0, 0f), P(s0, sy0, 0f), Vector3.down);
        }

        /// <summary>A projecting band along the whole facade: front, top and underside.</summary>
        internal static void Band(MB mb, System.Func<float, float, float, Vector3> P, Vector3 n, Vector3 t, float L, float y, float h, float out_)
        {
            mb.Quad(1, P(-out_, y, -out_), P(L + out_, y, -out_), P(L + out_, y + h, -out_), P(-out_, y + h, -out_), n);
            mb.Quad(1, P(-out_, y + h, -out_), P(L + out_, y + h, -out_), P(L + out_, y + h, 0f), P(-out_, y + h, 0f), Vector3.up);
            mb.Quad(1, P(-out_, y, -out_), P(L + out_, y, -out_), P(L + out_, y, 0f), P(-out_, y, 0f), Vector3.down);
        }

        // panes: 2 glass, 3 dark (broken / gutted), 4 lit (someone's lamp still burning), 6 boarded
        private static int Pane(System.Random rng, int floor)
        {
            double r = rng.NextDouble();
            if (r < 0.012) return 4;
            if (r < 0.3) return 3;
            if (r < (floor <= 1 ? 0.45 : 0.36)) return 6;
            return 2;
        }
        private static int Shopfront(System.Random rng) { double r = rng.NextDouble(); return r < 0.5 ? 5 : r < 0.75 ? 6 : 3; }

        // ------------------------------------------------------------------ plumbing
        internal static void LoadMaterials()
        {
            _wallBrick = Load("Assets/Art/Ch2/Weather/TSF_C2_WetBuilding.mat");
            _wallPlaster = Load("Assets/Art/Ch2/Weather/TSF_C2_ExchangeWall.mat");
            _wallPaint = Load("Assets/Art/Ch2/Weather/TSF_C2_WetPlaster.mat");
            _trim = Load("Assets/Art/Ch2/Weather/TSF_C2_WetSidewalk.mat");
            _boards = Load("Assets/Art/Ch2/Weather/TSF_C2_WetPlanks.mat");
            _shutter = Load("Assets/Art/Ch2/TSF_C2_RustyShutter.mat");
            if (_shutter == null)
            {
                var tex = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Art/Ch2/Textures/rusty_corrugated_iron/rusty_corrugated_iron_Diffuse.jpg");
                _shutter = Lit("TSF_C2_CityShutter", new Color(0.8f, 0.78f, 0.75f), 0.3f, 0.4f, null);
                if (tex != null) { _shutter.SetTexture("_BaseMap", tex); _shutter.SetTextureScale("_BaseMap", Vector2.one / 2f); }
            }
            _glass = Lit("TSF_C2_CityGlass", new Color(0.05f, 0.06f, 0.065f), 0.92f, 0.25f, null);
            _void = Lit("TSF_C2_CityVoid", new Color(0.012f, 0.011f, 0.01f), 0.05f, 0f, null);
            _lit = Lit("TSF_C2_CityLitWindow", new Color(0.35f, 0.22f, 0.1f), 0.6f, 0f, new Color(1f, 0.58f, 0.28f) * 1.6f);
        }

        private static Material Load(string path) => AssetDatabase.LoadAssetAtPath<Material>(path);

        internal static Material Lit(string name, Color c, float smooth, float metal, Color? emission)
        {
            string path = "Assets/Art/Ch2/" + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
            m.SetColor("_BaseColor", c); m.SetFloat("_Smoothness", smooth); m.SetFloat("_Metallic", metal);
            if (emission.HasValue) { m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", emission.Value); m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None; }
            EditorUtility.SetDirty(m);
            return m;
        }

        internal static GameObject Emit(Transform parent, string name, Vector3 pos, float yaw, MB mb, Material[] mats, bool shadows)
        {
            Mesh mesh = mb.ToMesh(name);
            if (mesh == null) return null;
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            var used = new Material[mesh.subMeshCount];
            for (int i = 0; i < used.Length; i++) used[i] = mats[Mathf.Min(mb.SubIndex(i), mats.Length - 1)];
            mr.sharedMaterials = used;
            mr.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic);
            return go;
        }

        /// <summary>Mesh builder: quads into numbered submeshes, UVs in metres (planar per face), empty submeshes dropped.</summary>
        internal sealed class MB
        {
            private readonly List<Vector3> _v = new List<Vector3>();
            private readonly List<Vector2> _uv = new List<Vector2>();
            private readonly Dictionary<int, List<int>> _t = new Dictionary<int, List<int>>();
            private List<int> _order;

            public void Quad(int sub, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n)
            {
                if (Vector3.Dot(Vector3.Cross(b - a, c - a), n) < 0f) { Vector3 x = b; b = d; d = x; }
                if (!_t.TryGetValue(sub, out var tris)) { tris = new List<int>(); _t[sub] = tris; }
                int i = _v.Count;
                Vector3 tan = Mathf.Abs(n.y) > 0.7f ? Vector3.right : Vector3.Cross(Vector3.up, n).normalized;
                foreach (Vector3 p in new[] { a, b, c, d })
                {
                    _v.Add(p);
                    _uv.Add(Mathf.Abs(n.y) > 0.7f ? new Vector2(p.x, p.z) : new Vector2(Vector3.Dot(p, tan), p.y));
                }
                tris.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
            }

            public void Tri(int sub, Vector3 a, Vector3 b, Vector3 c, Vector3 n)
            {
                if (Vector3.Dot(Vector3.Cross(b - a, c - a), n) < 0f) { Vector3 x = b; b = c; c = x; }
                if (!_t.TryGetValue(sub, out var tris)) { tris = new List<int>(); _t[sub] = tris; }
                int i = _v.Count;
                Vector3 tan = Mathf.Abs(n.y) > 0.7f ? Vector3.right : Vector3.Cross(Vector3.up, n).normalized;
                foreach (Vector3 p in new[] { a, b, c }) { _v.Add(p); _uv.Add(Mathf.Abs(n.y) > 0.7f ? new Vector2(p.x, p.z) : new Vector2(Vector3.Dot(p, tan), p.y)); }
                tris.AddRange(new[] { i, i + 1, i + 2 });
            }

            /// <summary>A box along an arbitrary direction: from a to b (centre line), w wide (sideways), h tall.</summary>
            public void Beam(int sub, Vector3 a, Vector3 b, float w, float h)
            {
                Vector3 f = (b - a).normalized, side = Vector3.Cross(Mathf.Abs(f.y) > 0.95f ? Vector3.forward : Vector3.up, f).normalized * (w * 0.5f);
                Vector3 up = Vector3.Cross(f, side).normalized * (h * 0.5f);
                Vector3[] c = { a - side - up, a + side - up, a + side + up, a - side + up, b - side - up, b + side - up, b + side + up, b - side + up };
                void Q(int i0, int i1, int i2, int i3) { Vector3 n = Vector3.Cross(c[i1] - c[i0], c[i2] - c[i0]); Vector3 mid = (c[i0] + c[i2]) * 0.5f; if (Vector3.Dot(n, mid - (a + b) * 0.5f) < 0f) n = -n; Quad(sub, c[i0], c[i1], c[i2], c[i3], n.normalized); }
                Q(0, 1, 5, 4); Q(1, 2, 6, 5); Q(2, 3, 7, 6); Q(3, 0, 4, 7); Q(0, 1, 2, 3); Q(4, 5, 6, 7);
            }

            public void Box(int sub, Vector3 mn, Vector3 mx)
            {
                Vector3 lo = Vector3.Min(mn, mx), hi = Vector3.Max(mn, mx); mn = lo; mx = hi;
                Quad(sub, new Vector3(mn.x, mx.y, mn.z), new Vector3(mx.x, mx.y, mn.z), new Vector3(mx.x, mx.y, mx.z), new Vector3(mn.x, mx.y, mx.z), Vector3.up);
                Quad(sub, new Vector3(mn.x, mn.y, mn.z), new Vector3(mx.x, mn.y, mn.z), new Vector3(mx.x, mx.y, mn.z), new Vector3(mn.x, mx.y, mn.z), Vector3.back);
                Quad(sub, new Vector3(mn.x, mn.y, mx.z), new Vector3(mx.x, mn.y, mx.z), new Vector3(mx.x, mx.y, mx.z), new Vector3(mn.x, mx.y, mx.z), Vector3.forward);
                Quad(sub, new Vector3(mn.x, mn.y, mn.z), new Vector3(mn.x, mn.y, mx.z), new Vector3(mn.x, mx.y, mx.z), new Vector3(mn.x, mx.y, mn.z), Vector3.left);
                Quad(sub, new Vector3(mx.x, mn.y, mn.z), new Vector3(mx.x, mn.y, mx.z), new Vector3(mx.x, mx.y, mx.z), new Vector3(mx.x, mx.y, mn.z), Vector3.right);
            }

            public int SubIndex(int i) => _order[i];

            public Mesh ToMesh(string name)
            {
                if (_v.Count == 0) return null;
                _order = new List<int>(_t.Keys); _order.Sort();
                var m = new Mesh { name = name };
                if (_v.Count > 65000) m.indexFormat = IndexFormat.UInt32;
                m.SetVertices(_v); m.SetUVs(0, _uv);
                m.subMeshCount = _order.Count;
                for (int i = 0; i < _order.Count; i++) m.SetTriangles(_t[_order[i]], i);
                m.RecalculateNormals(); m.RecalculateTangents(); m.RecalculateBounds();
                return m;
            }
        }
    }
}
