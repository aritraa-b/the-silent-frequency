using TSF.Gameplay;
using TSF.Listener;
using TSF.Player;
using TSF.Radio;
using UnityEditor;
using UnityEngine;

namespace TSF.Editor
{
    /// <summary>
    /// Chapter 2, step 3: the shared systems carried over from Chapter 1, reusing the same builders wherever they are
    /// scene-independent. The player becomes the full Chapter 1 player (Elias, hybrid camera, flashlight, footsteps,
    /// hiding, throwing, handheld detector); TSF_GameSystems gets the HUD, inventory, journal, voice-over, pause menu,
    /// game-over card and fonts; walk-in checkpoints mark the exchange. Chapter 2's own systems (rain, creatures,
    /// puzzles) arrive in later steps.
    /// </summary>
    public static class TSF_C2_SystemsBuilder
    {
        private const string Fonts = "Assets/Art/Fonts/";

        private static T GetOrAdd<T>(GameObject go) where T : Component
        {
            T c = go.GetComponent<T>();
            return c != null ? c : go.AddComponent<T>();
        }

        public static void AddToOpenScene()
        {
            var motor = Object.FindAnyObjectByType<TSF_PlayerMotor>();
            var look = motor != null ? motor.GetComponent<TSF_PlayerLook>() : null;
            if (motor == null || look == null || look.CameraTransform == null) { Debug.LogError("[TSF C2] Player not found: build the blockout first."); return; }

            // game systems
            GameObject systems = GameObject.Find("TSF_GameSystems");
            if (systems == null) systems = new GameObject("TSF_GameSystems");
            var hud = GetOrAdd<TSF_GameHud>(systems);
            GetOrAdd<TSF_Inventory>(systems);
            GetOrAdd<TSF_ClueLog>(systems);
            // the journal brings Chapter 1's radio receiver with it (a required component); Chapter 2 has no console, so no readout
            var receiver = systems.GetComponent<TSF_RadioReceiver>();
            if (receiver != null)
            {
                var so = new SerializedObject(receiver);
                so.FindProperty("showDebugReadout").boolValue = false;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
            GetOrAdd<TSF_GameOverScreen>(systems);
            var pause = GetOrAdd<TSF_PauseMenu>(systems);
            pause.Configure(null, 2);
            var fonts = GetOrAdd<TSF_UIFonts>(systems);
            fonts.Configure(AssetDatabase.LoadAssetAtPath<Font>(Fonts + "Anton-Regular.ttf"),
                AssetDatabase.LoadAssetAtPath<Font>(Fonts + "AnonymousPro-Regular.ttf"),
                AssetDatabase.LoadAssetAtPath<Font>(Fonts + "AnonymousPro-Bold.ttf"),
                AssetDatabase.LoadAssetAtPath<Font>(Fonts + "FiraSans-Regular.ttf"));
            EditorUtility.SetDirty(systems);

            // the same voice bank, subtitles and handheld voice as Chapter 1
            TSF_U5i_VoiceBuilder.AddToOpenScene();

            // the player: flashlight, Elias and the hybrid camera, footsteps, hiding / throwing / detector
            GetOrAdd<TSF_Flashlight>(look.CameraTransform.gameObject);
            TSF_H2_HybridCameraBuilder.AddToOpenScene();
            TSF_U5e_PlayerFeelBuilder.AddFootsteps(motor);
            TSF_F3a_FootstepsBuilder.AddToOpenScene();
            TSF_F2_StealthBuilder.AddPlayerParts();
            // Chapter 1's handheld Listener detector (Z key, hiss bars) does not belong in Chapter 2.
            foreach (var det in Object.FindObjectsByType<TSF.Gameplay.TSF_RadioDetector>(FindObjectsInactive.Include))
                Object.DestroyImmediate(det);

            // walk-in checkpoints: reaching the exchange, by the front door or through the back-lot fence
            int checkpoints = 0;
            foreach (string marker in new[] { "MARK_Ex_FrontDoor", "MARK_FenceClimb" })
            {
                GameObject m = GameObject.Find(marker);
                if (m == null) continue;
                var go = new GameObject("TSF_C2_Checkpoint_" + marker.Replace("MARK_", ""));
                go.transform.SetPositionAndRotation(m.transform.position, m.transform.rotation);
                var box = go.AddComponent<BoxCollider>();
                box.isTrigger = true; box.size = new Vector3(6f, 3f, 6f); box.center = new Vector3(0f, 1.5f, 0f);
                go.AddComponent<TSF_CheckpointTrigger>().Configure("The exchange", m.transform);
                checkpoints++;
            }

            hud.Objective = "Find a way into Harlow and reach the old telephone exchange.";
            EditorUtility.SetDirty(hud);
            Debug.Log("[TSF C2] Shared systems added: full player, HUD, journal, voice-over, pause menu, game-over card, " + checkpoints + " checkpoints.");
        }
    }
}
