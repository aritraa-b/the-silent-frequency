using System;

namespace TSF.Radio
{
    /// <summary>
    /// Procedural radio sound: band-limited static plus a steady tone, generated sample by
    /// sample with no audio files. Pure C# (no Unity objects), so it is safe on the audio thread
    /// and fully testable. No allocations while rendering.
    ///
    /// The two targets are written from the main thread and smoothed over 20 ms on the audio
    /// thread so level changes never click. The same sample is written to every output channel.
    /// </summary>
    public sealed class TSF_RadioSynth
    {
        public const float DefaultToneHz = 520f;
        private const float SmoothingSeconds = 0.02f;
        private const double TwoPi = 2.0 * Math.PI;

        /// <summary>Static (hiss) amplitude 0..1. Written on the main thread, read on the audio thread.</summary>
        public volatile float TargetStatic;

        /// <summary>Tone amplitude 0..1. Written on the main thread, read on the audio thread.</summary>
        public volatile float TargetTone;

        private readonly float _toneHz;
        private float _static;
        private float _tone;
        private float _lowPass;
        private double _phase;
        private uint _rng;

        public TSF_RadioSynth(float toneHz = DefaultToneHz, uint seed = 0x2F6E2B1u)
        {
            _toneHz = toneHz;
            _rng = seed == 0u ? 1u : seed;
        }

        public float CurrentStatic => _static;
        public float CurrentTone => _tone;

        public void Render(float[] data, int channels, int sampleRate)
        {
            if (data == null || channels <= 0 || sampleRate <= 0) return;

            int frames = data.Length / channels;
            float smooth = 1f - (float)Math.Exp(-1.0 / (sampleRate * SmoothingSeconds));
            double phaseStep = TwoPi * _toneHz / sampleRate;
            float targetStatic = TargetStatic;
            float targetTone = TargetTone;

            for (int i = 0; i < frames; i++)
            {
                _static += (targetStatic - _static) * smooth;
                _tone += (targetTone - _tone) * smooth;

                // xorshift32 white noise in [-1, 1], softened by a one-pole low-pass.
                _rng ^= _rng << 13;
                _rng ^= _rng >> 17;
                _rng ^= _rng << 5;
                float white = (_rng & 0xFFFFFFu) / 8388607.5f - 1f;
                _lowPass += 0.6f * (white - _lowPass);

                float sample = _static * _lowPass + _tone * (float)Math.Sin(_phase);
                _phase += phaseStep;
                if (_phase >= TwoPi) _phase -= TwoPi;

                if (sample > 1f) sample = 1f;
                else if (sample < -1f) sample = -1f;

                int index = i * channels;
                for (int c = 0; c < channels; c++) data[index + c] = sample;
            }
        }
    }
}
