using System.Collections;
using NUnit.Framework;
using TSF.Audio;
using TSF.Gameplay;
using TSF.Listener;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

#if UNITY_EDITOR
using UnityEditor.SceneManagement;
#endif

namespace TSF.Tests.U4a.PlayMode
{
    /// <summary>U5a/U5d: what the blind Listener hears, and how it reacts.</summary>
    public class TSF_U5a_ListenerTests
    {
        private const string RadioScenePath = "Assets/Scenes/TSF_U3a_RadioTest.unity";
        private static readonly Vector3 Origin = Vector3.zero;

        private static TSF_SoundEvent Sound(float distance, float loudness, float radius, float z = 0f)
        {
            return new TSF_SoundEvent(new Vector3(distance, 0f, z), loudness, radius, TSF_SoundCategory.Footstep);
        }

        // Matches the player's real footsteps: walk 0.5 / 6 m, crouch 0.2 / 2.5 m, sprint 1.0 / 12 m.
        private static TSF_SoundEvent Walk(float distance) => Sound(distance, 0.5f, 6f);
        private static TSF_SoundEvent Crouch(float distance) => Sound(distance, 0.2f, 2.5f);
        private static TSF_SoundEvent Sprint(float distance) => Sound(distance, 1f, 12f);

        [Test]
        public void U5a_Starts_On_Patrol_And_Asks_For_A_Waypoint()
        {
            var mind = new TSF_ListenerMind();
            Assert.AreEqual(ListenerState.Patrol, mind.State);
            Assert.IsTrue(mind.NeedsPatrolPoint);

            mind.SetPatrolDestination(new Vector3(10f, 0f, 0f));
            Assert.IsFalse(mind.NeedsPatrolPoint);
            Assert.AreEqual(1.2f, mind.Speed, 1e-4f);

            mind.Tick(0.1f, new Vector3(9.5f, 0f, 0f), new Vector3(100f, 0f, 100f));
            Assert.IsTrue(mind.NeedsPatrolPoint, "arrived: wants the next waypoint");
        }

        [Test]
        public void U5a_Hears_Walking_Nearby_But_Not_Far_Or_Crouched()
        {
            var mind = new TSF_ListenerMind();
            TSF_SoundEvent walkNear = Walk(4f);
            Assert.IsTrue(mind.Hear(Origin, in walkNear));
            Assert.AreEqual(ListenerState.Investigate, mind.State);
            Assert.AreEqual(4f, mind.Destination.x, 1e-4f);

            mind = new TSF_ListenerMind();
            TSF_SoundEvent walkFar = Walk(7f);
            Assert.IsFalse(mind.Hear(Origin, in walkFar), "beyond the 6 m reach of a footstep");
            Assert.AreEqual(ListenerState.Patrol, mind.State);

            TSF_SoundEvent crouchClose = Crouch(3f);
            Assert.IsFalse(mind.Hear(Origin, in crouchClose), "a crouched step only carries 2.5 m");
            TSF_SoundEvent crouchVeryClose = Crouch(2f);
            Assert.IsTrue(mind.Hear(Origin, in crouchVeryClose));

            mind = new TSF_ListenerMind();
            TSF_SoundEvent whisper = Sound(1f, 0.02f, 50f);
            Assert.IsFalse(mind.Hear(Origin, in whisper), "too quiet to matter");
        }

        [Test]
        public void U5a_A_Louder_Closer_Sound_Replaces_The_Current_Target_But_Not_A_Weaker_One()
        {
            var mind = new TSF_ListenerMind();
            TSF_SoundEvent first = Walk(5f);
            mind.Hear(Origin, in first);
            Assert.AreEqual(5f, mind.Destination.x, 1e-4f);

            TSF_SoundEvent weaker = Sound(5.5f, 0.3f, 6f, 3f);
            Assert.IsFalse(mind.Hear(Origin, in weaker));
            Assert.AreEqual(5f, mind.Destination.x, 1e-4f, "kept walking to the first sound");

            TSF_SoundEvent stronger = Walk(2f);
            Assert.IsTrue(mind.Hear(Origin, in stronger));
            Assert.AreEqual(2f, mind.Destination.x, 1e-4f);
        }

        [Test]
        public void U5a_A_Sprint_Close_By_Starts_A_Chase_Further_Away_It_Only_Investigates()
        {
            var mind = new TSF_ListenerMind();
            TSF_SoundEvent near = Sprint(5f);
            mind.Hear(Origin, in near);
            Assert.AreEqual(ListenerState.Chase, mind.State);
            Assert.AreEqual(2.8f, mind.Speed, 1e-4f);

            mind = new TSF_ListenerMind();
            TSF_SoundEvent far = Sprint(9f);
            mind.Hear(Origin, in far);
            Assert.AreEqual(ListenerState.Investigate, mind.State);
        }

        [Test]
        public void U5a_Investigates_Then_Searches_Then_Returns_To_Patrol()
        {
            var mind = new TSF_ListenerMind();
            TSF_SoundEvent sound = Walk(4f);
            mind.Hear(Origin, in sound);
            Vector3 far = new Vector3(200f, 0f, 200f);

            mind.Tick(0.1f, new Vector3(1f, 0f, 0f), far);
            Assert.AreEqual(ListenerState.Investigate, mind.State, "still on its way");

            mind.Tick(0.1f, new Vector3(3.5f, 0f, 0f), far);
            Assert.AreEqual(ListenerState.Search, mind.State, "arrived");
            Assert.AreEqual(0f, mind.Speed, 1e-4f, "stands and listens");

            mind.Tick(7f, new Vector3(3.5f, 0f, 0f), far);
            Assert.AreEqual(ListenerState.Search, mind.State);
            mind.Tick(1.5f, new Vector3(3.5f, 0f, 0f), far);
            Assert.AreEqual(ListenerState.Patrol, mind.State, "gives up after about 8 s");
        }

        [Test]
        public void U5d_It_Is_Blind_A_Silent_Player_In_Front_Of_It_Is_Not_Noticed()
        {
            var mind = new TSF_ListenerMind();
            mind.SetPatrolDestination(new Vector3(20f, 0f, 0f));
            mind.Tick(0.1f, Origin, new Vector3(2f, 0f, 0f));
            Assert.AreEqual(ListenerState.Patrol, mind.State, "2 m away and silent: it does not know");
        }

        [Test]
        public void U5d_Touching_The_Player_Catches_Them_And_Nothing_Changes_After()
        {
            var mind = new TSF_ListenerMind();
            ListenerState last = ListenerState.Patrol;
            mind.StateChanged += (a, b) => last = b;

            TSF_SoundEvent sprint = Sprint(3f);
            mind.Hear(Origin, in sprint);
            mind.Tick(0.1f, Origin, new Vector3(2f, 0f, 0f));
            Assert.AreEqual(ListenerState.Chase, mind.State, "2 m: not yet");
            mind.Tick(0.1f, Origin, new Vector3(0.8f, 0f, 0f));
            Assert.AreEqual(ListenerState.Caught, mind.State);
            Assert.AreEqual(ListenerState.Caught, last);
            Assert.AreEqual(0f, mind.Speed, 1e-4f);

            TSF_SoundEvent later = Walk(2f);
            Assert.IsFalse(mind.Hear(Origin, in later));
            mind.Tick(30f, Origin, new Vector3(100f, 0f, 0f));
            Assert.AreEqual(ListenerState.Caught, mind.State, "game over stays over");
        }

        [Test]
        public void U5d_Chase_Follows_Each_New_Sound_And_Loses_Track_After_Four_Silent_Seconds()
        {
            var mind = new TSF_ListenerMind();
            TSF_SoundEvent sprint = Sprint(4f);
            mind.Hear(Origin, in sprint);
            Assert.AreEqual(ListenerState.Chase, mind.State);

            TSF_SoundEvent next = Sprint(6f);
            Assert.IsTrue(mind.Hear(Origin, in next), "it keeps hearing the footsteps");
            Assert.AreEqual(6f, mind.Destination.x, 1e-4f);

            Vector3 player = new Vector3(8f, 0f, 0f);
            mind.Tick(3f, Origin, player);
            Assert.AreEqual(ListenerState.Chase, mind.State, "3 s of silence: still hunting");
            mind.Tick(1.5f, Origin, player);
            Assert.AreEqual(ListenerState.Investigate, mind.State, "4 s: goes to where it last heard them");
            Assert.AreEqual(6f, mind.Destination.x, 1e-4f);
        }

        [Test]
        public void U5d_Chase_Stops_To_Listen_Where_The_Last_Sound_Was()
        {
            var mind = new TSF_ListenerMind();
            TSF_SoundEvent sprint = Sprint(4f);
            mind.Hear(Origin, in sprint);
            mind.Tick(0.1f, new Vector3(3.5f, 0f, 0f), new Vector3(10f, 0f, 0f));
            Assert.AreEqual(ListenerState.Search, mind.State);
        }

        [Test]
        public void U5d_When_It_Cannot_Get_Closer_It_Stops_To_Listen_Then_Leaves()
        {
            var mind = new TSF_ListenerMind();
            TSF_SoundEvent walk = Walk(5f);
            mind.Hear(Origin, in walk);
            mind.CannotGetCloser();                       // e.g. a closed door in the way
            Assert.AreEqual(ListenerState.Search, mind.State);
            mind.Tick(8.5f, Origin, new Vector3(50f, 0f, 0f));
            Assert.AreEqual(ListenerState.Patrol, mind.State, "gives up and walks on");
        }

        [Test]
        public void U5d_A_Repeating_Quiet_Sound_Where_It_Already_Searched_Is_Ignored_For_A_While()
        {
            var mind = new TSF_ListenerMind();
            TSF_SoundEvent walk = Walk(2f);
            mind.Hear(Origin, in walk);
            mind.Tick(0.1f, new Vector3(2f, 0f, 0f), new Vector3(50f, 0f, 0f));   // arrived: search
            mind.Tick(8.5f, new Vector3(2f, 0f, 0f), new Vector3(50f, 0f, 0f));   // nothing found: patrol
            Assert.AreEqual(ListenerState.Patrol, mind.State);

            TSF_SoundEvent again = Walk(2.5f);
            Assert.IsFalse(mind.Hear(Origin, in again), "same spot: ignored");
            mind.Tick(11f, Origin, new Vector3(50f, 0f, 0f));
            Assert.IsTrue(mind.Hear(Origin, in again), "after a while it listens again");
        }

        [Test]
        public void U5a_Chase_Speed_Is_Slower_Than_A_Sprint_But_Faster_Than_Walking()
        {
            var mind = new TSF_ListenerMind();
            Assert.Less(mind.ChaseSpeed, 3.6f, "a sprinting player can outrun it");
            Assert.Greater(mind.ChaseSpeed, 1.8f, "but not a walking one");
            Assert.Less(mind.PatrolSpeed, mind.InvestigateSpeed);
            Assert.Less(mind.InvestigateSpeed, mind.ChaseSpeed);
        }

        [Test]
        public void U5a_Reset_Returns_To_Calm_Patrol()
        {
            var mind = new TSF_ListenerMind();
            TSF_SoundEvent sprint = Sprint(3f);
            mind.Hear(Origin, in sprint);
            mind.Reset();
            Assert.AreEqual(ListenerState.Patrol, mind.State);
            Assert.IsTrue(mind.NeedsPatrolPoint);
        }

        [Test]
        public void U5g_Animation_Follows_What_It_Is_Doing()
        {
            Assert.AreEqual(TSF_ListenerAnimator.Idle, TSF_ListenerAnimator.ClipFor(ListenerState.Patrol, 1.2f, false), "not hunting yet");
            Assert.AreEqual(TSF_ListenerAnimator.Walk, TSF_ListenerAnimator.ClipFor(ListenerState.Patrol, 1.2f, true));
            Assert.AreEqual(TSF_ListenerAnimator.Walk, TSF_ListenerAnimator.ClipFor(ListenerState.Investigate, 1.8f, true));
            Assert.AreEqual(TSF_ListenerAnimator.Idle, TSF_ListenerAnimator.ClipFor(ListenerState.Patrol, 0.0f, true), "standing still");
            Assert.AreEqual(TSF_ListenerAnimator.Run, TSF_ListenerAnimator.ClipFor(ListenerState.Chase, 2.8f, true));
            Assert.AreEqual(TSF_ListenerAnimator.Listen, TSF_ListenerAnimator.ClipFor(ListenerState.Search, 0f, true));
            Assert.AreEqual(TSF_ListenerAnimator.Scream, TSF_ListenerAnimator.ClipFor(ListenerState.Caught, 0f, true));
        }

        // ------------------------------------------------------------------ game over card

        [Test]
        public void U5a_Game_Over_Screen_Shows_Once_And_Allows_Restart_After_A_Moment()
        {
            var go = new GameObject("gameover");
            try
            {
                var screen = go.AddComponent<TSF_GameOverScreen>();
                Assert.IsFalse(screen.IsShowing);
                screen.Show("IT HEARD YOU", "line");
                Assert.IsTrue(screen.IsShowing);
                Assert.AreEqual("IT HEARD YOU", screen.Title);
                screen.Show("other", "other");
                Assert.AreEqual("IT HEARD YOU", screen.Title, "the first card stays");

                Assert.IsFalse(screen.CanRestart);
                screen.Tick(3f);
                Assert.IsTrue(screen.CanRestart);
            }
            finally
            {
                Object.Destroy(go);
            }
        }

        // ------------------------------------------------------------------ built scene

#if UNITY_EDITOR
        [UnityTest]
        public IEnumerator U5a_Scene_Has_A_Listener_On_The_NavMesh_With_A_Patrol_Route()
        {
            if (!System.IO.File.Exists(RadioScenePath))
                Assert.Ignore("Scene not built yet. In Unity run the menu: TSF > U3a > Build TSF_U3a_RadioTest Scene.");

            yield return EditorSceneManager.LoadSceneInPlayMode(RadioScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            yield return null;

            GameObject listener = GameObject.Find("TSF_Listener");
            Assert.IsNotNull(listener, "TSF_Listener missing: rebuild the scene.");
            var brain = listener.GetComponent<TSF_ListenerBrain>();
            Assert.IsNotNull(brain);
            Assert.GreaterOrEqual(brain.PatrolPointCount, 4, "patrol route");

            var agent = listener.GetComponent<NavMeshAgent>();
            Assert.IsNotNull(agent);
            Assert.IsTrue(agent.isOnNavMesh, "the Listener must stand on the baked NavMesh (check the console for the bake message)");

            Assert.IsNotNull(GameObject.Find("TSF_GameSystems").GetComponent<TSF_GameOverScreen>());
            Assert.IsFalse(brain.IsActive, "it waits 20 s before it starts hunting");
        }
#endif
    }
}
