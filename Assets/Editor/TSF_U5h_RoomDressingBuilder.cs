using UnityEditor;
using UnityEngine;

namespace TSF.Editor
{
    /// <summary>
    /// U5h: furnishes rooms A, C, E (TSF_Rooms_ACE_Props.fbx) and adds clutter to B and D (TSF_Rooms_BD_Props.fbx), both (made in Blender in station coordinates). Uses the project's materials, gives every
    /// solid prop a box collider (so the player and the NavMesh respect them), and leaves papers, posters, rugs and
    /// wall boards without one. Called by the U3a builder before the NavMesh is baked.
    /// </summary>
    public static class TSF_U5h_RoomDressingBuilder
    {
        private static readonly string[] Models = { "Assets/Art/Models/Rooms/TSF_Rooms_ACE_Props.fbx", "Assets/Art/Models/Rooms/TSF_Rooms_BD_Props.fbx" };
        private const string MaterialFolder = "Assets/Art/Materials/";
        public static void AddToOpenScene()
        {
            foreach (string path in Models) AddModel(path);
        }

        private static void AddModel(string ModelPath)
        {
            string RootName = System.IO.Path.GetFileNameWithoutExtension(ModelPath);
            GameObject old = GameObject.Find(RootName);
            if (old != null) Object.DestroyImmediate(old);

            var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            if (model == null)
            {
                Debug.LogError("[TSF U5h] Props model not found: " + ModelPath + " (let Unity finish importing, then rebuild).");
                return;
            }

            var root = (GameObject)PrefabUtility.InstantiatePrefab(model);
            PrefabUtility.UnpackPrefabInstance(root, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            root.name = RootName;
            root.transform.position = Vector3.zero;

            // Line the props up with the station, using room A's floor as the reference.
            GameObject floorA = GameObject.Find("TSF_Int_Floor_A");
            Renderer fr = floorA != null ? floorA.GetComponent<Renderer>() : null;
            if (fr != null)
            {
                Vector3 expected = new Vector3(0.035f, 0.475f, -4.395f);      // Blender (-0.035, 4.395, 0.475) in Unity space
                Vector3 offset = fr.bounds.center - expected;
                if (offset.magnitude > 0.01f && offset.magnitude < 50f) root.transform.position += offset;
            }
            else Debug.LogWarning("[TSF U5h] TSF_Int_Floor_A not found: props placed at the model origin.");

            int solid = 0, flat = 0, missing = 0;
            foreach (MeshRenderer r in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (mats[i] == null) continue;
                    string n = mats[i].name;
                    int dot = n.IndexOf('.'); if (dot > 0) n = n.Substring(0, dot);
                    var m = AssetDatabase.LoadAssetAtPath<Material>(MaterialFolder + n + ".mat");
                    if (m != null) mats[i] = m; else missing++;
                }
                r.sharedMaterials = mats;
                GameObjectUtility.SetStaticEditorFlags(r.gameObject, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic);

                foreach (Collider c in r.GetComponents<Collider>()) Object.DestroyImmediate(c);
                if (r.gameObject.name.EndsWith("_NC")) { flat++; continue; }
                MeshFilter mf = r.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null) continue;
                var box = r.gameObject.AddComponent<BoxCollider>();
                box.center = mf.sharedMesh.bounds.center;
                box.size = mf.sharedMesh.bounds.size;
                solid++;
            }
            if (missing > 0) Debug.LogWarning("[TSF U5h] " + missing + " prop material slot(s) had no matching material in " + MaterialFolder);
            Debug.Log("[TSF U5h] " + RootName + ": " + solid + " solid props, " + flat + " decorations.");
        }
    }
}
