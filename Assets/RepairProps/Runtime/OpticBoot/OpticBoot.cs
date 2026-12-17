using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace BorderRepair.RepairProps
{
    /// <summary>
    /// Puts the optic's start-up (<see cref="OpticBootView"/>) over the opening of the playable Berth 04. It adds itself to
    /// the entry when that entry has an opening, follows its clock and its sound, and edits nothing there: the opening's
    /// own black veil and captions stay underneath. The picture never opens before the opening has left its Black beat,
    /// however long that takes.
    /// </summary>
    [AddComponentMenu("")]
    public sealed class OpticBoot : MonoBehaviour
    {
        public static OpticBoot Current { get; private set; }
        public OpticBootView View { get; private set; }
        public float Clock { get; private set; }
        public bool Playing { get; private set; }
        /// <summary>The opening may wait on this before its last 0.42 s fade: it then leaves Black just as the iris opens.
        /// False whenever there is no boot to wait for.</summary>
        public static bool Holding => Current != null && Current.isActiveAndEnabled && Current.Clock < OpticBootView.Reveal - .43f;
        /// <summary>The veil is really on screen: drawn, and not faded out by anything above it (tests).</summary>
        public bool Covering => canvas != null && canvas.isActiveAndEnabled && shown.alpha > .99f && View.VeilShown;
        /// <summary>The pass ran for the eye camera this many frames (tests).</summary>
        public int WorldFrames { get; private set; }

        Berth04Playable entry;
        Berth04Opening opening;
        Canvas canvas;
        CanvasGroup shown;
        AudioSource voice, track;
        OpticBootPass pass;
        BorderRepair.FirstOrder.FirstPersonWalker held;
        System.Func<bool> hold;
        float lastCue = -1;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Hook()
        {
            Current = null;
            SceneManager.sceneLoaded -= Loaded;
            SceneManager.sceneLoaded += Loaded;
        }

        static void Loaded(Scene scene, LoadSceneMode mode)
        {
            if (scene.path != Berth04Playable.EntryScene) return;
            var entry = Berth04Playable.Current;
            if (entry != null && entry.GetComponent<Berth04Opening>() != null && entry.GetComponent<OpticBoot>() == null)
                entry.gameObject.AddComponent<OpticBoot>();
        }

        void Awake()
        {
            Current = this;
            entry = GetComponent<Berth04Playable>();
            opening = GetComponent<Berth04Opening>();
            canvas = ClinicHelpRuntime.OverlayCanvas("Optic boot", transform);
            canvas.sortingOrder = short.MaxValue;   // over the opening's own veil (one below)
            // The opening fades every other overlay canvas to 0 while it plays (Berth04Opening.HideHud): this one holds its own.
            shown = canvas.gameObject.AddComponent<CanvasGroup>();
            shown.blocksRaycasts = shown.interactable = false;
            View = canvas.gameObject.AddComponent<OpticBootView>();
            View.Build();
            voice = gameObject.AddComponent<AudioSource>();
            voice.playOnAwake = false; voice.spatialBlend = 0;
            pass = new OpticBootPass();
            hold = () => Playing && Clock < OpticBootView.Reveal + .2f;
            RenderPipelineManager.beginCameraRendering += BeforeCamera;
        }

        void LateUpdate()
        {
            if (opening == null || opening.Stage == Berth04Opening.Beat.Finished) { Destroy(this); return; }
            if (shown.alpha < 1) shown.alpha = 1;
            if (!Playing)
            {
                if (!entry.Ready || entry.Join == null) return;
                Playing = true;
                if (entry.Join.Walker != null)
                {
                    held = entry.Join.Walker;   // nobody walks blind: the opening lets go before the picture is back
                    held.CursorRequests.Add(hold);
                }
                foreach (var source in GetComponents<AudioSource>())
                    if (source != voice && source.clip != null && source.clip.name == "VisorColdStart") track = source;
            }
            float next = Clock + Mathf.Min(Time.deltaTime, .05f);
            // A long first frame: catch up with the sound, never wait for it.
            if (track != null && track.isPlaying && Time.timeScale > 0 && track.time > next + .06f && track.time < OpticBootView.Fault) next = track.time;
            if (opening.Stage == Berth04Opening.Beat.Black) next = Mathf.Min(next, Mathf.Max(Clock, OpticBootView.Reveal - .01f));
            Clock = next;
            View.Evaluate(Clock);
            Cues();
            if (Clock >= OpticBootView.End) Destroy(this);
        }

        void Cues()
        {
            foreach (float at in OpticBootView.LineTimes) Cue(at, OpticBootSounds.Tick, .5f);
            Cue(OpticBootView.Fault, OpticBootSounds.Fault, .55f);
            Cue(OpticBootView.Retry, OpticBootSounds.Tick, .6f);
            Cue(OpticBootView.Locked, OpticBootSounds.Locked, .6f);
            Cue(OpticBootView.Reveal, OpticBootSounds.Iris, .35f);
            lastCue = Clock;
        }

        void Cue(float at, AudioClip clip, float volume)
        {
            if (lastCue < at && Clock >= at) voice.PlayOneShot(clip, volume);
        }

        void BeforeCamera(ScriptableRenderContext context, Camera camera)
        {
            if (!Playing || entry == null || entry.Join == null || camera != entry.Join.Eye) return;
            if (!pass.Set(Clock, View)) return;
            pass.AddTo(camera);
            WorldFrames++;
        }

        void OnDestroy()
        {
            RenderPipelineManager.beginCameraRendering -= BeforeCamera;
            if (held != null) held.CursorRequests.Remove(hold);
            pass?.Dispose();
            if (canvas != null) Destroy(canvas.gameObject);
            if (voice != null) Destroy(voice);
            if (Current == this) Current = null;
        }
    }
}
