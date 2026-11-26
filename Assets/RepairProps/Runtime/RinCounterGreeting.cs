using UnityEngine;

namespace BorderRepair.RepairProps
{
    [AddComponentMenu("")]
    public sealed class RinCounterGreeting : MonoBehaviour
    {
        // Cues are in seconds on the Mandarin recording, including the silence after “开机”.
        const string Opening = "能开机，可信号就是不对劲。请保留原来的频段和约定呼叫时段。";
        const float RequestStart = 3.65f;
        static readonly AnimationCurve Aperture = new AnimationCurve(
            new Keyframe(.09f,0), new Keyframe(.18f,.34f), new Keyframe(.29f,.09f),
            new Keyframe(.44f,.52f), new Keyframe(.56f,.10f), new Keyframe(.69f,.23f),
            new Keyframe(.90f,0), new Keyframe(1.09f,0), new Keyframe(1.23f,.40f),
            new Keyframe(1.32f,.08f), new Keyframe(1.44f,.22f), new Keyframe(1.52f,.12f),
            new Keyframe(1.69f,.54f), new Keyframe(1.82f,.23f), new Keyframe(1.90f,.07f),
            new Keyframe(2.02f,.22f), new Keyframe(2.12f,.10f), new Keyframe(2.22f,.19f),
            new Keyframe(2.32f,0), new Keyframe(2.43f,.15f), new Keyframe(2.51f,.07f),
            new Keyframe(2.61f,.32f), new Keyframe(2.70f,.08f), new Keyframe(2.84f,.24f),
            new Keyframe(3.00f,.09f), new Keyframe(3.10f,0));
        static readonly AnimationCurve Rounding = new AnimationCurve(
            new Keyframe(0,0), new Keyframe(1.63f,0), new Keyframe(1.80f,.34f),
            new Keyframe(1.91f,.04f), new Keyframe(2.06f,.44f), new Keyframe(2.16f,0),
            new Keyframe(2.32f,0), new Keyframe(2.45f,.38f), new Keyframe(2.52f,.26f),
            new Keyframe(2.65f,.06f), new Keyframe(2.74f,0));
        // Local seconds on “请保留原来的频段和约定呼叫时段”.
        static readonly AnimationCurve RequestAperture = new AnimationCurve(
            new Keyframe(.09f,0), new Keyframe(.23f,.25f), new Keyframe(.38f,0),
            new Keyframe(.44f,.48f), new Keyframe(.54f,.19f), new Keyframe(.65f,.31f),
            new Keyframe(.76f,.13f), new Keyframe(.92f,.38f), new Keyframe(1.02f,.12f),
            new Keyframe(1.14f,.46f), new Keyframe(1.23f,.16f), new Keyframe(1.31f,.26f),
            new Keyframe(1.39f,0), new Keyframe(1.52f,.18f), new Keyframe(1.63f,.10f),
            new Keyframe(1.76f,.46f), new Keyframe(1.87f,.11f), new Keyframe(2.04f,.34f),
            new Keyframe(2.16f,.10f), new Keyframe(2.29f,.23f), new Keyframe(2.38f,.08f),
            new Keyframe(2.47f,.27f), new Keyframe(2.62f,.07f), new Keyframe(2.75f,.16f),
            new Keyframe(2.83f,.07f), new Keyframe(2.92f,.40f), new Keyframe(3.05f,.12f),
            new Keyframe(3.18f,.22f), new Keyframe(3.27f,.08f), new Keyframe(3.45f,.45f),
            new Keyframe(3.56f,.17f), new Keyframe(3.65f,0));
        static readonly AnimationCurve RequestRounding = new AnimationCurve(
            new Keyframe(.38f,0), new Keyframe(.52f,.26f), new Keyframe(.58f,.05f),
            new Keyframe(.74f,.38f), new Keyframe(.84f,.24f), new Keyframe(.99f,0),
            new Keyframe(1.61f,0), new Keyframe(1.68f,.31f), new Keyframe(1.78f,.13f),
            new Keyframe(1.88f,0), new Keyframe(2.18f,.33f), new Keyframe(2.34f,0),
            new Keyframe(2.62f,.04f), new Keyframe(2.76f,.40f), new Keyframe(2.86f,0),
            new Keyframe(3.0f,.29f), new Keyframe(3.13f,0), new Keyframe(3.31f,.34f),
            new Keyframe(3.47f,.12f), new Keyframe(3.64f,0));
        Transform receiver, tray;
        ClinicNpc npc;
        AudioSource voice;

        internal static void Play(ClinicNpc npc, string statement, Transform receiver)
        {
            if (statement == null || !statement.StartsWith(Opening, System.StringComparison.Ordinal)) return;
            var clip = Resources.Load<AudioClip>("Npcs/RinOpening");
            if (clip == null || npc.GetComponent<RinCounterGreeting>() != null) return;
            var greeting = npc.gameObject.AddComponent<RinCounterGreeting>();
            greeting.npc = npc;
            greeting.receiver = receiver;
            greeting.tray = receiver.parent;
            var voice = greeting.voice = npc.gameObject.AddComponent<AudioSource>();
            voice.playOnAwake = false;
            voice.clip = clip;
            voice.spatialBlend = .78f;
            voice.minDistance = 1.6f;
            voice.maxDistance = 8f;
            voice.rolloffMode = AudioRolloffMode.Linear;
            voice.dopplerLevel = 0;
            // Keep the two lines' expression timing while the temporary voice is muted.
            voice.mute = true;
            voice.volume = .76f;
            voice.Play();
        }

        void LateUpdate()
        {
            if (npc.Walking || (!voice.isPlaying && !AudioListener.pause))
            {
                Destroy(this);
                return;
            }
            float t = (float)voice.timeSamples / voice.clip.frequency;
            float concern = Mathf.SmoothStep(0f, .25f, Mathf.InverseLerp(2.20f, 2.65f, t))
                * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(2.91f, 3.22f, t)));
            float request = t - RequestStart;
            bool onTray = receiver != null && receiver.parent == tray;
            // Eyes lead the head into “保留”; the player look target takes over again at “原来”.
            float glance = onTray ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.29f, .42f, request))
                * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.82f, 1.03f, request))) : 0f;
            npc.HandlingLookTarget = onTray && request >= .35f && request < .89f ? receiver : null;
            var open = request < 0 ? Aperture.Evaluate(t) : RequestAperture.Evaluate(request);
            var round = request < 0 ? Rounding.Evaluate(t) : RequestRounding.Evaluate(request);
            npc.FacePerformance?.SetSpeech(open, round, concern, glance);
        }

        void OnDestroy()
        {
            if (npc != null)
            {
                if (npc.HandlingLookTarget == receiver) npc.HandlingLookTarget = null;
                npc.FacePerformance?.SetSpeech(0, 0, 0, 0);
            }
            if (voice != null) { voice.Stop(); Destroy(voice); }
        }
    }
}
