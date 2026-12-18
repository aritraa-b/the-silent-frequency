using System;
using TSF.Player;
using UnityEngine;

namespace TSF.Interaction
{
    /// <summary>
    /// Camera-attached interaction raycaster: 2.2 m reach, Interactable + solid occlusion check,
    /// zero per-frame heap allocations, cursor-lock gate, and E / Esc input dispatch.
    /// </summary>
    public sealed class TSF_InteractionRaycaster : MonoBehaviour
    {
        [Header("Raycast Settings")]
        [SerializeField] private float reachDistance = 2.2f;
        [SerializeField] private float occlusionEpsilon = 0.01f;
        [SerializeField] private LayerMask interactableMask;
        [SerializeField] private LayerMask blockingMask = ~((1 << 2) | (1 << 5));

        [Header("References")]
        [SerializeField] private TSF_CursorLock cursorLock;

        private readonly RaycastHit[] _solidHits = new RaycastHit[16];
        private readonly RaycastHit[] _interactHits = new RaycastHit[16];

        private ITSFPlayerInput _input;
        private Transform _playerRoot;

        public float ReachDistance => reachDistance;
        public ITSFInteractable CurrentFocus { get; private set; }
        public Collider CurrentFocusCollider { get; private set; }
        public float CurrentHitDistance { get; private set; }
        public Vector3 CurrentHitPoint { get; private set; }
        public string CurrentPrompt => CurrentFocus != null ? CurrentFocus.PromptText : string.Empty;

        public event Action<ITSFInteractable> OnFocusChanged;
        public event Action<ITSFInteractable> OnInteracted;

        /// <summary>
        /// Optional. Called on E with the target and the action to run. Return true to take over: the gate then runs
        /// the action itself (e.g. when the hand reaches the target). Return false (or leave null) to act at once.
        /// </summary>
        public Func<ITSFInteractable, Action, bool> InteractionGate { get; set; }

        public void SetInputProvider(ITSFPlayerInput input)
        {
            _input = input;
        }

        public void ConfigureMasks(LayerMask interactMask, LayerMask solidMask, TSF_CursorLock lockComp = null)
        {
            interactableMask = interactMask;
            blockingMask = solidMask;
            if (lockComp != null) cursorLock = lockComp;
        }

        private void Awake()
        {
            CacheReferences();
        }

        private void OnEnable()
        {
            CacheReferences();
        }

        private void CacheReferences()
        {
            if (interactableMask.value == 0)
            {
                int layer = LayerMask.NameToLayer("Interactable");
                if (layer >= 0) interactableMask = 1 << layer;
            }
            if (cursorLock == null)
            {
                cursorLock = GetComponentInParent<TSF_CursorLock>();
            }
            if (_input == null)
            {
                _input = GetComponentInParent<ITSFPlayerInput>();
            }
            if (_playerRoot == null)
            {
                var motor = GetComponentInParent<TSF_PlayerMotor>();
                _playerRoot = motor != null ? motor.transform : transform.root;
            }
        }

        private void Update()
        {
            Step();
        }

        public void Step()
        {
            UpdateFocus();

            bool cursorLocked = cursorLock == null || cursorLock.IsLocked;
            if (_input == null) return;

            // Active note overlays dismiss cleanly via Esc or E without firing a world interaction on the same frame.
            TSF_ReadableNote openNote = TSF_ReadableNote.ActiveNote;
            if (openNote != null)
            {
                if (_input.EscapePressed || (cursorLocked && _input.InteractPressed))
                {
                    openNote.Close();
                }
                return;
            }

            if (!cursorLocked) return;

            if (_input.InteractPressed && CurrentFocus != null && CurrentFocus.CanInteract)
            {
                var ctx = new TSF_InteractContext(
                    _playerRoot != null ? _playerRoot.gameObject : gameObject,
                    _input.SprintHeld);
                ITSFInteractable target = CurrentFocus;
                System.Action perform = () =>
                {
                    target.Interact(ctx);
                    OnInteracted?.Invoke(target);
                };
                // A gate (the first-person arms) may hold the action back until the hand actually touches the thing.
                if (InteractionGate == null || !InteractionGate(target, perform)) perform();
            }
        }

        public void UpdateFocus()
        {
            Ray ray = new Ray(transform.position, transform.forward);

            float minSolidDist = reachDistance + 1.0f;
            int solidCount = Physics.RaycastNonAlloc(ray, _solidHits, reachDistance, blockingMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < solidCount; i++)
            {
                Collider col = _solidHits[i].collider;
                if (col == null || IsPlayerCollider(col)) continue;
                if (_solidHits[i].distance < minSolidDist)
                {
                    minSolidDist = _solidHits[i].distance;
                }
            }

            ITSFInteractable bestTarget = null;
            Collider bestCol = null;
            float bestDist = reachDistance + 1.0f;
            Vector3 bestPoint = Vector3.zero;

            int hitCount = Physics.RaycastNonAlloc(ray, _interactHits, reachDistance, interactableMask, QueryTriggerInteraction.Collide);
            for (int i = 0; i < hitCount; i++)
            {
                RaycastHit hit = _interactHits[i];
                Collider col = hit.collider;
                if (col == null || IsPlayerCollider(col)) continue;
                if (hit.distance > minSolidDist + occlusionEpsilon) continue;
                if (hit.distance >= bestDist) continue;

                ITSFInteractable candidate = ResolveInteractable(col);
                if (candidate == null || !candidate.CanInteract) continue;

                bestDist = hit.distance;
                bestCol = col;
                bestPoint = hit.point;
                bestTarget = candidate;
            }

            ITSFInteractable previous = CurrentFocus;
            CurrentFocus = bestTarget;
            CurrentFocusCollider = bestCol;
            CurrentHitDistance = bestTarget != null ? bestDist : 0f;
            CurrentHitPoint = bestTarget != null ? bestPoint : Vector3.zero;

            if (!ReferenceEquals(previous, CurrentFocus))
            {
                OnFocusChanged?.Invoke(CurrentFocus);
            }
        }

        private bool IsPlayerCollider(Collider col)
        {
            if (_playerRoot == null) return false;
            Transform t = col.transform;
            return t == _playerRoot || t.IsChildOf(_playerRoot);
        }

        private static ITSFInteractable ResolveInteractable(Collider col)
        {
            var direct = col.GetComponent<ITSFInteractable>();
            return direct != null ? direct : col.GetComponentInParent<ITSFInteractable>();
        }
    }
}
