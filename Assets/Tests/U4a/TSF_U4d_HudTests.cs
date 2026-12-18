using NUnit.Framework;
using TSF.Gameplay;
using UnityEngine;

namespace TSF.Tests.U4a.PlayMode
{
    /// <summary>The objective box is hidden by default, shown briefly for a new objective, and toggled with a key.</summary>
    public class TSF_U4d_HudTests
    {
        private GameObject _go;

        [TearDown]
        public void TearDown()
        {
            if (_go != null) Object.Destroy(_go);
        }

        private TSF_GameHud NewHud()
        {
            _go = new GameObject("hud");
            return _go.AddComponent<TSF_GameHud>();
        }

        [Test]
        public void U4d_Objective_Is_Hidden_Until_There_Is_One()
        {
            TSF_GameHud hud = NewHud();
            Assert.IsFalse(hud.ObjectiveVisible, "clean screen by default");
        }

        [Test]
        public void U4d_New_Objective_Shows_Then_Hides_Itself()
        {
            TSF_GameHud hud = NewHud();
            hud.Objective = "Find the fuse";
            Assert.IsTrue(hud.ObjectiveVisible);

            hud.Tick(100f);                       // timer starts
            hud.Tick(103f);
            Assert.IsTrue(hud.ObjectiveVisible, "still showing after 3 s");
            hud.Tick(107f);
            Assert.IsFalse(hud.ObjectiveVisible, "gone after about 6 s");
            Assert.AreEqual("Find the fuse", hud.Objective, "the text is kept for the key");
        }

        [Test]
        public void U4d_Key_Toggles_The_Objective_And_It_Stays_Until_Toggled_Off()
        {
            TSF_GameHud hud = NewHud();
            hud.Objective = "Find the fuse";
            hud.Tick(0f);
            hud.Tick(10f);
            Assert.IsFalse(hud.ObjectiveVisible);

            hud.ToggleObjective();                // press O
            Assert.IsTrue(hud.ObjectiveVisible);
            hud.Tick(20f);
            hud.Tick(60f);
            Assert.IsTrue(hud.ObjectiveVisible, "shown by the key: stays");

            hud.ToggleObjective();
            Assert.IsFalse(hud.ObjectiveVisible);
        }

        [Test]
        public void U4d_Same_Objective_Text_Does_Not_Pop_Up_Again()
        {
            TSF_GameHud hud = NewHud();
            hud.Objective = "Find the fuse";
            hud.Tick(0f);
            hud.Tick(10f);
            hud.Objective = "Find the fuse";
            Assert.IsFalse(hud.ObjectiveVisible);

            hud.Objective = "Seat the fuse";
            Assert.IsTrue(hud.ObjectiveVisible, "a different objective does");
        }

        [Test]
        public void U4d_Timer_Waits_While_The_Intro_Notes_Are_Up()
        {
            TSF_GameHud hud = NewHud();
            var introGo = new GameObject("intro");
            TSF_IntroNotes intro = introGo.AddComponent<TSF_IntroNotes>();
            try
            {
                intro.Begin();
                hud.Objective = "Find the fuse";
                hud.Tick(0f);
                hud.Tick(100f);
                Assert.IsTrue(hud.ObjectiveVisible, "the clock does not run behind the notes");

                intro.Advance();
                intro.Advance();                  // game starts
                hud.Tick(100f);                   // timer starts now
                hud.Tick(107f);
                Assert.IsFalse(hud.ObjectiveVisible);
            }
            finally
            {
                Object.Destroy(introGo);
            }
        }
    }
}
