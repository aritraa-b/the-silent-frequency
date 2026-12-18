using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace TSF.Editor
{
    /// <summary>
    /// Realistic asset pipeline, Unity side. Every Assets/Art/Real/&lt;asset&gt;/&lt;asset&gt;.tsfmat.json (written by
    /// BlenderProject/scripts/tsf_real_export.py) is turned into URP Lit materials: base colour (+ alpha clip for
    /// foliage), OpenGL normal map, mask (R metal, A smoothness), texture sizes capped for the MacBook Air, and the FBX's
    /// materials are remapped to them. Runs automatically when a manifest is imported; also TSF > Real > Reimport All.
    /// </summary>
    public sealed class TSF_RealAssetImporter : AssetPostprocessor
    {
        [System.Serializable] private class Mat { public string name, @base, normal, mask; public bool alphaClip, doubleSided; public float[] color; }
        [System.Serializable] private class Manifest { public string name, fbx, credit, source; public int maxTexture = 2048; public Mat[] materials; }

        private static readonly HashSet<string> Pending = new HashSet<string>();

        private static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
        {
            foreach (string p in imported)
                if (p.EndsWith(".tsfmat.json") && p.StartsWith("Assets/Art/Real/")) Pending.Add(p);
            if (Pending.Count > 0) EditorApplication.delayCall += Flush;
        }

        private static void Flush()
        {
            var list = new List<string>(Pending); Pending.Clear();
            foreach (string p in list) Process(p);
        }

        [MenuItem("TSF/Real/Reimport All Real Assets")]
        public static void ReimportAll()
        {
            foreach (string guid in AssetDatabase.FindAssets("", new[] { "Assets/Art/Real" }))
            {
                string p = AssetDatabase.GUIDToAssetPath(guid);
                if (p.EndsWith(".tsfmat.json")) Process(p);
            }
        }

        public static void Process(string manifestPath)
        {
            string dir = Path.GetDirectoryName(manifestPath).Replace('\\', '/');
            var m = JsonUtility.FromJson<Manifest>(File.ReadAllText(manifestPath));
            if (m == null || m.materials == null) { Debug.LogError("[TSF Real] Bad manifest: " + manifestPath); return; }
            Shader lit = Shader.Find("Universal Render Pipeline/Lit");
            string matDir = dir + "/Materials";
            if (!AssetDatabase.IsValidFolder(matDir)) AssetDatabase.CreateFolder(dir, "Materials");

            var made = new Dictionary<string, Material>();
            foreach (Mat e in m.materials)
            {
                Texture2D baseTex = Tex(dir, e.@base, true, false, m.maxTexture, e.alphaClip);
                Texture2D nrm = Tex(dir, e.normal, false, true, m.maxTexture, false);
                Texture2D mask = Tex(dir, e.mask, false, false, m.maxTexture, false);
                string safe = Safe(e.name);
                string path = matDir + "/" + safe + ".mat";
                Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (mat == null) { mat = new Material(lit); AssetDatabase.CreateAsset(mat, path); }
                mat.shader = lit;
                mat.SetTexture("_BaseMap", baseTex);
                mat.SetColor("_BaseColor", e.color != null && e.color.Length >= 3 && baseTex == null ? new Color(e.color[0], e.color[1], e.color[2]).gamma : Color.white);
                if (nrm != null) { mat.SetTexture("_BumpMap", nrm); mat.SetFloat("_BumpScale", 1f); mat.EnableKeyword("_NORMALMAP"); }
                else mat.DisableKeyword("_NORMALMAP");
                if (mask != null)
                {
                    mat.SetTexture("_MetallicGlossMap", mask);
                    mat.EnableKeyword("_METALLICSPECGLOSSMAP");
                    mat.SetFloat("_Metallic", 1f);
                    mat.SetFloat("_Smoothness", 1f);
                    mat.SetFloat("_SmoothnessTextureChannel", 0f);   // metallic map alpha
                }
                mat.SetFloat("_AlphaClip", e.alphaClip ? 1f : 0f);
                mat.SetFloat("_Cutoff", 0.45f);
                if (e.alphaClip) { mat.EnableKeyword("_ALPHATEST_ON"); mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest; }
                else { mat.DisableKeyword("_ALPHATEST_ON"); mat.renderQueue = -1; }
                mat.SetFloat("_Cull", e.doubleSided ? 0f : 2f);
                mat.doubleSidedGI = e.doubleSided;
                mat.enableInstancing = true;
                EditorUtility.SetDirty(mat);
                made[e.name] = mat;
            }

            string fbxPath = dir + "/" + m.fbx;
            var imp = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
            if (imp != null)
            {
                bool changed = false;
                if (imp.materialImportMode != ModelImporterMaterialImportMode.ImportViaMaterialDescription) { imp.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription; changed = true; }
                if (imp.importCameras || imp.importLights) { imp.importCameras = false; imp.importLights = false; changed = true; }
                var map = imp.GetExternalObjectMap();
                foreach (var kv in made)
                {
                    var id = new AssetImporter.SourceAssetIdentifier(typeof(Material), kv.Key);
                    if (!map.TryGetValue(id, out Object cur) || cur != kv.Value) { imp.AddRemap(id, kv.Value); changed = true; }
                }
                if (changed) imp.SaveAndReimport();
            }
            AssetDatabase.SaveAssets();
            Debug.Log("[TSF Real] " + m.name + ": " + made.Count + " material(s) ready. " + m.credit);
        }

        private static string Safe(string s)
        {
            var c = s.ToCharArray();
            for (int i = 0; i < c.Length; i++) if (!char.IsLetterOrDigit(c[i]) && c[i] != '-' && c[i] != '_') c[i] = '_';
            return new string(c);
        }

        private static Texture2D Tex(string dir, string rel, bool srgb, bool normal, int maxSize, bool alpha)
        {
            if (string.IsNullOrEmpty(rel)) return null;
            string path = dir + "/" + rel;
            var ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (ti == null) { AssetDatabase.ImportAsset(path); ti = AssetImporter.GetAtPath(path) as TextureImporter; }
            if (ti != null)
            {
                bool changed = false;
                var type = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
                if (ti.textureType != type) { ti.textureType = type; changed = true; }
                if (!normal && ti.sRGBTexture != srgb) { ti.sRGBTexture = srgb; changed = true; }
                if (ti.maxTextureSize != maxSize) { ti.maxTextureSize = maxSize; changed = true; }
                if (ti.alphaIsTransparency != alpha) { ti.alphaIsTransparency = alpha; changed = true; }
                if (ti.mipmapEnabled == false) { ti.mipmapEnabled = true; changed = true; }
                // foliage: keep the cut-out coverage in distant mips so needles/leaves don't thin out
                if (ti.mipMapsPreserveCoverage != alpha) { ti.mipMapsPreserveCoverage = alpha; ti.alphaTestReferenceValue = 0.45f; changed = true; }
                if (changed) ti.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }
    }
}
