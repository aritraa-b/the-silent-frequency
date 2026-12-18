using System;
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using TSF.Gameplay;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

#if UNITY_EDITOR
using UnityEditor.SceneManagement;
#endif

namespace TSF.Tests.U4a.PlayMode
{
    /// <summary>The unpowered darkness and the looping night sound.</summary>
    public class TSF_U4b_AtmosphereTests
    {
                private const string RadioScenePath = "Assets/Scenes/TSF_U3a_RadioTest.unity";

        private readonly List<GameObject> _spawned = new List<GameObject>();
        private AmbientMode _savedMode;
        private Color _savedSky, _savedEquator, _savedGround, _savedFlat;

        [SetUp]
        public void SetUp()
        {
            _savedMode = RenderSettings.ambientMode;
            _savedSky = RenderSettings.ambientSkyColor;
            _savedEquator = RenderSettings.ambientEquatorColor;
            _savedGround = RenderSettings.ambientGroundColor;
            _savedFlat = RenderSettings.ambientLight;
        }

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject go in _spawned)
            {
                if (go != null) UnityEngine.Object.Destroy(go);
            }
            _spawned.Clear();

            RenderSettings.ambientMode = _savedMode;
            RenderSettings.ambientSkyColor = _savedSky;
            RenderSettings.ambientEquatorColor = _savedEquator;
            RenderSettings.ambientGroundColor = _savedGround;
            RenderSettings.ambientLight = _savedFlat;
        }

        private GameObject NewObject(string name)
        {
            var go = new GameObject(name);
            _spawned.Add(go);
            return go;
        }

        [Test]
        public void U4b_Moon_Is_Dimmed_Outdoors_Too()
        {
            RenderSettings.ambientMode = AmbientMode.Trilight;
            Light moon = NewObject("moon").AddComponent<Light>();
            moon.intensity = 1f;
            TSF_StationInterior interior = NewObject("interior").AddComponent<TSF_StationInterior>();
            Transform player = NewObject("player").transform;
            player.position = new Vector3(0f, 1f, 5f);
            interior.SetSubject(player);
            TSF_InteriorAmbient ambient = NewObject("ambient").AddComponent<TSF_InteriorAmbient>();
            ambient.Configure(interior, NewObject("grid").AddComponent<TSF_PowerGrid>());
            ambient.SetDimmedLights(new[] { new TSF_InteriorAmbient.DimmedLight(moon, 0.05f, true, 0.5f) });

            ambient.Evaluate(0.01f);
            ambient.Evaluate(10f);
            Assert.AreEqual(0.5f, moon.intensity, 1e-4f, "outdoors: half moon");

            player.position = new Vector3(0f, 1f, -6f);
            interior.Refresh();
            ambient.Evaluate(10f);
            Assert.AreEqual(0.05f, moon.intensity, 1e-4f, "inside, no power: almost none");
        }

        // ------------------------------------------------------------------ night sound (one looping recording)

        [Test]
        public void U4b_Night_Cutoff_Blends_From_Open_To_Muffled()
        {
            Assert.AreEqual(TSF_NightAmbience.OpenCutoffHz, TSF_NightAmbience.CutoffFor(0f, 600f), 1f);
            Assert.AreEqual(600f, TSF_NightAmbience.CutoffFor(1f, 600f), 0.5f);
            float mid = TSF_NightAmbience.CutoffFor(0.5f, 600f);
            Assert.Greater(mid, 600f);
            Assert.Less(mid, TSF_NightAmbience.OpenCutoffHz);
            Assert.AreEqual(600f, TSF_NightAmbience.CutoffFor(5f, 600f), 0.5f, "clamped");
        }

        [Test]
        public void U4b_Night_Targets_Depend_On_Being_Inside()
        {
            TSF_NightAmbience.ComputeTargets(false, 0.5f, 0.8f, out float level, out float muffle);
            Assert.AreEqual(0.5f, level, 1e-5f);
            Assert.AreEqual(0f, muffle, 1e-5f);

            TSF_NightAmbience.ComputeTargets(true, 0.5f, 0.8f, out level, out muffle);
            Assert.AreEqual(0.4f, level, 1e-5f);
            Assert.AreEqual(1f, muffle, 1e-5f);
        }

        // ------------------------------------------------------------------ where the player is

        [Test]
        public void U4b_Interior_Box_And_Subject_Tracking()
        {
            TSF_StationInterior interior = NewObject("interior").AddComponent<TSF_StationInterior>();
            Assert.IsTrue(interior.Contains(new Vector3(0f, 1f, -6f)), "room centre");
            Assert.IsFalse(interior.Contains(new Vector3(0f, 1f, 0f)), "the yard in front");
            Assert.IsFalse(interior.Contains(new Vector3(7f, 1f, -6f)), "beside the building");
            Assert.IsFalse(interior.Contains(new Vector3(0f, 5f, -6f)), "above the roof line");
            Assert.IsFalse(interior.Contains(new Vector3(0f, 1f, -11f)), "behind the building");

            Transform player = NewObject("player").transform;
            player.position = new Vector3(0f, 1f, -6f);
            interior.SetSubject(player);
            Assert.IsTrue(interior.IsInside);

            player.position = new Vector3(0f, 1f, 5f);
            interior.Refresh();
            Assert.IsFalse(interior.IsInside);
        }

        // ------------------------------------------------------------------ the dark

        [Test]
        public void U4b_Ambient_Target_Scale_Rules()
        {
            Assert.AreEqual(0.2f, TSF_InteriorAmbient.TargetScale(true, false, 0.2f, 0.5f), 1e-5f, "inside, no power: darkest");
            Assert.AreEqual(0.5f, TSF_InteriorAmbient.TargetScale(true, true, 0.2f, 0.5f), 1e-5f, "inside, powered");
            Assert.AreEqual(0.5f, TSF_InteriorAmbient.TargetScale(false, false, 0.2f, 0.5f), 1e-5f, "outside, no power");
            Assert.AreEqual(0.5f, TSF_InteriorAmbient.TargetScale(false, true, 0.2f, 0.5f), 1e-5f, "outside, powered");
        }

        [Test]
        public void U4b_Ambient_Darkens_Inside_Until_Power_Returns_And_Restores_On_Disable()
        {
            RenderSettings.ambientMode = AmbientMode.Trilight;
            var sky = new Color(0.5f, 0.5f, 0.6f, 1f);
            var equator = new Color(0.4f, 0.4f, 0.5f, 1f);
            var ground = new Color(0.2f, 0.2f, 0.3f, 1f);
            RenderSettings.ambientSkyColor = sky;
            RenderSettings.ambientEquatorColor = equator;
            RenderSettings.ambientGroundColor = ground;

            TSF_StationInterior interior = NewObject("interior").AddComponent<TSF_StationInterior>();
            Transform player = NewObject("player").transform;
            player.position = new Vector3(0f, 1f, -6f);
            interior.SetSubject(player);

            TSF_PowerGrid grid = NewObject("grid").AddComponent<TSF_PowerGrid>();
            TSF_InteriorAmbient ambient = NewObject("ambient").AddComponent<TSF_InteriorAmbient>();
            ambient.Configure(interior, grid);
            float dark = ambient.UnpoweredScale;
            float night = ambient.OutdoorScale;
            Assert.Less(night, 1f, "the outdoor night is darkened too");
            Assert.Less(dark, night, "and the dead station is darker than outdoors");
            Assert.LessOrEqual(dark, 0.25f, "the dead station is very dark: ambient colour at 25 percent or less");

            ambient.Evaluate(10f);                                   // inside, no power
            Assert.AreEqual(dark, ambient.CurrentScale, 1e-4f);
            Assert.AreEqual(sky.r * dark, RenderSettings.ambientSkyColor.r, 1e-4f);
            Assert.AreEqual(equator.g * dark, RenderSettings.ambientEquatorColor.g, 1e-4f);
            Assert.AreEqual(ground.b * dark, RenderSettings.ambientGroundColor.b, 1e-4f);

            player.position = new Vector3(0f, 1f, 5f);               // walk outside
            interior.Refresh();
            ambient.Evaluate(10f);
            Assert.AreEqual(night, ambient.CurrentScale, 1e-4f);
            Assert.AreEqual(sky.r * night, RenderSettings.ambientSkyColor.r, 1e-4f);

            player.position = new Vector3(0f, 1f, -6f);              // back inside
            interior.Refresh();
            ambient.Evaluate(10f);
            Assert.AreEqual(dark, ambient.CurrentScale, 1e-4f);

            grid.RestorePowerNow();                                  // power returns
            ambient.Evaluate(10f);
            Assert.AreEqual(night, ambient.CurrentScale, 1e-4f);
            Assert.AreEqual(sky.r * night, RenderSettings.ambientSkyColor.r, 1e-4f);

            ambient.Evaluate(0.1f);
            player.position = new Vector3(0f, 1f, 5f);
            interior.Refresh();
            ambient.enabled = false;                                 // disabling restores the originals
            Assert.AreEqual(sky.r, RenderSettings.ambientSkyColor.r, 1e-4f);
            Assert.AreEqual(ground.b, RenderSettings.ambientGroundColor.b, 1e-4f);
        }

        [Test]
        public void U4b_Ambient_Eases_Rather_Than_Jumping()
        {
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.5f, 0.5f, 0.5f, 1f);

            TSF_StationInterior interior = NewObject("interior").AddComponent<TSF_StationInterior>();
            Transform player = NewObject("player").transform;
            player.position = new Vector3(0f, 1f, -6f);
            interior.SetSubject(player);
            TSF_InteriorAmbient ambient = NewObject("ambient").AddComponent<TSF_InteriorAmbient>();
            ambient.Configure(interior, NewObject("grid").AddComponent<TSF_PowerGrid>());

            ambient.Evaluate(0.2f);
            Assert.Less(ambient.CurrentScale, ambient.OutdoorScale);
            Assert.Greater(ambient.CurrentScale, ambient.UnpoweredScale, "after 0.2 s it is only part of the way down");
        }

        [Test]
        public void U4b_Moon_And_Porch_Light_Are_Dimmed_Inside_The_Dead_Station()
        {
            RenderSettings.ambientMode = AmbientMode.Trilight;

            Light moon = NewObject("moon").AddComponent<Light>();
            moon.intensity = 3f;
            Light porch = NewObject("porch").AddComponent<Light>();
            porch.intensity = 2f;

            TSF_StationInterior interior = NewObject("interior").AddComponent<TSF_StationInterior>();
            Transform player = NewObject("player").transform;
            player.position = new Vector3(0f, 1f, 5f);              // start outside
            interior.SetSubject(player);
            TSF_PowerGrid grid = NewObject("grid").AddComponent<TSF_PowerGrid>();

            TSF_InteriorAmbient ambient = NewObject("ambient").AddComponent<TSF_InteriorAmbient>();
            ambient.Configure(interior, grid);
            ambient.SetDimmedLights(new[]
            {
                new TSF_InteriorAmbient.DimmedLight(moon, 0.05f, true),     // only while unpowered
                new TSF_InteriorAmbient.DimmedLight(porch, 0.1f, false),   // whenever inside
            });
            Assert.AreEqual(2, ambient.DimmedLightCount);

            ambient.Evaluate(10f);                                          // outside: untouched
            Assert.AreEqual(3f, moon.intensity, 1e-4f);
            Assert.AreEqual(2f, porch.intensity, 1e-4f);

            player.position = new Vector3(0f, 1f, -6f);                     // inside, no power
            interior.Refresh();
            ambient.Evaluate(10f);
            Assert.AreEqual(0.15f, moon.intensity, 1e-4f, "moon cut to 5 percent");
            Assert.AreEqual(0.2f, porch.intensity, 1e-4f, "porch light cut to 10 percent");

            grid.RestorePowerNow();                                         // power back, still inside
            ambient.Evaluate(10f);
            Assert.AreEqual(3f, moon.intensity, 1e-4f, "moon back to normal with power");
            Assert.AreEqual(0.2f, porch.intensity, 1e-4f, "porch light stays dimmed while inside");

            player.position = new Vector3(0f, 1f, 5f);                      // outside again
            interior.Refresh();
            ambient.Evaluate(10f);
            Assert.AreEqual(2f, porch.intensity, 1e-4f);

            player.position = new Vector3(0f, 1f, -6f);
            interior.Refresh();
            ambient.Evaluate(10f);
            ambient.enabled = false;                                        // disabling restores the originals
            Assert.AreEqual(3f, moon.intensity, 1e-4f);
            Assert.AreEqual(2f, porch.intensity, 1e-4f);
        }

        // ------------------------------------------------------------------ night sound component

        [UnityTest]
        public IEnumerator U4b_Night_Component_Plays_The_Clip_And_Muffles_Inside()
        {
            TSF_StationInterior interior = NewObject("interior").AddComponent<TSF_StationInterior>();
            Transform player = NewObject("player").transform;
            player.position = new Vector3(0f, 1f, 5f);
            interior.SetSubject(player);

            AudioClip clip = AudioClip.Create("test_night", 4410, 1, 44100, false);
            clip.SetData(new float[4410], 0);

            TSF_NightAmbience night = NewObject("night").AddComponent<TSF_NightAmbience>();
            night.Configure(interior, clip);
            Assert.IsNotNull(night.Source);
            Assert.AreSame(clip, night.Source.clip);
            Assert.AreEqual(0f, night.Source.spatialBlend, 1e-5f, "2D: it follows the player");
            Assert.IsTrue(night.Source.loop);
            Assert.IsNotNull(night.LowPass);

            night.Evaluate(0.016f);                                  // outside
            Assert.AreEqual(0.5f, night.TargetLevel, 1e-4f, "outside: open air");
            Assert.AreEqual(0f, night.TargetMuffle, 1e-4f);
            Assert.AreEqual(0.5f, night.Source.volume, 1e-4f, "starts at the right level, no fade from silence");
            Assert.AreEqual(TSF_NightAmbience.OpenCutoffHz, night.LowPass.cutoffFrequency, 1f);

            player.position = new Vector3(0f, 1f, -6f);              // walk inside
            interior.Refresh();
            night.Evaluate(0.1f);
            Assert.AreEqual(1f, night.TargetMuffle, 1e-4f);
            Assert.Less(night.Source.volume, 0.5f, "fading down");
            Assert.Greater(night.Source.volume, night.TargetLevel, "but not an instant jump");

            night.Evaluate(10f);
            Assert.AreEqual(0.5f * 0.35f, night.Source.volume, 1e-4f, "inside: quiet");
            Assert.AreEqual(night.IndoorCutoffHz, night.LowPass.cutoffFrequency, 1f, "inside: dull");

            player.position = new Vector3(0f, 1f, 5f);               // back outside
            interior.Refresh();
            night.Evaluate(10f);
            Assert.AreEqual(0.5f, night.Source.volume, 1e-4f);
            Assert.AreEqual(TSF_NightAmbience.OpenCutoffHz, night.LowPass.cutoffFrequency, 1f);
            yield return null;
        }

        // ------------------------------------------------------------------ built scene

#if UNITY_EDITOR
        [UnityTest]
        public IEnumerator U4b_Scene_Atmosphere_Is_Wired_And_Window_Glow_Needs_Power()
        {
            if (!System.IO.File.Exists(RadioScenePath))
            {
                Assert.Ignore("Scene not built yet. In Unity run the menu: TSF > U3a > Build TSF_U3a_RadioTest Scene.");
            }

            yield return EditorSceneManager.LoadSceneInPlayMode(
                RadioScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            yield return null;

            GameObject systems = GameObject.Find("TSF_GameSystems");
            Assert.IsNotNull(systems, "TSF_GameSystems missing: rebuild the scene with TSF > U3a > Build TSF_U3a_RadioTest Scene.");
            Assert.IsNotNull(systems.GetComponent<TSF_StationInterior>(), "TSF_StationInterior missing: rebuild the scene.");
            var ambient = systems.GetComponent<TSF_InteriorAmbient>();
            Assert.IsNotNull(ambient, "TSF_InteriorAmbient missing: rebuild the scene.");
            Assert.AreEqual(2, ambient.DimmedLightCount, "moon and porch light should be dimmed inside: rebuild the scene.");
            var night = systems.GetComponent<TSF_NightAmbience>();
            Assert.IsNotNull(night, "TSF_NightAmbience missing: rebuild the scene.");
            Assert.IsNotNull(systems.GetComponent<TSF_IntroNotes>(), "TSF_IntroNotes missing: rebuild the scene.");
            Assert.IsNotNull(night.Source);
            Assert.IsNotNull(night.Clip, "night sound clip missing: put TSF_NightAmbience.ogg in Assets/Audio and rebuild the scene.");
            Assert.Greater(night.Clip.length, 30f);

            foreach (string lightName in new[]
            {
                "TSF_Light_RoomB_Spill_WinE2", "TSF_Light_RoomB_Spill_WinRear",
                "TSF_Light_RoomD_Spill_WinFR", "TSF_Light_RoomD_Spill_WinE1",
            })
            {
                Assert.IsFalse(GameObject.Find(lightName).GetComponent<Light>().enabled,
                    lightName + " should be dark until power is restored");
            }

            systems.GetComponent<TSF_PowerGrid>().RestorePowerNow();
            yield return new WaitForSeconds(1.6f);
            Assert.IsTrue(GameObject.Find("TSF_Light_RoomB_Spill_WinE2").GetComponent<Light>().enabled, "window glow returns with power");
        }
#endif
    }
}
