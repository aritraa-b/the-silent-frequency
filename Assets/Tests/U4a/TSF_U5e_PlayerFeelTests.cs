using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using TSF.Audio;
using TSF.Gameplay;
using TSF.Player;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

#if UNITY_EDITOR
using UnityEditor.SceneManagement;
#endif

namespace TSF.Tests.U4a.PlayMode
{
    /// <summary>U5e: player footsteps, the fuse box cover, and the first-person arms.</summary>
    public class TSF_U5e_PlayerFeelTests
    {
        private const string RadioScenePath = "Assets/Scenes/TSF_U3a_RadioTest.unity";
        private readonly List<GameObject> _spawned = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject go in _spawned) if (go != null) Object.Destroy(go);
            _spawned.Clear();
        }

        private GameObject NewObject(string name)
        {
            var go = new GameObject(name);
            _spawned.Add(go);
            return go;
        }

        [Test]
        public void U5e_Footsteps_Are_Shorter_And_Quieter_Crouched_Longer_And_Louder_Sprinting()
        {
            GameObject player = NewObject("player");
            player.AddComponent<CharacterController>();
            player.AddComponent<TSF_PlayerMotor>();
            var steps = player.AddComponent<TSF_PlayerFootsteps>();

            Assert.Less(steps.StrideFor(TSF_LocomotionState.Crouch), steps.StrideFor(TSF_LocomotionState.Walk));
            Assert.Less(steps.StrideFor(TSF_LocomotionState.Walk), steps.StrideFor(TSF_LocomotionState.Sprint));
            Assert.Less(steps.VolumeFor(TSF_LocomotionState.Crouch), steps.VolumeFor(TSF_LocomotionState.Walk));
            Assert.Less(steps.VolumeFor(TSF_LocomotionState.Walk), steps.VolumeFor(TSF_LocomotionState.Sprint));
        }

        [UnityTest]
        public IEnumerator U5e_Fuse_Box_Cover_Opens_Seats_The_Fuse_And_Closes()
        {
            GameObject root = NewObject("lid");
            Transform hinge = new GameObject("hinge").transform;
            hinge.SetParent(root.transform, false);
            GameObject fuse = new GameObject("fuse");
            fuse.transform.SetParent(root.transform, false);
            var lid = root.AddComponent<TSF_FuseBoxLid>();
            lid.Configure(hinge, fuse, null, null, null);
            Assert.IsFalse(lid.FuseVisible, "no fuse until it is installed");

            lid.PlayInsert();
            Assert.IsTrue(lid.IsBusy);
            float maxAngle = 0f;
            float t = 0f;
            while (lid.IsBusy && t < 5f)
            {
                maxAngle = Mathf.Max(maxAngle, lid.CurrentAngle);
                t += Time.deltaTime;
                yield return null;
            }
            Assert.IsFalse(lid.IsBusy, "the sequence finishes");
            Assert.Greater(maxAngle, 90f, "it swung open");
            Assert.AreEqual(0f, lid.CurrentAngle, 0.01f, "and shut again");
            Assert.IsTrue(lid.FuseVisible, "the fuse is now seated inside");
        }

        [UnityTest]
        public IEnumerator U5e_Hands_Raise_The_Flashlight_And_Reach_With_The_Left_Hand()
        {
            GameObject cam = NewObject("cam");
            var torch = cam.AddComponent<TSF_Flashlight>();
            GameObject hands = new GameObject("hands");
            hands.transform.SetParent(cam.transform, false);
            Transform armR = new GameObject("Arm_R").transform; armR.SetParent(hands.transform, false);
            Transform armL = new GameObject("Arm_L").transform; armL.SetParent(hands.transform, false);
            Transform lens = new GameObject("lens").transform; lens.SetParent(armR, false); lens.localPosition = new Vector3(0f, 0f, 0.5f);
            Transform tail = new GameObject("tail").transform; tail.SetParent(armR, false);

            var fp = hands.AddComponent<TSF_FirstPersonHands>();
            fp.Configure(armR, armL, lens, tail, torch, null, null);
            yield return null;

            Assert.AreEqual(0f, fp.RaiseAmount, 1e-4f, "torch off: lowered");
            Assert.AreEqual(lens, torch.LightSource.transform.parent, "the beam comes out of the torch in the hand");

            torch.SetOn(true);
            yield return new WaitForSeconds(0.5f);
            Assert.AreEqual(1f, fp.RaiseAmount, 1e-4f, "torch on: raised");

            Assert.IsFalse(fp.LeftArmVisible);
            fp.Reach();
            yield return null;
            Assert.IsTrue(fp.IsReaching);
            Assert.IsTrue(fp.LeftArmVisible);
            yield return new WaitForSeconds(1f);
            Assert.IsFalse(fp.IsReaching, "the reach finishes");
        }

[Test]
        public void U5e_Arms_Pick_The_Right_Hand_Animation_For_Each_Thing()
        {
            Assert.AreEqual(TSF_FirstPersonArms.Press, TSF_FirstPersonArms.ActionFor("TSF_PushButton", false));
            Assert.AreEqual(TSF_FirstPersonArms.Press, TSF_FirstPersonArms.ActionFor("TSF_ToggleSwitch", false));
            Assert.AreEqual(TSF_FirstPersonArms.Press, TSF_FirstPersonArms.ActionFor("TSF_Dial", false));
            Assert.AreEqual(TSF_FirstPersonArms.LeverDown, TSF_FirstPersonArms.ActionFor("TSF_Lever", false));
            Assert.AreEqual(TSF_FirstPersonArms.DoorPull, TSF_FirstPersonArms.ActionFor("TSF_DoorInteractable", false));
            Assert.AreEqual(TSF_FirstPersonArms.FuseInspect, TSF_FirstPersonArms.ActionFor("TSF_FuseSocket", false), "no fuse: opens the cover to look");
            Assert.AreEqual(TSF_FirstPersonArms.FuseInsert, TSF_FirstPersonArms.ActionFor("TSF_FuseSocket", true));
            Assert.AreEqual(TSF_FirstPersonArms.Grab, TSF_FirstPersonArms.ActionFor("TSF_PickupItem", false));
            Assert.AreEqual(TSF_FirstPersonArms.Grab, TSF_FirstPersonArms.ActionFor("TSF_ReadableNote", false));
        }

        [UnityTest]
        public IEnumerator U5f_The_Game_Action_Waits_For_The_Hand_To_Touch()
        {
            GameObject cam = NewObject("cam2");
            GameObject rig = new GameObject("arms2");
            rig.transform.SetParent(cam.transform, false);
            var arms = rig.AddComponent<TSF_FirstPersonArms>();
            yield return null;
            int fired = 0;
            arms.StartAction(TSF_FirstPersonArms.Press, null, () => fired++);
            yield return new WaitForSeconds(0.2f);
            Assert.AreEqual(0, fired, "not yet: the hand is still on its way");
            yield return new WaitForSeconds(0.45f);
            Assert.AreEqual(1, fired, "fired once, at contact");
            Assert.IsTrue(arms.ActionPerformed);
            yield return new WaitForSeconds(0.6f);
            Assert.AreEqual(1, fired);
            Assert.IsFalse(arms.IsReaching);
        }

        [UnityTest]
        public IEnumerator U5e_Arms_Draw_And_Holster_The_Flashlight_And_Finish_Reaches()
        {
            GameObject cam = NewObject("cam");
            var torch = cam.AddComponent<TSF_Flashlight>();
            GameObject rig = new GameObject("arms");
            rig.transform.SetParent(cam.transform, false);
            var arms = rig.AddComponent<TSF_FirstPersonArms>();
            arms.Configure(null, null, null, null, null, null, torch, null, null);
            yield return null;

            Assert.AreEqual(TSF_FirstPersonArms.TorchState.Off, arms.Torch);
            torch.SetOn(true);
            yield return null;
            Assert.AreEqual(TSF_FirstPersonArms.TorchState.Drawing, arms.Torch, "the hand goes to fetch the torch");
            yield return new WaitForSeconds(1.0f);
            Assert.AreEqual(TSF_FirstPersonArms.TorchState.On, arms.Torch);
            torch.SetOn(false);
            yield return null;
            Assert.AreEqual(TSF_FirstPersonArms.TorchState.Holstering, arms.Torch);
            yield return new WaitForSeconds(0.9f);
            Assert.AreEqual(TSF_FirstPersonArms.TorchState.Off, arms.Torch);

            arms.Interact(TSF_FirstPersonArms.Press);
            Assert.IsTrue(arms.IsReaching);
            yield return new WaitForSeconds(1.3f);
            Assert.IsFalse(arms.IsReaching, "the hand comes back after the press");
        }

[UnityTest]
        public IEnumerator U5i_Voice_Lines_Are_Found_By_Key_And_Play_One_After_Another()
        {
            var bank = ScriptableObject.CreateInstance<TSF_VoiceBank>();
            AudioClip a = AudioClip.Create("a", 4410, 1, 44100, false), b = AudioClip.Create("b", 4410, 1, 44100, false);
            bank.SetLines(new System.Collections.Generic.List<TSF_VoiceLine>
            {
                new TSF_VoiceLine { id = "one", key = "Objective one", speaker = "DISPATCH", subtitle = "First.", clip = a },
                new TSF_VoiceLine { id = "two", key = "two", speaker = "DISPATCH", subtitle = "Second.", clip = b },
            });
            Assert.AreEqual("one", bank.Find("Objective one").id, "found by the text that triggers it");
            Assert.AreEqual("two", bank.Find("two").id);
            Assert.IsNull(bank.Find("nothing"));

            var go = NewObject("vo");
            var vo = go.AddComponent<TSF_VoiceOver>();
            vo.Configure(bank);
            Assert.IsTrue(vo.Say("one")); Assert.IsTrue(vo.Say("two")); Assert.IsFalse(vo.Say("nothing"));
            yield return null;
            Assert.AreEqual("one", vo.CurrentId);
            yield return new WaitForSeconds(0.6f);
            Assert.AreEqual("two", vo.CurrentId, "plays after the first one");
            yield return new WaitForSeconds(0.6f);
            Assert.IsFalse(vo.IsSpeaking);
        }

        [UnityTest]
        public IEnumerator U5j_Opening_Holds_The_Night_Back_Until_The_Gate()
        {
            var go = NewObject("opening");
            var opening = go.AddComponent<TSF_Opening>();
            yield return null;
            Assert.IsTrue(TSF_Opening.Active, "walking up the road");
            Assert.IsFalse(TSF_RadioVoiceCues.BriefingDone);
            opening.Finish();
            Assert.IsFalse(TSF_Opening.Active, "through the gate");
            Object.Destroy(go);
            yield return null;
            Assert.IsTrue(TSF_RadioVoiceCues.BriefingDone, "never left blocking objectives");
        }

#if UNITY_EDITOR
        [UnityTest]
        public IEnumerator U5e_Scene_Has_Footsteps_Fuse_Cover_And_Arms()
        {
            if (!System.IO.File.Exists(RadioScenePath))
                Assert.Ignore("Scene not built yet. In Unity run the menu: TSF > U3a > Build TSF_U3a_RadioTest Scene.");

            yield return EditorSceneManager.LoadSceneInPlayMode(RadioScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;

            var motor = Object.FindAnyObjectByType<TSF_PlayerMotor>();
            Assert.IsNotNull(motor);
            Assert.IsNotNull(motor.GetComponent<TSF_PlayerFootsteps>(), "footsteps on the player: rebuild the scene");
            Assert.IsNotNull(GameObject.Find("TSF_FuseBox_Lid"), "fuse box cover");
            var arms = Object.FindAnyObjectByType<TSF_FirstPersonArms>();
            Assert.IsNotNull(arms, "rigged first-person arms under the camera");
            var animation = arms.GetComponent<Animation>();
            Assert.IsNotNull(animation);
            foreach (string clip in new[] { "R_Idle", "L_Idle", "R_Walk", "L_Walk", "R_Run", "L_Run", "L_TorchIdle", "L_TorchWalk", "L_TorchRun", "L_TorchDraw", "L_TorchHolster", "R_Press", "R_Grab", "R_DoorPull", "R_DoorPush", "R_LeverDown", "R_LeverUp", "R_FuseInspect", "R_FuseInsert" })
                Assert.IsNotNull(animation[clip], "animation missing: " + clip);
        }
        [UnityTest]
        public IEnumerator U5h_Rooms_A_C_E_Are_Furnished_And_The_Fuse_Is_Still_Reachable()
        {
            if (!System.IO.File.Exists(RadioScenePath))
                Assert.Ignore("Scene not built yet. In Unity run the menu: TSF > U3a > Build TSF_U3a_RadioTest Scene.");
            yield return EditorSceneManager.LoadSceneInPlayMode(RadioScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            GameObject props = GameObject.Find("TSF_Rooms_ACE_Props");
            Assert.IsNotNull(props, "rebuild the scene");
            Assert.GreaterOrEqual(props.GetComponentsInChildren<BoxCollider>().Length, 20, "solid furniture");
            GameObject fuse = GameObject.Find("TSF_Pickup_Fuse");
            Assert.IsNotNull(fuse);
            foreach (BoxCollider c in props.GetComponentsInChildren<BoxCollider>())
                Assert.IsFalse(c.bounds.Contains(fuse.transform.position + Vector3.up * 0.05f), "the spare fuse is buried inside " + c.name);
        }
#endif
    }
}
