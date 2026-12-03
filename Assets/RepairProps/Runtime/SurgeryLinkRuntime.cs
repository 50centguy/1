using BorderRepair.Controls;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace BorderRepair.RepairProps
{
    /// <summary>
    /// The player linking into the operating table in the B1, and out again. The close-up (SurgeryCloseupRuntime) is open the
    /// whole time; this says when it has the screen and the controls:
    ///   the room's own eyes, the plug up from the bedside coupler and in behind the ear, the eyes shut
    ///   -> six fingers given up for six arms -> the table's camera opens, levels and locks -> its interface, control.
    /// The timing is SurgeryLinkClock's, the drawing SurgeryLinkView's, the picture SurgeryLinkPass's.
    /// The cameras are moved only while they render, so nothing that reads them in between sees the sway.
    /// </summary>
    [AddComponentMenu("")]
    [DefaultExecutionOrder(60)]   // after the close-up and the walker have placed their cameras
    public sealed class SurgeryLinkRuntime : MonoBehaviour
    {
        /// <summary>Off: the close-up opens and closes at once (tests of the operation).</summary>
        public static bool Enabled = true;
        /// <summary>The hands given up for the arms are part of the first link.</summary>
        public static bool ShowHands = true;
        public static SurgeryLinkRuntime Current { get; private set; }
        /// <summary>Linking or leaving: the table does not take the pointer and the keys.</summary>
        public static bool Holds => Current != null && Current.clock.Now != SurgeryLinkClock.State.Idle && !Current.clock.HasControl;
        /// <summary>The table's interface is not up yet, or already gone.</summary>
        public static bool HidesInterface => Current != null && (Current.clock.Now == SurgeryLinkClock.State.Leaving
            || Current.clock.Now == SurgeryLinkClock.State.Linking && Current.clock.T < SurgeryLinkView.Windows);

        // The plug's eye-space path is laid out for this lens; other fields of view are fitted to it.
        const float PathFocal = 1.55f, PathScale = .112f;

        readonly SurgeryLinkClock clock = new SurgeryLinkClock();
        SurgeryCloseupRuntime closeup;
        Camera room, table;
        SurgeryLinkView view;
        SurgeryLinkPass pass;
        SurgeryLinkPlug plug;
        AudioSource voice;
        AudioLowPassFilter muffle;
        Transform dock;
        float seconds, lastCue, roomNear, beat;
        Vector3 eyeAt, keptAt;
        Quaternion eyeTurn, keptTurn;
        float eyeFov, keptFov;
        Camera moved;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetHooks() { SceneManager.sceneLoaded -= OnSceneLoaded; Current = null; Enabled = true; ShowHands = true; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Install() => SceneManager.sceneLoaded += OnSceneLoaded;

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (!string.Equals(scene.path, RepairBenchV2Runtime.PlayableClinicPath, System.StringComparison.OrdinalIgnoreCase)) return;
            if (UnityEngine.XR.XRSettings.isDeviceActive) return;
            var host = new GameObject("SurgeryLink (runtime only)");
            SceneManager.MoveGameObjectToScene(host, scene);
            host.AddComponent<SurgeryLinkRuntime>();
        }

        void Awake()
        {
            Current = this;
            voice = gameObject.AddComponent<AudioSource>();
            voice.playOnAwake = false; voice.spatialBlend = 0; voice.bypassListenerEffects = true;
            var host = new GameObject("SurgeryLinkCanvas (runtime only)", typeof(RectTransform));
            SceneManager.MoveGameObjectToScene(host, gameObject.scene);
            view = host.AddComponent<SurgeryLinkView>();
            view.Build();
        }

        // ------------------------------------------------------------------------------------------------ in and out
        /// <summary>Starts the link for a close-up that has just opened. False: there is none here, it opens at once.</summary>
        internal static bool Begin(SurgeryCloseupRuntime owner, Camera eyes, Camera overhead)
        {
            if (Current == null || !Enabled || !Current.isActiveAndEnabled || eyes == null || overhead == null) return false;
            Current.Enter(owner, eyes, overhead);
            return true;
        }

        void Enter(SurgeryCloseupRuntime owner, Camera eyes, Camera overhead)
        {
            Release();
            closeup = owner; room = eyes; table = overhead;
            clock.NoHands = !ShowHands;
            clock.Begin();
            seconds = 0; lastCue = clock.T - .001f; beat = 0;
            roomNear = room.nearClipPlane;
            room.nearClipPlane = Mathf.Min(roomNear, .03f);   // the plug passes right by the eye
            pass ??= new SurgeryLinkPass();
            plug ??= new SurgeryLinkPlug(gameObject.scene);
            if (dock == null && SurgeryTableV2Runtime.Current != null) dock = SurgeryTableV2Runtime.Current.transform.Find("Bedside neural coupler");
            Muffle();
            RenderPipelineManager.beginCameraRendering += BeforeCamera;
            RenderPipelineManager.endCameraRendering += AfterCamera;
            Follow();
        }

        // With the socket live the room is heard from far off. The voice itself is kept out of it (bypassListenerEffects).
        void Muffle()
        {
            if (muffle != null) return;
            var ears = FindFirstObjectByType<AudioListener>();
            if (ears == null || ears.GetComponent<AudioLowPassFilter>() != null) return;
            muffle = ears.gameObject.AddComponent<AudioLowPassFilter>();
            muffle.cutoffFrequency = 22000;
        }

        /// <summary>Starts unlinking. False: there is nothing to play, the close-up can go at once.</summary>
        internal static bool BeginLeave()
        {
            if (Current == null || !Current.isActiveAndEnabled || Current.clock.Now == SurgeryLinkClock.State.Idle) return false;
            if (Current.clock.Now == SurgeryLinkClock.State.Leaving) return true;
            Current.clock.Leave();
            Current.lastCue = Current.clock.T - .001f;
            Current.Muffle();
            return Current.clock.Now == SurgeryLinkClock.State.Leaving;
        }

        /// <summary>The close-up is gone: everything back as it was.</summary>
        internal static void Stop()
        {
            if (Current == null) return;
            if (Current.clock.Now != SurgeryLinkClock.State.Idle) Current.clock.Cancel();
            Current.Release();
        }

        void Release()
        {
            RenderPipelineManager.beginCameraRendering -= BeforeCamera;
            RenderPipelineManager.endCameraRendering -= AfterCamera;
            Restore();
            if (room != null && roomNear > 0) room.nearClipPlane = roomNear;
            roomNear = 0;
            room = table = null; closeup = null;
            plug?.Hide();
            if (view != null) view.Hide();
            if (muffle != null) { Destroy(muffle); muffle = null; }
        }

        // ------------------------------------------------------------------------------------------------ each frame
        void Update()
        {
            if (clock.Now == SurgeryLinkClock.State.Idle)
            {
                // A first link is a first link with this patient.
                var patient = SurgeryPatientRuntime.Current;
                if (clock.Seen && (patient == null || !patient.Busy)) clock.Reset();
                return;
            }
            if (closeup == null || !closeup.Active) { Stop(); return; }
            float dt = Mathf.Min(Time.deltaTime, .05f);
            if (clock.HasControl) return;
            seconds += dt;
            clock.Tick(dt, dt > 0 && Pressed());
            if (clock.Now == SurgeryLinkClock.State.Idle)   // unlinked
            {
                closeup.Close();
                return;
            }
            Follow();
        }

        static bool Pressed()
        {
            var keys = Keyboard.current;
            if (keys != null && keys.anyKey.wasPressedThisFrame && !keys.escapeKey.wasPressedThisFrame) return true;
            return RepairInput.LeftPressed || RepairInput.RightPressed;
        }

        /// <summary>Which eyes are open, and what the link does to the arms.</summary>
        void Follow()
        {
            float t = clock.T;
            bool inRoom = t < SurgeryLinkClock.Dark || clock.Now == SurgeryLinkClock.State.Leaving && t >= SurgeryLinkClock.Back;
            if (room.enabled != inRoom) room.enabled = inRoom;
            if (table.enabled == inRoom) table.enabled = !inRoom;
            var gantry = SurgeryGantryV2Runtime.Current;
            var op = SurgeryProcedureRuntime.Current;
            // The first thing the hands do: the scan arm reaches in over the arm, stops, goes back.
            if (clock.Now == SurgeryLinkClock.State.Linking && gantry != null && op != null && closeup.Tool == null)
            {
                bool reach = t > SurgeryLinkClock.Lock + .12f && t < SurgeryLinkView.Windows;
                gantry.Drive(reach ? "Scanner" : null, op.TargetPoint(SurgeryProcedureRuntime.Whole) + Vector3.up * .22f);
            }
            if (muffle != null)
            {
                float closed = clock.Now == SurgeryLinkClock.State.Leaving
                    ? 1 - Ease(t, SurgeryLinkClock.Back + .08f, SurgeryLinkClock.Back + .6f)
                    : Ease(t, SurgeryLinkClock.In, SurgeryLinkClock.Dark) * (1 - Ease(t, SurgeryLinkClock.Lock, SurgeryLinkClock.Lock + .5f));
                muffle.cutoffFrequency = Mathf.Lerp(22000, 420, Mathf.Sqrt(closed));
            }
            Cues(t);
        }

        void LateUpdate()
        {
            if (clock.Now == SurgeryLinkClock.State.Idle || room == null) return;
            if (clock.HasControl)
            {
                if (view != null) view.Hide();
                plug?.Hide();
                if (muffle != null) { Destroy(muffle); muffle = null; }
                return;
            }
            if (Cursor.visible) Cursor.visible = false;   // the walker frees it; it shows again with the table's interface
            bool leaving = clock.Now == SurgeryLinkClock.State.Leaving;
            if (room.enabled) { Head(leaving); Plug(leaving); } else plug?.Hide();
            view.Draw(clock.T, !clock.Short && ShowHands, leaving);
            Picture(leaving);
        }

        // ------------------------------------------------------------------------------------------------ the player's head
        // Leaning in over the arm, a tip of the head to the plug, the contact, sinking; coming back, the other way round.
        void Head(bool leaving)
        {
            float t = clock.T, back = t - SurgeryLinkClock.Back;
            float lean = clock.Short && !leaving ? Ease(seconds, 0, .6f) : Ease(t, .10f, 1.30f), ear = Ease(t, 1.40f, SurgeryLinkClock.In);
            float sink = Ease(t, SurgeryLinkClock.Drop, SurgeryLinkClock.Dark), jolt = Ring(t - SurgeryLinkClock.In, 9, 62), pop = 0;
            if (leaving)
            {
                float ret = Ease(back, .25f, 1.25f);
                lean = ear = 1 - ret;
                sink = 1 - Ease(back, 0, .5f);
                jolt = 0;
                pop = Ring(back - .10f, 8, 48);
            }
            var at = room.transform.position;
            var turn = room.transform.rotation;
            var arm = SurgeryPatientRuntime.Current != null ? SurgeryPatientRuntime.Current.BoneTransform(SurgeryPatientRuntime.Bone.RightLowerArm) : null;
            eyeAt = at; eyeTurn = turn;
            if (arm != null)
            {
                var to = arm.position - at;
                eyeAt += to.normalized * (Mathf.Min(.24f, to.magnitude * .22f) * lean);
                eyeTurn = Quaternion.Slerp(turn, Quaternion.LookRotation(to), .78f * lean);
            }
            float breath = Mathf.Sin(Time.time * 1.7f) * .10f;
            eyeTurn *= Quaternion.Euler(breath + jolt * .9f - pop * .5f + 2.6f * sink, jolt * .5f, -1.6f * ear - 1.3f * jolt - 1.0f * pop - 3f * sink);
            eyeAt += eyeTurn * new Vector3(jolt * .004f, -.02f * sink, 0);
            eyeFov = room.fieldOfView * (1 - .10f * lean);
        }

        static float Ring(float since, float damp, float rate) => since > 0 && since < 2 ? Mathf.Exp(-since * damp) * Mathf.Sin(since * rate) : 0;

        // ------------------------------------------------------------------------------------------------ the plug
        void Plug(bool leaving)
        {
            float t = clock.T, back = t - SurgeryLinkClock.Back;
            bool shown = leaving ? back > .12f && back < 1.0f : t < SurgeryLinkClock.In + .02f && (clock.Short || t > .38f);
            if (plug == null) return;
            if (!shown) { plug.Hide(); return; }
            float rise = clock.Short ? Out(seconds, -.1f, .42f) : Out(t, .40f, 1.15f), ear = Ease(t, 1.40f, SurgeryLinkClock.In), turned = Ease(t, .90f, 1.35f), sway = Mathf.Sin(Time.time * 2.3f) * .015f;
            Vector3 held = new Vector3(.80f, -.40f, 2.30f), atEar = new Vector3(1.50f, -.05f, .98f);
            var p = Vector3.Lerp(held, atEar, ear);
            p.y = Mathf.Lerp(held.y, atEar.y, Ease(t, 1.40f, SurgeryLinkClock.In - .1f));
            // pins up and towards the eyes, then over to the left as it goes to the ear
            var turn = Quaternion.Euler(Mathf.Lerp(-4, -14, turned) - 10 * ear, Mathf.Lerp(38, 16, rise) - 10 * turned, Mathf.Lerp(4, -9, rise) + 62 * ear);
            float led = t < 1.15f ? .22f : t < SurgeryLinkClock.In ? Mathf.Floor((t - 1.15f) * 7) % 2 > 0 ? 1 : .35f : 0;
            float gone = 0;
            if (leaving)
            {
                gone = Ease(back, .10f, .95f);
                p = Vector3.Lerp(new Vector3(1.46f, -.06f, 1.0f), new Vector3(1.0f, -.7f, 2.4f), gone);
                turn = Quaternion.Euler(Mathf.Lerp(-18, -6, gone), Mathf.Lerp(8, 30, gone), Mathf.Lerp(46, 12, gone));
                led = .12f;
            }
            float fit = PathFocal * Mathf.Tan(eyeFov * .5f * Mathf.Deg2Rad);
            var eyePoint = new Vector3((p.x + sway * .4f) * fit, (p.y + sway) * fit, p.z) * PathScale;
            var world = eyeAt + eyeTurn * eyePoint;
            var facing = eyeTurn * turn;
            // from the coupler, and back to it
            var source = Source();
            float carried = leaving ? 1 - gone * gone : rise;
            world = Vector3.Lerp(source, world, carried);
            facing = Quaternion.Slerp(Quaternion.LookRotation(eyeTurn * Vector3.forward, Vector3.up), facing, Mathf.Clamp01(carried * 1.6f));
            keeper.SetPositionAndRotation(eyeAt, eyeTurn);
            plug.Show(world, facing, keeper, source + Vector3.down * .03f, led);
        }

        Transform keeperCache;
        Transform keeper
        {
            get
            {
                if (keeperCache != null) return keeperCache;
                keeperCache = new GameObject("Eye").transform;
                keeperCache.SetParent(transform, false);
                return keeperCache;
            }
        }

        // The head of the bedside coupler; without one, low at the right, as from the table's side.
        Vector3 Source() => dock != null ? dock.TransformPoint(new Vector3(0, .88f, .03f)) : eyeAt + eyeTurn * new Vector3(.34f, -.52f, .52f);

        // ------------------------------------------------------------------------------------------------ the picture
        void Picture(bool leaving)
        {
            if (pass == null) return;
            float t = clock.T, back = t - SurgeryLinkClock.Back;
            if (room.enabled)
            {
                pass.Grey = leaving ? 1 - Ease(back, .20f, .85f) : Ease(t, SurgeryLinkClock.In, SurgeryLinkClock.In + .2f);
                pass.Bleed = leaving ? 1 - Ease(back, .16f, .9f) : Ease(t, SurgeryLinkClock.In + .02f, SurgeryLinkClock.Dark - .12f);
                pass.Blur = leaving ? .018f * (1 - Ease(back, .1f, .75f)) : .020f * Ease(t, SurgeryLinkClock.In + .06f, SurgeryLinkClock.Dark) + .004f * Ease(t, 1.40f, SurgeryLinkClock.In);
                pass.BlurEdge = 1; pass.Tone = 0; pass.Gain = 1;
                pass.Seat = !leaving && t > SurgeryLinkClock.In ? Mathf.Exp(-(t - SurgeryLinkClock.In) * 14) : 0;
            }
            else
            {
                pass.Grey = pass.Bleed = pass.Seat = pass.BlurEdge = 0;
                pass.Blur = leaving ? 0 : .016f * (1 - Ease(t, SurgeryLinkClock.Feed + .15f, SurgeryLinkClock.Lock - .1f));
                pass.Tone = leaving ? Ease(t, SurgeryLinkClock.Out, SurgeryLinkClock.Out + .10f) : 1 - Ease(t, SurgeryLinkClock.Lock, SurgeryLinkClock.Lock + .5f);
                pass.Gain = leaving ? 1 : Mathf.Lerp(.72f, 1, Ease(t, SurgeryLinkClock.Lock - .1f, SurgeryLinkClock.Lock + .55f));
            }
        }

        void BeforeCamera(ScriptableRenderContext context, Camera camera)
        {
            if (clock.Now == SurgeryLinkClock.State.Idle || clock.HasControl || room == null || camera != room && camera != table) return;
            Restore();
            moved = camera;
            keptAt = camera.transform.localPosition; keptTurn = camera.transform.localRotation; keptFov = camera.fieldOfView;
            if (camera == room)
            {
                camera.transform.SetPositionAndRotation(eyeAt, eyeTurn);
                camera.fieldOfView = eyeFov;
            }
            else if (clock.Now == SurgeryLinkClock.State.Linking)
            {
                float t = clock.T;
                camera.transform.rotation *= Quaternion.Euler(0, 0, SurgeryLinkView.Roll(t));
                camera.fieldOfView *= 1 - .09f * (1 - Ease(t, SurgeryLinkClock.Lock - .4f, SurgeryLinkClock.Lock + .4f));
            }
            pass?.AddTo(camera);
        }

        void AfterCamera(ScriptableRenderContext context, Camera camera) { if (camera == moved) Restore(); }

        void Restore()
        {
            if (moved != null)
            {
                moved.transform.localPosition = keptAt; moved.transform.localRotation = keptTurn;
                moved.fieldOfView = keptFov;
            }
            moved = null;
        }

        // ------------------------------------------------------------------------------------------------ sound
        void Cues(float t)
        {
            if (clock.Now == SurgeryLinkClock.State.Leaving)
            {
                Cue(t, 9.11f, SurgeryLinkSounds.Tick, .6f); Cue(t, 9.14f, SurgeryLinkSounds.Shut, .5f);
                Cue(t, 9.72f, SurgeryLinkSounds.Pop, .75f); Cue(t, 9.78f, SurgeryLinkSounds.Breath, .6f); Cue(t, 10.48f, SurgeryLinkSounds.Tap, .4f);
            }
            else
            {
                if (!clock.Short) { Cue(t, .12f, SurgeryLinkSounds.Tick, .45f); Cue(t, .42f, SurgeryLinkSounds.Scrape, .6f); }
                else Cue(t, 1.13f, SurgeryLinkSounds.Scrape, .6f);
                for (int i = 0; i < 3; i++) Cue(t, 1.15f + i * 2 / 7f, SurgeryLinkSounds.Tick, .18f);
                Cue(t, SurgeryLinkClock.In, SurgeryLinkSounds.Seat, .8f); Cue(t, SurgeryLinkClock.In + .02f, SurgeryLinkSounds.Drain, .6f);
                Cue(t, SurgeryLinkClock.In + .08f, SurgeryLinkSounds.Breath, .4f);
                if (!clock.Short && ShowHands)
                    for (int i = 0; i < 6; i++)
                    {
                        float at = SurgeryLinkView.ArmAt(i);
                        Cue(t, at - .10f, SurgeryLinkSounds.Tick, .28f); Cue(t, at, SurgeryLinkSounds.Servo(i), .42f); Cue(t, at + .20f, SurgeryLinkSounds.Tap, .34f);
                    }
                Cue(t, SurgeryLinkClock.Feed, SurgeryLinkSounds.Relay, .5f); Cue(t, SurgeryLinkClock.Feed + .03f, SurgeryLinkSounds.Whirr, .5f);
                Cue(t, SurgeryLinkClock.Lock - .02f, SurgeryLinkSounds.Relay, .7f); Cue(t, SurgeryLinkClock.Lock, SurgeryLinkSounds.Locked, .55f);
                Cue(t, SurgeryLinkClock.Lock + .14f, SurgeryLinkSounds.Servo(3), .45f); Cue(t, SurgeryLinkView.Windows + .04f, SurgeryLinkSounds.Servo(1), .35f);
                // the one thing still heard with the eyes shut
                if (t > SurgeryLinkClock.Dark && t < SurgeryLinkClock.Lock && seconds >= beat) { beat = seconds + .70f; voice.PlayOneShot(SurgeryLinkSounds.Heart, .7f); }
            }
            lastCue = t;
        }

        // Skipped over, a beat makes no sound.
        void Cue(float t, float at, AudioClip clip, float volume)
        {
            if (lastCue < at && t >= at && t - at < .12f) voice.PlayOneShot(clip, volume);
        }

        static float Ease(float t, float a, float b) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(a, b, t));
        static float Out(float t, float a, float b) { float k = 1 - Mathf.InverseLerp(a, b, t); return 1 - k * k * k; }

        void OnDestroy()
        {
            Release();
            pass?.Dispose();
            plug?.Dispose();
            if (view != null) Destroy(view.gameObject);
            if (Current == this) Current = null;
        }
    }
}
