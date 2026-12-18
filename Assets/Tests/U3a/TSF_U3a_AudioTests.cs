using System;
using System.Collections;
using NUnit.Framework;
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
    /// U3a step 3: the procedural radio sound. The generator is tested as plain maths (no audio
    /// device needed); the scene test checks the wiring only.
    /// </summary>
    public class TSF_U3a_AudioTests
    {
        private const int SampleRate = 44100;
        private const float Tol = 1e-4f;
        private const string RadioScenePath = "Assets/Scenes/TSF_U3a_RadioTest.unity";

        private static float[] RenderMono(TSF_RadioSynth synth, int frames)
        {
            var result = new float[frames];
            var chunk = new float[1024];
            int written = 0;
            while (written < frames)
            {
                int n = Math.Min(chunk.Length, frames - written);
                synth.Render(chunk, 1, SampleRate);
                Array.Copy(chunk, 0, result, written, n);
                written += n;
            }
            return result;
        }

        private static float Rms(float[] a)
        {
            double sum = 0;
            for (int i = 0; i < a.Length; i++) sum += a[i] * a[i];
            return (float)Math.Sqrt(sum / a.Length);
        }

        // ------------------------------------------------------------------ generator

        [Test]
        public void U3a_Synth_Is_Silent_When_Targets_Are_Zero()
        {
            var synth = new TSF_RadioSynth();
            float[] a = RenderMono(synth, 4096);
            for (int i = 0; i < a.Length; i++) Assert.AreEqual(0f, a[i], 0f);
        }

        [Test]
        public void U3a_Synth_Tone_Has_The_Right_Pitch_And_Level()
        {
            var synth = new TSF_RadioSynth();
            synth.TargetTone = 0.5f;
            RenderMono(synth, SampleRate / 5);          // let the 20 ms smoothing settle
            float[] a = RenderMono(synth, SampleRate);  // exactly one second

            int crossings = 0;
            float peak = 0f;
            for (int i = 1; i < a.Length; i++)
            {
                if ((a[i - 1] < 0f) != (a[i] < 0f)) crossings++;
                peak = Math.Max(peak, Math.Abs(a[i]));
            }

            Assert.That(crossings, Is.InRange(1030, 1050), "520 Hz gives about 1040 zero-crossings per second");
            Assert.AreEqual(0.5f, peak, 0.01f);
        }

        [Test]
        public void U3a_Synth_Static_Level_Scales_With_Its_Target()
        {
            float rmsLow, rmsHigh;

            var low = new TSF_RadioSynth();
            low.TargetStatic = 0.2f;
            RenderMono(low, 4410);
            rmsLow = Rms(RenderMono(low, 20000));

            var high = new TSF_RadioSynth();
            high.TargetStatic = 0.4f;
            RenderMono(high, 4410);
            rmsHigh = Rms(RenderMono(high, 20000));

            Assert.Greater(rmsLow, 0.05f, "static is audible");
            Assert.AreEqual(2f, rmsHigh / rmsLow, 0.05f, "doubling the target doubles the level");
        }

        [Test]
        public void U3a_Synth_Level_Changes_Do_Not_Click()
        {
            var synth = new TSF_RadioSynth();
            synth.TargetTone = 0.5f;                    // jump from silence to 0.5
            float[] a = RenderMono(synth, 4096);

            float maxStep = 0f;
            for (int i = 1; i < a.Length; i++) maxStep = Math.Max(maxStep, Math.Abs(a[i] - a[i - 1]));
            Assert.Less(maxStep, 0.08f, "no sample-to-sample jump larger than the tone's own slope");
        }

        [Test]
        public void U3a_Synth_Writes_The_Same_Sample_To_Every_Channel()
        {
            foreach (int channels in new[] { 1, 2, 6 })
            {
                var synth = new TSF_RadioSynth();
                synth.TargetStatic = 0.3f;
                synth.TargetTone = 0.3f;
                var data = new float[1024 * channels];
                synth.Render(data, channels, SampleRate);

                for (int frame = 0; frame < 1024; frame++)
                {
                    for (int c = 1; c < channels; c++)
                        Assert.AreEqual(data[frame * channels], data[frame * channels + c], 0f);
                }
            }
        }

        [Test]
        public void U3a_Synth_Is_Deterministic_Finite_And_Clamped()
        {
            var a = new TSF_RadioSynth();
            var b = new TSF_RadioSynth();
            a.TargetStatic = b.TargetStatic = 0.3f;
            CollectionAssert.AreEqual(RenderMono(a, 2000), RenderMono(b, 2000), "same seed, same sound");

            var loud = new TSF_RadioSynth();
            loud.TargetStatic = 5f;
            loud.TargetTone = 5f;
            foreach (float v in RenderMono(loud, 5000))
            {
                Assert.IsFalse(float.IsNaN(v) || float.IsInfinity(v));
                Assert.That(v, Is.InRange(-1f, 1f));
            }
        }

        [Test]
        public void U3a_Synth_Ignores_Bad_Arguments()
        {
            var synth = new TSF_RadioSynth();
            synth.TargetTone = 0.5f;
            Assert.DoesNotThrow(() => synth.Render(null, 2, SampleRate));
            Assert.DoesNotThrow(() => synth.Render(new float[16], 0, SampleRate));
            Assert.DoesNotThrow(() => synth.Render(new float[16], 2, 0));
        }

        // ------------------------------------------------------------------ levels from the tuner

        [Test]
        public void U3a_Audio_Targets_Follow_Power_Volume_And_Signal()
        {
            var t = new TSF_RadioTuner();
            t.AddSignal(new TSF_RadioSignal("a", 913));
            t.SetVolume(1f);
            t.SetFrequencyTenths(913);

            TSF_RadioAudio.ComputeTargets(t, out float st, out float tone);
            Assert.AreEqual(0f, st, Tol, "off: silent");
            Assert.AreEqual(0f, tone, Tol, "off: silent");

            t.SetPowered(true);
            TSF_RadioAudio.ComputeTargets(t, out st, out tone);
            Assert.AreEqual(0f, st, Tol, "locked: no static");
            Assert.AreEqual(TSF_RadioAudio.MaxToneAmplitude, tone, Tol, "locked, full volume: full tone");

            t.SetFrequencyTenths(950);                  // far from every signal
            TSF_RadioAudio.ComputeTargets(t, out st, out tone);
            Assert.AreEqual(TSF_RadioAudio.MaxStaticAmplitude, st, Tol, "pure static at full volume");
            Assert.AreEqual(0f, tone, Tol, "no signal, no tone");

            t.SetVolume(0.5f);
            float gain = Mathf.Pow(0.5f, 1.5f);
            TSF_RadioAudio.ComputeTargets(t, out st, out tone);
            Assert.AreEqual(TSF_RadioAudio.MaxStaticAmplitude * gain, st, Tol, "half volume static");

            t.SetFrequencyTenths(913);
            TSF_RadioAudio.ComputeTargets(t, out st, out tone);
            Assert.AreEqual(TSF_RadioAudio.MaxToneAmplitude * gain, tone, Tol, "half volume tone");

            t.SetVolume(0f);
            TSF_RadioAudio.ComputeTargets(t, out st, out tone);
            Assert.AreEqual(0f, st, Tol, "volume 0 is silent");
            Assert.AreEqual(0f, tone, Tol, "volume 0 is silent");
        }

        // ------------------------------------------------------------------ built scene

#if UNITY_EDITOR
        [UnityTest]
        public IEnumerator U3a_Scene_Radio_Audio_Is_Wired_And_Follows_The_Dials()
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
            Assert.IsNotNull(console);
            var audio = console.GetComponent<TSF_RadioAudio>();
            Assert.IsNotNull(audio,
                "TSF_RadioAudio missing: rebuild the scene with TSF > U3a > Build TSF_U3a_RadioTest Scene.");
            Assert.IsNotNull(audio.Source, "no AudioSource");
            Assert.IsNotNull(audio.Source.clip, "no carrier clip");
            Assert.AreEqual(1f, audio.Source.spatialBlend, Tol, "radio sound is fully 3D");

            GameObject cam = GameObject.Find("PlayerCamera");
            Assert.IsNotNull(cam, "PlayerCamera missing");
            Assert.IsNotNull(cam.GetComponent<AudioListener>(),
                "no AudioListener on PlayerCamera: rebuild the scene with TSF > U3a > Build TSF_U3a_RadioTest Scene.");

            console.GetComponent<TSF_RadioReceiver>().SetMainPower(true);   // the scene starts without main power

            // Off at the start: silent.
            Assert.AreEqual(0f, audio.Synth.TargetStatic, Tol);
            Assert.AreEqual(0f, audio.Synth.TargetTone, Tol);

            // Power on, full volume, coarse 6 (91.4 MHz, inside the lock zone of 91.3): a clean tone.
            GameObject.Find("TSF_Prop_RadioConsole_Dial_1").GetComponent<TSF_Dial>().SetValue(6, instant: true);
            GameObject.Find("TSF_Prop_RadioConsole_Dial_3").GetComponent<TSF_Dial>().SetValue(35, instant: true);
            GameObject.Find("TSF_Prop_RadioConsole_PowerSwitch").GetComponent<TSF_ToggleSwitch>().SetState(true, instant: true);
            yield return null;
            yield return null;

            Assert.AreEqual(0f, audio.Synth.TargetStatic, Tol, "locked: no static");
            Assert.AreEqual(TSF_RadioAudio.MaxToneAmplitude, audio.Synth.TargetTone, Tol, "locked: full tone");

            // Off the signal: static, no tone.
            GameObject.Find("TSF_Prop_RadioConsole_Dial_1").GetComponent<TSF_Dial>().SetValue(12, instant: true);
            yield return null;
            Assert.Greater(audio.Synth.TargetStatic, 0.2f, "off-signal: static");
            Assert.AreEqual(0f, audio.Synth.TargetTone, Tol, "off-signal: no tone");
        }
#endif
    }
}
