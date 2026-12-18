using TSF.Audio;
using TSF.Player;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TSF.Gameplay
{
    /// <summary>Carries one throwable and throws it (right mouse button or G) where you are looking.</summary>
    public sealed class TSF_ThrowHand : MonoBehaviour
    {
        public static TSF_ThrowHand Instance { get; private set; }

        [SerializeField] private TSF_PlayerLook look;
        [SerializeField] private TSF_CursorLock cursor;
        [SerializeField] private TSF_GameHud hud;
        [SerializeField] private AudioClip throwClip, pickupClip;
        [SerializeField] private float throwSpeed = 12f;

        private TSF_Throwable _held;
        private AudioSource _src;
        private bool _hinted;
        private GUIStyle _style;

        public bool Holding => _held != null;
        public TSF_Throwable Held => _held;

        public void Configure(TSF_PlayerLook playerLook, TSF_CursorLock cursorLock, TSF_GameHud gameHud, AudioClip throwSound, AudioClip pickupSound)
        {
            look = playerLook; cursor = cursorLock; hud = gameHud; throwClip = throwSound; pickupClip = pickupSound;
        }

        private void Awake()
        {
            Instance = this;
            var go = new GameObject("TSF_ThrowAudio");
            go.SetActive(false);
            go.transform.SetParent(transform, false);
            _src = go.AddComponent<AudioSource>(); _src.playOnAwake = false; _src.spatialBlend = 0f;
            go.SetActive(true);
        }

        private void OnDestroy() { if (Instance == this) Instance = null; }

        public void Take(TSF_Throwable item)
        {
            if (_held != null || item == null) return;
            _held = item;
            item.OnTaken();
            if (pickupClip != null) _src.PlayOneShot(pickupClip, 0.8f);
            if (!_hinted && hud != null)
            {
                _hinted = true;
                hud.ShowMessage("Right mouse button or G throws it. Wherever it lands, it will go to listen.", 6f);
            }
        }

        private void Update()
        {
            if (_held == null || TSF_PauseMenu.IsPaused || TSF_Hiding.IsHidden) return;
            if (cursor != null && !cursor.IsLocked) return;
            bool pressed = (Mouse.current != null && Mouse.current.rightButton.wasPressedThisFrame) ||
                           (Keyboard.current != null && Keyboard.current.gKey.wasPressedThisFrame);
            if (!pressed || look == null || look.CameraTransform == null) return;
            Transform cam = look.CameraTransform;
            TSF_Throwable item = _held; _held = null;
            item.ResetFlight();
            item.Launch(cam.position + cam.forward * 0.55f - cam.up * 0.12f, cam.forward * throwSpeed + Vector3.up * 2.2f);
            if (throwClip != null) _src.PlayOneShot(throwClip, 0.7f);
            var evt = new TSF_SoundEvent(transform.position, 0.12f, 2f, TSF_SoundCategory.Other, gameObject.GetEntityId().GetHashCode());
            TSF_SoundEventBus.Raise(in evt);
        }

        private void OnGUI()
        {
            if (_held == null || TSF_ScreenGate.HideGameUi || TSF_Hiding.IsHidden) return;
            if (_style == null) _style = TSF_UIStyle.Make(TSF_UIStyle.Mono, TSF_UIStyle.Px(19), TSF_UIStyle.Ink, TextAnchor.MiddleRight);
            float w = TSF_UIStyle.Px(460);
            var r = new Rect(Screen.width - w - TSF_UIStyle.Px(30), Screen.height - TSF_UIStyle.Px(130), w, TSF_UIStyle.Px(30));
            GUI.Label(r, "HOLDING  " + _held.ItemName + "      <color=#d9b77a>RMB / G</color>  throw", _style);
        }
    }
}
