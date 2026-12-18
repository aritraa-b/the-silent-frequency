using System.Collections;
using UnityEngine;

namespace TSF.Gameplay
{
    /// <summary>
    /// The fuse box's hinged cover. Inspecting the box swings it open, shows the (empty) slot and closes it again;
    /// installing the fuse opens it, seats the fuse visibly inside, then shuts it with a metal clank.
    /// Purely visual and audio: the power rules are in TSF_FuseSocket / TSF_PowerGrid.
    /// </summary>
    public sealed class TSF_FuseBoxLid : MonoBehaviour
    {
        [SerializeField] private Transform hinge;
        [SerializeField] private GameObject fuseVisual;
        [SerializeField] private float openAngle = 105f;
        [SerializeField] private float degreesPerSecond = 260f;
        [SerializeField] private float holdOpenSeconds = 1.1f;
        [SerializeField] private AudioClip openClip;
        [SerializeField] private AudioClip closeClip;
        [SerializeField] private AudioClip fuseClip;

        private AudioSource _audio;
        private float _angle;
        private Coroutine _routine;

        private bool _manual;
        [SerializeField] private float width = 0.31f;

        public bool IsBusy => _routine != null;
        public bool IsManual => _manual;
        public GameObject FuseVisual => fuseVisual;

        /// <summary>The cover's free (latch) edge, closed, in world space: where a hand hooks it.</summary>
        public Vector3 ClosedEdgeWorld => transform.TransformPoint(new Vector3(-width, 0f, 0.012f));

        public void SetWidth(float coverWidth)
        {
            width = coverWidth;
        }

        /// <summary>The first-person arms take over: the cover follows the hand exactly.</summary>
        public void BeginManual()
        {
            if (_routine != null) { StopCoroutine(_routine); _routine = null; }
            _manual = true;
        }

        public void DriveAngle(float angle)
        {
            if (_manual) Apply(angle);
        }

        public void EndManual()
        {
            Apply(0f);
            _manual = false;
        }

        public void PlayFuseClick()
        {
            Play(fuseClip, 0.9f);
        }
        public float CurrentAngle => _angle;
        public bool FuseVisible => fuseVisual != null && fuseVisual.activeSelf;

        public void Configure(Transform hingeTransform, GameObject fuse, AudioClip open, AudioClip close, AudioClip click)
        {
            hinge = hingeTransform;
            fuseVisual = fuse;
            openClip = open;
            closeClip = close;
            fuseClip = click;
            if (fuseVisual != null) fuseVisual.SetActive(false);
        }

        private void Awake()
        {
            _audio = gameObject.AddComponent<AudioSource>();
            _audio.playOnAwake = false;
            _audio.spatialBlend = 1f;
            _audio.minDistance = 1f;
            _audio.maxDistance = 12f;
            if (fuseVisual != null) fuseVisual.SetActive(false);
            Apply(0f);
        }

        /// <summary>Open, look at the slot, close.</summary>
        public void PlayInspect()
        {
            if (_manual) return;
            Run(Sequence(false));
        }

        /// <summary>Open, seat the fuse, close.</summary>
        public void PlayInsert()
        {
            if (_manual) { ShowFuseNow(); PlayFuseClick(); return; }
            Run(Sequence(true));
        }

        /// <summary>Show the seated fuse at once (used when power is restored some other way).</summary>
        public void ShowFuseNow()
        {
            if (fuseVisual != null) fuseVisual.SetActive(true);
        }

        private void Run(IEnumerator routine)
        {
            if (_routine != null) return;               // already moving: ignore repeated presses
            if (!isActiveAndEnabled)
            {
                return;
            }
            _routine = StartCoroutine(routine);
        }

        private IEnumerator Sequence(bool insertFuse)
        {
            Play(openClip, 0.8f);
            yield return Swing(openAngle);

            if (insertFuse)
            {
                yield return new WaitForSeconds(0.35f);
                if (fuseVisual != null) fuseVisual.SetActive(true);
                Play(fuseClip, 0.9f);
            }

            yield return new WaitForSeconds(holdOpenSeconds);
            Play(closeClip, 0.9f);
            yield return Swing(0f);
            _routine = null;
        }

        private IEnumerator Swing(float target)
        {
            while (!Mathf.Approximately(_angle, target))
            {
                Apply(Mathf.MoveTowards(_angle, target, degreesPerSecond * Time.deltaTime));
                yield return null;
            }
        }

        private void Apply(float angle)
        {
            _angle = angle;
            if (hinge != null) hinge.localRotation = Quaternion.Euler(0f, angle, 0f);
        }

        private void Play(AudioClip clip, float volume)
        {
            if (clip != null && _audio != null) _audio.PlayOneShot(clip, volume);
        }
    }
}
