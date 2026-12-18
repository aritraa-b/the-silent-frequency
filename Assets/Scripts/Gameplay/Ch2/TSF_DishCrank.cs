using System;
using TSF.Interaction;
using TSF.Radio;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TSF.Gameplay
{
    /// <summary>
    /// Chapter 2, puzzle 3: the crank on the mast's top platform that swings the relay dish round. Press E to take the
    /// handle, then keep E held to turn it; letting go keeps the progress. About three and a half seconds of cranking, with your back
    /// to the street. Needs the relay patched first. When the dish is round, DishAligned fires.
    /// </summary>
    public sealed class TSF_DishCrank : TSF_Interactable
    {
        [SerializeField] private Transform dish;            // swung round as the crank turns
        [SerializeField] private float turnDegrees = 110f;
        [SerializeField] private float seconds = 3.5f;
        [SerializeField] private AudioClip crankClip, doneClip;

        public static bool Aligned { get; private set; }
        public static event Action DishAligned;

        private float _progress;
        private bool _cranking;
        private Quaternion _dishStart;
        private AudioSource _src;
        private Transform _player;
        private GUIStyle _style;

        public override string PromptText => !TSF_PatchPanel.Patched ? "The dish crank (the relay must be patched first)" : "Turn the dish crank (hold E)";
        public override bool CanInteract => isActiveAndEnabled && !Aligned && !_cranking;

        public void Configure(Transform dishTransform, AudioClip crank, AudioClip done) { dish = dishTransform; crankClip = crank; doneClip = done; }

        private void Awake()
        {
            Aligned = false;
            if (dish != null) _dishStart = dish.rotation;
            _src = gameObject.AddComponent<AudioSource>();
            _src.playOnAwake = false; _src.loop = true; _src.spatialBlend = 1f; _src.maxDistance = 25f; _src.clip = crankClip;
        }

        protected override bool ExecuteInteraction(TSF_InteractContext context)
        {
            if (!TSF_PatchPanel.Patched)
            {
                var hud = FindAnyObjectByType<TSF_GameHud>();
                if (hud != null) hud.ShowMessage("The dish won't carry anything until the relay is patched.", 3f);
                return false;
            }
            _player = context.Interactor != null ? context.Interactor.transform : null;
            _cranking = true;
            return false;
        }

        private void Update()
        {
            if (!_cranking || Aligned) return;
            Keyboard kb = Keyboard.current;
            bool holding = kb != null && kb.eKey.isPressed && !TSF_PauseMenu.IsPaused;
            bool near = _player == null || Vector3.Distance(_player.position, transform.position) < 3.5f;
            if (!near) { Stop(); return; }
            if (holding)
            {
                _progress = Mathf.Min(1f, _progress + Time.deltaTime / seconds);
                if (!_src.isPlaying && crankClip != null) _src.Play();
                if (dish != null) dish.rotation = _dishStart * Quaternion.Euler(0f, turnDegrees * Mathf.SmoothStep(0f, 1f, _progress), 0f);
                if (_progress >= 1f) Finish();
            }
            else if (_src.isPlaying) _src.Pause();
        }

        private void Stop()
        {
            _cranking = false;
            if (_src.isPlaying) _src.Pause();
        }

        private void Finish()
        {
            Aligned = true; _cranking = false;
            _src.Stop();
            if (doneClip != null) _src.PlayOneShot(doneClip, 1f);
            var log = FindAnyObjectByType<TSF_ClueLog>();
            if (log != null) log.AddNote("c2_dish", "The dish is aligned", "The relay dish on the mast is turned north. The link is open.");
            var hud = FindAnyObjectByType<TSF_GameHud>();
            if (hud != null)
            {
                hud.ShowMessage("The dish locks into place, facing north. The relay link is open.", 5f);
                hud.Objective = "Get down from the mast and back to the truck.";
            }
            DishAligned?.Invoke();
        }

        private void OnGUI()
        {
            if (!_cranking || Aligned || TSF.Audio.TSF_ScreenGate.HideGameUi) return;
            if (_style == null) _style = TSF_UIStyle.Make(TSF_UIStyle.Mono, TSF_UIStyle.Px(16), TSF_UIStyle.Ink, TextAnchor.MiddleCenter);
            float w = TSF_UIStyle.Px(320), h = TSF_UIStyle.Px(14);
            float x = (Screen.width - w) * 0.5f, y = Screen.height * 0.68f;
            GUI.Label(new Rect(x, y - TSF_UIStyle.Px(28), w, TSF_UIStyle.Px(24)), "TURNING THE DISH  (hold E)", _style);
            TSF_UIStyle.Fill(new Rect(x, y, w, h), new Color(0f, 0f, 0f, 0.6f));
            TSF_UIStyle.Fill(new Rect(x, y, w * _progress, h), TSF_UIStyle.Warm);
        }
    }
}
