using TSF.Listener;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

namespace TSF.Editor
{
    /// <summary>
    /// R3b — re-bakes the Listener's walkable area now that trunks and rocks are solid, then checks its patrol route:
    /// a patrol point that ended up inside a trunk or rock is moved to the nearest walkable spot, and every point must
    /// be reachable from where the Listener starts.
    /// </summary>
    public static class TSF_R3b_NavRebake
    {
        [MenuItem("TSF/R3/Rebake Listener Paths In Open Scene")]
        public static void Apply()
        {
            if (EditorApplication.isPlaying) { Debug.LogWarning("[TSF R3b] Stop Play mode first."); return; }
            TSF_U5a_ListenerBuilder.BakeNavMesh();

            var brain = Object.FindAnyObjectByType<TSF_ListenerBrain>(FindObjectsInactive.Include);
            if (brain == null) { Debug.LogWarning("[TSF R3b] Paths re-baked; no Listener in the scene to check."); Save(); return; }

            var so = new SerializedObject(brain);
            var pts = so.FindProperty("patrolPoints");
            Vector3 start = brain.transform.position;
            bool startOk = NavMesh.SamplePosition(start, out NavMeshHit sh, 2f, NavMesh.AllAreas);
            if (startOk) start = sh.position;

            int moved = 0, unreachable = 0;
            var path = new NavMeshPath();
            for (int i = 0; i < pts.arraySize; i++)
            {
                var p = pts.GetArrayElementAtIndex(i);
                Vector3 v = p.vector3Value;
                if (!NavMesh.SamplePosition(v, out NavMeshHit hit, 0.3f, NavMesh.AllAreas)
                    && NavMesh.SamplePosition(v, out hit, 3f, NavMesh.AllAreas))
                {
                    p.vector3Value = hit.position; v = hit.position; moved++;
                }
                if (!startOk || !NavMesh.CalculatePath(start, v, NavMesh.AllAreas, path) || path.status != NavMeshPathStatus.PathComplete)
                {
                    unreachable++;
                    Debug.LogWarning($"[TSF R3b] Patrol point {i} at {v} can't be reached from the Listener's start.");
                }
            }
            so.ApplyModifiedPropertiesWithoutUndo();
            Save();
            Debug.Log($"[TSF R3b] Listener paths re-baked around the solid trees and rocks. Patrol points: {pts.arraySize}, "
                      + $"{moved} nudged out of trunks/rocks, {unreachable} unreachable{(startOk ? "" : " (the Listener's start is off the walkable area!)")}.");
        }

        private static void Save()
        {
            var scene = EditorSceneManager.GetActiveScene();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }
    }
}
