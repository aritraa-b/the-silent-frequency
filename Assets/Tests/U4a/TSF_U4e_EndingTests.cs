using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using TSF.Gameplay;
using TSF.Player;
using TSF.Radio;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

#if UNITY_EDITOR
using UnityEditor.SceneManagement;
#endif

namespace TSF.Tests.U4a.PlayMode
{
    /// <summary>U4b: the transmitter keypad, the tower's answer and the escape.</summary>
    public class TSF_U4e_EndingTests
    {
        private const string RadioScenePath = "Assets/Scenes/TSF_U3a_RadioTest.unity";
        private readonly List<GameObject> _spawned = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject go in _spawned)
            {
                if (go != null) Object.Destroy(go);
            }
            _spawned.Clear();
        }

        private T Make<T>(string name) where T : Component
        {
            var go = new GameObject(name);
            _spawned.Add(go);
            return go.AddComponent<T>();
        }

        private static void Type(TSF_EndingSequence e, string digits)
        {
            foreach (char c in digits) e.PressDigit(c - '0');
        }

        // ------------------------------------------------------------------ pure keypad logic

        [Test]
        public void U4e_Code_Types_Backspaces_And_Pads_The_Display()
        {
            var code = new TSF_TransmitterCode("739");
            Assert.AreEqual("_ _ _", code.Display());
            Assert.IsTrue(code.Append(7));
            Assert.AreEqual("7 _ _", code.Display());
            Assert.IsTrue(code.Append(3));
            code.Backspace();
            Assert.AreEqual("7", code.Entry);
            Assert.IsFalse(code.Append(10), "not a digit");
            Assert.IsFalse(code.Append(-1));
            code.Append(3);
            code.Append(9);
            Assert.IsFalse(code.Append(1), "full");
            Assert.AreEqual("739", code.Entry);
            code.Clear();
            Assert.AreEqual("", code.Entry);
            code.Backspace();                                        // empty: harmless
            Assert.AreEqual("", code.Entry);
        }

        [Test]
        public void U4e_Code_Submit_Incomplete_Wrong_And_Correct()
        {
            var code = new TSF_TransmitterCode("739");
            code.Append(7);
            Assert.AreEqual(TSF_TransmitterCode.Result.Incomplete, code.Submit());
            Assert.AreEqual(0, code.Attempts, "an unfinished entry is not an attempt");

            code.Append(9);
            code.Append(3);                                          // 793: right digits, wrong order
            Assert.AreEqual(TSF_TransmitterCode.Result.Wrong, code.Submit());
            Assert.AreEqual(1, code.Attempts);
            Assert.AreEqual("", code.Entry, "a wrong entry is cleared");

            foreach (int d in new[] { 7, 3, 9 }) code.Append(d);
            Assert.AreEqual(TSF_TransmitterCode.Result.Correct, code.Submit());
            Assert.AreEqual(2, code.Attempts);
        }

        // ------------------------------------------------------------------ the sequence

        [Test]
        public void U4e_Keypad_Opens_Freezes_The_Player_And_Cancels()
        {
            TSF_CursorLock cursor = Make<TSF_CursorLock>("cursor");
            TSF_EndingSequence ending = Make<TSF_EndingSequence>("ending");
            Assert.AreEqual(TSF_EndingSequence.EndingState.Waiting, ending.State);

            ending.PressDigit(1);                                    // keys do nothing while closed
            Assert.AreEqual("", ending.CodeEntry);

            ending.OpenKeypad();
            Assert.AreEqual(TSF_EndingSequence.EndingState.Keypad, ending.State);
            Assert.IsFalse(cursor.enabled, "frozen while typing");

            ending.CloseKeypad();
            Assert.AreEqual(TSF_EndingSequence.EndingState.Waiting, ending.State);
            Assert.IsTrue(cursor.enabled, "controls return");
        }

        [Test]
        public void U4e_Wrong_Code_Is_Denied_Cleared_And_Keeps_The_Keypad_Open()
        {
            TSF_EndingSequence ending = Make<TSF_EndingSequence>("ending");
            ending.OpenKeypad();

            ending.Submit();
            StringAssert.Contains("3 digits", ending.Status);

            Type(ending, "123");
            ending.Submit();
            Assert.AreEqual("ACCESS DENIED", ending.Status);
            Assert.AreEqual(TSF_EndingSequence.EndingState.Keypad, ending.State);
            Assert.AreEqual("", ending.CodeEntry);
            Assert.AreEqual(1, ending.Attempts);

            Type(ending, "7");
            Assert.AreEqual("", ending.Status, "typing clears the message");
            ending.CloseKeypad();
        }

        [Test]
        public void U4e_Right_Code_Makes_The_Tower_Answer_And_Sets_The_Escape_Objective()
        {
            TSF_CursorLock cursor = Make<TSF_CursorLock>("cursor");
            TSF_GameHud hud = Make<TSF_GameHud>("hud");
            TSF_EndingSequence ending = Make<TSF_EndingSequence>("ending");
            ending.Configure(hud, null);

            ending.OpenKeypad();
            Type(ending, "739");
            ending.Submit();

            Assert.AreEqual(TSF_EndingSequence.EndingState.Answered, ending.State);
            Assert.IsTrue(cursor.enabled, "the player is free to run");
            StringAssert.Contains("gate", hud.Objective);
            Assert.AreEqual("TRANSMISSION SENT", hud.CurrentMessage);

            ending.OpenKeypad();                                     // cannot be opened again
            Assert.AreEqual(TSF_EndingSequence.EndingState.Answered, ending.State);
        }

        [Test]
        public void U4e_Tower_Speaks_In_Order_Then_Goes_Quiet()
        {
            Assert.AreEqual("[ static ]", TSF_EndingSequence.TowerLineAt(0.2f, 14f));
            Assert.AreEqual("...we hear you.", TSF_EndingSequence.TowerLineAt(2f, 14f));
            Assert.AreEqual("Stay where you are.", TSF_EndingSequence.TowerLineAt(6f, 14f));
            Assert.AreEqual("We are coming for you.", TSF_EndingSequence.TowerLineAt(10f, 14f));
            Assert.AreEqual("", TSF_EndingSequence.TowerLineAt(14f, 14f));
            Assert.AreEqual("", TSF_EndingSequence.TowerLineAt(-1f, 14f));
        }

        [Test]
        public void U4e_Escape_Zone_Only_Works_After_The_Tower_Answers()
        {
            TSF_EndingSequence ending = Make<TSF_EndingSequence>("ending");
            var inZone = new Vector3(3.2f, 1f, 48.6f);                 // the truck at the bottom of the road
            Assert.IsFalse(ending.TryEscapeAt(inZone), "no escape before the code is sent");
            Assert.AreEqual(TSF_EndingSequence.EndingState.Waiting, ending.State);

            ending.OpenKeypad();
            Type(ending, "739");
            ending.Submit();

            Assert.IsFalse(ending.TryEscapeAt(new Vector3(0f, 1f, -6f)), "inside the station");
            Assert.IsFalse(ending.TryEscapeAt(new Vector3(0.9f, 1f, 2f)), "at the gate, not through it yet");
            Assert.IsFalse(ending.GatePassed);
            Assert.IsFalse(ending.TryEscapeAt(new Vector3(0.9f, 1f, 7f)), "through the gate is a checkpoint, not the end");
            Assert.IsTrue(ending.GatePassed);
            Assert.IsFalse(ending.TryEscapeAt(new Vector3(2f, 1f, 30f)), "half way down the road");
            Assert.AreEqual(TSF_EndingSequence.EndingState.Answered, ending.State);

            Assert.IsTrue(ending.TryEscapeAt(inZone));
            Assert.AreEqual(TSF_EndingSequence.EndingState.Escaped, ending.State);
        }

        [Test]
        public void U4e_Escaping_Freezes_The_Player_And_Hides_The_Objective()
        {
            TSF_CursorLock cursor = Make<TSF_CursorLock>("cursor");
            TSF_GameHud hud = Make<TSF_GameHud>("hud");
            TSF_EndingSequence ending = Make<TSF_EndingSequence>("ending");
            ending.Configure(hud, null);
            ending.OpenKeypad();
            Type(ending, "739");
            ending.Submit();
            Assert.IsTrue(hud.ObjectiveVisible);

            ending.TryEscapeAt(new Vector3(3.2f, 1f, 48.6f));
            Assert.IsFalse(cursor.enabled, "the end card owns the screen");
            Assert.IsFalse(hud.ObjectiveVisible);

            ending.Tick(10f);
            Assert.AreEqual(TSF_EndingSequence.EndingState.Escaped, ending.State);
        }

        [Test]
        public void U4e_Journal_Completion_Updates_The_Objective()
        {
            TSF_GameHud hud = Make<TSF_GameHud>("hud");
            TSF_ClueLog log = MakeClueLog();
            TSF_EndingSequence ending = Make<TSF_EndingSequence>("ending");
            ending.Configure(hud, log);

            log.Book.Add(new TSF_ClueEntry("a", "A", "s", "7"));
            log.Book.Add(new TSF_ClueEntry("b", "B", "s", "3"));
            Assert.IsFalse(hud.Objective.Contains("SEND"), "two of three: no change yet");

            log.Book.Add(new TSF_ClueEntry("c", "C", "s", "9"));
            StringAssert.Contains("SEND", hud.Objective);
        }

        private TSF_ClueLog MakeClueLog()
        {
            var go = new GameObject("clues");
            _spawned.Add(go);
            go.AddComponent<TSF_TransmissionPlayer>();
            return go.AddComponent<TSF_ClueLog>();
        }

        // ------------------------------------------------------------------ the SEND button

        [Test]
        public void U4e_Send_Button_Needs_Power_Then_Opens_The_Keypad()
        {
            TSF_GameHud hud = Make<TSF_GameHud>("hud");
            TSF_PowerGrid grid = Make<TSF_PowerGrid>("grid");
            TSF_EndingSequence ending = Make<TSF_EndingSequence>("ending");
            TSF_TransmitterConsole console = Make<TSF_TransmitterConsole>("send");
            console.Configure(grid, hud, ending);

            console.OnPressed();                                     // no power
            Assert.AreEqual(TSF_EndingSequence.EndingState.Waiting, ending.State);
            StringAssert.Contains("no power", hud.CurrentMessage);

            grid.RestorePowerNow();
            console.OnPressed();
            Assert.AreEqual(TSF_EndingSequence.EndingState.Keypad, ending.State);
            ending.CloseKeypad();
        }

        // ------------------------------------------------------------------ built scene

#if UNITY_EDITOR
        [UnityTest]
        public IEnumerator U4e_Scene_Has_The_Ending_Wired()
        {
            if (!System.IO.File.Exists(RadioScenePath))
                Assert.Ignore("Scene not built yet. In Unity run the menu: TSF > U3a > Build TSF_U3a_RadioTest Scene.");

            yield return EditorSceneManager.LoadSceneInPlayMode(RadioScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            yield return null;

            GameObject systems = GameObject.Find("TSF_GameSystems");
            Assert.IsNotNull(systems, "TSF_GameSystems missing: rebuild the scene.");
            Assert.IsNotNull(systems.GetComponent<TSF_EndingSequence>(), "TSF_EndingSequence missing: rebuild the scene.");

            GameObject send = GameObject.Find("TSF_Prop_RadioConsole_Button_6");
            Assert.IsNotNull(send, "console button 6 missing");
            Assert.IsNotNull(send.GetComponent<TSF_TransmitterConsole>(), "SEND button not wired: rebuild the scene.");
        }
#endif
    }
}
