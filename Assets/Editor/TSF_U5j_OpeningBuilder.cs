using TSF.Gameplay;
using TSF.Interaction;
using TSF.Player;
using UnityEditor;
using UnityEngine;

namespace TSF.Editor
{
    /// <summary>
    /// U5j: the playable walk-in. Moves the start to the forest road below the station, replaces the intro notes with
    /// the radio briefing and in-game control hints (the notes component stays, switched off).
    /// </summary>
    public static class TSF_U5j_OpeningBuilder
    {
        // Blender (-2.85, -44.3) on the entrance road = Unity (2.85, ?, 44.3); the front gate is at Unity z = 8.
        private static readonly Vector2 StartXZ = new Vector2(2.85f, 44.0f);
        private static readonly Vector2 GateXZ = new Vector2(0f, 8f);

        public static void AddToOpenScene()
        {
            GameObject systems = GameObject.Find("TSF_GameSystems");
            var motor = Object.FindAnyObjectByType<TSF_PlayerMotor>();
            if (systems == null || motor == null) { Debug.LogError("[TSF U5j] TSF_GameSystems or the player not found."); return; }

            var intro = systems.GetComponent<TSF_IntroNotes>();
            if (intro != null) { intro.enabled = false; EditorUtility.SetDirty(intro); }

            Vector3 start = new Vector3(StartXZ.x, 2f, StartXZ.y);
            Physics.SyncTransforms();
            if (Physics.Raycast(new Vector3(StartXZ.x, 80f, StartXZ.y), Vector3.down, out RaycastHit hit, 200f, ~0, QueryTriggerInteraction.Ignore))
                start = hit.point + Vector3.up * 0.1f;
            else Debug.LogWarning("[TSF U5j] No ground under the road start; using y = 2.");

            Vector2 d = GateXZ - StartXZ;
            float yaw = Mathf.Atan2(d.x, d.y) * Mathf.Rad2Deg;

            var opening = systems.GetComponent<TSF_Opening>();
            if (opening == null) opening = systems.AddComponent<TSF_Opening>();
            opening.Configure(motor, Object.FindAnyObjectByType<TSF_InteractionRaycaster>(), Object.FindAnyObjectByType<TSF_GameHud>(),
                Object.FindAnyObjectByType<TSF_PowerGrid>(), start, yaw, GateXZ.y);
            EditorUtility.SetDirty(opening);
            Debug.Log("[TSF U5j] Opening: start on the road at " + start + ", facing " + yaw.ToString("0") + " degrees.");
        }
    }
}
