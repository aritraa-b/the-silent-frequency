using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace TSF.Editor
{
    /// <summary>
    /// The main menu's backdrop once Chapter 1 is finished: a still of Harlow rendered from the built Chapter 2 scene
    /// (standing in the flood at the south end of Main Street, the relay mast against the evening sky), saved where
    /// the menu can load it at run time (Resources/TSF_MenuBackdrop_Ch2.png). The menu adds the slow drift, the rain
    /// and the lightning. Runs at the end of every Chapter 2 build, or from TSF > C2 > Capture Menu Backdrop.
    /// </summary>
    public static class TSF_C2_MenuBackdrop
    {
        private const string OutPath = "Assets/Resources/TSF_MenuBackdrop_Ch2.png";
        private const int W = 2560, H = 1440;

        [MenuItem("TSF/C2/Capture Menu Backdrop")]
        public static void Capture()
        {
            if (EditorApplication.isPlaying) { Debug.LogWarning("[TSF C2] Stop Play mode first."); return; }
            GameObject mast = GameObject.Find("MARK_MastTop");
            Vector3 eye = new Vector3(2.5f, 1.65f, 80f);                                  // knee-deep in the south flood, on Main Street
            Vector3 target = mast != null ? Vector3.Lerp(new Vector3(0f, 6f, 0f), mast.transform.position, 0.45f) : new Vector3(-8f, 9f, 0f);

            var camGo = new GameObject("TSF_MenuBackdropCam");
            var cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 52f; cam.nearClipPlane = 0.1f; cam.farClipPlane = 400f;
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = RenderSettings.fogColor;
            var data = cam.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true; data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            camGo.transform.position = eye; camGo.transform.LookAt(target);

            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
            try
            {
                cam.targetTexture = rt; cam.Render();
                RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply();
                Directory.CreateDirectory(Path.GetDirectoryName(OutPath));
                File.WriteAllBytes(OutPath, tex.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active = null; cam.targetTexture = null;
                Object.DestroyImmediate(tex); rt.Release(); Object.DestroyImmediate(rt); Object.DestroyImmediate(camGo);
            }
            AssetDatabase.ImportAsset(OutPath);
            if (AssetImporter.GetAtPath(OutPath) is TextureImporter ti)
            {
                ti.textureType = TextureImporterType.Default; ti.mipmapEnabled = false; ti.maxTextureSize = 4096;
                ti.textureCompression = TextureImporterCompression.CompressedHQ; ti.wrapMode = TextureWrapMode.Clamp;
                ti.SaveAndReimport();
            }
            Debug.Log("[TSF C2] Menu backdrop captured: " + OutPath);
        }

        /// <summary>Review stills of the basement stairs (Review/C2_Stairs_*.png), so the stairwell can be checked without playing.</summary>
        [MenuItem("TSF/C2/Capture Stair Review Shots")]
        public static void ReviewStairs()
        {
            if (TSF_C2_InteriorLightsBuilder.StairWidth <= 0f) { Debug.LogWarning("[TSF C2] Build the scene first (the stairs publish their position then)."); return; }
            Vector3 top = TSF_C2_InteriorLightsBuilder.StairTop, foot = TSF_C2_InteriorLightsBuilder.StairFoot, dir = TSF_C2_InteriorLightsBuilder.StairDir;
            Vector3 into = TSF_C2_InteriorLightsBuilder.StairInto != Vector3.zero ? TSF_C2_InteriorLightsBuilder.StairInto : Vector3.Cross(Vector3.up, dir);
            Vector3 mid = (top + foot) * 0.5f;
            Shot("C2_Stairs_1_from_basement.png", foot + into * 7f - dir * 2f + Vector3.up * 1.6f, mid);
            Shot("C2_Stairs_2_from_landing.png", foot + dir * 2.8f + Vector3.up * 1.6f, top);
            Shot("C2_Stairs_3_from_doorway.png", top - dir * 3f + Vector3.up * 1.7f, foot);
            Shot("C2_Stairs_4_overview.png", mid + into * 9f + Vector3.up * 5f - dir * 1f, mid - Vector3.up * 1f);
            if (TSF_C2_StairsUpBuilder.UpDir != Vector3.zero)
            {
                Vector3 ut = TSF_C2_StairsUpBuilder.UpTop, uf = TSF_C2_StairsUpBuilder.UpFoot, ud = TSF_C2_StairsUpBuilder.UpDir;
                Vector3 ux = Vector3.Cross(Vector3.up, ud), um = (ut + uf) * 0.5f;
                Shot("C2_Up_1_from_endwall.png", uf + ud * 4.4f + Vector3.up * 1.6f, ut);
                Shot("C2_Up_2_side.png", um + ux * 3f + Vector3.up * 0.3f - ud * 0.5f, um + Vector3.down * 0.5f);
                Shot("C2_Up_3_from_top.png", ut - ud * 2.5f + Vector3.up * 1.7f, uf);
                Shot("C2_Up_4_well_from_above.png", um + ux * 2.6f + Vector3.up * 3.9f, um);
            }
            GameObject tt = GameObject.Find("DishTurntable"), lat = GameObject.Find("MastLattice"), hatch = GameObject.Find("RoofHatch");
            if (tt != null && lat != null)
            {
                Bounds mb = lat.GetComponent<Renderer>().bounds;
                Vector3 baseC = new Vector3(mb.center.x, mb.min.y, mb.center.z);
                Shot("C2_Mast_1_from_roof.png", baseC + new Vector3(9f, 1.7f, -7f), baseC + Vector3.up * 9f);
                Shot("C2_Mast_2_ladder.png", baseC + new Vector3(3.2f, 1.7f, 0.5f), baseC + new Vector3(0.6f, 5f, 0f));
                Shot("C2_Mast_3_dish.png", tt.transform.position + new Vector3(4.5f, 3.4f, 4.5f), tt.transform.position + Vector3.up * 3f);
            }
            if (hatch != null)
            {
                Bounds hb = hatch.GetComponent<Renderer>().bounds;
                Shot("C2_Mast_4_roof_ladder.png", new Vector3(hb.center.x, hb.min.y - 3.0f, hb.center.z + 3.2f), new Vector3(hb.center.x, hb.min.y - 1.5f, hb.center.z - 0.3f));
            }
            Debug.Log("[TSF C2] Stair review shots saved in Review/.");
        }

        private static void Shot(string file, Vector3 eye, Vector3 target)
        {
            const int w = 1280, h = 720;
            var camGo = new GameObject("TSF_ReviewCam");
            var cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 70f; cam.nearClipPlane = 0.05f; cam.farClipPlane = 200f;
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Color.black;
            cam.GetUniversalAdditionalCameraData().renderPostProcessing = true;
            camGo.transform.position = eye; camGo.transform.LookAt(target);
            var lamp = new GameObject("TSF_ReviewLamp").AddComponent<Light>();
            lamp.type = LightType.Point; lamp.range = 14f; lamp.intensity = 2.5f; lamp.color = new Color(1f, 0.95f, 0.88f);
            lamp.transform.position = eye + Vector3.up * 0.5f;
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 2 };
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            try
            {
                cam.targetTexture = rt; cam.Render();
                RenderTexture.active = rt; tex.ReadPixels(new Rect(0, 0, w, h), 0, 0); tex.Apply();
                string dirOut = Path.Combine(Directory.GetCurrentDirectory(), "Review");
                Directory.CreateDirectory(dirOut);
                File.WriteAllBytes(Path.Combine(dirOut, file), tex.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active = null; cam.targetTexture = null;
                Object.DestroyImmediate(tex); rt.Release(); Object.DestroyImmediate(rt);
                Object.DestroyImmediate(camGo); Object.DestroyImmediate(lamp.gameObject);
            }
        }
    }
}
