using System.Linq;
using BorderRepair.TwoNight;
using UnityEngine;

namespace BorderRepair.RepairProps
{
    public sealed partial class SurgeryPatientRuntime
    {
        enum Prep { Waiting, InHand, Inhaling, Buckling, Paid, Belt }
        Prep prep;
        float prepTime, strain, releaseBreath, breathTarget;
        float palmPressure, legPressure;
        int lastWorkFrame;
        bool billUnavailable;
        bool loadedLastFrame;
        MoritaBedsideKit bedside;
        SkinnedMeshRenderer face;
        int braceShape, exhaleShape;
        Vector3 spineRest, chestRest, rightShoulderRest;
        float breathingTime;

        internal bool CanChooseBelt => phase == Phase.AwaitStraps && (prep == Prep.Waiting || prep == Prep.InHand);
        public bool UsedInhaler => prep == Prep.Paid;
        public static string PickupHint => "拿起止痛吸入器 · 森田支付 " + TwoNightRun.MoritaInhalerPrice;
        public static string OfferHint => "递给森田 · 确认收费 " + TwoNightRun.MoritaInhalerPrice;
        string PreparationHint => prep switch {
            Prep.InHand when billUnavailable => "账单未就绪 · 请稍后递交或扣紧胸带",
            Prep.InHand => "递到森田嘴边确认 · 或扣紧胸带",
            Prep.Inhaling => "森田吸了一口，慢慢呼气",
            Prep.Buckling => "森田：没事。扣吧。",
            _ => PickupHint + "  /  扣紧胸带 · 免费"
        };

        void ResetPreparation()
        {
            prep = Prep.Waiting;
            prepTime = strain = releaseBreath = breathTarget = palmPressure = legPressure = 0;
            lastWorkFrame = -2;
            billUnavailable = false;
            loadedLastFrame = false;
            bedside = null;
            breathingTime = 0;
            spineRest = bones[Bone.Spine].localPosition;
            chestRest = bones[Bone.Chest].localPosition;
            rightShoulderRest = bones[Bone.RightUpperArm].localPosition;
            face = patient.GetComponentsInChildren<SkinnedMeshRenderer>(true).FirstOrDefault(r => r.name == "Morita_Head");
            braceShape = face != null ? face.sharedMesh.GetBlendShapeIndex("Brace") : -1;
            exhaleShape = face != null ? face.sharedMesh.GetBlendShapeIndex("Exhale") : -1;
        }

        void SetExpression(float brace, float breath)
        {
            if (braceShape >= 0 && face != null) face.SetBlendShapeWeight(braceShape, 100 * Mathf.Clamp01(brace));
            if (exhaleShape >= 0 && face != null) face.SetBlendShapeWeight(exhaleShape, 100 * Mathf.Clamp01(breath));
        }

        internal void PickUpInhaler()
        {
            if (phase != Phase.AwaitStraps || bedside == null || prep != Prep.Waiting) return;
            prep = Prep.InHand;
            prepTime = 0;
            bedside.Take();
        }

        internal void AcceptInhaler()
        {
            if (phase != Phase.AwaitStraps || prep != Prep.InHand) return;
            var state = TwoNightRun.Current;
            billUnavailable = state == null || !state.unifiedClinic || state.phase != TwoNightPhase.Night1Counter;
            if (billUnavailable) return;
            prep = Prep.Inhaling;
            prepTime = 0;
            bedside.Offer();
            if (TwoNightRun.Post(state, TwoNightRun.MoritaInhalerReceipt, TwoNightRun.MoritaInhalerPrice,
                "森田支付 · 止痛吸入器", state.night))
                FindFirstObjectByType<UnifiedClinicDirector>()?.RefreshEconomyStatus();
        }

        internal bool BeginBuckle()
        {
            if (phase != Phase.AwaitStraps || (prep != Prep.Waiting && prep != Prep.InHand)) return false;
            prep = Prep.Buckling;
            prepTime = 0;
            bedside?.Stow();
            return true;
        }

        static float Rise(float t, float a, float b) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(a, b, t));

        // A short intake and a longer release, continuous across preparation and the operation.
        void Breathe(float amplitude)
        {
            breathingTime = Mathf.Repeat(breathingTime + Time.deltaTime, 4.2f);
            float ribs = Rise(breathingTime, .14f, 1.64f) - Rise(breathingTime, 1.64f, 4.10f);
            float belly = Rise(breathingTime, 0, 1.48f) - Rise(breathingTime, 1.48f, 3.94f);
            var spine = bones[Bone.Spine];
            spine.position += bones[Bone.Hips].forward * (.010f * belly * amplitude);
            bones[Bone.Chest].localRotation *= Quaternion.Euler(-2.8f*ribs*amplitude,0,0);
            bones[Bone.Neck].localRotation *= Quaternion.Euler(1.8f*ribs*amplitude,0,0);
            bones[Bone.LeftUpperArm].localRotation *= Quaternion.Euler(.9f*ribs*amplitude,0,0);
        }

        void BreatheOnTable()
        {
            var chest = bones[Bone.Chest];
            chest.localPosition = chestRest;
            bones[Bone.Spine].localPosition = spineRest;
            SetPose(Lying());
            var shoulder = bones[Bone.RightUpperArm];
            var anchor = shoulder.position;
            var rotation = shoulder.rotation;
            Breathe(1);
            chest.position += anchor - shoulder.position;
            shoulder.rotation = rotation;
        }

        void PrepareAtBedside()
        {
            BreatheOnTable();
            if (bedside == null)
            {
                bedside = patient.AddComponent<MoritaBedsideKit>();
                bedside.Build(this, Table);
            }
            prepTime += Time.deltaTime;
            var head = bones[Bone.Head];
            if (prep == Prep.Waiting) return;
            if (prep == Prep.InHand)
            {
                head.localRotation *= Quaternion.Euler(0, -8 * Rise(prepTime,0,.3f), 2 * Rise(prepTime,0,.3f));
                bedside.Hold(Camera.main);
                return;
            }
            if (prep == Prep.Buckling)
            {
                float lift = Rise(prepTime, 0, .34f) - Rise(prepTime, .70f, 1.07f);
                bones[Bone.LeftUpperArm].localRotation *= Quaternion.Euler(-12 * lift, 0, -15 * lift);
                float give = Rise(prepTime,.20f,.58f) - Rise(prepTime,.78f,1.08f);
                bones[Bone.Spine].localRotation *= Quaternion.Euler(-1.8f * give, 0, -2.5f * give);
                bones[Bone.LeftLowerArm].localRotation *= Quaternion.Euler(-9 * lift, 0, 0);
                bones[Bone.LeftHand].localRotation *= Quaternion.Euler(5 * give, 0, 0);
                bones[Bone.RightUpperArm].localRotation *= Quaternion.AngleAxis(2.6f * give, Vector3.down);
                FlexLegs(.28f * (Rise(prepTime,.28f,.65f) - Rise(prepTime,.78f,1.08f)));
                head.localRotation *= Quaternion.Euler(4 * lift, 9 * lift, 0);
                SetExpression(.16f * lift, 0);
                bedside.PullBelt(Rise(prepTime,.18f,.73f));
                if (prepTime >= .73f && Table.StrapsClosed == 0) Table.FastenChest();
                if (prepTime < 1.08f) return;
                prep = Prep.Belt;
            }
            else if (prep == Prep.Inhaling)
            {
                float reach = Rise(prepTime, 0, .63f) - Rise(prepTime, 1.68f, 2.37f);
                float inhale = Rise(prepTime, .63f, 1.35f) - Rise(prepTime, 1.45f, 2.42f);
                bones[Bone.Spine].localRotation *= Quaternion.Euler(-1.4f * inhale, 0, 0);
                bones[Bone.Chest].localRotation *= Quaternion.Euler(-2.8f * inhale, 0, 0);
                bones[Bone.LeftHand].localRotation *= Quaternion.Euler(-6 * reach, 0, 0);
                bones[Bone.RightUpperArm].localRotation *= Quaternion.AngleAxis(1.8f * inhale, Vector3.down);
                FlexLegs(.19f * (Rise(prepTime,.74f,1.44f) - Rise(prepTime,1.58f,2.32f)));
                head.localRotation *= Quaternion.Euler(7 * reach, -7 * reach, 0);
                var mouth = head.TransformPoint(new Vector3(-.001f,.032f,.132f));
                bedside.Inhale(head, mouth, prepTime);
                PlaceLeftKnuckles(bedside.Grip, reach, true);
                SetExpression(0, .22f * inhale + .74f * Rise(prepTime, 1.42f, 2.22f));
                if (prepTime < 2.44f) return;
                prep = Prep.Paid;
                breathTarget = releaseBreath = .76f;
            }
            bedside.Stow();
            Enter(Phase.Secured);
        }

        internal void FeelToolContact() => lastWorkFrame = Time.frameCount;

        void PoseAtBedside()
        {
            var shoulder = bones[Bone.RightUpperArm];
            var chest = bones[Bone.Chest];
            chest.localPosition = chestRest;
            bones[Bone.Spine].localPosition = spineRest;
            shoulder.localPosition = rightShoulderRest;
            SetPose(Lying());
            Vector3 neutralKnuckles = bones[Bone.LeftHand].TransformPoint(Vector3.down * .075f);
            Vector3 anchor = shoulder.position;
            Quaternion socket = shoulder.rotation;
            var forearm = bones[Bone.RightLowerArm];
            Quaternion supportedArm = forearm.rotation;
            // Work reports per successful step. Allow for Update ordering at low frame rates.
            bool working = SurgeryCloseupRuntime.Current?.Active == true && SurgeryProcedureRuntime.Current?.Manual == true &&
                Time.timeScale > 0 && Time.frameCount - lastWorkFrame <= 1;
            float dt = Time.unscaledDeltaTime;
            if (loadedLastFrame && !working) breathTarget = Mathf.Max(breathTarget, .45f + .55f * strain);
            loadedLastFrame = working;
            // His palm takes the load first. Tension reaches the leg only on a sustained press.
            palmPressure = Mathf.MoveTowards(palmPressure, working ? 1 : 0, dt * (working ? 7.5f : 1.55f));
            float legDemand = working ? Mathf.InverseLerp(.30f, .94f, strain) : 0;
            legPressure = Mathf.MoveTowards(legPressure, legDemand, dt * (working ? 2.9f : 1.30f));
            strain = Mathf.MoveTowards(strain, working ? 1 : 0, dt * (working ? 4.0f : 2.1f));
            if (working) breathTarget = 0;
            releaseBreath = Mathf.Lerp(releaseBreath, breathTarget, 1 - Mathf.Exp(-9 * dt));
            breathTarget = Mathf.MoveTowards(breathTarget, 0, .80f * dt);
            float pain = strain * (UsedInhaler ? .18f : .98f);
            Breathe((1 - pain) * (1 - .8f * releaseBreath));
            float support = palmPressure * (UsedInhaler ? .26f : 1);
            float legs = legPressure * (UsedInhaler ? .23f : 1);
            var hips = bones[Bone.Hips];
            hips.position -= hips.right * (.004f * legs);
            bones[Bone.Spine].localRotation *= Quaternion.Euler(-1.6f*pain + releaseBreath, 0, -1.8f*pain);
            bones[Bone.Chest].localRotation *= Quaternion.Euler(-4*pain + 2.8f*releaseBreath, 0, 1.7f*pain);
            // Pivot his jacket and socket together about the supported shoulder, keeping its seam seated.
            chest.position += anchor - shoulder.position;
            // His upper arm rolls inward against the elbow support. Counter-rotate the forearm
            // at that joint so the drill stays on the screw throughout the reaction.
            shoulder.rotation = socket * Quaternion.AngleAxis(8f * pain - 2.5f * releaseBreath, Vector3.down);
            forearm.rotation = supportedArm;
            bones[Bone.Neck].localRotation *= Quaternion.Euler(5*pain - 3*releaseBreath,
                UsedInhaler ? 7 + 12*strain : -11*pain, 4*pain);
            bones[Bone.LeftHand].localRotation *= Quaternion.Euler(-13*support, 0, 7*support);
            // Knuckles press the padded left armrest, measured on the fitted chair in its own metres.
            var palmRest = Table.FittedChair.transform.TransformPoint(new Vector3(-.395f,.920f,.064f));
            PlaceLeftKnuckles(Vector3.Lerp(neutralKnuckles, palmRest, support), 1, true);
            FlexLegs(legs);
            SetExpression(pain, ((UsedInhaler ? .48f : .04f) + releaseBreath * .75f) * (1 - pain));
        }

        // Flex at the hip and knee together so the ankles stay supported on the pad.
        void FlexLegs(float legs)
        {
            bones[Bone.LeftUpperLeg].localRotation *= Quaternion.Euler(-5.5f*legs,0,0);
            bones[Bone.LeftLowerLeg].localRotation *= Quaternion.Euler(11.1f*legs,0,0);
            bones[Bone.LeftFoot].localRotation *= Quaternion.Euler(-8.5f*legs,0,0);
            bones[Bone.RightUpperLeg].localRotation *= Quaternion.Euler(-3.2f*legs,0,0);
            bones[Bone.RightLowerLeg].localRotation *= Quaternion.Euler(6.5f*legs,0,0);
            bones[Bone.RightFoot].localRotation *= Quaternion.Euler(-5.7f*legs,0,0);
        }
    }
}
