using TSF.Audio;
using TSF.Interaction;
using UnityEngine;

namespace TSF.Gameplay
{
    /// <summary>
    /// A bottle or a can. E takes it (one at a time); TSF_ThrowHand throws it. Where it lands it makes a sound the
    /// Listener will come to investigate: a bottle shatters (loud, single use), a can clatters and can be picked up again.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public sealed class TSF_Throwable : TSF_Interactable
    {
        public enum Kind { Bottle, Can }

        [SerializeField] private Kind kind;
        [SerializeField] private AudioClip impactClip;

        private Rigidbody _rb;
        private bool _flying, _spent;
        private float _flightTime, _settle;

        public Kind ItemKind => kind;
        public string ItemName => kind == Kind.Bottle ? "BOTTLE" : "CAN";
        public override string PromptText => kind == Kind.Bottle ? "Take bottle" : "Take can";
        public override bool CanInteract => base.CanInteract && !_flying && !_spent && TSF_ThrowHand.Instance != null && !TSF_ThrowHand.Instance.Holding;

        public void Configure(Kind itemKind, AudioClip impact)
        {
            kind = itemKind; impactClip = impact; emitSoundOnInteract = false;
        }

        private void Awake()
        {
            _rb = GetComponent<Rigidbody>();
        }

        /// <summary>
        /// Rest on whatever is below. The bottles and cans were placed on the old placeholder furniture, which the
        /// realistic furniture later replaced, so some were left hovering where a table used to be.
        /// </summary>
        private void Start()
        {
            if (_flying) return;
            var own = GetComponentsInChildren<Collider>();
            Bounds b = default; bool any = false;
            foreach (var c in own)
            {
                if (c.isTrigger) continue;          // the body only, not a larger interaction trigger
                if (!any) { b = c.bounds; any = true; } else b.Encapsulate(c.bounds);
            }
            if (!any) return;
            float bottom = b.min.y;
            var hits = Physics.RaycastAll(new Vector3(b.center.x, bottom + 0.05f, b.center.z), Vector3.down, 3f, ~0, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue; float surface = bottom;
            foreach (var h in hits)
            {
                if (h.collider.transform.IsChildOf(transform)) continue;
                if (h.distance < best) { best = h.distance; surface = h.point.y; }
            }
            if (best == float.MaxValue) return;
            float gap = bottom - surface;
            if (gap > 0.01f || gap < -0.03f) transform.position += Vector3.down * gap;
        }

        protected override bool ExecuteInteraction(TSF_InteractContext context)
        {
            if (TSF_ThrowHand.Instance == null) return false;
            TSF_ThrowHand.Instance.Take(this);
            return false;
        }

        public void OnTaken()
        {
            gameObject.SetActive(false);
        }

        public void Launch(Vector3 position, Vector3 velocity)
        {
            transform.position = position;
            transform.rotation = Random.rotation;
            gameObject.SetActive(true);
            _rb.isKinematic = false;
            _rb.interpolation = RigidbodyInterpolation.Interpolate;
            _rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            _rb.linearVelocity = velocity;
            _rb.angularVelocity = Random.insideUnitSphere * 12f;
            _flying = true; _flightTime = 0f; _settle = 0f;
        }

        private void Update()
        {
            if (!_flying) return;
            _flightTime += Time.deltaTime;
            if (_rb.linearVelocity.sqrMagnitude < 0.02f) _settle += Time.deltaTime; else _settle = 0f;
            if (_flightTime > 1f && _settle > 0.8f) _flying = false;          // at rest: a can can be picked up again
        }

        private void OnCollisionEnter(Collision c)
        {
            if (!_flying || _flightTime < 0.04f || c.relativeVelocity.magnitude < 1.5f) return;
            Vector3 at = c.contactCount > 0 ? c.GetContact(0).point : transform.position;
            bool first = _flightTime < 3f && !_hitOnce;
            _hitOnce = true;
            float loud = kind == Kind.Bottle ? 0.8f : (first ? 0.65f : 0.35f);
            float radius = kind == Kind.Bottle ? 16f : (first ? 12f : 6f);
            if (impactClip != null && (first || kind == Kind.Can)) AudioSource.PlayClipAtPoint(impactClip, at, first ? 1f : 0.4f);
            var evt = new TSF_SoundEvent(at, loud, radius, TSF_SoundCategory.Object, gameObject.GetEntityId().GetHashCode());
            TSF_SoundEventBus.Raise(in evt);
            if (kind == Kind.Bottle)
            {
                _spent = true; _flying = false;
                foreach (Renderer r in GetComponentsInChildren<Renderer>()) r.enabled = false;
                foreach (Collider col in GetComponentsInChildren<Collider>()) col.enabled = false;
                _rb.isKinematic = true;
                Destroy(gameObject, 2f);
            }
        }

        private bool _hitOnce;

        public void ResetFlight() { _hitOnce = false; }
    }
}
