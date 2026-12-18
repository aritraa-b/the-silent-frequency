using TSF.Gameplay;
using TSF.Interaction;
using UnityEditor;
using UnityEngine;

namespace TSF.Editor
{
    /// <summary>
    /// Chapter 2, step 7: the story. The story director on TSF_GameSystems (title card, Dispatch's lines, the twist,
    /// the run to the truck, the outro and the Chapter 3 card), Marsh's site log by the patch panel, Okafor's notebook by
    /// the basement beacon, and Lin's last tape by the top-floor beacon. The voice lines live in Assets/Audio/Voice and
    /// TSF_VoiceLines.json (the voice bank is rebuilt by the systems step).
    /// </summary>
    public static class TSF_C2_StoryBuilder
    {
        private const string MarshTitle = "Marsh: site log, Relay Twelve";
        private const string MarshBody =
            "Day 1. Exchange is dry above the ground floor. Relay dead, panel intact. Dispatch says hold.\n\n" +
            "Day 2. The panel was rewired overnight. Every link. Okafor swears it wasn't him.\n\n" +
            "Day 3. Voices in the static. Lin says it's Dispatch. I rang County on the old landline. County says nobody has called us since we got here.\n\n" +
            "Day 4. Whatever is talking wants this relay pointed north. It wants it badly.\n\n" +
            "Day 5. I split the route onto three beacon cards and hid them, so no one can patch it alone. Not even us.\n\n" +
            "If you are reading this and a voice is telling you what to do: don't finish the job.";
        private const string OkaforTitle = "Okafor: notebook (water-stained)";
        private const string OkaforBody =
            "They come when the rain stops. Every lull the street fills up with them. Harlow's own people, the ones the flood took in '98. They can't see. They listen.\n\n" +
            "Downpour: walk. Thunder: run. Quiet: don't breathe.\n\n" +
            "Something is down here in the water with me. It doesn't hear. It feels the floor. Stand still and it loses you.\n\n" +
            "Leaving card three on the crate. Marsh wants them kept apart. I'm not sure we should have made them at all.";

        public static void AddToOpenScene()
        {
            var old = GameObject.Find("TSF_C2_Story");
            if (old != null) Object.DestroyImmediate(old);
            var root = new GameObject("TSF_C2_Story");
            Material paper = Mat("TSF_C2_Paper", new Color(0.78f, 0.74f, 0.64f), 0.1f);
            Material crate = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Ch2/Puzzles/TSF_C2_Crate.mat");
            Material plastic = Mat("TSF_C2_Cassette", new Color(0.08f, 0.08f, 0.09f), 0.5f);

            // Marsh's log beside the patch panel, Okafor's notebook by beacon 3, Lin's tape by beacon 2
            GameObject panel = GameObject.Find("TSF_C2_PatchPanel");
            if (panel != null)
            {
                Vector3 p = panel.transform.position + panel.transform.forward * 0.9f + panel.transform.right * 1.3f;
                Note(root.transform, "TSF_C2_MarshLog", Floor(p), MarshTitle, MarshBody, "Read Marsh's log", paper, crate);
            }
            GameObject b3 = GameObject.Find("TSF_C2_Beacon_3");
            if (b3 != null) Note(root.transform, "TSF_C2_OkaforNotebook", b3.transform.position + b3.transform.right * 1.0f, OkaforTitle, OkaforBody, "Read Okafor's notebook", paper, crate, 1.0f);
            GameObject b2 = GameObject.Find("TSF_C2_Beacon_2");
            if (b2 != null) Tape(root.transform, b2.transform.position + b2.transform.right * 1.0f, plastic, paper, crate);

            // the director
            GameObject systems = GameObject.Find("TSF_GameSystems");
            GameObject truck = GameObject.Find("MARK_Truck"), mastTop = GameObject.Find("MARK_MastTop"), church = GameObject.Find("MARK_Church");
            if (systems != null)
            {
                var story = systems.GetComponent<TSF_C2_Story>();
                if (story == null) story = systems.AddComponent<TSF_C2_Story>();
                Transform eye = null, target = null;
                if (mastTop != null && church != null)
                {
                    eye = new GameObject("OutroEye").transform; eye.SetParent(root.transform, false);
                    Vector3 north = church.transform.position - mastTop.transform.position; north.y = 0f; north.Normalize();
                    eye.position = mastTop.transform.position - north * 12f + Vector3.up * 6f;
                    target = new GameObject("OutroTarget").transform; target.SetParent(root.transform, false);
                    target.position = church.transform.position + north * 200f;
                }
                story.Configure(truck != null ? truck.transform : null, eye, target);
                {
                    const string lampPath = "Assets/Art/Ch2/TSF_C2_RelayLamp.mat";
                    var lamp = AssetDatabase.LoadAssetAtPath<Material>(lampPath);
                    if (lamp == null) { lamp = new Material(Shader.Find("Universal Render Pipeline/Unlit")); AssetDatabase.CreateAsset(lamp, lampPath); }
                    lamp.SetColor("_BaseColor", new Color(1f, 0.12f, 0.08f));
                    EditorUtility.SetDirty(lamp);
                    story.ConfigureLamp(lamp);
                }
                EditorUtility.SetDirty(story);
            }
            Debug.Log("[TSF C2] Story (7): director, Marsh's log, Okafor's notebook, Lin's tape.");
        }

        private static Vector3 Floor(Vector3 p)
        {
            Physics.SyncTransforms();
            return Physics.Raycast(p + Vector3.up * 0.5f, Vector3.down, out RaycastHit h, 3f, ~0, QueryTriggerInteraction.Ignore) ? h.point : p;
        }

        private static GameObject Crate(Transform parent, string name, Vector3 floor, float height, Material crate)
        {
            var holder = new GameObject(name);
            holder.transform.SetParent(parent, false);
            holder.transform.SetPositionAndRotation(floor, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
            var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = "Crate"; box.transform.SetParent(holder.transform, false);
            box.transform.localPosition = new Vector3(0f, height * 0.5f, 0f);
            box.transform.localScale = new Vector3(0.6f, height, 0.5f);
            if (crate != null) box.GetComponent<MeshRenderer>().sharedMaterial = crate;
            return holder;
        }

        private static void Note(Transform parent, string name, Vector3 at, string title, string body, string prompt, Material paper, Material crate, float crateH = 0.75f)
        {
            GameObject holder = Crate(parent, name, Floor(at), crateH, crate);
            var item = new GameObject("Note");
            item.transform.SetParent(holder.transform, false);
            item.transform.localPosition = new Vector3(0f, crateH + 0.02f, 0f);
            item.transform.localRotation = Quaternion.Euler(0f, 15f, 0f);
            int layer = LayerMask.NameToLayer("Interactable");
            if (layer >= 0) item.layer = layer;
            var col = item.AddComponent<BoxCollider>(); col.size = new Vector3(0.45f, 0.25f, 0.4f); col.center = new Vector3(0f, 0.08f, 0f);
            var page = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Object.DestroyImmediate(page.GetComponent<Collider>());
            page.name = "Pages"; page.layer = item.layer; page.transform.SetParent(item.transform, false);
            page.transform.localScale = new Vector3(0.22f, 0.025f, 0.3f);
            page.GetComponent<MeshRenderer>().sharedMaterial = paper;
            var note = item.AddComponent<TSF_ReadableNote>();
            note.ConfigureNote(title, body, prompt);
            EditorUtility.SetDirty(note);
        }

        private static void Tape(Transform parent, Vector3 at, Material plastic, Material label, Material crate)
        {
            GameObject holder = Crate(parent, "TSF_C2_LinTape", Floor(at), 0.75f, crate);
            var item = new GameObject("Tape");
            item.transform.SetParent(holder.transform, false);
            item.transform.localPosition = new Vector3(0f, 0.77f, 0f);
            int layer = LayerMask.NameToLayer("Interactable");
            if (layer >= 0) item.layer = layer;
            var col = item.AddComponent<BoxCollider>(); col.size = new Vector3(0.4f, 0.25f, 0.35f); col.center = new Vector3(0f, 0.06f, 0f);
            var shell = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Object.DestroyImmediate(shell.GetComponent<Collider>());
            shell.name = "Cassette"; shell.layer = item.layer; shell.transform.SetParent(item.transform, false);
            shell.transform.localScale = new Vector3(0.1f, 0.016f, 0.064f); shell.transform.localPosition = new Vector3(0f, 0.008f, 0f);
            shell.GetComponent<MeshRenderer>().sharedMaterial = plastic;
            var lbl = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Object.DestroyImmediate(lbl.GetComponent<Collider>());
            lbl.name = "Label"; lbl.layer = item.layer; lbl.transform.SetParent(item.transform, false);
            lbl.transform.localScale = new Vector3(0.08f, 0.017f, 0.03f); lbl.transform.localPosition = new Vector3(0f, 0.009f, 0.008f);
            lbl.GetComponent<MeshRenderer>().sharedMaterial = label;
            var tape = item.AddComponent<TSF_CrewTape>();
            tape.Configure("c2_lin", "Lin's last tape",
                "Lin, Sector Four: Marsh is gone, Okafor never came up from the basement. The voice kept telling her to turn the dish north; Marsh said never. She climbed the mast to cut the feed, and something on the roof across the street came closer every time she looked away.",
                new[] { "lin_1", "lin_2", "lin_3", "lin_4" });
            tape.ConfigureSound(true, TSF.Audio.TSF_SoundCategory.Object, 0.1f, 2f);
            EditorUtility.SetDirty(tape);
        }

        private static Material Mat(string name, Color c, float smooth)
        {
            string folder = "Assets/Art/Ch2/Puzzles";
            if (!AssetDatabase.IsValidFolder(folder)) AssetDatabase.CreateFolder("Assets/Art/Ch2", "Puzzles");
            string path = folder + "/" + name + ".mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null) { mat = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(mat, path); }
            mat.SetColor("_BaseColor", c); mat.SetFloat("_Smoothness", smooth);
            EditorUtility.SetDirty(mat);
            return mat;
        }
    }
}
