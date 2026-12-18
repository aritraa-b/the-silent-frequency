using System;
using System.Collections.Generic;

namespace TSF.Radio
{
    /// <summary>
    /// Pure-logic radio tuner (no scene or UI dependencies, no per-frame allocations).
    ///
    /// The dial covers 88.0 to 108.0 MHz in 0.1 MHz steps, stored as integer tenths.
    /// Each signal has a "lock zone" (default +-0.1 MHz) where it is received at full strength;
    /// outside it the strength falls off linearly to zero at 1.0 MHz away. The tuner tracks
    /// the nearest signal and reports the strength, the amount of static (1 - strength) and
    /// which signal, if any, is locked.
    ///
    /// Event order when a change affects both: LockChanged fires first, then FrequencyChanged
    /// (or PowerChanged).
    /// </summary>
    public sealed class TSF_RadioTuner
    {
        public const int MinFrequencyTenths = 880;
        public const int MaxFrequencyTenths = 1080;
        public const int DefaultLockHalfWidthTenths = 1;
        public const int DefaultFalloffTenths = 10;

        private readonly List<TSF_RadioSignal> _signals = new List<TSF_RadioSignal>(8);
        private readonly int _lockHalfWidth;
        private readonly int _falloff;

        private int _frequencyTenths = MinFrequencyTenths;
        private bool _powered;
        private float _volume = 0.5f;
        private float _rawStrength;
        private int _lockedIndex = -1;

        /// <summary>Raised with the new frequency (tenths of a MHz) after it changes.</summary>
        public event Action<int> FrequencyChanged;

        /// <summary>Raised with the new power state after it changes.</summary>
        public event Action<bool> PowerChanged;

        /// <summary>Raised with the index into Signals of the newly locked signal, or -1 when the lock is lost.</summary>
        public event Action<int> LockChanged;

        public TSF_RadioTuner(
            int lockHalfWidthTenths = DefaultLockHalfWidthTenths,
            int falloffTenths = DefaultFalloffTenths)
        {
            if (lockHalfWidthTenths < 0)
                throw new ArgumentOutOfRangeException(nameof(lockHalfWidthTenths), "Lock half-width cannot be negative.");
            if (falloffTenths <= lockHalfWidthTenths)
                throw new ArgumentOutOfRangeException(nameof(falloffTenths), "Falloff must be wider than the lock zone.");

            _lockHalfWidth = lockHalfWidthTenths;
            _falloff = falloffTenths;
        }

        public int FrequencyTenths => _frequencyTenths;
        public float FrequencyMHz => _frequencyTenths / 10f;
        public bool Powered => _powered;
        public float Volume => _volume;
        public IReadOnlyList<TSF_RadioSignal> Signals => _signals;

        /// <summary>0..1 reception quality of the nearest signal; 0 while the radio is off.</summary>
        public float SignalStrength => _powered ? _rawStrength : 0f;

        /// <summary>0..1 amount of static (1 - strength) while powered; 0 while the radio is off.</summary>
        public float StaticAmount => _powered ? 1f - _rawStrength : 0f;

        public int LockedIndex => _lockedIndex;
        public bool IsLocked => _lockedIndex >= 0;
        public string LockedSignalId => _lockedIndex >= 0 ? _signals[_lockedIndex].Id : null;

        public void AddSignal(TSF_RadioSignal signal)
        {
            if (string.IsNullOrEmpty(signal.Id))
                throw new ArgumentException("A signal needs a non-empty id.", nameof(signal));
            if (signal.FrequencyTenths < MinFrequencyTenths || signal.FrequencyTenths > MaxFrequencyTenths)
                throw new ArgumentOutOfRangeException(nameof(signal), "Signal frequency is outside 88.0 to 108.0 MHz.");
            for (int i = 0; i < _signals.Count; i++)
            {
                if (_signals[i].FrequencyTenths == signal.FrequencyTenths)
                    throw new ArgumentException("Another signal already uses this frequency.", nameof(signal));
                if (_signals[i].Id == signal.Id)
                    throw new ArgumentException("Another signal already uses this id.", nameof(signal));
            }

            _signals.Add(signal);
            Recompute();
        }

        public void ClearSignals()
        {
            _signals.Clear();
            Recompute();
        }

        public void SetFrequencyTenths(int frequencyTenths)
        {
            int clamped = Math.Max(MinFrequencyTenths, Math.Min(MaxFrequencyTenths, frequencyTenths));
            if (clamped == _frequencyTenths) return;

            _frequencyTenths = clamped;
            Recompute();
            FrequencyChanged?.Invoke(_frequencyTenths);
        }

        public void Nudge(int deltaTenths)
        {
            SetFrequencyTenths(_frequencyTenths + deltaTenths);
        }

        public void SetPowered(bool powered)
        {
            if (powered == _powered) return;

            _powered = powered;
            Recompute();
            PowerChanged?.Invoke(_powered);
        }

        public void SetVolume(float volume)
        {
            _volume = volume < 0f ? 0f : (volume > 1f ? 1f : volume);
        }

        private void Recompute()
        {
            int nearestIndex = -1;
            int nearestDistance = int.MaxValue;
            for (int i = 0; i < _signals.Count; i++)
            {
                int d = Math.Abs(_signals[i].FrequencyTenths - _frequencyTenths);
                if (d < nearestDistance)
                {
                    nearestDistance = d;
                    nearestIndex = i;
                }
            }

            float strength = 0f;
            if (nearestIndex >= 0)
            {
                if (nearestDistance <= _lockHalfWidth)
                    strength = 1f;
                else if (nearestDistance < _falloff)
                    strength = 1f - (float)(nearestDistance - _lockHalfWidth) / (_falloff - _lockHalfWidth);
            }
            _rawStrength = strength;

            int newLock = (_powered && nearestIndex >= 0 && nearestDistance <= _lockHalfWidth) ? nearestIndex : -1;
            if (newLock != _lockedIndex)
            {
                _lockedIndex = newLock;
                LockChanged?.Invoke(_lockedIndex);
            }
        }
    }
}
