using System;
using System.Linq;
using BorderRepair.TwoNight;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BorderRepair.RepairProps
{
    // Morita's visit in the B1, after the first order (Rin's receiver) has been handed over:
    //   Rin leaves -> two metal knocks at the gate -> the player goes to the door and answers -> he comes in and gets on
    //   the table (SurgeryPatientRuntime, unchanged from there) -> the operation -> a word at the bedside, he leaves
    //   -> the next order comes in.
    // Until he has left, no next order is pending and no call rings. Lines use the counter's delivery caption.
    [AddComponentMenu("")]
    public sealed class MoritaArrival : MonoBehaviour
    {
        public enum Beat { Waiting, Clearing, Approach, AtDoor, Talk, Visit, Farewell, Leaving, Done }

        /// <summary>Off: the orders follow each other at once, without him or UNIT 07's trips to the door (tests of the counter).</summary>
        public static bool Enabled = true;
        public static MoritaArrival Current { get; private set; }
        /// <summary>No call rings while he is expected or in the room.</summary>
        public static bool HoldsCalls => Current != null && Current.Stage != Beat.Waiting && Current.Stage != Beat.Done;

        static readonly string[] DoorLines =
        {
            "森田：老板，还开着吧。",
            "我：手什么时候锁的？",
            "森田：今早，吊机抓重箱抓到一半。平时敲两下就松，今天敲不松了。",
            "森田：……没事，凑合能用就行。",
            "我：凑合不了，得拆。上台吧。",
        };
        static readonly string[] FarewellLines =
        {
            "森田：旧的放这儿吧，签个字，让回收船拉走。",
            "回收单　旧前臂 1 件　签收方：岸壁潮汐回收船",
            "我：签好了。",
            "森田：……谢了，老板。走了。",
        };
        // When the knuckles land in SurgeryPatientRuntime.TapLockedWrist.
        static readonly float[] WristTaps = { 1.16f, 1.60f };

        public Beat Stage { get; private set; }

        UnifiedClinicDirector clinic;
        AudioSource door, hand;
        AudioClip knock, tap;
        float quiet, waited, atDoorFor, tapBefore;
        bool announced;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetHooks() { SceneManager.sceneLoaded -= OnSceneLoaded; Current = null; Enabled = true; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Install() => SceneManager.sceneLoaded += OnSceneLoaded;

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (!string.Equals(scene.path, RepairBenchV2Runtime.PlayableClinicPath, StringComparison.OrdinalIgnoreCase)) return;
            if (UnityEngine.XR.XRSettings.isDeviceActive) return;
            var host = new GameObject("MoritaArrival (runtime only)");
            SceneManager.MoveGameObjectToScene(host, scene);
            host.AddComponent<MoritaArrival>();
        }

        static SurgeryPatientRuntime Patient => SurgeryPatientRuntime.Current;

        void Awake()
        {
            Current = this;
            door = Source(SurgeryPatientRuntime.DoorJamb);
            hand = Source(Vector3.up);
            knock = Strike("MoritaKnock", .62f, 96f, 1f);
            tap = Strike("MoritaWristTap", .30f, 210f, .5f);
        }

        void Start()
        {
            clinic = FindObjectsByType<UnifiedClinicDirector>(FindObjectsSortMode.None).FirstOrDefault(c => c.gameObject.scene == gameObject.scene);
            if (clinic == null) { enabled = false; return; }
            clinic.ItemDelivered += OnDelivered;
            if (Patient != null) Patient.Knocked += OnKnock;
        }

        void OnDestroy()
        {
            if (clinic != null) { clinic.ItemDelivered -= OnDelivered; clinic.NextOrderHeld = null; }
            if (Patient != null) Patient.Knocked -= OnKnock;
            foreach (var clip in new[] { knock, tap }) if (clip != null) Destroy(clip);
            if (Current == this) Current = null;
        }

        // Runs inside the hand-over, before the next order's parcel would be put on the tray.
        void OnDelivered(string caseId, GameObject item)
        {
            var trade = clinic.State.ActiveTrade;
            if (!Enabled || Stage != Beat.Waiting || trade == null || trade.queueIndex != 0 || trade.returnedUnpaid ||
                caseId == null || !caseId.EndsWith("receiver") || !clinic.NextOrderDue) return;
            if (Patient == null || Patient.Busy || SurgeryTableV2Runtime.Current == null) return;
            clinic.NextOrderHeld = "下一位客人还没到。";
            Stage = Beat.Clearing;
        }

        void Update()
        {
            if (Stage == Beat.Waiting || Stage == Beat.Done || clinic == null || ClinicStartScreenRuntime.Blocking || Time.timeScale == 0) return;
            var patient = Patient;
            if (patient == null || clinic.State == null || clinic.State.phase != TwoNightPhase.Night1Counter) { Finish(); return; }
            switch (Stage)
            {
                case Beat.Clearing: Clear(patient); break;
                case Beat.Approach:
                    if (patient.PhaseNow == SurgeryPatientRuntime.Phase.AtDoor) Stage = Beat.AtDoor;
                    break;
                case Beat.AtDoor:
                    atDoorFor += Time.deltaTime;
                    if (!announced && atDoorFor > 2.4f) { announced = true; ClinicAssistantRuntime.Current?.Announce("morita-door"); }
                    patient.DoorHint = atDoorFor > 2.4f && clinic.RoomWalking ? "门口有人：走过去看看" : null;
                    if (atDoorFor > 1.6f && clinic.CanAimAtWorkSurface && Facing(patient)) Answer();
                    break;
                case Beat.Visit:
                    WristTap(patient);
                    if (patient.PhaseNow == SurgeryPatientRuntime.Phase.StandUp && patient.PhaseTime > 1.1f && clinic.CanAimAtWorkSurface)
                    {
                        Stage = Beat.Farewell;
                        Say(FarewellLines, () => { if (Patient != null) Patient.HoldAtBedside = false; quiet = 0; Stage = Beat.Leaving; });
                    }
                    else if (!patient.Busy) Finish();
                    break;
                case Beat.Leaving:
                    if (patient.Busy) break;
                    quiet += Time.deltaTime;
                    if (quiet > 2.5f) Finish();
                    break;
            }
        }

        // Rin is out of the door, nobody is talking, and the player is indoors and not staring at the spot he walks in from.
        void Clear(SurgeryPatientRuntime patient)
        {
            if (patient.Busy) { Finish(); return; }
            bool talking = clinic.Counter != null && clinic.Counter.DialogueVisible;
            var calls = ClinicCallRuntime.Current;
            var npcs = ClinicNpcRuntime.Current;
            waited += Time.deltaTime;
            bool clear = !talking && (calls == null || !calls.Active) && (npcs == null || !npcs.Collecting || waited > 45);
            quiet = clear ? quiet + Time.deltaTime : 0;
            if (quiet < 3) return;
            var join = Berth04Playable.Current != null ? Berth04Playable.Current.Join : null;
            if (join != null && !join.EyeInRoom) return;
            if (quiet < 9 && Looking(SurgeryPatientRuntime.DoorJamb, 38)) return;
            if (!patient.BeginAtDoor()) { Finish(); return; }
            patient.HoldAtBedside = true;
            atDoorFor = 0;
            Stage = Beat.Approach;
        }

        /// <summary>Answers the door (also the F5 play-test key). False when nobody is waiting there.</summary>
        public bool Answer()
        {
            var patient = Patient;
            if (Stage != Beat.AtDoor || patient == null || clinic.Counter == null) return false;
            Stage = Beat.Talk;
            patient.DoorHint = null;
            patient.Answered = true;
            Say(DoorLines, () =>
            {
                Stage = Beat.Visit;
                if (Patient == null || !Patient.Invite()) Finish();
            });
            return true;
        }

        void Say(string[] lines, Action done)
        {
            var counter = clinic.Counter;
            counter.BeginDeliveryDialogue();
            void Show(int i)
            {
                if (i < lines.Length) { counter.ShowDeliveryLine(lines[i], () => Show(i + 1)); return; }
                counter.EndDeliveryDialogue();
                done();
            }
            Show(0);
        }

        void Finish()
        {
            if (Patient != null) { Patient.DoorHint = null; Patient.HoldAtBedside = false; }
            Stage = Beat.Done;
            // The next order is UNIT 07's to fetch, where it does.
            var assistant = ClinicAssistantRuntime.Current;
            clinic.NextOrderHeld = assistant != null && assistant.TripDue ? ClinicAssistantRuntime.Fetching : null;
        }

        bool Facing(SurgeryPatientRuntime patient)
        {
            var view = Camera.main;
            var chest = patient.BoneTransform(SurgeryPatientRuntime.Bone.Chest);
            if (view == null || chest == null) return false;
            var to = chest.position - view.transform.position;
            to.y = 0;
            return to.magnitude < 2.6f && Looking(chest.position, 30);
        }

        static bool Looking(Vector3 at, float degrees)
        {
            var view = Camera.main;
            return view != null && Vector3.Angle(view.transform.forward, at - view.transform.position) < degrees;
        }

        // ------------------------------------------------------------------------------------------------ sound
        void OnKnock() { if (Stage == Beat.Approach || Stage == Beat.AtDoor) door.PlayOneShot(knock, UnityEngine.Random.Range(.82f, .95f)); }

        void WristTap(SurgeryPatientRuntime patient)
        {
            if (patient.PhaseNow != SurgeryPatientRuntime.Phase.TapLockedWrist) { tapBefore = 0; return; }
            float now = patient.PhaseTime;
            foreach (float at in WristTaps)
                if (tapBefore < at && now >= at)
                {
                    if (patient.CyberArm != null) hand.transform.position = patient.CyberArm.position;
                    hand.PlayOneShot(tap, .8f);
                }
            tapBefore = now;
        }

        AudioSource Source(Vector3 at)
        {
            var host = new GameObject("MoritaSound");
            host.transform.SetParent(transform, false);
            host.transform.position = at;
            var source = host.AddComponent<AudioSource>();
            source.playOnAwake = false; source.spatialBlend = .75f; source.dopplerLevel = 0;
            source.rolloffMode = AudioRolloffMode.Linear; source.minDistance = 2; source.maxDistance = 14;
            return source;
        }

        // A dead metal hand on steel: a dull body and two short, inharmonic rings that stop quickly.
        static AudioClip Strike(string name, float seconds, float body, float weight)
        {
            const int rate = 22050;
            var random = new System.Random(403);
            var data = new float[Mathf.CeilToInt(seconds * rate)];
            float low = 0;
            for (int i = 0; i < data.Length; i++)
            {
                float t = i / (float)rate;
                low += ((float)random.NextDouble() * 2 - 1 - low) * .18f;
                data[i] = Mathf.Clamp(.62f * weight * Mathf.Sin(2 * Mathf.PI * body * t) * Mathf.Exp(-t * 17)
                    + .20f * Mathf.Sin(2 * Mathf.PI * 437 * t) * Mathf.Exp(-t * 15)
                    + .11f * Mathf.Sin(2 * Mathf.PI * 1163 * t) * Mathf.Exp(-t * 26)
                    + .55f * low * Mathf.Exp(-t * 70), -1, 1) * Mathf.Clamp01((seconds - t) / .04f);
            }
            var clip = AudioClip.Create(name, data.Length, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
