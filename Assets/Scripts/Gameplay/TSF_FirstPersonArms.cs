using System;
using System.Collections.Generic;
using TSF.Doors;
using TSF.Interaction;
using TSF.Player;
using UnityEngine;

namespace TSF.Gameplay
{
    /// <summary>
    /// The animated first-person arms (TSF_FP_Arms_Animated.fbx). Left hand: the flashlight. Right hand: interactions.
    ///
    /// Interactions are contact-synced: pressing E starts the hand animation, and the game action (door swings, button
    /// clicks, lever flips, item is taken, fuse is seated) only happens at the frame the hand touches the thing.
    /// The hand is steered onto the real target, the fuse box cover is driven by the hand itself, and picked-up items
    /// are carried in the hand until they are stashed.
    ///
    /// Layer 0 = right arm, layer 1 = left arm; every clip only drives its own arm (mixing transforms).
    /// </summary>
    public sealed class TSF_FirstPersonArms : MonoBehaviour
    {
        public enum TorchState { Off, Drawing, On, Holstering }

        [SerializeField] private Animation anim;
        [SerializeField] private Transform rightArmRoot;
        [SerializeField] private Transform leftArmRoot;
        [SerializeField] private Transform lensPoint;
        [SerializeField] private Transform tailPoint;
        [SerializeField] private Renderer torchRenderer;
        [SerializeField] private TSF_Flashlight flashlight;
        [SerializeField] private TSF_PlayerMotor motor;
        [SerializeField] private TSF_InteractionRaycaster raycaster;

        [Header("Feel")]
        [SerializeField] private float swayAmount = 0.0015f;
        [SerializeField] private float swayMax = 0.03f;
        [SerializeField] private float wallClearance = 0.6f;

        public const string Press = "R_Press", Grab = "R_Grab", DoorPull = "R_DoorPull", DoorPush = "R_DoorPush";
        public const string LeverDown = "R_LeverDown", LeverUp = "R_LeverUp", FuseInspect = "R_FuseInspect", FuseInsert = "R_FuseInsert";
        public const string TorchDraw = "L_TorchDraw", TorchHolster = "L_TorchHolster";

        private sealed class Spec
        {
            public float Contact;                 // seconds into the clip when the game action fires
            public Vector3 Point;                 // where the hand meets the target, camera space (right, up, forward)
            public Vector2[] Reach;               // (time, weight) keys: how strongly the hand is steered onto the target
            public float HoldFrom = -1f, HoldTo = -1f;   // carry an object in the hand between these times
            public bool Pinch;
            public float LidOpenFrom = -1f, LidOpenTo, LidCloseFrom, LidCloseTo;
        }

        private static readonly Vector3 CP = new Vector3(0.03f, -0.05f, 0.52f);
        private static readonly Dictionary<string, Spec> Specs = new Dictionary<string, Spec>
        {
            { Press, new Spec { Contact = 0.44f, Point = CP, Reach = K(0.12f, 0, 0.42f, 1, 0.52f, 1, 0.90f, 0) } },
            { Grab, new Spec { Contact = 0.52f, Point = CP, Reach = K(0.10f, 0, 0.45f, 1, 0.66f, 1, 0.92f, 0), HoldFrom = 0.52f, HoldTo = 1.02f } },
            { DoorPull, new Spec { Contact = 0.46f, Point = new Vector3(0.08f, -0.05f, 0.52f), Reach = K(0.10f, 0, 0.42f, 1, 0.86f, 1, 1.20f, 0) } },
            { DoorPush, new Spec { Contact = 0.40f, Point = new Vector3(0.03f, -0.05f, 0.50f), Reach = K(0.10f, 0, 0.40f, 1, 0.64f, 1, 1.05f, 0) } },
            { LeverDown, new Spec { Contact = 0.46f, Point = new Vector3(0.03f, -0.01f, 0.52f), Reach = K(0.10f, 0, 0.42f, 1, 0.74f, 1, 1.05f, 0) } },
            { LeverUp, new Spec { Contact = 0.46f, Point = new Vector3(0.03f, -0.09f, 0.52f), Reach = K(0.10f, 0, 0.42f, 1, 0.74f, 1, 1.05f, 0) } },
            { FuseInspect, new Spec { Contact = 0.46f, Point = new Vector3(0.08f, -0.05f, 0.52f), Reach = K(0.10f, 0, 0.42f, 1, 1.62f, 1, 1.95f, 0),
                LidOpenFrom = 0.48f, LidOpenTo = 0.84f, LidCloseFrom = 1.30f, LidCloseTo = 1.62f } },
            { FuseInsert, new Spec { Contact = 1.58f, Point = new Vector3(0.08f, -0.05f, 0.52f), Reach = K(0.10f, 0, 0.42f, 1, 0.90f, 1, 1.06f, 0.25f, 1.42f, 1, 2.20f, 1, 2.62f, 0),
                HoldFrom = 1.00f, HoldTo = 1.58f, Pinch = true, LidOpenFrom = 0.48f, LidOpenTo = 0.84f, LidCloseFrom = 1.86f, LidCloseTo = 2.20f } },
        };
        private const float LidAngle = 100f;

        private static Vector2[] K(params float[] v)
        {
            var k = new Vector2[v.Length / 2];
            for (int i = 0; i < k.Length; i++) k[i] = new Vector2(v[2 * i], v[2 * i + 1]);
            return k;
        }

        private bool _ready;
        private string _gait = "Idle";
        // right-hand action
        private string _action;
        private float _actionTime;
        private Action _perform;
        private bool _performed;
        private Vector3 _reachOffset;
        private TSF_FuseBoxLid _lid;
        private GameObject _held;
        private ITSFInteractable _target;
        // flashlight
        private TorchState _torch = TorchState.Off;
        private float _torchTimer;
        private float _beamIntensity = -1f;
        // feel
        private Vector3 _basePos;
        private Quaternion _baseRot;
        private Vector3 _sway;
        private Quaternion _lastCamRot;
        private float _wallPush;
        private Light _spill;
        private Material _lensMat;
        private Transform _handR, _middle2R, _index3R, _thumb3R;

        public TorchState Torch => _torch;
        public string RightAction => _action;
        public bool IsReaching => _action != null;
        public bool ActionPerformed => _performed;
        public string Gait => _gait;
        public GameObject HeldObject => _held;

        public void Configure(Animation animation, Transform rightRoot, Transform leftRoot, Transform lens, Transform tail,
            Renderer torchMesh, TSF_Flashlight torch, TSF_PlayerMotor playerMotor, TSF_InteractionRaycaster interaction)
        {
            anim = animation; rightArmRoot = rightRoot; leftArmRoot = leftRoot; lensPoint = lens; tailPoint = tail;
            torchRenderer = torchMesh; flashlight = torch; motor = playerMotor; raycaster = interaction;
        }

        private void OnEnable() { if (raycaster != null) raycaster.InteractionGate = Gate; }
        private void OnDisable() { if (raycaster != null && raycaster.InteractionGate == (Func<ITSFInteractable, Action, bool>)Gate) raycaster.InteractionGate = null; }
        private void Start() { Setup(); }

        private Transform Cam => transform.parent != null ? transform.parent : transform;

        private void Setup()
        {
            if (_ready) return;
            _ready = true;
            _basePos = transform.localPosition;
            _baseRot = transform.localRotation;
            _lastCamRot = Cam.rotation;

            if (anim != null)
            {
                anim.playAutomatically = false;
                anim.cullingType = AnimationCullingType.AlwaysAnimate;
                foreach (AnimationState s in anim)
                {
                    bool right = s.name.StartsWith("R_");
                    s.layer = right ? 0 : 1;
                    Transform root = right ? rightArmRoot : leftArmRoot;
                    if (root != null) s.AddMixingTransform(root, true);
                    s.wrapMode = IsLoop(s.name) ? WrapMode.Loop : WrapMode.ClampForever;
                }
            }

            foreach (Renderer r in GetComponentsInChildren<Renderer>(true))
            {
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
                if (r is SkinnedMeshRenderer sk) sk.updateWhenOffscreen = true;
                foreach (Material m in r.materials)
                {
                    if (m == null) continue;
                    if (m.HasProperty("_Cull")) m.SetFloat("_Cull", 0f);          // both faces
                    if (m.name.Contains("Lens")) _lensMat = m;
                }
            }

            if (flashlight != null && lensPoint != null)
            {
                Light beam = flashlight.LightSource;
                _beamIntensity = beam.intensity;
                beam.transform.SetParent(lensPoint, true);
                beam.transform.localPosition = Vector3.zero;
                AimBeam(beam.transform);
                var spillGo = new GameObject("TSF_FlashlightSpill");
                spillGo.transform.SetParent(lensPoint, false);
                _spill = spillGo.AddComponent<Light>();
                _spill.type = LightType.Point; _spill.range = 0.6f; _spill.intensity = 0.15f;
                _spill.color = new Color(1f, 0.93f, 0.82f); _spill.shadows = LightShadows.None; _spill.enabled = false;
            }

            _handR = FindDeep("Hand_R"); _middle2R = FindDeep("Middle_2_R"); _index3R = FindDeep("Index_3_R"); _thumb3R = FindDeep("Thumb_3_R");

            _torch = flashlight != null && flashlight.IsOn ? TorchState.On : TorchState.Off;
            Play(RightLoop(), 0f);
            Play(LeftLoop(), 0f);
        }

        private Transform FindDeep(string n)
        {
            foreach (Transform t in GetComponentsInChildren<Transform>(true)) if (t.name == n) return t;
            return null;
        }

        private static bool IsLoop(string clip) => clip.EndsWith("Idle") || clip.EndsWith("Walk") || clip.EndsWith("Run");
        private string RightLoop() => "R_" + _gait;
        private string LeftLoop() => (_torch == TorchState.On ? "L_Torch" : "L_") + _gait;
        private bool Has(string clip) => anim != null && anim[clip] != null;
        private float Length(string clip, float fallback) => Has(clip) ? anim[clip].length : fallback;

        private void Play(string clip, float fade, bool restart = false)
        {
            if (!Has(clip)) return;
            if (restart) anim[clip].time = 0f;
            if (fade <= 0f) anim.Play(clip, PlayMode.StopSameLayer);
            else anim.CrossFade(clip, fade, PlayMode.StopSameLayer);
        }

        // ------------------------------------------------------------------ choosing the animation

        /// <summary>The right-hand animation for an interactable (by type name; state-dependent cases handled by the caller).</summary>
        public static string ActionFor(string typeName, bool fuseInHand)
        {
            string t = typeName ?? "";
            if (t.Contains("FuseSocket")) return fuseInHand ? FuseInsert : FuseInspect;
            if (t.Contains("Lever")) return LeverDown;
            if (t.Contains("Door")) return DoorPull;
            if (t.Contains("Button") || t.Contains("Switch") || t.Contains("Dial") || t.Contains("Console") || t.Contains("Breaker")) return Press;
            return Grab;
        }

        private string ChooseAction(ITSFInteractable target, out Vector3? worldPoint)
        {
            worldPoint = null;
            var mb = target as MonoBehaviour;
            string action = ActionFor(target != null ? target.GetType().Name : "", false);

            if (target is TSF_FuseSocket socket)
            {
                bool hasFuse = socket.PromptText.Contains("Install");      // "Install Fuse" only while the fuse is in the inventory
                action = socket.FuseSeated ? Press : (hasFuse ? FuseInsert : FuseInspect);
                _lid = socket.Lid;
                if (_lid != null && action != Press) worldPoint = _lid.ClosedEdgeWorld;
            }
            else if (target is TSF_Lever lever)
            {
                action = lever.IsOn ? LeverDown : LeverUp;
            }
            else if (target is TSF_DoorInteractable doorI && doorI.Door != null)
            {
                action = WillSwingAway(doorI.Door) ? DoorPush : DoorPull;
            }

            if (!worldPoint.HasValue && raycaster != null && raycaster.CurrentHitDistance > 0f && raycaster.CurrentHitDistance < 1.6f)
                worldPoint = raycaster.CurrentHitPoint;
            if (action == Grab && mb != null)
            {
                Renderer r = mb.GetComponentInChildren<Renderer>();
                if (r != null) worldPoint = r.bounds.center;
            }
            return action;
        }

        private bool WillSwingAway(TSF_Door door)
        {
            Renderer leaf = door.GetComponentInChildren<Renderer>();
            if (leaf == null) return false;
            Transform pivot = door.HingePivot;
            float delta = door.IsOpen ? door.ClosedAngle - door.OpenAngle : door.OpenAngle - door.ClosedAngle;
            Vector3 up = pivot.parent != null ? pivot.parent.up : Vector3.up;
            Vector3 c = leaf.bounds.center, h = pivot.position;
            Vector3 after = h + Quaternion.AngleAxis(delta, up) * (c - h);
            Vector3 me = Cam.position;
            return Vector3.Distance(after, me) > Vector3.Distance(c, me);
        }

        // ------------------------------------------------------------------ the interaction gate

        private bool Gate(ITSFInteractable target, Action perform)
        {
            if (!_ready || anim == null) return false;          // no rig: act at once
            if (_action != null) return true;                   // busy: ignore the extra press
            string action = ChooseAction(target, out Vector3? point);
            if (!Has(action)) return false;
            StartAction(action, point, perform, target);
            return true;
        }

        /// <summary>Start a right-hand action; `perform` (the game action) runs at the contact frame.</summary>
        public void StartAction(string action, Vector3? worldPoint = null, Action perform = null, ITSFInteractable target = null)
        {
            _action = action;
            _actionTime = 0f;
            _perform = perform;
            _performed = false;
            _target = target;
            _reachOffset = Vector3.zero;
            if (worldPoint.HasValue && Specs.TryGetValue(action, out Spec s))
            {
                Vector3 d = Cam.InverseTransformPoint(worldPoint.Value) - s.Point;
                d.x = Mathf.Clamp(d.x, -0.22f, 0.22f);
                d.y = Mathf.Clamp(d.y, -0.2f, 0.18f);
                d.z = Mathf.Clamp(d.z, -0.18f, 0.14f);
                _reachOffset = d;
            }
            if (Specs.TryGetValue(action, out Spec spec) && spec.LidOpenFrom >= 0f && _lid != null) _lid.BeginManual();
            Play(action, 0.1f, true);
        }

        /// <summary>Backwards-compatible helper used by tests: start an action with no target.</summary>
        public void Interact(string action, Vector3? worldPoint = null) => StartAction(action, worldPoint);

        // ------------------------------------------------------------------ per frame

        private void Update()
        {
            if (!_ready) Setup();
            float dt = Time.deltaTime;

            // gait
            float speed = motor != null ? motor.CurrentHorizontalSpeed : 0f;
            TSF_LocomotionState loco = motor != null ? motor.LocomotionState : TSF_LocomotionState.Idle;
            string gait = speed < 0.15f ? "Idle" : (loco == TSF_LocomotionState.Sprint && speed > 2.4f ? "Run" : "Walk");
            if (gait != _gait)
            {
                float phase = Has(RightLoop()) ? Mathf.Repeat(anim[RightLoop()].normalizedTime, 1f) : 0f;
                _gait = gait;
                foreach (string c in new[] { "R_" + gait, "L_" + gait, "L_Torch" + gait }) if (Has(c)) anim[c].normalizedTime = phase;
                if (_action == null) Play(RightLoop(), 0.25f);
                if (_torch == TorchState.On || _torch == TorchState.Off) Play(LeftLoop(), 0.25f);
            }
            float rate = gait == "Run" ? Mathf.Clamp(speed / 3.6f, 0.8f, 1.2f) : gait == "Walk" ? Mathf.Clamp(speed / 1.8f, 0.5f, 1.4f) : 1f;
            foreach (string c in new[] { "R_Walk", "L_Walk", "L_TorchWalk", "R_Run", "L_Run", "L_TorchRun" }) if (Has(c)) anim[c].speed = rate;

            UpdateTorch(dt);
            UpdateAction(dt);
            ApplyFeel(dt);
        }

        private void UpdateTorch(float dt)
        {
            bool wantOn = flashlight != null && flashlight.IsOn;
            if (wantOn && (_torch == TorchState.Off || _torch == TorchState.Holstering)) { _torch = TorchState.Drawing; _torchTimer = 0f; Play(TorchDraw, 0.12f, true); }
            else if (!wantOn && (_torch == TorchState.On || _torch == TorchState.Drawing)) { _torch = TorchState.Holstering; _torchTimer = 0f; Play(TorchHolster, 0.1f, true); }
            _torchTimer += dt;
            if (_torch == TorchState.Drawing && _torchTimer >= Length(TorchDraw, 0.8f) - 0.05f) { _torch = TorchState.On; Play(LeftLoop(), 0.2f); }
            if (_torch == TorchState.Holstering && _torchTimer >= Length(TorchHolster, 0.62f) - 0.04f) { _torch = TorchState.Off; Play(LeftLoop(), 0.3f); }

            bool visible = _torch == TorchState.On || (_torch == TorchState.Drawing && _torchTimer >= 0.27f) || (_torch == TorchState.Holstering && _torchTimer < 0.45f);
            if (torchRenderer != null) torchRenderer.enabled = visible;
            bool beam = wantOn && (_torch == TorchState.On || (_torch == TorchState.Drawing && _torchTimer >= 0.66f));
            if (flashlight != null && _beamIntensity > 0f) flashlight.LightSource.intensity = beam ? _beamIntensity : 0f;
            if (_spill != null) _spill.enabled = beam;
            if (_lensMat != null)
            {
                _lensMat.EnableKeyword("_EMISSION");
                _lensMat.SetColor("_EmissionColor", beam ? new Color(2.4f, 2.2f, 1.9f) : Color.black);
            }
        }

        private void UpdateAction(float dt)
        {
            if (_action == null) return;
            _actionTime += dt;
            Specs.TryGetValue(_action, out Spec s);
            float contact = s != null ? s.Contact : 0.4f;

            // carried object appears (fuse fetched from the pocket) before the contact
            if (s != null && s.HoldFrom >= 0f && _held == null && _actionTime >= s.HoldFrom && _actionTime < s.HoldTo)
            {
                if (_action == FuseInsert && _lid != null && _lid.FuseVisual != null) _held = MakeCopy(_lid.FuseVisual);
                else if (_action == Grab && _target is MonoBehaviour item) _held = MakeCopy(item.gameObject);
            }

            if (!_performed && _actionTime >= contact)
            {
                _performed = true;
                Action p = _perform; _perform = null;
                p?.Invoke();
                if (_action == FuseInsert && _held != null) { Destroy(_held); _held = null; }   // it is in the box now
            }

            if (s != null && _held != null && _actionTime >= s.HoldTo) { Destroy(_held); _held = null; }   // stashed

            if (_actionTime >= Length(_action, 1f) - 0.06f)
            {
                if (!_performed) { _performed = true; _perform?.Invoke(); _perform = null; }
                if (_lid != null && _lid.IsManual) _lid.EndManual();
                if (_held != null) { Destroy(_held); _held = null; }
                _action = null; _target = null; _lid = null;
                Play(RightLoop(), 0.2f);
            }
        }

        /// <summary>A render-only copy (meshes and materials, no scripts or colliders) of an object, for the hand.</summary>
        private GameObject MakeCopy(GameObject source)
        {
            var root = new GameObject("TSF_HeldItem");
            Transform src = source.transform;
            foreach (MeshRenderer mr in source.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (!mr.enabled) continue;   // hidden stand-ins (the old low-poly fuse kept for its transform) stay hidden
                MeshFilter mf = mr.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null) continue;
                var part = new GameObject(mr.name);
                part.transform.SetParent(root.transform, false);
                part.transform.localPosition = src.InverseTransformPoint(mr.transform.position);
                part.transform.localRotation = Quaternion.Inverse(src.rotation) * mr.transform.rotation;
                part.transform.localScale = mr.transform.lossyScale;
                part.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
                var r = part.AddComponent<MeshRenderer>();
                r.sharedMaterials = mr.sharedMaterials;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            // centre the copy on its own bounds so it sits in the palm
            Bounds b = new Bounds(); bool first = true;
            foreach (Renderer r in root.GetComponentsInChildren<Renderer>()) { if (first) { b = r.bounds; first = false; } else b.Encapsulate(r.bounds); }
            if (!first) foreach (Transform c in root.transform) c.position -= b.center - root.transform.position;
            root.transform.SetParent(transform, true);
            return root;
        }

        private static float Envelope(Vector2[] keys, float t)
        {
            if (keys == null || keys.Length == 0) return 0f;
            if (t <= keys[0].x) return keys[0].y;
            for (int i = 1; i < keys.Length; i++)
            {
                if (t <= keys[i].x)
                {
                    float u = Mathf.InverseLerp(keys[i - 1].x, keys[i].x, t);
                    u = u * u * (3f - 2f * u);
                    return Mathf.Lerp(keys[i - 1].y, keys[i].y, u);
                }
            }
            return keys[keys.Length - 1].y;
        }

        private void ApplyFeel(float dt)
        {
            Transform cam = Cam;
            if (dt > 0f)
            {
                Vector3 e = (Quaternion.Inverse(_lastCamRot) * cam.rotation).eulerAngles;
                Vector3 target = new Vector3(-Mathf.DeltaAngle(0f, e.y), Mathf.DeltaAngle(0f, e.x), 0f) * swayAmount;
                _sway = Vector3.Lerp(_sway, Vector3.ClampMagnitude(target, swayMax), 1f - Mathf.Exp(-dt * 10f));
            }
            _lastCamRot = cam.rotation;

            float push = 0f;
            if (Physics.Raycast(cam.position, cam.forward, out RaycastHit hit, wallClearance, ~0, QueryTriggerInteraction.Ignore))
                if (motor == null || !hit.transform.IsChildOf(motor.transform)) push = wallClearance - hit.distance;
            if (_action != null) push = 0f;                    // reaching for something on a wall
            _wallPush = Mathf.Lerp(_wallPush, push, 1f - Mathf.Exp(-dt * 12f));
            float crouch = motor != null && motor.IsCrouching ? -0.012f : 0f;

            transform.localPosition = _basePos + new Vector3(0f, crouch - _wallPush * 0.3f, -_wallPush * 0.8f) + _sway;
            transform.localRotation = _baseRot * Quaternion.Euler(_wallPush * 25f, 0f, 0f);
        }

        private void LateUpdate()
        {
            if (_action != null && Specs.TryGetValue(_action, out Spec s))
            {
                // steer the hand onto the real target, after the clip has posed it
                if (rightArmRoot != null && _reachOffset != Vector3.zero)
                    rightArmRoot.position += Cam.TransformVector(_reachOffset * Envelope(s.Reach, _actionTime));

                // the fuse box cover follows the hand exactly
                if (_lid != null && _lid.IsManual && s.LidOpenFrom >= 0f)
                {
                    float t = _actionTime;
                    float open = Smooth((t - s.LidOpenFrom) / (s.LidOpenTo - s.LidOpenFrom));
                    float close = Smooth((t - s.LidCloseFrom) / (s.LidCloseTo - s.LidCloseFrom));
                    _lid.DriveAngle(LidAngle * open * (1f - close));
                }

                // the carried object sits in the palm (or between thumb and index for the fuse)
                if (_held != null && _handR != null)
                {
                    Vector3 p;
                    if (s.Pinch && _index3R != null && _thumb3R != null) p = (_index3R.position + _thumb3R.position) * 0.5f;
                    else p = _middle2R != null ? Vector3.Lerp(_handR.position, _middle2R.position, 0.75f) : _handR.position;
                    _held.transform.position = p;
                    _held.transform.rotation = _handR.rotation;
                }
            }
            if (flashlight != null && lensPoint != null && flashlight.LightSource.transform.parent == lensPoint)
                AimBeam(flashlight.LightSource.transform);
        }

        private static float Smooth(float t) { t = Mathf.Clamp01(t); return t * t * (3f - 2f * t); }

        private void AimBeam(Transform beam)
        {
            if (lensPoint == null || tailPoint == null) return;
            Vector3 dir = lensPoint.position - tailPoint.position;
            if (dir.sqrMagnitude > 1e-6f) beam.rotation = Quaternion.LookRotation(dir.normalized, transform.up);
        }
    }
}
