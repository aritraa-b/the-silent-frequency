using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using TSF.Gameplay;
using TSF.Player;
using UnityEngine;
using UnityEngine.TestTools;

namespace TSF.Tests.U4a.PlayMode
{
    /// <summary>The two notes shown before the game starts.</summary>
    public class TSF_U4c_IntroTests
    {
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

        [UnityTest]
        public IEnumerator U4c_Intro_Starts_On_The_Mission_Note()
        {
            TSF_IntroNotes intro = Make<TSF_IntroNotes>("intro");
            yield return null;
            Assert.IsTrue(intro.IsShowing);
            Assert.AreEqual(TSF_IntroNotes.MissionPage, intro.Page);
        }

        [Test]
        public void U4c_Next_Then_Enter_Finishes_The_Intro()
        {
            TSF_IntroNotes intro = Make<TSF_IntroNotes>("intro");
            intro.Begin();
            Assert.AreEqual(TSF_IntroNotes.MissionPage, intro.Page);

            intro.Advance();                                         // NEXT
            Assert.IsTrue(intro.IsShowing);
            Assert.AreEqual(TSF_IntroNotes.ControlsPage, intro.Page);

            intro.Advance();                                         // ENTER
            Assert.IsFalse(intro.IsShowing);
            Assert.AreEqual(TSF_IntroNotes.Finished, intro.Page);

            intro.Advance();                                         // nothing left to advance
            Assert.AreEqual(TSF_IntroNotes.Finished, intro.Page);
        }

        [Test]
        public void U4c_Player_Controls_Are_Frozen_During_The_Notes_And_Return_After()
        {
            TSF_CursorLock cursor = Make<TSF_CursorLock>("cursor");
            Assert.IsTrue(cursor.enabled);

            TSF_IntroNotes intro = Make<TSF_IntroNotes>("intro");
            intro.Begin();
            Assert.IsFalse(cursor.enabled, "frozen while the notes are up");
            Assert.GreaterOrEqual(intro.FrozenCount, 1);

            intro.Advance();
            Assert.IsFalse(cursor.enabled, "still frozen on the controls note");

            intro.Advance();
            Assert.IsTrue(cursor.enabled, "the game starts: controls return");
            Assert.AreEqual(0, intro.FrozenCount);
        }

        [Test]
        public void U4c_Disabling_The_Intro_Never_Leaves_The_Player_Frozen()
        {
            TSF_CursorLock cursor = Make<TSF_CursorLock>("cursor");
            TSF_IntroNotes intro = Make<TSF_IntroNotes>("intro");
            intro.Begin();
            intro.enabled = false;
            Assert.IsTrue(cursor.enabled);
        }

        [Test]
        public void U4c_Notes_Have_Mission_And_Control_Text()
        {
            TSF_IntroNotes intro = Make<TSF_IntroNotes>("intro");
            StringAssert.Contains("MISSION", intro.MissionText);
            foreach (string key in new[] { "W A S D", "Shift", "|E", "|F", "|J", "Esc" })
                StringAssert.Contains(key, intro.ControlsText);
        }
    }
}
