using TSF.Gameplay;
using TSF.Player;
using UnityEngine;

namespace TSF.Listener
{
    /// <summary>
    /// Chapter 2 puzzle hooks on the creature side: a checkpoint each time a repeater beacon is found and when the relay
    /// is patched (where the player stands at that moment), and the patch panel's close-up is shut if a creature
    /// catches the player while they are working it.
    /// </summary>
    public sealed class TSF_BeaconCheckpoints : MonoBehaviour
    {
        private TSF_GameOverScreen _gameOver;

        private void OnEnable() { TSF_RelayRoute.BeaconFound += OnFound; TSF_PatchPanel.RelayPatched += OnPatched; TSF_DishCrank.DishAligned += OnAligned; }
        private void OnDisable() { TSF_RelayRoute.BeaconFound -= OnFound; TSF_PatchPanel.RelayPatched -= OnPatched; TSF_DishCrank.DishAligned -= OnAligned; }

        private void Update()
        {
            if (TSF_PatchPanel.Open == null) return;
            if (_gameOver == null) _gameOver = FindAnyObjectByType<TSF_GameOverScreen>();
            if (_gameOver != null && _gameOver.IsShowing) { TSF_PatchPanel.Open.Close(); _gameOver.Refreeze(); }
        }

        private void OnFound(int beacon, Vector3 where) => Record("Beacon " + (beacon + 1));
        private void OnPatched() => Record("Relay patched");
        private void OnAligned() => Record("Top of the mast");

        private void Record(string name)
        {
            var motor = FindAnyObjectByType<TSF_PlayerMotor>();
            if (motor == null || TSF_Checkpoints.Instance == null) return;
            var look = motor.GetComponent<TSF_PlayerLook>();
            float yaw = look != null ? look.transform.eulerAngles.y : motor.transform.eulerAngles.y;
            TSF_Checkpoints.Instance.Record(name, motor.transform.position, yaw);
        }
    }
}
