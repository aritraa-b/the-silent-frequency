using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using TSF.Audio;
using TSF.Gameplay;
using TSF.Interaction;
using TSF.Radio;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

#if UNITY_EDITOR
using UnityEditor.SceneManagement;
#endif

namespace TSF.Tests.U4a.PlayMode
{
    /// <summary>U4a: the power puzzle (fuse, breakers, power restored), HUD, inventory and flashlight.</summary>
    public class TSF_U4a_PowerTests
    {
        private const string RadioScenePath = "Assets/Scenes/TSF_U3a_RadioTest.unity";
        private static readonly bool[] Pattern = { true, false, true, true, false, true };

        private readonly List<GameObject> _spawned = new List<GameObject>();

        private sealed class World
        {
            public TSF_Lever[] Levers;
            public TSF_BreakerBank Bank;
            public TSF_RadioReceiver Radio;
            public TSF_GameHud Hud;
            public TSF_Inventory Inventory;
            public TSF_PowerGrid Grid;
            public Light[] Lights;
            public TSF_FuseSocket Socket;
            public TSF_PickupItem Fuse;
        }

        private GameObject NewObject(string name)
        {
            var go = new GameObject(name);
            _spawned.Add(go);
            return go;
        }

        private World MakeWorld()
        {
            var w = new World();

            w.Levers = new TSF_Lever[6];
            for (int i = 0; i < 6; i++) w.Levers[i] = NewObject("lever" + i).AddComponent<TSF_Lever>();
            w.Bank = NewObject("bank").AddComponent<TSF_BreakerBank>();
            w.Bank.ConfigureLevers(w.Levers);

            w.Radio = NewObject("radio").AddComponent<TSF_RadioReceiver>();
            w.Hud = NewObject("hud").AddComponent<TSF_GameHud>();
            w.Inventory = NewObject("inventory").AddComponent<TSF_Inventory>();

            w.Lights = new Light[2];
            for (int i = 0; i < 2; i++)
            {
                w.Lights[i] = NewObject("light" + i).AddComponent<Light>();
                w.Lights[i].intensity = 2f + i;    // 2 and 3
                w.Lights[i].enabled = true;
            }

            w.Grid = NewObject("grid").AddComponent<TSF_PowerGrid>();
            w.Grid.SetFlickerSeconds(0f);
            w.Grid.Configure(w.Bank, w.Radio, w.Hud, w.Lights);

            w.Socket = NewObject("socket").AddComponent<TSF_FuseSocket>();
            w.Socket.Configure(w.Inventory, w.Grid, w.Hud);

            w.Fuse = NewObject("fuse").AddComponent<TSF_PickupItem>();
            w.Fuse.Configure(w.Inventory, w.Hud, "fuse", "Spare Fuse");
            return w;
        }

        private static void SetLevers(World w, bool[] states)
        {
            for (int i = 0; i < 6; i++) w.Levers[i].SetState(states[i], instant: true);
        }

        private static readonly TSF_InteractContext Ctx = new TSF_InteractContext(null);

        [SetUp]
        public void SetUp()
        {
            TSF_SoundEventBus.Clear();
        }

        [TearDown]
        public void TearDown()
        {
            TSF_SoundEventBus.Clear();
            foreach (GameObject go in _spawned)
            {
                if (go != null) Object.Destroy(go);
            }
            _spawned.Clear();
        }

        // ------------------------------------------------------------------ pure rules

        [Test]
        public void U4a_PowerLogic_Needs_The_Fuse_And_The_Exact_Pattern()
        {
            Assert.IsTrue(TSF_PowerLogic.PatternMatches(Pattern, Pattern));
            Assert.IsTrue(TSF_PowerLogic.IsPowered(true, Pattern, Pattern));
            Assert.IsFalse(TSF_PowerLogic.IsPowered(false, Pattern, Pattern), "no fuse, no power");

            var wrong = (bool[])Pattern.Clone();
            wrong[1] = true;
            Assert.IsFalse(TSF_PowerLogic.PatternMatches(wrong, Pattern));
            Assert.IsFalse(TSF_PowerLogic.IsPowered(true, wrong, Pattern));

            Assert.IsFalse(TSF_PowerLogic.PatternMatches(null, Pattern));
            Assert.IsFalse(TSF_PowerLogic.PatternMatches(Pattern, null));
            Assert.IsFalse(TSF_PowerLogic.PatternMatches(new bool[5], Pattern), "length mismatch");
        }

        // ------------------------------------------------------------------ inventory, pickup, hud

        [Test]
        public void U4a_Inventory_Holds_One_Of_Each_Item()
        {
            TSF_Inventory inv = NewObject("inv").AddComponent<TSF_Inventory>();
            int changes = 0;
            inv.Changed += () => changes++;

            Assert.IsFalse(inv.Has("fuse"));
            Assert.IsTrue(inv.Add("fuse"));
            Assert.IsFalse(inv.Add("fuse"), "already carried");
            Assert.IsFalse(inv.Add(""));
            Assert.IsFalse(inv.Add(null));
            Assert.IsTrue(inv.Has("fuse"));
            Assert.AreEqual(1, inv.Count);
            Assert.IsFalse(inv.Remove("key"));
            Assert.IsTrue(inv.Remove("fuse"));
            Assert.IsFalse(inv.Has("fuse"));
            Assert.AreEqual(2, changes, "one change for the add, one for the remove");
        }

        [Test]
        public void U4a_Hud_Objective_And_Message()
        {
            TSF_GameHud hud = NewObject("hud").AddComponent<TSF_GameHud>();
            Assert.AreEqual("", hud.Objective);
            Assert.AreEqual("", hud.CurrentMessage);

            hud.Objective = "Find the fuse";
            hud.ShowMessage("Hello");
            Assert.AreEqual("Find the fuse", hud.Objective);
            Assert.AreEqual("Hello", hud.CurrentMessage);

            hud.Objective = null;
            Assert.AreEqual("", hud.Objective, "null becomes empty");
        }

        [Test]
        public void U4a_Pickup_Takes_The_Item_Once_And_Hides_Itself()
        {
            World w = MakeWorld();
            Assert.AreEqual("Take Spare Fuse", w.Fuse.PromptText);

            w.Fuse.Interact(Ctx);
            Assert.IsTrue(w.Inventory.Has("fuse"));
            Assert.IsFalse(w.Fuse.gameObject.activeSelf, "the picked-up item disappears");
            StringAssert.Contains("Picked up", w.Hud.CurrentMessage);

            w.Fuse.Interact(Ctx);   // hidden: nothing more happens
            Assert.AreEqual(1, w.Inventory.Count);
        }

        // ------------------------------------------------------------------ the power puzzle

        [Test]
        public void U4a_Grid_Starts_Dark_And_Without_Main_Power()
        {
            World w = MakeWorld();
            Assert.IsFalse(w.Grid.MainPower);
            Assert.IsFalse(w.Grid.FuseInstalled);
            Assert.IsFalse(w.Radio.MainPowerAvailable);
            Assert.IsFalse(w.Lights[0].enabled);
            Assert.IsFalse(w.Lights[1].enabled);
            StringAssert.Contains("spare fuse", w.Hud.Objective);
            CollectionAssert.AreEqual(Pattern, w.Grid.RequiredPattern);
        }

        [Test]
        public void U4a_Fuse_Box_Without_A_Fuse_Does_Nothing_Useful()
        {
            World w = MakeWorld();
            Assert.AreEqual("Inspect Fuse Box", w.Socket.PromptText);
            w.Socket.Interact(Ctx);
            Assert.IsFalse(w.Grid.FuseInstalled);
            StringAssert.Contains("empty", w.Hud.CurrentMessage);
        }

        [Test]
        public void U4a_Fuse_First_Then_Breakers_Restores_Power()
        {
            World w = MakeWorld();
            int powerEvents = 0;
            w.Grid.MainPowerChanged += on => { if (on) powerEvents++; };

            w.Fuse.Interact(Ctx);
            Assert.AreEqual("Install Fuse", w.Socket.PromptText);
            w.Socket.Interact(Ctx);
            Assert.IsTrue(w.Grid.FuseInstalled);
            Assert.IsFalse(w.Inventory.Has("fuse"), "the fuse is used up");
            Assert.AreEqual("Fuse Box", w.Socket.PromptText);
            Assert.IsFalse(w.Grid.MainPower, "levers are still all off");
            StringAssert.Contains("breakers", w.Hud.Objective);

            // Almost right: lever 2 is wrong.
            var almost = (bool[])Pattern.Clone();
            almost[1] = true;
            SetLevers(w, almost);
            Assert.IsFalse(w.Grid.MainPower);

            w.Levers[1].SetState(false, instant: true);   // now exactly the pattern
            Assert.IsTrue(w.Grid.MainPower);
            Assert.AreEqual(1, powerEvents);
            Assert.IsTrue(w.Radio.MainPowerAvailable);
            Assert.IsTrue(w.Lights[0].enabled);
            Assert.IsTrue(w.Lights[1].enabled);
            Assert.AreEqual(2f, w.Lights[0].intensity, 1e-4f, "original intensity restored");
            Assert.AreEqual(3f, w.Lights[1].intensity, 1e-4f);
            StringAssert.Contains("Power", w.Hud.CurrentMessage);
            StringAssert.Contains("radio console", w.Hud.Objective);
        }

        [Test]
        public void U4a_Breakers_First_Then_The_Fuse_Also_Works_And_A_Wrong_Breaker_Cuts_Power()
        {
            World w = MakeWorld();
            SetLevers(w, Pattern);
            Assert.IsFalse(w.Grid.MainPower, "right breakers but no fuse");

            w.Fuse.Interact(Ctx);
            w.Socket.Interact(Ctx);
            Assert.IsTrue(w.Grid.MainPower, "seating the fuse completes the puzzle");

            w.Levers[0].SetState(false, instant: true);   // flipping a lever afterwards
            Assert.IsFalse(w.Grid.MainPower, "a wrong breaker cuts the power");
            Assert.IsFalse(w.Radio.MainPowerAvailable);
            Assert.IsFalse(w.Lights[0].enabled, "lights go out");

            w.Levers[0].SetState(true, instant: true);    // flip it back
            Assert.IsTrue(w.Grid.MainPower, "power returns");
            Assert.IsTrue(w.Radio.MainPowerAvailable);

            w.Socket.Interact(Ctx);
            StringAssert.Contains("seated", w.Hud.CurrentMessage);
        }

        [Test]
        public void U4a_Power_Restoration_Makes_A_Noise_For_The_Listener()
        {
            World w = MakeWorld();
            var events = new List<TSF_SoundEvent>();
            TSF_SoundEventBus.Subscribe(e => events.Add(e));

            SetLevers(w, Pattern);
            w.Fuse.Interact(Ctx);
            w.Socket.Interact(Ctx);

            bool heardSurge = false;
            foreach (TSF_SoundEvent e in events)
            {
                if (e.Category == TSF_SoundCategory.Object && Mathf.Approximately(e.Loudness, 0.6f) && Mathf.Approximately(e.Radius, 14f))
                    heardSurge = true;
            }
            Assert.IsTrue(heardSurge, "the power surge raises a loud sound event");
        }

        // ------------------------------------------------------------------ flashlight

        [Test]
        public void U4a_Flashlight_Toggles_A_Spot_Light()
        {
            TSF_Flashlight torch = NewObject("torch").AddComponent<TSF_Flashlight>();
            Assert.IsFalse(torch.IsOn, "starts off");

            torch.SetOn(true);
            Assert.IsTrue(torch.IsOn);
            Assert.AreEqual(LightType.Spot, torch.LightSource.type);
            Assert.AreEqual(LightShadows.None, torch.LightSource.shadows);

            torch.Toggle();
            Assert.IsFalse(torch.IsOn);
            torch.Toggle();
            Assert.IsTrue(torch.IsOn);
        }

        // ------------------------------------------------------------------ built scene

#if UNITY_EDITOR
        [UnityTest]
        public IEnumerator U4a_Scene_Power_Puzzle_Works_End_To_End()
        {
            if (!System.IO.File.Exists(RadioScenePath))
            {
                Assert.Ignore("Scene not built yet. In Unity run the menu: TSF > U3a > Build TSF_U3a_RadioTest Scene.");
            }

            yield return EditorSceneManager.LoadSceneInPlayMode(
                RadioScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            yield return null;

            GameObject systems = GameObject.Find("TSF_GameSystems");
            Assert.IsNotNull(systems, "TSF_GameSystems missing: rebuild the scene with TSF > U3a > Build TSF_U3a_RadioTest Scene.");
            var grid = systems.GetComponent<TSF_PowerGrid>();
            var hud = systems.GetComponent<TSF_GameHud>();
            Assert.IsNotNull(grid);
            Assert.IsNotNull(hud);
            Assert.IsNotNull(systems.GetComponent<TSF_Inventory>());

            var receiver = GameObject.Find("TSF_Prop_RadioConsole").GetComponent<TSF_RadioReceiver>();
            Assert.IsFalse(grid.MainPower, "the station starts without power");
            Assert.IsFalse(receiver.MainPowerAvailable);

            Light deskLamp = GameObject.Find("TSF_Light_RoomB_DeskLamp").GetComponent<Light>();
            Light roomALight = GameObject.Find("TSF_Light_RoomA_Ceiling").GetComponent<Light>();
            Light porch = GameObject.Find("TSF_Light_Porch_Warm").GetComponent<Light>();
            Assert.IsFalse(deskLamp.enabled, "interior lamps start dark");
            Assert.IsFalse(roomALight.enabled);
            Assert.IsTrue(porch.enabled, "outdoor lights are unaffected");
            StringAssert.Contains("fuse", hud.Objective.ToLowerInvariant());

            var note = GameObject.Find("TSF_Prop_PowerNote").GetComponent<TSF_ReadableNote>();
            StringAssert.Contains("ON", note.NoteBody);
            StringAssert.Contains("fuse", note.NoteBody.ToLowerInvariant());

            var pickup = GameObject.Find("TSF_Pickup_Fuse").GetComponent<TSF_PickupItem>();
            var socket = GameObject.Find("TSF_Prop_FuseBox").GetComponent<TSF_FuseSocket>();
            Assert.IsNotNull(pickup, "fuse pickup missing");
            Assert.IsNotNull(socket, "fuse socket missing");
            Assert.IsNotNull(GameObject.Find("PlayerCamera").GetComponent<TSF_Flashlight>(), "flashlight missing");

            pickup.Interact(Ctx);
            socket.Interact(Ctx);
            Assert.IsTrue(grid.FuseInstalled);
            Assert.IsFalse(grid.MainPower);

            bool[] pattern = grid.RequiredPattern;
            for (int i = 0; i < 6; i++)
            {
                GameObject.Find("TSF_Prop_BreakerPanel_Switch_" + (i + 1)).GetComponent<TSF_Lever>().SetState(pattern[i], instant: true);
            }
            Assert.IsTrue(grid.MainPower, "fuse seated and breakers set: power is back");
            Assert.IsTrue(receiver.MainPowerAvailable);

            yield return new WaitForSeconds(1.6f);       // let the power-up flicker finish
            Assert.IsTrue(deskLamp.enabled, "lights come on");
            Assert.IsTrue(roomALight.enabled);
            Assert.Greater(deskLamp.intensity, 0.5f);
        }
#endif
    }
}
