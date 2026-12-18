using TSF.Audio;
using UnityEngine;

namespace TSF.Gameplay
{
    /// <summary>
    /// Speaks game text over the radio: every new objective is read out by dispatch (once each), and the tower's
    /// answer is heard from the console speaker. Objectives wait until the opening briefing has finished.
    /// </summary>
    public sealed class TSF_RadioVoiceCues : MonoBehaviour
    {
        [SerializeField] private TSF_GameHud hud;
        [SerializeField] private TSF_EndingSequence ending;
        [SerializeField] private Transform consoleSpeaker;
        [SerializeField] private float objectiveDelay = 1.2f;

        private string _lastObjective;
        private float _objectiveTimer = -1f;
        private string _pendingObjective;
        private string _lastTowerLine = "";
        private readonly System.Collections.Generic.HashSet<string> _spoken = new System.Collections.Generic.HashSet<string>();

        /// <summary>Set by the opening once the briefing is over (objectives are held back until then).</summary>
        public static bool BriefingDone { get; set; } = true;

        public void Configure(TSF_GameHud gameHud, TSF_EndingSequence endingSequence, Transform speaker)
        {
            hud = gameHud; ending = endingSequence; consoleSpeaker = speaker;
        }

        private void Update()
        {
            TSF_VoiceOver vo = TSF_VoiceOver.Instance;
            if (vo == null) return;

            // objectives
            string objective = hud != null ? hud.Objective : null;
            if (objective != _lastObjective)
            {
                _lastObjective = objective;
                if (!string.IsNullOrEmpty(objective) && !_spoken.Contains(objective)) { _pendingObjective = objective; _objectiveTimer = objectiveDelay; }
            }
            bool towerTalking = ending != null && !string.IsNullOrEmpty(ending.CurrentTowerLine);
            if (_pendingObjective != null && BriefingDone && !TSF_IntroNotes.AnyShowing && !towerTalking)
            {
                _objectiveTimer -= Time.deltaTime;
                if (_objectiveTimer <= 0f)
                {
                    if (_pendingObjective == hud.Objective && vo.Say(_pendingObjective)) _spoken.Add(_pendingObjective);
                    _pendingObjective = null;
                }
            }

            // the tower answers through the console speaker
            string tower = ending != null ? ending.CurrentTowerLine : "";
            if (tower != _lastTowerLine)
            {
                _lastTowerLine = tower;
                if (!string.IsNullOrEmpty(tower))
                {
                    if (tower.Contains("we hear you")) vo.Interrupt();
                    Vector3 at = consoleSpeaker != null ? consoleSpeaker.position : (Camera.main != null ? Camera.main.transform.position : Vector3.zero);
                    vo.PlayAt(tower, at, 1f);
                }
            }
        }
    }
}
