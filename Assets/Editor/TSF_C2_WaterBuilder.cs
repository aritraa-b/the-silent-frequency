using TSF.Gameplay;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace TSF.Editor
{
    /// <summary>
    /// Chapter 2: real floodwater instead of a flat coloured sheet. Every WATER_ surface gets world-space UVs (so the
    /// ripples are life-sized whatever the plane's size), upward-facing normals, and a murky, glossy URP Lit material
    /// with two layers of ripples that drift (TSF_WaterSurface). The street flood reflects the evening sky; the
    /// basement water reflects only the lamps, so it stays black and oily under the building.
    /// </summary>
    public static class TSF_C2_WaterBuilder
    {
        private const string Dir = "Assets/Art/Ch2/Water/";

        public static void AddToOpenScene()
        {
            Texture2D normal = NormalTex(Dir + "TSF_WaterNormal.png");
            Material flood = Mat("TSF_C2_FloodWater", normal, new Color(0.045f, 0.05f, 0.042f), 0.93f, true);
            Material basement = Mat("TSF_C2_BasementWater", normal, new Color(0.022f, 0.026f, 0.022f), 0.95f, false);
            basement.SetFloat("_BumpScale", 0.16f); basement.SetFloat("_DetailNormalMapScale", 0.1f);   // still, oily water: broad slow swells, no sparkle
            basement.SetTextureScale("_DetailAlbedoMap", Vector2.one / 3.5f); basement.SetFloat("_Smoothness", 0.86f);

            int n = 0;
            foreach (Transform t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include))
            {
                if (!t.name.StartsWith("WATER_")) continue;
                var mr = t.GetComponent<MeshRenderer>(); var mf = t.GetComponent<MeshFilter>();
                if (mr == null || mf == null || mf.sharedMesh == null) continue;
                bool indoor = t.name.Contains("Basement");
                mf.sharedMesh = WorldUVMesh(mf.sharedMesh, t);
                mr.sharedMaterial = indoor ? basement : flood;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                var ws = t.GetComponent<TSF_WaterSurface>();
                if (ws == null) ws = t.gameObject.AddComponent<TSF_WaterSurface>();
                ws.Configure(indoor ? 0.35f : 1f);                 // the basement barely moves; the street is stirred by rain
                n++;
            }
            // wading footsteps for the player
            var walk = new System.Collections.Generic.List<AudioClip>(); var run = new System.Collections.Generic.List<AudioClip>();
            for (int i = 1; i <= 6; i++)
            {
                var w = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/Footsteps/Water/TSF_Step_Water_Walk_" + i.ToString("00") + ".wav");
                var r = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/Footsteps/Water/TSF_Step_Water_Run_" + i.ToString("00") + ".wav");
                if (w != null) walk.Add(w); if (r != null) run.Add(r);
            }
            foreach (TSF_PlayerFootsteps fs in Object.FindObjectsByType<TSF_PlayerFootsteps>(FindObjectsInactive.Include))
            { fs.ConfigureWater(walk.ToArray(), run.ToArray()); EditorUtility.SetDirty(fs); }
            Debug.Log("[TSF C2] Water: " + n + " surfaces given real ripples.");
        }

        /// <summary>A copy of the water mesh with UVs = world X/Z in metres, tangents for the normal map, facing up.</summary>
        private static Mesh WorldUVMesh(Mesh src, Transform t)
        {
            var m = Object.Instantiate(src);
            m.name = src.name.Replace("(Clone)", "") + "_Water";
            Vector3[] v = m.vertices; Vector3[] nrm = m.normals;
            var uv = new Vector2[v.Length];
            for (int i = 0; i < v.Length; i++) { Vector3 w = t.TransformPoint(v[i]); uv[i] = new Vector2(w.x, w.z); }
            m.uv = uv;
            // the re-exported planes face down (that is why the basement water vanished from above): turn them over
            Vector3 avg = Vector3.zero;
            if (nrm != null && nrm.Length == v.Length) foreach (Vector3 q in nrm) avg += t.TransformDirection(q);
            if (avg.y < 0f)
            {
                for (int s = 0; s < m.subMeshCount; s++)
                {
                    int[] tri = m.GetTriangles(s);
                    for (int i = 0; i < tri.Length; i += 3) { int k = tri[i]; tri[i] = tri[i + 1]; tri[i + 1] = k; }
                    m.SetTriangles(tri, s);
                }
            }
            m.RecalculateNormals();
            m.RecalculateTangents();
            m.RecalculateBounds();
            return m;
        }

        private static Material Mat(string name, Texture2D normal, Color colour, float smooth, bool skyReflections)
        {
            string path = Dir + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
            m.shader = Shader.Find("Universal Render Pipeline/Lit");
            m.SetColor("_BaseColor", colour);
            m.SetFloat("_Smoothness", smooth); m.SetFloat("_Metallic", 0f);
            if (normal != null)
            {
                m.SetTexture("_BumpMap", normal); m.SetFloat("_BumpScale", 0.5f); m.EnableKeyword("_NORMALMAP");
                m.SetTexture("_DetailNormalMap", normal); m.SetFloat("_DetailNormalMapScale", 0.45f);
                m.EnableKeyword("_DETAIL_MULX2");
            }
            m.SetTextureScale("_BaseMap", Vector2.one / 7f);           // broad, slow swells (7 m)
            m.SetTextureScale("_DetailAlbedoMap", Vector2.one / 1.9f); // fine ripples (1.9 m)
            m.SetFloat("_EnvironmentReflections", skyReflections ? 1f : 0f);
            if (skyReflections) m.DisableKeyword("_ENVIRONMENTREFLECTIONS_OFF"); else m.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
            m.SetFloat("_Cull", 2f);
            EditorUtility.SetDirty(m);
            return m;
        }

        private static Texture2D NormalTex(string path)
        {
            var ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (ti == null) { Debug.LogWarning("[TSF C2] Missing " + path); return null; }
            if (ti.textureType != TextureImporterType.NormalMap || ti.wrapMode != TextureWrapMode.Repeat || ti.maxTextureSize != 1024)
            {
                ti.textureType = TextureImporterType.NormalMap; ti.wrapMode = TextureWrapMode.Repeat;
                ti.maxTextureSize = 1024; ti.anisoLevel = 4;
                ti.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }
    }
}
