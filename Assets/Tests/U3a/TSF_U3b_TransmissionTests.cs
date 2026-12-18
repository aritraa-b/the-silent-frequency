using System.Collections;
using NUnit.Framework;
using TSF.Interaction;
using TSF.Radio;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
#endif

namespace TSF.Tests.U3a.PlayMode
{
    /// <summary>
    /// U3b: transmissions as data, subtitle playback, and the journal.
    /// </summary>
    public class TSF_U3b_TransmissionTests
    {
        private const string RadioScenePath = "Assets/Scenes/TSF_U3a_RadioTest.unity";
        private readonly System.Collections.Generic.List<Object> _spawned = new System.Collections.Generic.List<Object>();

        private TSF_Transmission MakeTransmission(string id, string title, int frequencyTenths, string clue, string fragment, params float[] seconds)
        {
            var t = ScriptableObject.CreateInstance<TSF_Transmission>();
            var lines = new TSF_TransmissionLine[seconds.Length];
            for (int i = 0; i < seconds.Length; i++) lines[i] = new TSF_TransmissionLine(id + " line " + i, seconds[i]);
            t.Configure(id, title, frequencyTenths, lines, clue, fragment);
            _spawned.Add(t);
            return t;
        }

        private TSF_TransmissionSet MakeSet(params TSF_Transmission[] items)
        {
            var set = ScriptableObject.CreateInstance<TSF_TransmissionSet>();
            set.Configure(items);
            _spawned.Add(set);
            return set;
        }

        private TSF_TransmissionSet MakeStandardSet()
        {
            return MakeSet(
                MakeTransmission("signal_a", "Alpha", 913, "Alpha clue", "1", 2f, 3f),
                MakeTransmission("signal_b", "Beta", 977, "Beta clue", "2", 1f),
                MakeTransmission("signal_c", "Gamma", 1042, "Gamma clue", "3", 1f, 1f, 1f));
        }

        [TearDown]
        public void TearDown()
        {
            foreach (Object o in _spawned)
            {
                if (o != null) Object.Destroy(o);
            }
            _spawned.Clear();
        }

        // ------------------------------------------------------------------ data

        [Test]
        public void U3b_Data_Transmission_Reports_Its_Fields_And_Duration()
        {
            TSF_Transmission t = MakeTransmission("signal_a", "Alpha", 913, "clue", "7", 2f, 3f, 0f);
            Assert.AreEqual("signal_a", t.Id);
            Assert.AreEqual("Alpha", t.Title);
            Assert.AreEqual(913, t.FrequencyTenths);
            Assert.AreEqual(91.3f, t.FrequencyMHz, 1e-4f);
            Assert.AreEqual(3, t.Lines.Count);
            Assert.AreEqual("clue", t.ClueSummary);
            Assert.AreEqual("7", t.ClueFragment);
            Assert.AreEqual(2f + 3f + 0.1f, t.TotalSeconds, 1e-4f, "a zero-length line counts as 0.1 s");
        }

        [Test]
        public void U3b_Data_Set_Lookup_And_Validation()
        {
            TSF_TransmissionSet set = MakeStandardSet();
            Assert.AreEqual(3, set.Count);
            Assert.AreEqual("Beta", set.FindById("signal_b").Title);
            Assert.IsNull(set.FindById("nope"));
            Assert.IsNull(set.FindById(null));
            Assert.IsTrue(set.Validate(out string error), error);

            var dupFrequency = MakeSet(
                MakeTransmission("x", "X", 913, "", "", 1f),
                MakeTransmission("y", "Y", 913, "", "", 1f));
            Assert.IsFalse(dupFrequency.Validate(out error));
            StringAssert.Contains("duplicate frequency", error);

            var dupId = MakeSet(
                MakeTransmission("x", "X", 913, "", "", 1f),
                MakeTransmission("x", "Y", 920, "", "", 1f));
            Assert.IsFalse(dupId.Validate(out error));
            StringAssert.Contains("duplicate id", error);

            var noLines = MakeSet(MakeTransmission("x", "X", 913, "", ""));
            Assert.IsFalse(noLines.Validate(out error));
            StringAssert.Contains("no lines", error);

            var outOfRange = MakeSet(MakeTransmission("x", "X", 2000, "", "", 1f));
            Assert.IsFalse(outOfRange.Validate(out error));
            StringAssert.Contains("outside", error);

            var withNull = MakeSet(new TSF_Transmission[] { null });
            Assert.IsFalse(withNull.Validate(out error));
            StringAssert.Contains("null", error);

            Assert.IsTrue(MakeSet().Validate(out error), "an empty set is valid");
        }

        // ------------------------------------------------------------------ playback timeline

        [Test]
        public void U3b_Playback_Advances_Lines_And_Completes_Once()
        {
            TSF_TransmissionSet set = MakeStandardSet();
            TSF_Transmission a = set.FindById("signal_a");   // lines of 2 s and 3 s
            var pb = new TSF_TransmissionPlayback();
            int heard = 0;
            pb.Completed += _ => heard++;

            pb.Start(a);
            Assert.IsTrue(pb.IsPlaying);
            Assert.AreEqual(0, pb.LineIndex);
            Assert.AreEqual("signal_a line 0", pb.CurrentText);

            pb.Tick(1.9f);
            Assert.AreEqual(0, pb.LineIndex);
            pb.Tick(0.2f);
            Assert.AreEqual(1, pb.LineIndex);
            Assert.AreEqual("signal_a line 1", pb.CurrentText);
            pb.Tick(2.8f);
            Assert.AreEqual(1, pb.LineIndex);
            Assert.AreEqual(0, heard);

            pb.Tick(0.2f);
            Assert.IsFalse(pb.IsPlaying);
            Assert.IsTrue(pb.IsComplete);
            Assert.AreEqual("", pb.CurrentText);
            Assert.AreEqual(1, heard);

            pb.Tick(10f);
            Assert.AreEqual(1, heard, "completion is reported once");

            pb.Stop();
            Assert.IsFalse(pb.IsComplete);
            pb.Start(a);
            Assert.IsTrue(pb.IsPlaying, "can be played again after stopping");
            Assert.AreEqual(0, pb.LineIndex);
        }

        [Test]
        public void U3b_Playback_Handles_Big_Steps_Short_Lines_And_Empty_Input()
        {
            TSF_TransmissionSet set = MakeStandardSet();
            var pb = new TSF_TransmissionPlayback();
            int heard = 0;
            pb.Completed += _ => heard++;

            // A long frame can skip lines (1 s lines, tick 2.5 s lands on the third).
            pb.Start(set.FindById("signal_c"));
            pb.Tick(2.5f);
            Assert.AreEqual(2, pb.LineIndex);
            pb.Tick(0.6f);
            Assert.IsTrue(pb.IsComplete);
            Assert.AreEqual(1, heard);

            // A zero-second line is treated as 0.1 s, never an endless loop.
            TSF_Transmission quick = MakeTransmission("q", "Q", 900, "", "", 0f);
            pb.Start(quick);
            pb.Tick(0.05f);
            Assert.IsTrue(pb.IsPlaying);
            pb.Tick(0.1f);
            Assert.IsTrue(pb.IsComplete);
            Assert.AreEqual(2, heard);

            // Null does nothing; a transmission with no lines completes immediately.
            pb.Start(null);
            Assert.IsFalse(pb.IsPlaying);
            Assert.AreEqual(2, heard);
            pb.Start(MakeTransmission("empty", "Empty", 901, "", ""));
            Assert.IsTrue(pb.IsComplete);
            Assert.AreEqual(3, heard);

            // Ticking with nothing playing or with a non-positive step is harmless.
            pb.Stop();
            Assert.DoesNotThrow(() => pb.Tick(1f));
            pb.Start(set.FindById("signal_b"));
            pb.Tick(0f);
            pb.Tick(-1f);
            Assert.IsTrue(pb.IsPlaying);
        }

        // ------------------------------------------------------------------ journal book

        [Test]
        public void U3b_ClueBook_Keeps_Order_And_Rejects_Duplicates()
        {
            var book = new TSF_ClueBook();
            int added = 0;
            book.Added += _ => added++;

            Assert.IsTrue(book.Add(new TSF_ClueEntry("a", "Alpha", "first", "1")));
            Assert.IsTrue(book.Add(new TSF_ClueEntry("b", "Beta", "second", "2")));
            Assert.IsFalse(book.Add(new TSF_ClueEntry("a", "Alpha again", "dup", "9")), "duplicate id");
            Assert.IsFalse(book.Add(null));
            Assert.IsFalse(book.Add(new TSF_ClueEntry("", "No id", "", "")));

            Assert.AreEqual(2, book.Count);
            Assert.AreEqual(2, added);
            Assert.IsTrue(book.Contains("b"));
            Assert.IsFalse(book.Contains("c"));
            Assert.AreEqual("Alpha", book.Entries[0].Title, "entries stay in the order earned");
            Assert.AreEqual("2", book.Entries[1].Fragment);
        }

        // ------------------------------------------------------------------ receiver, player, journal together

        private sealed class Rig
        {
            public GameObject Root;
            public TSF_Dial Coarse, Fine, Volume;
            public TSF_ToggleSwitch Power;
            public TSF_RadioReceiver Receiver;
            public TSF_TransmissionPlayer Player;
            public TSF_ClueLog Log;
        }

        private Rig MakeRig(TSF_TransmissionSet set)
        {
            var rig = new Rig { Root = new GameObject("TransmissionRig") };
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
            rig.Receiver.SetTransmissions(set);
            rig.Player = rig.Root.AddComponent<TSF_TransmissionPlayer>();
            rig.Log = rig.Root.AddComponent<TSF_ClueLog>();

            rig.Fine.SetValue(18, instant: true);    // fine dial centred: no offset
            rig.Volume.SetValue(35, instant: true);  // full volume
            return rig;
        }

        [Test]
        public void U3b_Receiver_Puts_The_Transmissions_On_The_Dial()
        {
            TSF_TransmissionSet set = MakeStandardSet();
            Rig rig = MakeRig(set);

            var signals = rig.Receiver.Tuner.Signals;
            Assert.AreEqual(3, signals.Count);
            Assert.AreEqual("signal_a", signals[0].Id);
            Assert.AreEqual(913, signals[0].FrequencyTenths);
            Assert.AreEqual(1042, signals[2].FrequencyTenths);
            Assert.AreEqual("Beta", rig.Receiver.FindTransmission("signal_b").Title);
            Assert.IsNull(rig.Receiver.FindTransmission("missing"));

            // Removing the set falls back to the three placeholder signals.
            rig.Receiver.SetTransmissions(null);
            Assert.AreEqual(3, rig.Receiver.Tuner.Signals.Count);
            Assert.IsNull(rig.Receiver.FindTransmission("signal_a"));
        }

        [Test]
        public void U3b_Subtitles_Play_Only_While_Locked_Loud_Enough_And_Powered()
        {
            Rig rig = MakeRig(MakeStandardSet());

            rig.Coarse.SetValue(6, instant: true);   // 914 -> inside the lock zone of 91.3
            rig.Player.Advance(0.1f);
            Assert.IsNull(rig.Player.ActiveSignalId, "radio is off");
            Assert.IsFalse(rig.Player.Playback.IsPlaying);

            rig.Power.SetState(true, instant: true);
            rig.Player.Advance(0.1f);
            Assert.AreEqual("signal_a", rig.Player.ActiveSignalId);
            Assert.IsTrue(rig.Player.Playback.IsPlaying);
            Assert.AreEqual("signal_a line 0", rig.Player.Playback.CurrentText);

            rig.Volume.SetValue(0, instant: true);
            rig.Player.Advance(0.1f);
            Assert.IsNull(rig.Player.ActiveSignalId, "volume down to silence stops it");
            Assert.IsFalse(rig.Player.Playback.IsPlaying);

            rig.Volume.SetValue(35, instant: true);
            rig.Coarse.SetValue(12, instant: true);  // far from every signal
            rig.Player.Advance(0.1f);
            Assert.IsNull(rig.Player.ActiveSignalId, "detuned");

            rig.Coarse.SetValue(6, instant: true);
            rig.Player.Advance(0.1f);
            Assert.IsTrue(rig.Player.Playback.IsPlaying);
            rig.Power.SetState(false, instant: true);
            rig.Player.Advance(0.1f);
            Assert.IsFalse(rig.Player.Playback.IsPlaying, "switched off");
        }

        [Test]
        public void U3b_Hearing_A_Transmission_To_The_End_Adds_One_Journal_Entry()
        {
            Rig rig = MakeRig(MakeStandardSet());
            int heard = 0;
            rig.Player.TransmissionHeard += _ => heard++;

            rig.Power.SetState(true, instant: true);
            rig.Coarse.SetValue(6, instant: true);           // lock signal_a (lines of 2 s and 3 s)
            rig.Player.Advance(0.1f);
            rig.Player.Advance(2.1f);
            Assert.AreEqual(0, rig.Log.Book.Count, "not finished yet");
            rig.Player.Advance(3.1f);

            Assert.AreEqual(1, heard);
            Assert.AreEqual(1, rig.Log.Book.Count);
            TSF_ClueEntry entry = rig.Log.Book.Entries[0];
            Assert.AreEqual("signal_a", entry.Id);
            Assert.AreEqual("Alpha", entry.Title);
            Assert.AreEqual("Alpha clue", entry.Summary);
            Assert.AreEqual("1", entry.Fragment);

            // Detune and come back: it plays again, but the journal does not duplicate it.
            rig.Coarse.SetValue(12, instant: true);
            rig.Player.Advance(0.1f);
            Assert.IsFalse(rig.Player.Playback.IsPlaying);
            rig.Coarse.SetValue(6, instant: true);
            rig.Player.Advance(0.1f);
            Assert.IsTrue(rig.Player.Playback.IsPlaying, "starts again from the beginning");
            Assert.AreEqual(0, rig.Player.Playback.LineIndex);
            rig.Player.Advance(10f);
            Assert.AreEqual(2, heard, "heard twice");
            Assert.AreEqual(1, rig.Log.Book.Count, "but only one journal entry");
        }

        [Test]
        public void U3b_Interrupted_Transmission_Earns_Nothing()
        {
            Rig rig = MakeRig(MakeStandardSet());
            rig.Power.SetState(true, instant: true);
            rig.Coarse.SetValue(6, instant: true);
            rig.Player.Advance(0.1f);
            rig.Player.Advance(3f);                           // into the second line
            rig.Coarse.SetValue(12, instant: true);           // detune before the end
            rig.Player.Advance(0.1f);
            Assert.AreEqual(0, rig.Log.Book.Count);
        }

        // ------------------------------------------------------------------ built scene

#if UNITY_EDITOR
        [UnityTest]
        public IEnumerator U3b_Scene_Transmissions_Are_Wired_And_Earn_A_Journal_Entry()
        {
            if (!System.IO.File.Exists(RadioScenePath))
            {
                Assert.Ignore("Scene not built yet. In Unity run the menu: TSF > U3a > Build TSF_U3a_RadioTest Scene.");
            }

            var assetSet = AssetDatabase.LoadAssetAtPath<TSF_TransmissionSet>("Assets/Data/Transmissions/TransmissionSet_Station.asset");
            Assert.IsNotNull(assetSet, "transmission set asset missing: rebuild the scene with TSF > U3a > Build TSF_U3a_RadioTest Scene.");
            Assert.IsTrue(assetSet.Validate(out string error), "set on disk is invalid: " + error);
            Assert.AreEqual(3, assetSet.Count);

            yield return EditorSceneManager.LoadSceneInPlayMode(
                RadioScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            yield return null;

            GameObject console = GameObject.Find("TSF_Prop_RadioConsole");
            var receiver = console.GetComponent<TSF_RadioReceiver>();
            var player = console.GetComponent<TSF_TransmissionPlayer>();
            var log = console.GetComponent<TSF_ClueLog>();
            receiver.SetMainPower(true);   // the scene starts without main power (the power puzzle)
            Assert.IsNotNull(player, "TSF_TransmissionPlayer missing: rebuild the scene.");
            Assert.IsNotNull(log, "TSF_ClueLog missing: rebuild the scene.");
            Assert.IsNotNull(receiver.Transmissions, "no transmission set assigned: rebuild the scene.");
            Assert.AreEqual(3, receiver.Tuner.Signals.Count);
            Assert.AreEqual(913, receiver.Tuner.Signals[0].FrequencyTenths);
            Assert.AreEqual(0, log.Book.Count);

            GameObject.Find("TSF_Prop_RadioConsole_Dial_3").GetComponent<TSF_Dial>().SetValue(35, instant: true);
            GameObject.Find("TSF_Prop_RadioConsole_Dial_1").GetComponent<TSF_Dial>().SetValue(6, instant: true);
            GameObject.Find("TSF_Prop_RadioConsole_PowerSwitch").GetComponent<TSF_ToggleSwitch>().SetState(true, instant: true);
            yield return null;

            Assert.AreEqual("signal_a", receiver.Tuner.LockedSignalId);
            player.Advance(60f);                              // far longer than the 16 s message
            Assert.AreEqual(1, log.Book.Count);
            Assert.AreEqual("signal_a", log.Book.Entries[0].Id);
            Assert.AreEqual("7", log.Book.Entries[0].Fragment);
        }
#endif
    }
}
