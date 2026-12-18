using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using TSF.Audio;
using TSF.Interaction;
using TSF.Radio;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

#if UNITY_EDITOR
using UnityEditor.SceneManagement;
#endif

namespace TSF.Tests.U3a.PlayMode
{
    /// <summary>
    /// U3a step 2: dial mapping, receiver wiring, power rules, radio noise and the built scene.
    /// </summary>
    public class TSF_U3a_ReceiverTests
    {
        private const float Tol = 1e-4f;
        private const string RadioScenePath = "Assets/Scenes/TSF_U3a_RadioTest.unity";

        private sealed class Rig
        {
            public GameObject Root;
            public TSF_Dial Coarse;
            public TSF_Dial Fine;
            public TSF_Dial Volume;
            public TSF_ToggleSwitch Power;
            public TSF_RadioReceiver Receiver;
        }

        private readonly List<GameObject> _spawned = new List<GameObject>();

        private Rig MakeRig()
        {
            var rig = new Rig { Root = new GameObject("RadioRig") };
            _spawned.Add(rig.Root);

            T Child<T>(string name) where T : Component
            {
                var go = new GameObject(name);
                go.transform.SetParent(rig.Root.transform, false);
                return go.AddComponent<T>();
            }

            rig.Coarse = Child<TSF_Dial>("coarse");
            rig.Fine = Child<TSF_Dial>("fine");
            rig.Volume = Child<TSF_Dial>("volume");
            rig.Power = Child<TSF_ToggleSwitch>("power");
            rig.Receiver = rig.Root.AddComponent<TSF_RadioReceiver>();
            rig.Receiver.Configure(rig.Coarse, rig.Fine, rig.Volume, rig.Power);
            return rig;
        }

        [SetUp]
        public void SetUp()
        {
            TSF_SoundEventBus.Clear();
        }

        [TearDown]
        public void TearDown()
        {
            TSF_SoundEventBus.Clear();
            for (int i = 0; i < _spawned.Count; i++)
            {
                if (_spawned[i] != null) Object.Destroy(_spawned[i]);
            }
            _spawned.Clear();
        }

        // ------------------------------------------------------------------ mapping

        [Test]
        public void U3a_Mapping_Coarse_And_Fine_Dials()
        {
            Assert.AreEqual(880, TSF_RadioReceiver.FrequencyTenthsFromDials(0, 18), "coarse 0, fine centred");
            Assert.AreEqual(1080, TSF_RadioReceiver.FrequencyTenthsFromDials(35, 18), "coarse 35, fine centred");
            Assert.AreEqual(886, TSF_RadioReceiver.FrequencyTenthsFromDials(1, 18));
            Assert.AreEqual(937, TSF_RadioReceiver.FrequencyTenthsFromDials(10, 18));
            Assert.AreEqual(977, TSF_RadioReceiver.FrequencyTenthsFromDials(17, 18), "lands on signal_b");
            Assert.AreEqual(1074, TSF_RadioReceiver.FrequencyTenthsFromDials(34, 18));

            Assert.AreEqual(939, TSF_RadioReceiver.FrequencyTenthsFromDials(10, 20), "fine +2");
            Assert.AreEqual(932, TSF_RadioReceiver.FrequencyTenthsFromDials(10, 13), "fine -5");

            Assert.AreEqual(880, TSF_RadioReceiver.FrequencyTenthsFromDials(0, 0), "clamped at the bottom");
            Assert.AreEqual(1080, TSF_RadioReceiver.FrequencyTenthsFromDials(35, 35), "clamped at the top");
        }

        [Test]
        public void U3a_Mapping_Every_Frequency_Is_Reachable()
        {
            var reachable = new HashSet<int>();
            for (int c = 0; c <= TSF_RadioReceiver.DialMaxValue; c++)
            {
                for (int f = 0; f <= TSF_RadioReceiver.DialMaxValue; f++)
                {
                    reachable.Add(TSF_RadioReceiver.FrequencyTenthsFromDials(c, f));
                }
            }

            for (int tenths = TSF_RadioTuner.MinFrequencyTenths; tenths <= TSF_RadioTuner.MaxFrequencyTenths; tenths++)
            {
                Assert.IsTrue(reachable.Contains(tenths), $"{tenths / 10f:F1} MHz is not reachable");
            }
            Assert.AreEqual(201, reachable.Count);
        }

        [Test]
        public void U3a_Mapping_Volume_Dial()
        {
            Assert.AreEqual(0f, TSF_RadioReceiver.VolumeFromDial(0), Tol);
            Assert.AreEqual(1f, TSF_RadioReceiver.VolumeFromDial(35), Tol);
            Assert.AreEqual(18f / 35f, TSF_RadioReceiver.VolumeFromDial(18), Tol);
            Assert.AreEqual(0f, TSF_RadioReceiver.VolumeFromDial(-4), Tol, "clamped");
            Assert.AreEqual(1f, TSF_RadioReceiver.VolumeFromDial(99), Tol, "clamped");
        }

        // ------------------------------------------------------------------ receiver

        [Test]
        public void U3a_Receiver_Starts_Off_With_Three_Placeholder_Signals()
        {
            Rig rig = MakeRig();
            Assert.AreEqual(3, rig.Receiver.Tuner.Signals.Count);
            Assert.IsFalse(rig.Receiver.Tuner.Powered);
            Assert.IsFalse(rig.Receiver.Tuner.IsLocked);
            Assert.AreEqual(0f, rig.Receiver.Tuner.SignalStrength, Tol);
            Assert.AreEqual(0f, rig.Receiver.Tuner.StaticAmount, Tol, "no static while the radio is off");
        }

        [Test]
        public void U3a_Receiver_Dials_Drive_Frequency_Volume_And_Lock()
        {
            Rig rig = MakeRig();

            // Coarse 6 gives 91.4 MHz; fine 17 is -0.1 MHz, so 91.3 MHz.
            rig.Fine.SetValue(17, instant: true);
            rig.Coarse.SetValue(6, instant: true);
            Assert.AreEqual(913, rig.Receiver.Tuner.FrequencyTenths);
            Assert.IsFalse(rig.Receiver.Tuner.IsLocked, "still off");

            rig.Power.SetState(true, instant: true);
            Assert.IsTrue(rig.Receiver.Tuner.Powered);
            Assert.AreEqual("signal_a", rig.Receiver.Tuner.LockedSignalId);
            Assert.AreEqual(1f, rig.Receiver.Tuner.SignalStrength, Tol);
            Assert.AreEqual(0f, rig.Receiver.Tuner.StaticAmount, Tol);

            rig.Volume.SetValue(35, instant: true);
            Assert.AreEqual(1f, rig.Receiver.Tuner.Volume, Tol);

            // Move the coarse dial off the signal: lock lost, static comes back.
            rig.Coarse.SetValue(8, instant: true);   // coarse 8 = 92.6 MHz, fine -0.1 -> 92.5 MHz, far from every signal
            Assert.IsFalse(rig.Receiver.Tuner.IsLocked);
            Assert.Greater(rig.Receiver.Tuner.StaticAmount, 0f);

            // Locking signal_b from the dials: coarse 17, fine centred is exactly 97.7 MHz.
            rig.Fine.SetValue(18, instant: true);
            rig.Coarse.SetValue(17, instant: true);
            Assert.AreEqual(977, rig.Receiver.Tuner.FrequencyTenths);
            Assert.AreEqual("signal_b", rig.Receiver.Tuner.LockedSignalId);
        }

        [Test]
        public void U3a_Receiver_Needs_Main_Power_As_Well_As_The_Switch()
        {
            Rig rig = MakeRig();
            rig.Receiver.SetMainPower(false);
            rig.Power.SetState(true, instant: true);
            Assert.IsFalse(rig.Receiver.Tuner.Powered, "switch on but no main power");

            rig.Receiver.SetMainPower(true);
            Assert.IsTrue(rig.Receiver.Tuner.Powered);

            rig.Power.SetState(false, instant: true);
            Assert.IsFalse(rig.Receiver.Tuner.Powered);
        }

        // ------------------------------------------------------------------ noise

        [Test]
        public void U3a_Noise_Events_While_Powered_And_Audible()
        {
            Rig rig = MakeRig();
            rig.Root.transform.position = new Vector3(1f, 2f, 3f);
            var events = new List<TSF_SoundEvent>();
            TSF_SoundEventBus.Subscribe(e => events.Add(e));

            // Off: silent.
            rig.Receiver.AdvanceNoiseTimer(5f);
            Assert.AreEqual(0, events.Count, "radio off");

            // On at full volume: first tick emits immediately, then once per second.
            rig.Volume.SetValue(35, instant: true);
            rig.Power.SetState(true, instant: true);
            for (int i = 0; i < 5; i++) rig.Receiver.AdvanceNoiseTimer(0.5f);
            Assert.AreEqual(3, events.Count, "ticks 1, 3 and 5");

            TSF_SoundEvent first = events[0];
            Assert.AreEqual(TSF_SoundCategory.Radio, first.Category);
            Assert.AreEqual(0.9f, first.Loudness, Tol, "full volume loudness");
            Assert.AreEqual(14f, first.Radius, Tol, "full volume radius");
            Assert.AreEqual(new Vector3(1f, 2f, 3f), first.WorldPosition);
        }

        [Test]
        public void U3a_Noise_Scales_With_Volume_And_Stops_When_Silent()
        {
            Rig rig = MakeRig();
            var events = new List<TSF_SoundEvent>();
            TSF_SoundEventBus.Subscribe(e => events.Add(e));

            rig.Power.SetState(true, instant: true);

            rig.Volume.SetValue(0, instant: true);
            rig.Receiver.AdvanceNoiseTimer(3f);
            Assert.AreEqual(0, events.Count, "volume 0 is silent");

            rig.Volume.SetValue(18, instant: true);   // about 51 percent
            rig.Receiver.AdvanceNoiseTimer(1.5f);
            Assert.AreEqual(1, events.Count);
            float volume = 18f / 35f;
            Assert.AreEqual(volume * 0.9f, events[0].Loudness, Tol);
            Assert.AreEqual(Mathf.Lerp(2f, 14f, volume), events[0].Radius, Tol);

            rig.Power.SetState(false, instant: true);
            rig.Receiver.AdvanceNoiseTimer(3f);
            Assert.AreEqual(1, events.Count, "switched off: no more events");
        }

        // ------------------------------------------------------------------ built scene

#if UNITY_EDITOR
        [UnityTest]
        public IEnumerator U3a_Scene_Console_Is_Wired_And_Locks_Signal_A()
        {
            if (!System.IO.File.Exists(RadioScenePath))
            {
                Assert.Ignore("Scene not built yet. In Unity run the menu: TSF > U3a > Build TSF_U3a_RadioTest Scene.");
            }

            yield return EditorSceneManager.LoadSceneInPlayMode(
                RadioScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            yield return null;

            GameObject console = GameObject.Find("TSF_Prop_RadioConsole");
            Assert.IsNotNull(console, "console object missing");
            var receiver = console.GetComponent<TSF_RadioReceiver>();
            Assert.IsNotNull(receiver, "TSF_RadioReceiver missing on the console");
            receiver.SetMainPower(true);   // the scene starts without main power (the power puzzle)

            var coarse = GameObject.Find("TSF_Prop_RadioConsole_Dial_1").GetComponent<TSF_Dial>();
            var fine = GameObject.Find("TSF_Prop_RadioConsole_Dial_2").GetComponent<TSF_Dial>();
            var volume = GameObject.Find("TSF_Prop_RadioConsole_Dial_3").GetComponent<TSF_Dial>();
            var power = GameObject.Find("TSF_Prop_RadioConsole_PowerSwitch").GetComponent<TSF_ToggleSwitch>();

            Assert.AreEqual(0, coarse.Value, "coarse dial starts at 0 (88.0 MHz)");
            Assert.AreEqual(18, fine.Value, "fine dial starts centred");
            Assert.AreEqual(18, volume.Value, "volume dial starts at about half");
            Assert.IsFalse(power.IsOn, "radio starts off");
            Assert.IsFalse(receiver.Tuner.Powered);
            Assert.AreEqual(880, receiver.Tuner.FrequencyTenths);

            // Dial in 97.7 MHz and switch on.
            coarse.SetValue(17, instant: true);
            power.SetState(true, instant: true);
            yield return null;

            Assert.IsTrue(receiver.Tuner.Powered);
            Assert.AreEqual(977, receiver.Tuner.FrequencyTenths);
            Assert.AreEqual("signal_b", receiver.Tuner.LockedSignalId);
        }
#endif
    }
}
