using TSF.Listener;
using UnityEditor;
using UnityEngine;

namespace TSF.Editor
{
    /// <summary>
    /// Chapter 2, step 9 (polish): small scripted touches added at the end of the scene build.
    ///  - The first Drowned's introduction: lightning, a sting and Dispatch's warning (TSF_DrownedIntro).
    /// </summary>
    public static class TSF_C2_PolishBuilder
    {
        public static void AddToOpenScene()
        {
            var old = GameObject.Find("TSF_C2_Polish");
            if (old != null) Object.DestroyImmediate(old);
            var root = new GameObject("TSF_C2_Polish");

            var intro = new GameObject("TSF_C2_DrownedIntro");
            intro.transform.SetParent(root.transform, false);
            intro.AddComponent<TSF_DrownedIntro>().Configure(AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/Ch2/Drowned/TSF_SFX_DrownedSting.wav"));
            Debug.Log("[TSF C2] Polish: first-Drowned introduction in place.");
        }
    }
}
