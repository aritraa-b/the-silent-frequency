using System.Collections.Generic;
using TSF.Player;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;

namespace TSF.Gameplay
{
    /// <summary>
    /// H2 — hybrid camera. The player's head camera (look, interaction ray, flashlight, ears, first-person arms) stays
    /// exactly as it is; in third person it just stops drawing and an over-the-shoulder camera draws instead, orbiting
    /// with the same mouse look and pulling in when something gets between it and Elias. Elias faces where the camera faces
    /// (W ahead, S backs away, A/D sidestep); in first person it is hidden. V toggles the view outdoors; inside the station, while hiding and in the ending it is always
    /// first person.
    /// </summary>
    [DefaultExecutionOrder(900)]   // after look, motor and camera feel
    public sealed class TSF_HybridCamera : MonoBehaviour
    {
        public enum View { FirstPerson, ThirdPerson }

        [SerializeField] private TSF_PlayerLook look;
        [SerializeField] private TSF_PlayerMotor motor;
        [SerializeField] private Camera headCamera;
        [SerializeField] private Transform body;                     // Elias (TSF_Elias instance under the player)
        [SerializeField] private View startView = View.ThirdPerson;     // outdoors is third person (the station forces first)
        [SerializeField] private bool allowToggleKey = true;

        [Header("Third person")]
        [SerializeField] private Vector3 shoulderOffset = new Vector3(0.42f, 0.12f, 0f);
        [SerializeField] private float distance = 2.3f;
        [SerializeField] private float minDistance = 0.55f;
        [SerializeField] private float fieldOfView = 60f;
        [SerializeField] private float collisionRadius = 0.22f;
        [SerializeField] private LayerMask collisionMask = ~0;
        [SerializeField] private float turnSpeed = 540f;               // body turn, degrees per second
        [SerializeField] private float pitchMin = -35f, pitchMax = 60f;  // camera orbit range (aim keeps the full range)
        [SerializeField] private float enterSeconds = 0.45f;            // first → third person glide
        [SerializeField] private float exitSeconds = 0.35f;             // third → first person glide

        public static TSF_HybridCamera Instance { get; private set; }
        public View Current => _view;
        public bool IsThirdPerson => _view == View.ThirdPerson && !Forced;
        /// <summary>True while the third-person camera is drawing (including the glide into or out of it).</summary>
        public bool DrawingThirdPerson => _renderThird;
        public Camera ThirdPersonCamera => _tpp;

        private View _view;
        private Camera _tpp;
        private float _dist;
        private float _bodyYaw;
        private Vector3 _lastPos;
        private bool _applied, _appliedTpp;
        private TSF_EndingSequence _ending;
        private TSF_StationInterior _interior;
        private Transform _torch;              // the flashlight's light (child of the head camera)
        private Vector3 _torchLocalPos;
        private Quaternion _torchLocalRot;
        private Transform _chest;
        private bool _tooClose;
        private bool _turningInPlace;
        private bool _renderThird, _started;
        private float _blend;
        private readonly List<Renderer> _headRenderers = new List<Renderer>();
        private readonly List<Renderer> _bodyRenderers = new List<Renderer>();
        private float _rescan;
        private readonly RaycastHit[] _hits = new RaycastHit[16];

        /// <summary>Set by other systems (cutscenes, H3 doors) to request a view.</summary>
        public void SetView(View v) => _view = v;

        /// <summary>First person is forced while hiding, during the ending, and anywhere inside the station
        /// (the rooms are too small for a camera behind the shoulder).</summary>
        private bool Forced => TSF_Hiding.IsHidden || EndingForcesFirstPerson || Indoors;

        /// <summary>The keypad (at the console) and the truck cinematic use the head camera; the escape run itself
        /// (EndingState.Answered: station → truck with the Listener chasing) stays over the shoulder.</summary>
        private bool EndingForcesFirstPerson => _ending != null
            && (_ending.State == TSF_EndingSequence.EndingState.Keypad || _ending.State == TSF_EndingSequence.EndingState.Escaped);

        public bool Indoors => _interior != null && look != null && look.CameraTransform != null && _interior.Contains(look.CameraTransform.position);

        private void Awake()
        {
            Instance = this;
            if (look == null) look = GetComponent<TSF_PlayerLook>();
            if (motor == null) motor = GetComponent<TSF_PlayerMotor>();
            if (headCamera == null && look != null && look.CameraTransform != null) headCamera = look.CameraTransform.GetComponent<Camera>();
            _view = startView;
            _dist = distance;
            _bodyYaw = transform.eulerAngles.y;
            _lastPos = transform.position;

            if (body != null)
            {
                body.GetComponentsInChildren(true, _bodyRenderers);
                var anim = body.GetComponentInChildren<Animator>();
                if (anim != null)
                {
                    anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                    if (anim.isHuman) _chest = anim.GetBoneTransform(HumanBodyBones.Chest) ?? anim.GetBoneTransform(HumanBodyBones.Spine);
                }
            }
            BuildCamera();
            var flashlight = headCamera != null ? headCamera.GetComponent<TSF_Flashlight>() : null;
            if (flashlight != null && flashlight.LightSource != null)
            {
                _torch = flashlight.LightSource.transform;
                _torchLocalPos = _torch.localPosition;
                _torchLocalRot = _torch.localRotation;
            }
        }

        private void OnDestroy() { if (Instance == this) Instance = null; }

        private void Start() { _ending = FindAnyObjectByType<TSF_EndingSequence>(); _interior = FindAnyObjectByType<TSF_StationInterior>(); }

        private void BuildCamera()
        {
            if (headCamera == null) return;
            var go = new GameObject("TSF_ThirdPersonCamera");
            go.tag = "MainCamera";                 // Camera.main still works while the head camera is not drawing
            _tpp = go.AddComponent<Camera>();
            _tpp.CopyFrom(headCamera);
            _tpp.fieldOfView = fieldOfView;
            _tpp.nearClipPlane = 0.05f;
            var src = headCamera.GetUniversalAdditionalCameraData();
            var dst = _tpp.GetUniversalAdditionalCameraData();
            dst.renderPostProcessing = src.renderPostProcessing;
            dst.antialiasing = src.antialiasing;
            dst.antialiasingQuality = src.antialiasingQuality;
            dst.volumeLayerMask = src.volumeLayerMask;
            dst.renderShadows = src.renderShadows;
            dst.dithering = src.dithering;
            dst.stopNaN = src.stopNaN;
            _tpp.enabled = false;
        }

        private void Update()
        {
            if (allowToggleKey && !TSF_MainMenu.IsOpen && Keyboard.current != null && Keyboard.current.vKey.wasPressedThisFrame)
                _view = _view == View.FirstPerson ? View.ThirdPerson : View.FirstPerson;
        }

        private void LateUpdate()
        {
            if (headCamera == null || _tpp == null || look == null) return;
            bool wantThird = IsThirdPerson;
            bool menu = TSF_MainMenu.IsOpen;
            bool snap = !_started || TSF_Hiding.IsHidden || EndingForcesFirstPerson;
            _started = true;

            // H3: glide between the two views instead of cutting (hiding / ending / the first frame still cut)
            if (wantThird && !_renderThird) { _renderThird = true; _blend = snap ? 1f : 0f; }
            else if (wantThird) _blend = Mathf.MoveTowards(_blend, 1f, Time.deltaTime / enterSeconds);
            else if (_renderThird)
            {
                _blend = snap ? 0f : Mathf.MoveTowards(_blend, 0f, Time.deltaTime / exitSeconds);
                if (_blend <= 0f) _renderThird = false;
            }
            bool third = _renderThird;

            // which camera draws (the main menu owns the head camera while it is open)
            if (!menu) headCamera.enabled = !third;
            _tpp.enabled = third && !menu;

            UpdateBody(wantThird);
            if (third) UpdateCamera(Smooth(_blend));
            UpdateTorch(third);

            // first-person arms / held items are not drawn in third person; Elias is not drawn in first person,
            // nor while the camera is squeezed right against his head (gliding in or out, or a wall behind him)
            Transform eye = look.CameraTransform != null ? look.CameraTransform : headCamera.transform;
            bool close = third && Vector3.Distance(_tpp.transform.position, eye.position) < 0.95f;
            _rescan -= Time.unscaledDeltaTime;
            if (_rescan <= 0f || !_applied || third != _appliedTpp || close != _tooClose)
            {
                _tooClose = close;
                _rescan = 1f;
                _headRenderers.Clear();
                headCamera.GetComponentsInChildren(true, _headRenderers);
                foreach (var r in _headRenderers) if (r != null) r.forceRenderingOff = third;
                foreach (var r in _bodyRenderers) if (r != null) r.forceRenderingOff = !third || close;
                _applied = true; _appliedTpp = third;
            }
        }

        private static float Smooth(float t) { t = Mathf.Clamp01(t); return t * t * (3f - 2f * t); }

        private void UpdateBody(bool third)
        {
            if (body == null) return;
            float dt = Mathf.Max(Time.deltaTime, 1e-5f);
            Vector3 v = (transform.position - _lastPos) / dt; v.y = 0f;
            _lastPos = transform.position;
            float viewYaw = transform.eulerAngles.y;     // the player root turns with the mouse
            if (!third)
            {
                _bodyYaw = viewYaw;                       // hidden body follows the view
            }
            else
            {
                // over the shoulder: Elias faces where the camera faces. W runs ahead, S backs away, A/D sidestep.
                // Standing still he keeps his feet planted for small look-arounds and turns once the view is 60° away.
                bool moving = v.sqrMagnitude > 0.04f && v.sqrMagnitude < 64f;
                float diff = Mathf.Abs(Mathf.DeltaAngle(_bodyYaw, viewYaw));
                if (moving || diff > 60f || _turningInPlace)
                {
                    _turningInPlace = !moving && diff > 2f;
                    float speed = moving ? turnSpeed : 300f;
                    _bodyYaw = Mathf.MoveTowardsAngle(_bodyYaw, viewYaw, speed * dt);
                }
            }
            body.rotation = Quaternion.Euler(0f, _bodyYaw, 0f);
            body.position = transform.position;
        }

        /// <summary>
        /// First person: the beam sits by the eyes, as it always has. Third person: that spot is inside Elias's head
        /// (and the light casts no shadows, so it lit his hair from inside); the beam starts in front of his chest instead,
        /// on the side he is aiming, and points where the player looks.
        /// </summary>
        private void UpdateTorch(bool third)
        {
            if (_torch == null) return;
            if (!third)
            {
                if (_torch.parent == headCamera.transform) { _torch.localPosition = _torchLocalPos; _torch.localRotation = _torchLocalRot; }
                return;
            }
            Transform head = look.CameraTransform;
            Vector3 aim = head != null ? head.forward : transform.forward;
            Vector3 flat = new Vector3(aim.x, 0f, aim.z);
            flat = flat.sqrMagnitude > 1e-4f ? flat.normalized : transform.forward;
            Vector3 chest = _chest != null ? _chest.position : transform.position + Vector3.up * 1.35f;
            _torch.SetPositionAndRotation(chest + flat * 0.35f + Vector3.up * 0.05f, Quaternion.LookRotation(aim, Vector3.up));
        }

        /// <summary>Over-the-shoulder pose, blended toward the head camera's own pose by (1 - k).</summary>
        private void UpdateCamera(float k)
        {
            float yaw = look.YawDegrees;
            float pitch = Mathf.Clamp(look.PitchDegrees, pitchMin, pitchMax);
            Quaternion rot = Quaternion.Euler(pitch, yaw, 0f);

            // orbit pivot: the head (follows crouching), nudged over the right shoulder
            Vector3 head = look.CameraTransform != null ? look.CameraTransform.position : transform.position + Vector3.up * 1.62f;
            Vector3 pivot = head + Quaternion.Euler(0f, yaw, 0f) * shoulderOffset;
            // keep the shoulder offset itself out of walls
            Vector3 toPivot = pivot - head;
            if (Cast(head, toPivot.normalized, toPivot.magnitude, out float hp)) pivot = head + toPivot.normalized * Mathf.Max(0f, hp);

            Vector3 back = rot * Vector3.back;
            float want = distance;
            // a wall closer than minDistance wins: the camera goes right up to Elias (he is hidden that close) instead of
            // being pushed back out into the wall, which showed the wall's inside as a black frame
            if (Cast(pivot, back, distance, out float hit)) want = hit >= minDistance ? hit : Mathf.Max(0.12f, hit);
            // pull in at once, ease back out
            _dist = want < _dist ? want : Mathf.MoveTowards(_dist, want, 3f * Time.deltaTime);

            Vector3 orbitPos = pivot + back * _dist;
            if (k >= 0.999f)
            {
                _tpp.transform.SetPositionAndRotation(orbitPos, rot);
                _tpp.fieldOfView = fieldOfView;
                return;
            }
            Transform eye = headCamera.transform;
            _tpp.transform.SetPositionAndRotation(Vector3.Lerp(eye.position, orbitPos, k), Quaternion.Slerp(eye.rotation, rot, k));
            _tpp.fieldOfView = Mathf.Lerp(headCamera.fieldOfView, fieldOfView, k);
        }

        private bool Cast(Vector3 from, Vector3 dir, float len, out float dist)
        {
            dist = len;
            if (len <= 1e-4f) return false;
            int n = Physics.SphereCastNonAlloc(from, collisionRadius, dir, _hits, len, collisionMask, QueryTriggerInteraction.Ignore);
            bool any = false;
            for (int i = 0; i < n; i++)
            {
                Collider c = _hits[i].collider;
                if (c == null || c.transform.IsChildOf(transform)) continue;   // the player's own capsule
                // a sphere that starts inside a wall reports distance 0: that is the closest possible hit, not a miss
                float d = _hits[i].distance <= 0f ? 0f : _hits[i].distance - 0.05f;
                if (d < dist) { dist = d; any = true; }
            }
            return any;
        }

        private void OnDisable()
        {
            if (headCamera != null && !TSF_MainMenu.IsOpen) headCamera.enabled = true;
            if (_tpp != null) _tpp.enabled = false;
            foreach (var r in _headRenderers) if (r != null) r.forceRenderingOff = false;
            if (_torch != null && headCamera != null && _torch.parent == headCamera.transform) { _torch.localPosition = _torchLocalPos; _torch.localRotation = _torchLocalRot; }
        }
    }
}
