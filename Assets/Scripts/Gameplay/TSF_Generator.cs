using System;
using System.Collections;
using TSF.Audio;
using TSF.Interaction;
using UnityEngine;

namespace TSF.Gameplay
{
    /// <summary>
    /// Act 2 "No Power": the station generator is dry. Bring the fuel can, pour it in, then pull the cord
    /// (the first pull only coughs). Once it roars, the power grid can come on, and the noise wakes the
    /// Listener for its first appearance (the Listener subscribes to <see cref="Started"/>).
    /// </summary>
    public sealed class TSF_Generator : TSF_Interactable
    {
        public enum GenState { NoFuel, Filling, Fueled, Pulling, Running, Dead }

        [SerializeField] private TSF_PowerGrid grid;
        [SerializeField] private TSF_Jerrycan can;
        [SerializeField] private Transform canRestPoint;            // where the empty can is set down
        [SerializeField] private AudioClip pourClip, coughClip, startClip, idleLoop;
        [SerializeField] private float runningVolume = 0.9f;
        [SerializeField] private float roarLoudness = 0.8f;         // just under a chase: it investigates
        [SerializeField] private float roarRadius = 70f;
        [SerializeField] private float lureSeconds = 14f;           // the roar keeps calling it for this long

        /// <summary>Raised once when the engine catches (world position of the generator).</summary>
        public static event Action<Vector3> Started;

        public const string ObjFuel = "Restore power. The generator is out of fuel. Find a fuel can (try the storage shed).";
        public const string ObjCarry = "Carry the fuel can to the generator beside the station. Walk: it sloshes.";
        public const string ObjStart = "Start the generator: pull the starter cord.";

        public GenState State => _state;
        public bool Running => _state == GenState.Running;

        private GenState _state = GenState.NoFuel;
        private int _pulls;
        private AudioSource _oneShot, _loop;
        private TSF_GameHud _hud;

        public void Configure(TSF_PowerGrid powerGrid, TSF_Jerrycan fuelCan, Transform restPoint,
            AudioClip pour, AudioClip cough, AudioClip start, AudioClip loop)
        {
            grid = powerGrid; can = fuelCan; canRestPoint = restPoint;
            pourClip = pour; coughClip = cough; startClip = start; idleLoop = loop;
        }

        public string ObjectiveText
        {
            get
            {
                switch (_state)
                {
                    case GenState.NoFuel: return can != null && can.Carried ? ObjCarry : ObjFuel;
                    case GenState.Filling: return ObjCarry;
                    default: return ObjStart;
                }
            }
        }

        public override string PromptText
        {
            get
            {
                switch (_state)
                {
                    case GenState.NoFuel: return can != null && can.Carried ? "Pour the fuel in" : "Generator (out of fuel)";
                    case GenState.Fueled: return _pulls == 0 ? "Pull the starter cord" : "Pull the cord again";
                    default: return "Generator";
                }
            }
        }

        public override bool CanInteract =>
            isActiveAndEnabled && (_state == GenState.Fueled || (_state == GenState.NoFuel && can != null && can.Carried));

        public void NotifyChanged()
        {
            if (grid != null) grid.Evaluate();
        }

        protected override bool ExecuteInteraction(TSF_InteractContext context)
        {
            if (_state == GenState.NoFuel && can != null && can.Carried) { StartCoroutine(Fill()); return false; }
            if (_state == GenState.Fueled) { StartCoroutine(Pull()); return false; }
            return false;
        }

        private void Awake()
        {
            _oneShot = MakeSource(false);
            _loop = MakeSource(true);
            _hud = FindAnyObjectByType<TSF_GameHud>();
        }

        private void OnEnable()
        {
            if (grid != null) grid.MainPowerChanged += OnPower;
        }

        private void OnDisable()
        {
            if (grid != null) grid.MainPowerChanged -= OnPower;
        }

        private AudioSource MakeSource(bool loop)
        {
            var s = gameObject.AddComponent<AudioSource>();
            s.playOnAwake = false;
            s.loop = loop;
            s.spatialBlend = 1f;
            s.rolloffMode = AudioRolloffMode.Logarithmic;
            s.minDistance = 3f;
            s.maxDistance = 60f;
            s.dopplerLevel = 0f;
            return s;
        }

        private IEnumerator Fill()
        {
            _state = GenState.Filling;
            Vector3 rest = canRestPoint != null ? canRestPoint.position : transform.position + transform.right * 0.8f;
            Quaternion restRot = canRestPoint != null ? canRestPoint.rotation : transform.rotation;
            can.UseUp(rest, restRot);
            if (pourClip != null) _oneShot.PlayOneShot(pourClip, 0.9f);
            EmitSound(TSF_SoundCategory.Object, 0.25f, 6f, transform.position);
            if (_hud != null) _hud.ShowMessage("Pouring...", 3f);
            yield return new WaitForSeconds(pourClip != null ? pourClip.length * 0.9f : 2.5f);
            _state = GenState.Fueled;
            if (_hud != null) _hud.ShowMessage("The tank is full.", 3f);
            NotifyChanged();
        }

        private IEnumerator Pull()
        {
            _state = GenState.Pulling;
            _pulls++;
            bool catches = _pulls >= 2;
            AudioClip clip = catches ? startClip : coughClip;
            if (clip != null) _oneShot.PlayOneShot(clip, 1f);
            EmitSound(TSF_SoundCategory.Object, 0.5f, 18f, transform.position);
            if (!catches)
            {
                yield return new WaitForSeconds(clip != null ? clip.length * 0.85f : 2f);
                if (_hud != null) _hud.ShowMessage("It coughed and died. Try again.", 3f);
                _state = GenState.Fueled;
                yield break;
            }

            yield return new WaitForSeconds(1.2f);     // the engine catches inside the start clip
            _state = GenState.Running;
            if (idleLoop != null)
            {
                _loop.clip = idleLoop;
                _loop.volume = 0f;
                _loop.Play();
                StartCoroutine(FadeLoop(runningVolume, 2.5f));
            }
            Started?.Invoke(transform.position);
            EmitSound(TSF_SoundCategory.Other, roarLoudness, roarRadius, transform.position);
            if (_hud != null) _hud.ShowMessage("The generator roars to life. That's loud.", 4f);
            if (TSF_VoiceOver.Instance != null) TSF_VoiceOver.Instance.Say("gen_warn");
            NotifyChanged();

            // the roar keeps drawing it in for a while
            float t = 0f;
            while (t < lureSeconds && _state == GenState.Running)
            {
                yield return new WaitForSeconds(3.5f);
                t += 3.5f;
                EmitSound(TSF_SoundCategory.Other, roarLoudness * 0.9f, roarRadius, transform.position);
            }
        }

        private IEnumerator FadeLoop(float to, float seconds)
        {
            float from = _loop.volume, t = 0f;
            while (t < seconds)
            {
                t += Time.deltaTime;
                _loop.volume = Mathf.Lerp(from, to, t / seconds);
                yield return null;
            }
            _loop.volume = to;
            if (to <= 0f) _loop.Stop();
        }

        // the ending: when the station dies for good, the generator stalls too
        private void OnPower(bool on)
        {
            if (!on && grid != null && grid.IsDead && _state == GenState.Running)
            {
                _state = GenState.Dead;
                StopAllCoroutines();
                StartCoroutine(FadeLoop(0f, 1.8f));
            }
        }
    }
}
