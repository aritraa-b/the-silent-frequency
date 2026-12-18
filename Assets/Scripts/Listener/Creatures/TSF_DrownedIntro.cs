using System.Collections;
using TSF.Audio;
using TSF.Gameplay;
using TSF.Player;
using UnityEngine;

namespace TSF.Listener
{
    /// <summary>
    /// The first Drowned is met, not stumbled on: the first time one is lying in the flood in front of you (on screen,
    /// in clear sight, 6-26 m away), lightning strikes right overhead and lights it up, a sting hits, and a moment
    /// later Dispatch warns you over the radio. Once per play-through of the scene.
    /// </summary>
    public sealed class TSF_DrownedIntro : MonoBehaviour
    {
        [SerializeField] private float revealDistance = 26f;
        [SerializeField] private AudioClip sting;

        private TSF_Drowned[] _drowned = new TSF_Drowned[0];
        private Transform _player;
        private AudioSource _src;
        private float _check;
        private bool _done;

        public void Configure(AudioClip stingClip) { sting = stingClip; }

        private void Start()
        {
            var motor = FindAnyObjectByType<TSF_PlayerMotor>();
            if (motor != null) _player = motor.transform;
            _drowned = FindObjectsByType<TSF_Drowned>();
            _src = gameObject.AddComponent<AudioSource>();
            _src.playOnAwake = false; _src.spatialBlend = 0f;
        }

        private void Update()
        {
            if (_done || _player == null) return;
            _check -= Time.deltaTime;
            if (_check > 0f) return;
            _check = 0.15f;
            Camera cam = TSF_Weather.ActiveCamera();
            if (cam == null) return;
            foreach (TSF_Drowned d in _drowned)
            {
                if (d == null || d.State != TSF_Drowned.DrownedState.Resting) continue;
                Vector3 p = d.transform.position + Vector3.up * 0.3f;
                float dist = Vector3.Distance(_player.position, p);
                if (dist > revealDistance || dist < 6f) continue;
                Vector3 vp = cam.WorldToViewportPoint(p);
                if (vp.z < 0f || vp.x < 0.2f || vp.x > 0.8f || vp.y < 0.12f || vp.y > 0.85f) continue;
                Vector3 eye = cam.transform.position;
                if (Physics.Linecast(eye, p, out RaycastHit h, ~0, QueryTriggerInteraction.Ignore) && !h.transform.IsChildOf(d.transform) && h.distance < Vector3.Distance(eye, p) - 1.5f) continue;
                _done = true;
                StartCoroutine(Reveal());
                return;
            }
        }

        private IEnumerator Reveal()
        {
            if (TSF_Weather.Instance != null) TSF_Weather.Instance.StrikeNow(0.25f);
            if (sting != null) _src.PlayOneShot(sting, 0.85f);
            yield return new WaitForSeconds(2.4f);
            if (TSF_VoiceOver.Instance != null) TSF_VoiceOver.Instance.Say("c2_drowned_1");
        }
    }
}
