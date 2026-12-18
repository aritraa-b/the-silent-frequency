using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
// the material is rebuilt from scratch if its shader changes: delete Assets/Resources/TSF_LightShaft.mat or use the menu

namespace TSF.Editor
{
    /// <summary>
    /// Assets the runtime cinematic look (TSF_CinematicLook) loads. It must reference a material asset, never
    /// Shader.Find at runtime (shader stripping), so the light-shaft material lives in Resources. Created automatically
    /// on the next recompile when missing; TSF → Look → Recreate Cinematic Assets rebuilds it.
    /// </summary>
    [InitializeOnLoad]
    public static class TSF_CinematicAssets
    {
        private const string ShaftPath = "Assets/Resources/TSF_LightShaft.mat";
        private const string DustPath = "Assets/Resources/TSF_DustMote.mat";

        static TSF_CinematicAssets()
        {
            EditorApplication.delayCall += () => { if (AssetDatabase.LoadAssetAtPath<Material>(ShaftPath) == null || AssetDatabase.LoadAssetAtPath<Material>(DustPath) == null) Create(); };
        }

        [MenuItem("TSF/Look/Recreate Cinematic Assets")]
        public static void Create()
        {
            var shader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/Art/Shaders/TSF_LightShaft.shader");
            if (shader == null) { Debug.LogError("[TSF Look] Assets/Art/Shaders/TSF_LightShaft.shader missing."); return; }
            Directory.CreateDirectory("Assets/Resources");
            var m = AssetDatabase.LoadAssetAtPath<Material>(ShaftPath);
            bool isNew = m == null;
            if (isNew) m = new Material(shader); else m.shader = shader;
            m.name = "TSF_LightShaft";
            m.renderQueue = (int)RenderQueue.Transparent;
            m.SetColor("_BaseColor", new Color(0.2f, 0.16f, 0.1f, 1f));
            m.SetFloat("_SoftDistance", 0.8f);
            if (isNew) AssetDatabase.CreateAsset(m, ShaftPath); else EditorUtility.SetDirty(m);
            AssetDatabase.SaveAssets();
            Debug.Log("[TSF Look] light-shaft material ready: " + ShaftPath);

            // floating dust (TSF_CinematicLook loads it from Resources, so the build keeps the shader)
            var dustShader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/Art/Shaders/TSF_DustMote.shader");
            if (dustShader == null) { Debug.LogError("[TSF Look] Assets/Art/Shaders/TSF_DustMote.shader missing."); return; }
            var d = AssetDatabase.LoadAssetAtPath<Material>(DustPath);
            bool dNew = d == null;
            if (dNew) d = new Material(dustShader); else d.shader = dustShader;
            d.name = "TSF_DustMote";
            d.renderQueue = (int)RenderQueue.Transparent;
            d.SetColor("_BaseColor", new Color(0.35f, 0.31f, 0.25f, 1f));
            if (dNew) AssetDatabase.CreateAsset(d, DustPath); else EditorUtility.SetDirty(d);
            AssetDatabase.SaveAssets();
            Debug.Log("[TSF Look] dust material ready: " + DustPath);
        }
    }
}
