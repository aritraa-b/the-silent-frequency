using System;
using System.Collections.Generic;
using NUnit.Framework;
using TSF.Radio;

namespace TSF.Tests.U3a.PlayMode
{
    /// <summary>
    /// U3a step 1: pure-logic tests for the radio tuner. No scene is loaded.
    /// </summary>
    public class TSF_U3a_TunerTests
    {
        private const float Tol = 1e-4f;

        private static TSF_RadioTuner MakeTuner(bool powered = true)
        {
            var t = new TSF_RadioTuner();
            t.AddSignal(new TSF_RadioSignal("signal_a", 913));   // 91.3 MHz
            t.AddSignal(new TSF_RadioSignal("signal_b", 977));   // 97.7 MHz
            t.AddSignal(new TSF_RadioSignal("signal_c", 1042));  // 104.2 MHz
            t.SetPowered(powered);
            return t;
        }

        [Test]
        public void U3a_Tuner_Defaults()
        {
            var t = new TSF_RadioTuner();
            Assert.AreEqual(880, TSF_RadioTuner.MinFrequencyTenths);
            Assert.AreEqual(1080, TSF_RadioTuner.MaxFrequencyTenths);
            Assert.AreEqual(880, t.FrequencyTenths);
            Assert.AreEqual(88.0f, t.FrequencyMHz, Tol);
            Assert.IsFalse(t.Powered);
            Assert.AreEqual(0.5f, t.Volume, Tol);
            Assert.AreEqual(0, t.Signals.Count);
            Assert.AreEqual(0f, t.SignalStrength, Tol);
            Assert.AreEqual(0f, t.StaticAmount, Tol);
            Assert.IsFalse(t.IsLocked);
            Assert.AreEqual(-1, t.LockedIndex);
            Assert.IsNull(t.LockedSignalId);
        }

        [Test]
        public void U3a_Tuner_Frequency_Clamps_And_Raises_Event_Only_On_Change()
        {
            var t = new TSF_RadioTuner();
            var seen = new List<int>();
            t.FrequencyChanged += f => seen.Add(f);

            t.SetFrequencyTenths(880);              // already 880: no event
            t.SetFrequencyTenths(2000);             // clamps to 1080
            Assert.AreEqual(1080, t.FrequencyTenths);
            t.SetFrequencyTenths(1080);             // unchanged: no event
            t.SetFrequencyTenths(500);              // clamps to 880
            Assert.AreEqual(880, t.FrequencyTenths);
            t.Nudge(5);
            Assert.AreEqual(885, t.FrequencyTenths);
            t.Nudge(-100);
            Assert.AreEqual(880, t.FrequencyTenths);

            CollectionAssert.AreEqual(new[] { 1080, 880, 885, 880 }, seen);
        }

        [Test]
        public void U3a_Tuner_SignalStrength_Curve()
        {
            var t = MakeTuner();

            t.SetFrequencyTenths(913);
            Assert.AreEqual(1f, t.SignalStrength, Tol, "exact");
            t.SetFrequencyTenths(912);
            Assert.AreEqual(1f, t.SignalStrength, Tol, "inside lock zone (-0.1)");
            t.SetFrequencyTenths(914);
            Assert.AreEqual(1f, t.SignalStrength, Tol, "inside lock zone (+0.1)");

            // Linear falloff from 1.0 at 1 tenth away down to 0.0 at 10 tenths away.
            t.SetFrequencyTenths(915);
            Assert.AreEqual(1f - 1f / 9f, t.SignalStrength, Tol, "2 tenths away");
            t.SetFrequencyTenths(918);
            Assert.AreEqual(1f - 4f / 9f, t.SignalStrength, Tol, "5 tenths away");
            t.SetFrequencyTenths(922);
            Assert.AreEqual(1f - 8f / 9f, t.SignalStrength, Tol, "9 tenths away");
            t.SetFrequencyTenths(923);
            Assert.AreEqual(0f, t.SignalStrength, Tol, "10 tenths away");
            t.SetFrequencyTenths(950);
            Assert.AreEqual(0f, t.SignalStrength, Tol, "far from every signal");

            // Strength must fall monotonically as we move away from the signal.
            float previous = 2f;
            for (int f = 913; f <= 930; f++)
            {
                t.SetFrequencyTenths(f);
                Assert.LessOrEqual(t.SignalStrength, previous + Tol, $"monotonic at {f}");
                previous = t.SignalStrength;
            }
        }

        [Test]
        public void U3a_Tuner_StaticAmount_Is_One_Minus_Strength_When_Powered()
        {
            var t = MakeTuner();
            for (int f = 880; f <= 1080; f += 3)
            {
                t.SetFrequencyTenths(f);
                Assert.AreEqual(1f, t.StaticAmount + t.SignalStrength, Tol, $"at {f}");
            }

            t.SetFrequencyTenths(880);
            Assert.AreEqual(1f, t.StaticAmount, Tol, "pure static far from any signal");
        }

        [Test]
        public void U3a_Tuner_Lock_Events_Fire_Once_On_Enter_And_Leave()
        {
            var t = MakeTuner();
            var locks = new List<int>();
            t.LockChanged += i => locks.Add(i);

            t.SetFrequencyTenths(900);   // no lock
            t.SetFrequencyTenths(913);   // enter signal_a
            Assert.IsTrue(t.IsLocked);
            Assert.AreEqual(0, t.LockedIndex);
            Assert.AreEqual("signal_a", t.LockedSignalId);
            t.SetFrequencyTenths(913);   // unchanged
            t.SetFrequencyTenths(914);   // still inside the zone
            t.SetFrequencyTenths(915);   // lost
            Assert.IsFalse(t.IsLocked);
            Assert.IsNull(t.LockedSignalId);
            t.SetFrequencyTenths(976);   // enter signal_b
            Assert.AreEqual("signal_b", t.LockedSignalId);

            CollectionAssert.AreEqual(new[] { 0, -1, 1 }, locks);
        }

        [Test]
        public void U3a_Tuner_Power_Off_Silences_And_Unlocks()
        {
            var t = MakeTuner();
            t.SetFrequencyTenths(913);
            Assert.IsTrue(t.IsLocked);

            var locks = new List<int>();
            var powers = new List<bool>();
            t.LockChanged += i => locks.Add(i);
            t.PowerChanged += p => powers.Add(p);

            t.SetPowered(false);
            t.SetPowered(false);   // no change: no extra event
            Assert.AreEqual(0f, t.SignalStrength, Tol);
            Assert.AreEqual(0f, t.StaticAmount, Tol);
            Assert.IsFalse(t.IsLocked);

            t.SetPowered(true);
            Assert.IsTrue(t.IsLocked, "lock returns with power at the same frequency");
            Assert.AreEqual(1f, t.SignalStrength, Tol);

            CollectionAssert.AreEqual(new[] { false, true }, powers);
            CollectionAssert.AreEqual(new[] { -1, 0 }, locks);
        }

        [Test]
        public void U3a_Tuner_Nearest_Signal_Wins_And_Ties_Pick_The_First_Added()
        {
            var t = new TSF_RadioTuner();
            t.AddSignal(new TSF_RadioSignal("x", 920));
            t.AddSignal(new TSF_RadioSignal("y", 924));
            t.SetPowered(true);

            t.SetFrequencyTenths(923);   // y is nearest (1 away), x is 3 away
            Assert.AreEqual("y", t.LockedSignalId);

            t.SetFrequencyTenths(922);   // tie (2 and 2): first added (x), outside the lock zone
            Assert.IsFalse(t.IsLocked);
            Assert.AreEqual(1f - 1f / 9f, t.SignalStrength, Tol);
        }

        [Test]
        public void U3a_Tuner_Volume_Is_Clamped_To_Zero_One()
        {
            var t = new TSF_RadioTuner();
            t.SetVolume(2f);
            Assert.AreEqual(1f, t.Volume, Tol);
            t.SetVolume(-1f);
            Assert.AreEqual(0f, t.Volume, Tol);
            t.SetVolume(0.25f);
            Assert.AreEqual(0.25f, t.Volume, Tol);
        }

        [Test]
        public void U3a_Tuner_Rejects_Bad_Input()
        {
            var t = new TSF_RadioTuner();
            t.AddSignal(new TSF_RadioSignal("a", 913));

            Assert.Throws<ArgumentException>(() => t.AddSignal(new TSF_RadioSignal("", 950)));
            Assert.Throws<ArgumentException>(() => t.AddSignal(new TSF_RadioSignal(null, 950)));
            Assert.Throws<ArgumentOutOfRangeException>(() => t.AddSignal(new TSF_RadioSignal("low", 879)));
            Assert.Throws<ArgumentOutOfRangeException>(() => t.AddSignal(new TSF_RadioSignal("high", 1081)));
            Assert.Throws<ArgumentException>(() => t.AddSignal(new TSF_RadioSignal("other", 913)), "duplicate frequency");
            Assert.Throws<ArgumentException>(() => t.AddSignal(new TSF_RadioSignal("a", 950)), "duplicate id");
            Assert.AreEqual(1, t.Signals.Count, "rejected signals must not be added");

            Assert.Throws<ArgumentOutOfRangeException>(() => new TSF_RadioTuner(-1, 10));
            Assert.Throws<ArgumentOutOfRangeException>(() => new TSF_RadioTuner(5, 5));
            Assert.Throws<ArgumentOutOfRangeException>(() => new TSF_RadioTuner(5, 3));
        }

        [Test]
        public void U3a_Tuner_Boundary_Signals_Are_Accepted_And_Received()
        {
            var t = new TSF_RadioTuner();
            t.AddSignal(new TSF_RadioSignal("low_edge", 880));
            t.AddSignal(new TSF_RadioSignal("high_edge", 1080));
            t.SetPowered(true);

            t.SetFrequencyTenths(880);
            Assert.AreEqual("low_edge", t.LockedSignalId);
            t.SetFrequencyTenths(1080);
            Assert.AreEqual("high_edge", t.LockedSignalId);
        }

        [Test]
        public void U3a_Tuner_ClearSignals_Drops_Lock_And_Strength()
        {
            var t = MakeTuner();
            t.SetFrequencyTenths(913);
            Assert.IsTrue(t.IsLocked);

            t.ClearSignals();
            Assert.IsFalse(t.IsLocked);
            Assert.AreEqual(0f, t.SignalStrength, Tol);
            Assert.AreEqual(1f, t.StaticAmount, Tol, "powered with nothing to receive is pure static");
        }
    }
}
