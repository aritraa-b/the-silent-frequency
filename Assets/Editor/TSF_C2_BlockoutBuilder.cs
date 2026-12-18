using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace TSF.Editor
{
    /// <summary>
    /// Chapter 2, step 2: a walkable greybox of Harlow. Creates Assets/Scenes/TSF_Ch2_Relay.unity with the Blender
    /// blockout (TSF_Ch2_Blockout.fbx), colliders on every solid piece, the player at SPAWN_Player facing up Main
    /// Street, and a dark rainy-night light so scale and sightlines read. The real art, rain and creatures come later;
    /// this scene is not in Build Settings yet, so the Chapter 1 build is untouched.
    /// </summary>
    public static class TSF_C2_BlockoutBuilder
    {
        private const string ModelPath = "Assets/Art/Ch2/Blockout/TSF_Ch2_Blockout.fbx";
        private const string PlayerPrefab = "Assets/Lighting/U6a/TSF_Player_U6a.prefab";   // the same configured player as Chapter 1
        private const string ScenePath = "Assets/Scenes/TSF_Ch2_Relay.unity";

        [MenuItem("TSF/C2/Build Chapter 2 Scene")]
        public static void Build()
        {
            if (EditorApplication.isPlaying) { Debug.LogWarning("[TSF C2] Stop Play mode first."); return; }
            if (File.Exists(ScenePath) && !Application.isBatchMode && !EditorUtility.DisplayDialog("TSF C2", ScenePath + " already exists. Rebuild it?", "Rebuild", "Cancel")) return;
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            // the model: plain static geometry, no cameras, lights or animation
            var mi = AssetImporter.GetAtPath(ModelPath) as ModelImporter;
            if (mi == null) { Debug.LogError("[TSF C2] Blockout model not found: " + ModelPath); return; }
            mi.importCameras = false; mi.importLights = false; mi.animationType = ModelImporterAnimationType.None;
            mi.globalScale = 1f; mi.useFileScale = true;
            mi.SaveAndReimport();
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var town = (GameObject)PrefabUtility.InstantiatePrefab(model);
            PrefabUtility.UnpackPrefabInstance(town, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            town.name = "TSF_Ch2_Harlow_Blockout";

            var water = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "TSF_C2_BlockoutWater" };
            water.SetColor("_BaseColor", new Color(0.03f, 0.07f, 0.09f)); water.SetFloat("_Smoothness", 0.95f);
            water.SetFloat("_Cull", 0f);   // both sides: the water reads from above and below whichever way the plane faces
            string waterPath = "Assets/Art/Ch2/Blockout/TSF_C2_BlockoutWater.mat";
            AssetDatabase.DeleteAsset(waterPath); AssetDatabase.CreateAsset(water, waterPath);

            int colliders = 0;
            Transform spawn = null, church = null, frontDoor = null, railBridge = null, fence = null;
            foreach (Transform t in town.GetComponentsInChildren<Transform>(true))
            {
                string n = t.name;
                if (n == "SPAWN_Player") spawn = t;
                if (n == "MARK_Church") church = t;
                if (n == "MARK_Ex_FrontDoor") frontDoor = t;
                if (n == "MARK_RailBridge") railBridge = t;
                if (n == "MARK_FenceClimb") fence = t;
                var mf = t.GetComponent<MeshFilter>();
                if (mf == null) continue;
                GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic);
                if (n.StartsWith("BLK_") || n.StartsWith("LADDER_") || n.StartsWith("EDGE_"))
                {
                    var mc = t.gameObject.AddComponent<MeshCollider>();
                    mc.sharedMesh = mf.sharedMesh; colliders++;
                }
                if (n.StartsWith("EDGE_")) t.GetComponent<MeshRenderer>().enabled = false;            // invisible town limits
                if (n.StartsWith("WATER_")) t.GetComponent<MeshRenderer>().sharedMaterial = water;
            }

            TSF_C2_BasementEntranceBuilder.CutGroundOverBasement();   // the ground slab capped the basement stairwell
            TSF_C2_BasementEntranceBuilder.MoveBackDoor();            // the back door opened onto the stairwell, 2 m up
            TSF_C2_BasementEntranceBuilder.CutFloorForStairs();       // a wider opening: the flight stands 5 m off the east wall
            TSF_C2_StairsUpBuilder.Build();                          // real stairs to the top floor, 5 m off the end wall

            // a dark rainy night (the real weather comes in step 4)
            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            // an overcast, rainy evening (Aritra's choice): flat grey-blue daylight under heavy cloud, haze down the streets
            RenderSettings.ambientSkyColor = new Color(0.4f, 0.39f, 0.4f);        // a little warmer: the sun is low behind the cloud
            RenderSettings.ambientEquatorColor = new Color(0.3f, 0.28f, 0.26f);
            RenderSettings.ambientGroundColor = new Color(0.12f, 0.11f, 0.1f);
            RenderSettings.fog = true; RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = 0.013f; RenderSettings.fogColor = new Color(0.47f, 0.46f, 0.45f);
            var moon = new GameObject("TSF_C2_Moon").AddComponent<Light>();
            moon.name = "TSF_C2_OvercastSun";
            moon.type = LightType.Directional; moon.color = new Color(1f, 0.84f, 0.66f); moon.intensity = 0.65f;    // low evening sun behind cloud
            moon.shadows = LightShadows.Soft; moon.shadowStrength = 0.55f; moon.transform.rotation = Quaternion.Euler(28f, -35f, 0f);
            // streetlights, rain and the night grade come from TSF_C2_WeatherBuilder (step 4)

            // the player at the truck, looking north up the road toward town
            var playerAsset = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefab);
            if (playerAsset != null && spawn != null)
            {
                var player = (GameObject)PrefabUtility.InstantiatePrefab(playerAsset);
                Vector3 look = church != null ? church.position - spawn.position : Vector3.forward; look.y = 0f;
                player.transform.SetPositionAndRotation(spawn.position + Vector3.up * 0.1f, Quaternion.LookRotation(look.normalized, Vector3.up));
                var cam = player.GetComponentInChildren<Camera>();
                if (cam != null)
                {
                    cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = RenderSettings.fogColor; cam.farClipPlane = 400f;
                    if (cam.GetComponent<AudioListener>() == null) cam.gameObject.AddComponent<AudioListener>();
                }
            }
            else Debug.LogError("[TSF C2] Player prefab or SPAWN_Player marker missing.");

            TSF_C2_SystemsBuilder.AddToOpenScene();      // step 3: the shared Chapter 1 systems
            TSF_C2_WeatherBuilder.AddToOpenScene();      // step 4: the rainy night
            TSF_C2_WaterBuilder.AddToOpenScene();        // real floodwater: drifting ripples, glossy and murky
            TSF_C2_PropsBuilder.AddToOpenScene();        // step 8b: real cars, streetlights, fences, dumpsters
            TSF_C2_BuildingsBuilder.AddToOpenScene();    // step 8d: real buildings on the shop blocks, a dead city beyond
            TSF_C2_CityBuilder.AddToOpenScene();         // the city beyond the town limits, and the invisible walls round the play area
            TSF_C2_TownDressBuilder.AddToOpenScene();    // church, diner, gas station, facades, rail bridge and track, road bridge
            TSF_C2_FoliageBuilder.AddToOpenScene();      // step 8c: grass and ivy taking the town back
            TSF_C2_DrownedBuilder.AddToOpenScene();      // step 5a: the Drowned in the flooded street
            TSF_C2_InteriorLightsBuilder.AddToOpenScene(); // warm bulbs (some flickering) inside the buildings
            TSF_C2_BasementEntranceBuilder.AddToOpenScene(); // a real doorway and stairwell down to the basement
            TSF_C2_CrawlerBuilder.AddToOpenScene();      // step 5b: the Crawler in the flooded basement
            TSF_C2_WatcherBuilder.AddToOpenScene();      // step 5c: the Watchers in the north of town
            TSF_C2_PuzzleBuilder.AddToOpenScene();       // step 6: the puzzles (direction finder, patch panel, mast)
            TSF_C2_StoryBuilder.AddToOpenScene();        // step 7: the story (Dispatch, crew logs, the twist, the outro)
            TSF_C2_FurnitureBuilder.AddToOpenScene();     // realistic furniture in the exchange and the hardware store
            TSF_C2_PolishBuilder.AddToOpenScene();        // step 9: scripted touches (the first Drowned's introduction)
            TSF_C2_WeatheringBuilder.AddToOpenScene();    // v1.2 polish: rain streaks, grime, moss and more ivy on the outside walls

            EditorSceneManager.SaveScene(scene, ScenePath);
            TSF_C2_MenuBackdrop.ReviewStairs();           // stills of the basement stairs in Review/ (for checking without playing)
            TSF_C2_MenuBackdrop.Capture();                // the title screen's Harlow backdrop (shown once Chapter 1 is finished)
            // Chapter 2 must be in the build, right after Chapter 1, or the menu's Continue can never reach it
            var list = new System.Collections.Generic.List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            if (!list.Exists(e => e.path == ScenePath))
            {
                list.Insert(Mathf.Min(1, list.Count), new EditorBuildSettingsScene(ScenePath, true));
                EditorBuildSettings.scenes = list.ToArray();
                Debug.Log("[TSF C2] Added " + ScenePath + " to the build (index " + list.FindIndex(e => e.path == ScenePath) + ").");
            }
            Debug.Log("[TSF C2] Blockout scene saved: " + ScenePath + " (" + colliders + " colliders). Press Play to walk it.");
        }
    }
}
