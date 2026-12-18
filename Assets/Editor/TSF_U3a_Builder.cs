using System.IO;
using TSF.Audio;
using TSF.Gameplay;
using TSF.Interaction;
using TSF.Radio;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TSF.Editor
{
    /// <summary>
    /// Creates Assets/Scenes/TSF_U3a_RadioTest.unity as a copy of TSF_U6d_PlayTest.unity with
    /// a TSF_RadioReceiver, TSF_RadioAudio, TSF_TransmissionPlayer and TSF_ClueLog on the radio console, wired to its three dials and
    /// power switch, plus an AudioListener on the player camera (none existed before).
    /// The fine and volume dials start at 18 (centred / about half); the coarse dial at 0.
    /// The source scene is never saved.
    /// </summary>
    public static class TSF_U3a_Builder
    {
        private const string SourceScenePath = "Assets/Scenes/TSF_U6d_PlayTest.unity";
        private const string TargetScenePath = "Assets/Scenes/TSF_U3a_RadioTest.unity";

        [MenuItem("TSF/U3a/Build TSF_U3a_RadioTest Scene")]
        public static void RunBuild()
        {
            if (!File.Exists(SourceScenePath))
            {
                Debug.LogError("[TSF U3a] Missing source scene: " + SourceScenePath);
                return;
            }

            if (File.Exists(TargetScenePath) &&
                !EditorUtility.DisplayDialog("TSF U3a", TargetScenePath + " already exists. Rebuild it from the U6d scene?", "Rebuild", "Cancel"))
            {
                return;
            }

            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            Scene scene = EditorSceneManager.OpenScene(SourceScenePath, OpenSceneMode.Single);

            GameObject console = Require("TSF_Prop_RadioConsole");
            var coarse = RequireComp<TSF_Dial>("TSF_Prop_RadioConsole_Dial_1");
            var fine = RequireComp<TSF_Dial>("TSF_Prop_RadioConsole_Dial_2");
            var volume = RequireComp<TSF_Dial>("TSF_Prop_RadioConsole_Dial_3");
            var power = RequireComp<TSF_ToggleSwitch>("TSF_Prop_RadioConsole_PowerSwitch");
            if (console == null || coarse == null || fine == null || volume == null || power == null) return;

            SetInitialValue(coarse, 0);
            SetInitialValue(fine, 18);
            SetInitialValue(volume, 18);

            var receiver = console.GetComponent<TSF_RadioReceiver>();
            if (receiver == null) receiver = console.AddComponent<TSF_RadioReceiver>();
            receiver.Configure(coarse, fine, volume, power);
            EditorUtility.SetDirty(receiver);

            // Sound: the radio's speaker on the console...
            var radioAudio = console.GetComponent<TSF_RadioAudio>();
            if (radioAudio == null) radioAudio = console.AddComponent<TSF_RadioAudio>();
            EditorUtility.SetDirty(radioAudio);

            // ...and the player's ears. No prefab or scene in the project had an AudioListener.
            GameObject playerCamera = GameObject.Find("PlayerCamera");
            if (playerCamera == null)
            {
                Debug.LogError("[TSF U3a] Object not found in scene: PlayerCamera (no audio listener added)");
            }
            else if (playerCamera.GetComponent<AudioListener>() == null)
            {
                playerCamera.AddComponent<AudioListener>();
            }

            // Transmissions: three editable data assets (created once, your later edits are kept).
            TSF_TransmissionSet set = EnsureTransmissionAssets();
            receiver.SetTransmissions(set);
            EditorUtility.SetDirty(receiver);

            var player = console.GetComponent<TSF_TransmissionPlayer>();
            if (player == null) player = console.AddComponent<TSF_TransmissionPlayer>();
            var clueLog = console.GetComponent<TSF_ClueLog>();
            if (clueLog == null) clueLog = console.AddComponent<TSF_ClueLog>();
            EditorUtility.SetDirty(player);
            EditorUtility.SetDirty(clueLog);

            // Gameplay: the power puzzle, objective HUD, fuse pickup and flashlight.
            WireGameplay(receiver);

            // The Listener: NavMesh, body, brain and game-over card.
            TSF_U5i_VoiceBuilder.AddToOpenScene();          // radio voice-over
            TSF_U5h_RoomDressingBuilder.AddToOpenScene();   // furniture first, so the NavMesh bake sees it
            TSF_U7a_EnvironmentBuilder.AddToOpenScene();    // restyled forest (trunk colliders join the NavMesh bake)
            TSF_R2_TerrainBuilder.AddToOpenScene();          // realistic terrain (replaces the ground mesh, paths and low-poly grass)
            TSF_R3_VegetationBuilder.AddToOpenScene();      // realistic trees, snags, shrubs, rocks + forest floor dressing
            TSF_U7c_StationBuilder.AddToOpenScene();        // station cabin restyle (visual only)
            TSF_U7d_PropsBuilder.AddToOpenScene();          // tower, signs, lamps, fences, generator restyle
            TSF_U7e_LightingBuilder.ApplyToOpenSceneNoSave(); // moonlit night mood (sky, fog, post-processing)
            TSF_U7b_EscapeBuilder.AddTruck();               // the truck at the bottom of the road (a NavMesh obstacle)
            TSF_R4_ExteriorBuilder.AddToOpenScene();        // realistic surfaces on the cabin, props, tower and truck
            TSF_R4_ExteriorBuilder.ResurfaceInterior();     // R5a: realistic floors, walls, ceilings, doors and furniture surfaces
            TSF_U5a_ListenerBuilder.AddToOpenScene();
            TSF_U7b_EscapeBuilder.WireEscape();             // escape run + closing cinematic (needs the Listener)
            TSF_U5e_PlayerFeelBuilder.AddToOpenScene();
            TSF_U5j_OpeningBuilder.AddToOpenScene();         // walk-in from the road
            TSF_F1_MenuBuilder.AddToOpenScene(1);            // main menu, pause menu, settings, chapter card
            TSF_F2_StealthBuilder.AddToOpenScene();          // hiding, throwables, radio detector
            TSF_R5_FurnitureBuilder.AddToOpenScene();         // R5b: realistic furniture, radio gear, breaker panel, fuse box (last: earlier steps measure the old props)
            TSF_R6_LightingBuilder.AddToOpenScene(true);    // R6: reflection probes (baked, power off), soft lamp shadows, room bulbs
            TSF_H2_HybridCameraBuilder.AddToOpenScene();    // H2: Elias under the player + hybrid camera (V toggles)
            TSF_F3a_FootstepsBuilder.AddToOpenScene();      // F3a: surface footsteps (porch, forest floor, gravel)
            TSF_F3b_AmbienceBuilder.AddToOpenScene();       // F3b: wind, placed night sounds, the station settling
            TSF_F3c_TensionBuilder.AddToOpenScene();        // F3c: Listener-driven tension music
            TSF_A2_NoPowerBuilder.AddToOpenScene();         // Act 2: dry generator, fuel can, the Listener wakes to the roar
            TSF_A3_TapesBuilder.AddToOpenScene();           // Act 3: the relief crew's three tapes
            TSF_L1_ListenerSwapBuilder.AddToOpenScene();    // L1: the Listener's realistic body (Mixamo Parasite)

            EditorSceneManager.MarkSceneDirty(scene);
            bool saved = EditorSceneManager.SaveScene(scene, TargetScenePath);
            AssetDatabase.Refresh();

            Debug.Log(saved
                ? "[TSF U3a] Built " + TargetScenePath + ". The source scene " + SourceScenePath + " was not modified."
                : "[TSF U3a] FAILED to save " + TargetScenePath);
        }

        private static GameObject Require(string name)
        {
            GameObject go = GameObject.Find(name);
            if (go == null) Debug.LogError("[TSF U3a] Object not found in scene: " + name);
            return go;
        }

        private static T RequireComp<T>(string name) where T : Component
        {
            GameObject go = Require(name);
            if (go == null) return null;
            var c = go.GetComponent<T>();
            if (c == null) Debug.LogError("[TSF U3a] " + name + " has no " + typeof(T).Name);
            return c;
        }

        private static T GetOrAdd<T>(GameObject go) where T : Component
        {
            T existing = go.GetComponent<T>();
            return existing != null ? existing : go.AddComponent<T>();
        }

        /// <summary>
        /// Power puzzle: the station starts without power (interior lights dark, console dead). A spare
        /// fuse lies in the operator office; the fuse box is in the storage room; the breaker schedule
        /// note gives the lever pattern. Also adds the objective HUD and a flashlight (F).
        /// </summary>
        private static void WireGameplay(TSF_RadioReceiver receiver)
        {
            GameObject systems = GameObject.Find("TSF_GameSystems");
            if (systems == null) systems = new GameObject("TSF_GameSystems");
            TSF_GameHud hud = GetOrAdd<TSF_GameHud>(systems);
            TSF_Inventory inventory = GetOrAdd<TSF_Inventory>(systems);
            TSF_PowerGrid grid = GetOrAdd<TSF_PowerGrid>(systems);

            GameObject panel = GameObject.Find("TSF_Prop_BreakerPanel");
            TSF_BreakerBank bank = panel != null ? panel.GetComponent<TSF_BreakerBank>() : null;
            if (bank == null)
            {
                Debug.LogError("[TSF U4a] TSF_BreakerBank not found on TSF_Prop_BreakerPanel");
                return;
            }

            // Everything that lights the inside of the station: the lamps AND the warm window glow.
            string[] lightNames =
            {
                "TSF_Light_RoomA_Ceiling", "TSF_Light_RoomB_DeskLamp",
                "TSF_Light_RoomB_MeterLamps", "TSF_Light_RoomD_HangingLamp",
                "TSF_Light_RoomB_Spill_WinE2", "TSF_Light_RoomB_Spill_WinRear",
                "TSF_Light_RoomD_Spill_WinFR", "TSF_Light_RoomD_Spill_WinE1",
            };
            var lights = new System.Collections.Generic.List<Light>();
            foreach (string lightName in lightNames)
            {
                GameObject go = GameObject.Find(lightName);
                Light l = go != null ? go.GetComponent<Light>() : null;
                if (l == null) Debug.LogError("[TSF U4a] Light not found: " + lightName);
                else lights.Add(l);
            }

            grid.Configure(bank, receiver, hud, lights.ToArray());
            EditorUtility.SetDirty(grid);

            // Atmosphere: knows when the player is inside, darkens the dead station, and plays the night sound.
            TSF_StationInterior interior = GetOrAdd<TSF_StationInterior>(systems);
            TSF_InteriorAmbient ambient = GetOrAdd<TSF_InteriorAmbient>(systems);
            ambient.Configure(interior, grid);

            // The moon is halved outdoors (darker night) and, while the player is inside the dead station
            // (it leaks through the windows), cut to 5 percent, and the porch light (no shadows, so it shines through the walls) to 10 percent.
            var dimmed = new System.Collections.Generic.List<TSF_InteriorAmbient.DimmedLight>();
            GameObject moonGo = GameObject.Find("TSF_Light_Moon");
            GameObject porchGo = GameObject.Find("TSF_Light_Porch_Warm");
            Light moonLight = moonGo != null ? moonGo.GetComponent<Light>() : null;
            Light porchLight = porchGo != null ? porchGo.GetComponent<Light>() : null;
            if (moonLight != null) dimmed.Add(new TSF_InteriorAmbient.DimmedLight(moonLight, 0.05f, true, 0.5f));
            else Debug.LogError("[TSF U4a] Light not found: TSF_Light_Moon");
            if (porchLight != null) dimmed.Add(new TSF_InteriorAmbient.DimmedLight(porchLight, 0.10f, false));
            else Debug.LogError("[TSF U4a] Light not found: TSF_Light_Porch_Warm");
            ambient.SetDimmedLights(dimmed.ToArray());
            TSF_NightAmbience night = GetOrAdd<TSF_NightAmbience>(systems);
            AudioClip nightClip = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/TSF_NightAmbience.ogg");
            if (nightClip == null) Debug.LogError("[TSF U4a] Night sound not found: Assets/Audio/TSF_NightAmbience.ogg (let Unity finish importing it, then rebuild).");
            night.Configure(interior, nightClip);
            TSF_IntroNotes intro = GetOrAdd<TSF_IntroNotes>(systems);   // mission note, controls note, then the game starts
            EditorUtility.SetDirty(intro);

            // The ending: the console's rightmost button (SEND) opens a keypad; the right code makes the tower
            // answer; the escape zone is just south of the gate, where the player began.
            TSF_EndingSequence ending = GetOrAdd<TSF_EndingSequence>(systems);
            var clueLogInScene = UnityEngine.Object.FindAnyObjectByType<TSF_ClueLog>();
            if (clueLogInScene == null) Debug.LogError("[TSF U4b] TSF_ClueLog not found (the journal-complete objective will not appear).");
            ending.Configure(hud, clueLogInScene);
            EditorUtility.SetDirty(ending);

            GameObject sendButton = GameObject.Find("TSF_Prop_RadioConsole_Button_6");
            if (sendButton == null)
            {
                Debug.LogError("[TSF U4b] Object not found: TSF_Prop_RadioConsole_Button_6");
            }
            else
            {
                if (sendButton.GetComponent<TSF_PushButton>() == null) GetOrAdd<TSF_PushButton>(sendButton);
                TSF_TransmitterConsole sendConsole = GetOrAdd<TSF_TransmitterConsole>(sendButton);
                sendConsole.Configure(grid, hud, ending);
                EditorUtility.SetDirty(sendConsole);
            }
            EditorUtility.SetDirty(interior);
            EditorUtility.SetDirty(ambient);
            EditorUtility.SetDirty(night);

            // The maintenance schedule note gives the lever pattern.
            GameObject noteGo = GameObject.Find("TSF_Prop_PowerNote");
            TSF_ReadableNote note = noteGo != null ? noteGo.GetComponent<TSF_ReadableNote>() : null;
            if (note != null)
            {
                note.ConfigureNote(
                    "Breaker schedule (placeholder)",
                    "Levers are numbered left to right.\n\n   1  ON        2  OFF       3  ON\n   4  ON        5  OFF       6  ON\n\n" +
                    "Seat a spare fuse in the fuse box first. Spares are kept in the operator office.",
                    "Read Note");
                EditorUtility.SetDirty(note);
            }

            // The fuse box: replace the read-only note with a real fuse socket.
            GameObject fuseBox = GameObject.Find("TSF_Prop_FuseBox");
            if (fuseBox != null)
            {
                var oldNote = fuseBox.GetComponent<TSF_FuseBoxNote>();
                if (oldNote != null) UnityEngine.Object.DestroyImmediate(oldNote);
                var oldSimple = fuseBox.GetComponent<TSF_SimpleInteractable>();
                if (oldSimple != null) UnityEngine.Object.DestroyImmediate(oldSimple);

                TSF_FuseSocket socket = GetOrAdd<TSF_FuseSocket>(fuseBox);
                socket.ConfigureSound(true, TSF_SoundCategory.Object, 0.2f, 4f);
                socket.Configure(inventory, grid, hud);
                EditorUtility.SetDirty(socket);
            }

            // The spare fuse: a small glowing block on the operator office floor.
            GameObject pickup = GameObject.Find("TSF_Pickup_Fuse");
            if (pickup == null)
            {
                pickup = new GameObject("TSF_Pickup_Fuse");
                pickup.transform.position = new Vector3(4.2f, 0.49f, -5.0f);
                pickup.layer = LayerMask.NameToLayer("Interactable");

                var trigger = pickup.AddComponent<BoxCollider>();
                trigger.isTrigger = true;
                trigger.center = new Vector3(0f, 0.08f, 0f);
                trigger.size = new Vector3(0.5f, 0.3f, 0.5f);

                GameObject visual = GameObject.CreatePrimitive(PrimitiveType.Cube);
                visual.name = "FuseVisual";
                UnityEngine.Object.DestroyImmediate(visual.GetComponent<Collider>());
                visual.transform.SetParent(pickup.transform, false);
                visual.transform.localPosition = new Vector3(0f, 0.03f, 0f);
                visual.transform.localRotation = Quaternion.Euler(0f, 25f, 0f);
                visual.transform.localScale = new Vector3(0.12f, 0.04f, 0.05f);
                var mat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Materials/TSF_Mat_Warning_Red_Emissive.mat");
                if (mat != null) visual.GetComponent<MeshRenderer>().sharedMaterial = mat;
            }
            TSF_PickupItem item = GetOrAdd<TSF_PickupItem>(pickup);
            item.ConfigureSound(true, TSF_SoundCategory.Object, 0.1f, 2f);
            item.Configure(inventory, hud, "fuse", "Spare Fuse");
            EditorUtility.SetDirty(item);

            // Flashlight on the player camera (F).
            GameObject cam = GameObject.Find("PlayerCamera");
            if (cam != null) GetOrAdd<TSF_Flashlight>(cam);
        }

        private const string DataFolder = "Assets/Data/Transmissions";
        private const string SetPath = DataFolder + "/TransmissionSet_Station.asset";

        /// <summary>
        /// Creates the three placeholder transmissions and their set the first time only. If the set
        /// already exists it is reused untouched, so text you have edited in the Inspector is kept.
        /// </summary>
        private static TSF_TransmissionSet EnsureTransmissionAssets()
        {
            var existing = AssetDatabase.LoadAssetAtPath<TSF_TransmissionSet>(SetPath);
            if (existing != null) return existing;

            if (!AssetDatabase.IsValidFolder("Assets/Data")) AssetDatabase.CreateFolder("Assets", "Data");
            if (!AssetDatabase.IsValidFolder(DataFolder)) AssetDatabase.CreateFolder("Assets/Data", "Transmissions");

            TSF_Transmission a = CreateTransmission(
                "Transmission_A_StationLog", "signal_a", "Station log (placeholder)", 913,
                new[]
                {
                    new TSF_TransmissionLine("This is Operator Hale, Radio Station Nine. If anyone can hear this, do not call back.", 5f),
                    new TSF_TransmissionLine("It listens for us. Every footstep. Every switch. Every word we put on the air.", 5.5f),
                    new TSF_TransmissionLine("Keep the volume low and your voice lower. First part of the sequence: seven.", 5.5f),
                },
                "Hale warns that something listens for noise. First part of the transmitter sequence: 7.", "7");

            TSF_Transmission b = CreateTransmission(
                "Transmission_B_Maintenance", "signal_b", "Maintenance notice (placeholder)", 977,
                new[]
                {
                    new TSF_TransmissionLine("Maintenance notice for all staff. The generator feed now runs through the south store.", 5.5f),
                    new TSF_TransmissionLine("Throw the breakers in order before the console will hold power.", 5f),
                    new TSF_TransmissionLine("Second part of the transmitter sequence: three.", 4f),
                },
                "The generator feed runs through the south store, and the breakers must be thrown in order. Second part of the sequence: 3.", "3");

            TSF_Transmission c = CreateTransmission(
                "Transmission_C_LastTransmission", "signal_c", "The last transmission (placeholder)", 1042,
                new[]
                {
                    new TSF_TransmissionLine("Nine days since the last relief crew. The tower is still broadcasting. We did not switch it on.", 6f),
                    new TSF_TransmissionLine("If you restore the transmitter it will answer. Some signals should never be answered.", 5.5f),
                    new TSF_TransmissionLine("Final part of the sequence: nine. Do not stay.", 4f),
                },
                "The tower broadcasts by itself, and restoring the transmitter will make it answer. Final part of the sequence: 9.", "9");

            var set = ScriptableObject.CreateInstance<TSF_TransmissionSet>();
            set.Configure(new[] { a, b, c });
            AssetDatabase.CreateAsset(set, SetPath);
            AssetDatabase.SaveAssets();
            return set;
        }

        private static TSF_Transmission CreateTransmission(
            string assetName, string id, string title, int frequencyTenths,
            TSF_TransmissionLine[] lines, string clueSummary, string clueFragment)
        {
            var t = ScriptableObject.CreateInstance<TSF_Transmission>();
            t.Configure(id, title, frequencyTenths, lines, clueSummary, clueFragment);
            AssetDatabase.CreateAsset(t, DataFolder + "/" + assetName + ".asset");
            return t;
        }

        private static void SetInitialValue(TSF_Dial dial, int value)
        {
            var so = new SerializedObject(dial);
            so.FindProperty("initialValue").intValue = value;
            so.ApplyModifiedProperties();
        }
    }
}
