using UnityEngine;

namespace TSF.Listener
{
    /// <summary>Builds the Listener's scream in code (no audio asset needed): a harsh, distorted, wailing sweep over noise.</summary>
    public static class TSF_ListenerScream
    {
        public const int SampleRate = 44100;

        public static AudioClip Create(float seconds = 2.4f)
        {
            float[] data = Generate(seconds, SampleRate, 1234);
            AudioClip clip = AudioClip.Create("TSF_ListenerScream", data.Length, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        public static float[] Generate(float seconds, int sampleRate, int seed)
        {
            int n = Mathf.Max(1, Mathf.RoundToInt(seconds * sampleRate));
            var data = new float[n];
            var rng = new System.Random(seed);
            double phaseA = 0, phaseB = 0;
            float lowNoise = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sampleRate;
                float u = t / seconds;
                // pitch: rises fast, wails high, then falls; with fast vibrato
                float pitch = 380f + 900f * Mathf.Sin(Mathf.Clamp01(u * 1.15f) * Mathf.PI * 0.85f) + 60f * Mathf.Sin(t * 38f);
                phaseA += pitch / sampleRate;
                phaseB += pitch * 1.51f / sampleRate;
                float saw = (float)(phaseA - System.Math.Floor(phaseA)) * 2f - 1f;
                float saw2 = (float)(phaseB - System.Math.Floor(phaseB)) * 2f - 1f;
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                lowNoise += (white - lowNoise) * 0.25f;
                float s = 0.55f * saw + 0.35f * saw2 + 0.5f * (white - lowNoise);
                s = (float)System.Math.Tanh(s * 2.6f);                       // distortion
                float env = Mathf.Clamp01(t / 0.04f) * Mathf.Clamp01((seconds - t) / 0.7f);
                data[i] = s * env * 0.8f;
            }
            return data;
        }
    }
}
