using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TSF.EditorTools
{
    /// <summary>
    /// The first-person arms (Sketchfab "First Person arms" by bumstrum, CC BY 4.0) use a project URP Lit material
    /// with their base colour, normal and metallic/smoothness maps. This makes sure the normal map imports as a
    /// normal map, the material exists, and the arms FBX's "TSF_FP_Arms_Skin" material is remapped to it.
    /// Runs after every script reload; does nothing once everything is in place.
    /// </summary>
    [InitializeOnLoad]
    public static class TSF_U6a_FPArmsMaterial
    {
        public const string Folder = "Assets/Art/Textures/FP_Arms";
        public const string MatPath = "Assets/Art/Materials/TSF_Mat_FP_Arms.mat";
        public const string ModelPath = "Assets/Art/Models/FirstPerson/TSF_FP_Arms_Animated.fbx";
        public const string SourceMaterialName = "TSF_FP_Arms_Skin";

        static TSF_U6a_FPArmsMaterial() { EditorApplication.delayCall += Ensure; }

        [MenuItem("TSF/U6a/Fix First-Person Arms Material")]
        public static void Ensure()
        {
            string basePath = Folder + "/TSF_FP_Arms_BaseColor.png";
            string normalPath = Folder + "/TSF_FP_Arms_Normal.png";
            string maskPath = Folder + "/TSF_FP_Arms_MetallicSmooth.png";
            if (AssetDatabase.LoadAssetAtPath<Texture2D>(basePath) == null) return;

            var ni = AssetImporter.GetAtPath(normalPath) as TextureImporter;
            if (ni != null && ni.textureType != TextureImporterType.NormalMap) { ni.textureType = TextureImporterType.NormalMap; ni.SaveAndReimport(); }
            var mi = AssetImporter.GetAtPath(maskPath) as TextureImporter;
            if (mi != null && mi.sRGBTexture) { mi.sRGBTexture = false; mi.SaveAndReimport(); }

            var mat = AssetDatabase.LoadAssetAtPath<Material>(MatPath);
            if (mat == null)
            {
                Shader lit = Shader.Find("Universal Render Pipeline/Lit");
                if (lit == null) return;
                mat = new Material(lit) { name = "TSF_Mat_FP_Arms" };
                mat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(basePath));
                mat.SetColor("_BaseColor", new Color(0.92f, 0.9f, 0.9f));
                mat.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(normalPath));
                mat.SetFloat("_BumpScale", 1f);
                mat.EnableKeyword("_NORMALMAP");
                mat.SetTexture("_MetallicGlossMap", AssetDatabase.LoadAssetAtPath<Texture2D>(maskPath));
                mat.EnableKeyword("_METALLICSPECGLOSSMAP");
                mat.SetFloat("_Metallic", 0f);
                mat.SetFloat("_Smoothness", 1f);         // scaled by the map's alpha
                mat.SetFloat("_Cull", 0f);               // both faces (open sleeve end)
                AssetDatabase.CreateAsset(mat, MatPath);
                AssetDatabase.SaveAssets();
            }

            var mimp = AssetImporter.GetAtPath(ModelPath) as ModelImporter;
            if (mimp == null) return;
            var id = new AssetImporter.SourceAssetIdentifier(typeof(Material), SourceMaterialName);
            var map = mimp.GetExternalObjectMap();
            if (!map.TryGetValue(id, out Object current) || current != mat)
            {
                mimp.AddRemap(id, mat);
                mimp.SaveAndReimport();
                Debug.Log("[TSF] First-person arms material remapped to " + MatPath);
            }
            FixOpenScenes();
        }

        /// <summary>Put the arms material on the Arm_R / Arm_L renderers under the given root (the scene copy is unpacked).</summary>
        public static int ApplyTo(GameObject root)
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(MatPath);
            if (mat == null || root == null) return 0;
            int n = 0;
            foreach (SkinnedMeshRenderer r in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (r.name != "Arm_R" && r.name != "Arm_L") continue;
                if (r.sharedMaterial == mat && r.sharedMaterials.Length == 1) continue;
                r.sharedMaterials = new[] { mat };
                n++;
            }
            return n;
        }

        private static void FixOpenScenes()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                Scene sc = SceneManager.GetSceneAt(i);
                if (!sc.isLoaded) continue;
                int n = 0;
                foreach (GameObject go in sc.GetRootGameObjects()) n += ApplyTo(go);
                if (n > 0)
                {
                    EditorSceneManager.MarkSceneDirty(sc);
                    EditorSceneManager.SaveScene(sc);
                    Debug.Log("[TSF] Arms material applied to " + n + " renderer(s) in " + sc.name);
                }
            }
        }
    }
}
