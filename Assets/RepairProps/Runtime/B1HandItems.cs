using System;
using System.Collections.Generic;
using UnityEngine;

namespace BorderRepair.RepairProps
{
    // Something the player carries in the right hand while walking the B1 and the street (B1Hand). It rests on a spot
    // (B1ActivitySpot) or comes from somewhere (a paper cup off the dispenser's stack, a cigarette out of the pocket),
    // rises into the hand and goes back down onto a spot. While it is in the hand its solids are off, so the crosshair
    // looks past it.
    public abstract class B1Holdable : MonoBehaviour
    {
        public abstract string Label { get; }
        public virtual string Status => null;
        public abstract string Controls { get; }
        // Paper cups and cigarettes are not put down anywhere: the right button gets rid of them.
        public virtual bool Disposable => false;
        // Turned on a spot so it stands the way it was dressed (the bedside mug's handle).
        public virtual float RestYaw => 0;

        public bool Held { get; private set; }
        public bool Resting => !Held && lift <= 0 && !Gone;
        public bool Gone { get; private set; }
        public B1ActivitySpot RestSpot { get; private set; }
        public B1ActivitySpot HomeSpot { get; protected set; }
        public float Lift => lift;

        protected float lift;
        Vector3 fromPos;
        Quaternion fromRot;
        Vector3 overridePos;
        Quaternion overrideRot;
        float overrideWeight;
        bool overrideAsked;
        Collider[] solids = new Collider[0];

        protected void FindSolids() => solids = GetComponentsInChildren<Collider>(true);

        // Stands it on a spot: at once (dressing, stowing) or down out of the hand.
        public void PutOn(B1ActivitySpot spot, bool instant)
        {
            if (RestSpot != null && RestSpot.Occupant == this) RestSpot.Occupant = null;
            RestSpot = spot;
            if (spot != null)
            {
                spot.Occupant = this;
                fromPos = spot.Surface;
                fromRot = spot.transform.rotation * Quaternion.Euler(0, RestYaw, 0);
            }
            bool wasHeld = Held;
            Held = false;
            if (wasHeld) OnReleased();
            if (instant || lift <= 0) Settle(false);
        }

        // Out of the hand and gone (tossed, stubbed out, put in a pocket).
        public void Discard()
        {
            if (RestSpot != null && RestSpot.Occupant == this) RestSpot.Occupant = null;
            if (Held) OnReleased();
            Held = false;
            Gone = true;
            SetSolid(false);
        }

        // From where it stands (or from where it came from) into the hand.
        public void TakeIntoHand(Vector3? from = null, Quaternion? fromRotation = null)
        {
            if (RestSpot != null && RestSpot.Occupant == this) RestSpot.Occupant = null;
            if (from.HasValue) { fromPos = from.Value; fromRot = fromRotation ?? transform.rotation; transform.SetPositionAndRotation(fromPos, fromRot); }
            else if (lift <= 0) { fromPos = transform.position; fromRot = transform.rotation; }
            Held = true;
            SetSolid(false);
            OnTaken();
        }

        // For this frame: hold it here instead (under the tap, over a cup, beside the thermos). Eased in and out.
        public void Override(Vector3 position, Quaternion rotation)
        {
            overridePos = position;
            overrideRot = rotation;
            overrideAsked = true;
        }

        public float OverrideWeight => overrideWeight;

        public abstract void HandPose(Camera eye, out Vector3 position, out Quaternion rotation);

        protected virtual void OnTaken() { }
        protected virtual void OnReleased() { }
        protected virtual void OnSettled(bool fromHand) { }

        void Settle(bool fromHand)
        {
            lift = 0;
            overrideWeight = 0;
            transform.SetPositionAndRotation(fromPos, fromRot);
            SetSolid(true);
            OnSettled(fromHand);
        }

        void SetSolid(bool on)
        {
            foreach (var c in solids) if (c != null) c.enabled = on;
        }

        protected virtual void LateUpdate()
        {
            float dt = Time.unscaledDeltaTime;
            overrideWeight = Mathf.MoveTowards(overrideWeight, overrideAsked && Held ? 1 : 0, dt * 3.2f);
            overrideAsked = false;
            if (Gone || (!Held && lift <= 0)) return;
            var eye = B1Hand.Eye;
            lift = Mathf.MoveTowards(lift, Held ? 1 : 0, dt * 3.4f);
            if (eye == null || (!Held && lift <= 0)) { if (!Held) Settle(true); return; }
            HandPose(eye, out var hp, out var hr);
            if (overrideWeight > 0)
            {
                float w = Mathf.SmoothStep(0, 1, overrideWeight);
                hp = Vector3.Lerp(hp, overridePos, w);
                hr = Quaternion.Slerp(hr, overrideRot, w);
            }
            float blend = Mathf.SmoothStep(0, 1, lift);
            transform.SetPositionAndRotation(Vector3.Lerp(fromPos, hp, blend) + Vector3.up * (.036f * Mathf.Sin(Mathf.PI * blend)),
                Quaternion.Slerp(fromRot, hr, blend));
        }

        // Held in the right hand low in the view: the camera's heading, not its pitch, so it does not swing with every glance.
        protected static Vector3 InView(Camera eye, float x, float y, float depth) =>
            eye.ViewportToWorldPoint(new Vector3(x, y, Mathf.Max(eye.nearClipPlane + .06f, depth)));

        protected static Quaternion Heading(Camera eye) =>
            Quaternion.LookRotation(Vector3.ProjectOnPlane(eye.transform.forward, Vector3.up).sqrMagnitude > 1e-4f
                ? Vector3.ProjectOnPlane(eye.transform.forward, Vector3.up) : eye.transform.up, Vector3.up);
    }

    // Takes water (the dispenser's tap, the kettle).
    public interface IB1Fillable
    {
        bool Full { get; }
        float RimHeight { get; }                // metres above its origin
        void Fill(float ml, float temperature, float tea);
    }

    public enum B1VesselKind { Mug, PaperCup }

    // A cup that holds something to drink: the bedside enamel mug, or a paper cup off the dispenser. It knows how full it
    // is, how hot, and how far a tea bag has coloured it; it steams while hot and cools towards the room.
    public sealed class B1Vessel : B1Holdable, IB1Fillable
    {
        public const float Room = 18f;
        public B1VesselKind Kind { get; private set; }
        public float CapacityMl { get; private set; }
        public float Level { get; private set; }
        public float Temperature { get; private set; } = Room;
        public float Tea { get; private set; }
        public bool TeaBag { get; private set; }
        public int Sips { get; private set; }
        public float RimHeight { get; private set; }
        public bool Full => Level >= .97f;
        public bool Empty => Level <= .005f;
        public float SipBlend => sip;
        public override bool Disposable => Kind == B1VesselKind.PaperCup;
        public override float RestYaw => restYaw;

        Action<float> showLevel;
        Action<Color> showColour;
        Action<bool> showGrip;
        ParticleSystem steam;
        float sip, restYaw, coolSeconds;
        bool sipCounted, drinking;
        static readonly Color WaterColour = new Color(.612f, .729f, .729f, .46f), TeaColour = new Color(.42f, .22f, .07f, .93f);

        public override string Label => Kind == B1VesselKind.Mug ? "搪瓷杯" : "纸杯";

        public override string Status
        {
            get
            {
                if (Empty) return TeaBag ? "空的，泡着一个茶包" : "空的";
                string what = Tea > .2f ? (Temperature > 50 ? "热茶" : "凉了的茶") : TeaBag ? (Temperature > 50 ? "刚泡上的茶" : "泡着茶包的凉水")
                    : Temperature > 75 ? "开水" : Temperature > 45 ? "热水" : "凉水";
                string much = Level > .8f ? "满满一杯" : Level > .5f ? "大半杯" : Level > .25f ? "半杯" : "杯底一点";
                return what + " · " + much;
            }
        }

        public override string Controls => Kind == B1VesselKind.Mug ? "按住左键 喝 · 右键 放下" : "按住左键 喝 · 右键 揉了扔掉";

        public void SetUp(B1VesselKind kind, float capacityMl, float rimHeight, Action<float> level, Action<Color> colour, Action<bool> grip, float yawOnSpot = 0)
        {
            Kind = kind;
            CapacityMl = capacityMl;
            RimHeight = rimHeight;
            showLevel = level;
            showColour = colour;
            showGrip = grip;
            restYaw = yawOnSpot;
            coolSeconds = kind == B1VesselKind.Mug ? 480 : 260;
            FindSolids();
            var rim = B1HandProps.Child(transform, "Rim");
            rim.localPosition = Vector3.up * rimHeight;
            steam = B1HandProps.Wisps(rim, "Steam off the cup", new Color(.84f, .86f, .88f, .2f), .05f, .09f, 2.2f);
            Show();
        }

        public void StartWith(float level, float temperature, float tea = 0, bool bag = false)
        {
            Level = Mathf.Clamp01(level); Temperature = temperature; Tea = tea; TeaBag = bag;
            Show();
        }

        public void HomeOn(B1ActivitySpot spot)
        {
            HomeSpot = spot;
            PutOn(spot, true);
        }

        public void Fill(float ml, float temperature, float tea)
        {
            if (ml <= 0) return;
            float before = Level * CapacityMl, added = Mathf.Min(ml, CapacityMl - before);
            if (added <= 0) return;
            float after = before + added;
            Temperature = (Temperature * before + temperature * added) / after;
            Tea = (Tea * before + tea * added) / after;
            Level = after / CapacityMl;
            Show();
        }

        public bool AddTeaBag()
        {
            if (TeaBag) return false;
            TeaBag = true;
            Show();
            return true;
        }

        // The left button held with nothing else under the crosshair: up to the lips, a sip once it is there.
        public string Drink(bool hold, float dt)
        {
            string line = null;
            sip = Mathf.MoveTowards(sip, hold ? 1 : 0, Time.unscaledDeltaTime * 2.6f);
            if (!hold) { sipCounted = false; drinking = false; return null; }
            if (sip < .85f) return null;
            if (Empty)
            {
                if (!sipCounted) { sipCounted = true; line = Kind == B1VesselKind.Mug ? "杯子空了。" : "纸杯空了。"; }
                return line;
            }
            if (!sipCounted)
            {
                sipCounted = true;
                Sips++;
                B1Hand.Instance?.Play(B1HandSound.Sip, .55f);
                if (Temperature > 70) line = "烫，只能小口抿。";
                else if (Tea > .2f && Temperature > 45) line = Tea > .75f ? "茶泡得很浓，有点涩。" : "热茶下肚，手指头慢慢暖过来。";
                else if (Temperature < 25 && Tea <= .2f) line = "凉水，冰得牙根发酸。";
            }
            drinking = true;
            float rate = Temperature > 70 ? .035f : Temperature > 50 ? .08f : .14f;
            Level = Mathf.Max(0, Level - rate * dt * 330f / CapacityMl);
            if (Empty) { Level = 0; TeaBag = false; Tea = 0; }
            Show();
            return line;
        }

        public bool Drinking => drinking;

        void Update()
        {
            float dt = Time.deltaTime;
            Temperature = Room + (Temperature - Room) * Mathf.Exp(-dt / coolSeconds);
            if (TeaBag && !Empty && Tea < 1)
            {
                Tea = Mathf.Min(1, Tea + dt / (Temperature > 60 ? 35f : 240f));
                Show();
            }
            if (steam != null)
            {
                var em = steam.emission;
                float hot = Empty ? 0 : Mathf.InverseLerp(48, 95, Temperature);
                em.rateOverTime = hot <= 0 ? 0 : Mathf.Lerp(1.2f, 7, hot);
            }
        }

        void Show()
        {
            showLevel?.Invoke(Level);
            var c = Color.Lerp(WaterColour, TeaColour, Mathf.SmoothStep(0, 1, Tea));
            showColour?.Invoke(c);
        }

        protected override void OnTaken() => showGrip?.Invoke(true);
        protected override void OnReleased() { sip = 0; sipCounted = false; drinking = false; }

        protected override void OnSettled(bool fromHand)
        {
            showGrip?.Invoke(false);
            if (fromHand && Kind == B1VesselKind.Mug) B1Hand.Instance?.PlayAt(B1HandSound.Clink, transform.position, .5f);
        }

        public override void HandPose(Camera eye, out Vector3 position, out Quaternion rotation)
        {
            // the bedside mug's hold (B1NightShiftBreak before the hand took it over); a paper cup a little nearer and tipped further
            if (Kind == B1VesselKind.Mug)
            {
                position = InView(eye, .59f - .045f * sip, .22f + .13f * sip, Mathf.Max(eye.nearClipPlane + .12f, .34f - .055f * sip));
                rotation = Heading(eye) * Quaternion.Euler(-5f - 36f * sip, -12f, -4f);
            }
            else
            {
                position = InView(eye, .6f - .045f * sip, .2f + .12f * sip, Mathf.Max(eye.nearClipPlane + .11f, .32f - .045f * sip));
                rotation = Heading(eye) * Quaternion.Euler(-4f - 40f * sip, -10f, -3f);
            }
        }
    }

    // The old electric kettle on its base by the window: filled at the dispenser, switched on at its base, about forty
    // seconds to the boil, when it clicks itself off. Lifting it off the base while it heats switches it off too.
    public sealed class B1Kettle : B1Holdable, IB1Fillable
    {
        public const float CapacityMl = 1200;
        public float Level { get; private set; } = .3f;
        public float Temperature { get; private set; } = B1Vessel.Room;
        public bool On { get; private set; }
        public bool Full => Level >= .97f;
        public bool Empty => Level <= .01f;
        public float RimHeight => .2f;
        public bool OnBase => Resting && RestSpot != null && RestSpot == HomeSpot;
        public Vector3 SpoutTip => transform.TransformPoint(spoutTip);
        public float PourBlend { get; set; }

        B1HandProps.KettleParts parts;
        Vector3 spoutTip;
        AudioSource boil;
        ParticleSystem steam;
        float boiledAt = -100;
        static readonly int Emission = Shader.PropertyToID("_EmissionColor");

        public override string Label => "电水壶";
        // the handle to the room, the spout to the wall
        public override float RestYaw => 180;
        public override string Status => Empty ? "空的" : (Temperature > 95 ? "刚烧开" : Temperature > 60 ? $"热水 {Temperature:0}°C" : "凉水") + " · " + (Level > .75f ? "满壶" : Level > .4f ? "半壶" : "壶底一点");
        public override string Controls => "对准杯子按住左键 倒水 · 右键 放下";

        internal void SetUp(B1HandProps.KettleParts kettle, B1ActivitySpot stand)
        {
            parts = kettle;
            spoutTip = kettle.SpoutTip;
            FindSolids();
            HomeSpot = stand;
            PutOn(stand, true);
            boil = gameObject.AddComponent<AudioSource>();
            boil.clip = B1HandSounds.Get(B1HandSound.Boil);
            boil.loop = true; boil.playOnAwake = false; boil.volume = 0;
            boil.spatialBlend = 1; boil.dopplerLevel = 0; boil.minDistance = .5f; boil.maxDistance = 9; boil.rolloffMode = AudioRolloffMode.Linear;
            var spout = B1HandProps.Child(transform, "Spout");
            spout.localPosition = spoutTip;
            steam = B1HandProps.Wisps(spout, "Steam off the spout", new Color(.86f, .88f, .9f, .26f), .07f, .22f, 2.4f);
            ShowGauge();
        }

        public string Switch()
        {
            if (!OnBase) return "先把壶放回底座上。";
            if (On) { On = false; B1Hand.Instance?.PlayAt(B1HandSound.Switch, transform.position, .6f); return null; }
            if (Empty) { B1Hand.Instance?.PlayAt(B1HandSound.Switch, transform.position, .4f); return "壶里没水，先去饮水机接点。"; }
            if (Temperature > 98) return "水刚开过。";
            On = true;
            B1Hand.Instance?.PlayAt(B1HandSound.Switch, transform.position, .6f);
            return null;
        }

        public void Fill(float ml, float temperature, float tea)
        {
            float before = Level * CapacityMl, added = Mathf.Min(ml, CapacityMl - before);
            if (added <= 0) return;
            Temperature = (Temperature * before + temperature * added) / (before + added);
            Level = (before + added) / CapacityMl;
            ShowGauge();
        }

        public float Drain(float ml)
        {
            float have = Level * CapacityMl, taken = Mathf.Min(ml, have);
            Level = (have - taken) / CapacityMl;
            ShowGauge();
            return taken;
        }

        protected override void OnTaken()
        {
            if (parts?.Grip != null) parts.Grip.gameObject.SetActive(true);
            if (On) { On = false; B1Hand.Instance?.PlayAt(B1HandSound.Switch, transform.position, .5f); }
        }

        protected override void OnReleased() => PourBlend = 0;

        protected override void OnSettled(bool fromHand)
        {
            if (parts?.Grip != null) parts.Grip.gameObject.SetActive(false);
            if (fromHand) B1Hand.Instance?.PlayAt(B1HandSound.Clink, transform.position, .3f);
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (On && OnBase && !Empty)
            {
                // a little faster with less water in it
                Temperature += dt * Mathf.Lerp(3.4f, 2f, Level);
                if (Temperature >= 100)
                {
                    Temperature = 100; On = false; boiledAt = Time.time;
                    B1Hand.Instance?.PlayAt(B1HandSound.Switch, transform.position, .7f);
                    B1FiddleRuntime.Instance?.Toast("水开了，开关“咔”地跳了起来。");
                }
            }
            else Temperature = B1Vessel.Room + (Temperature - B1Vessel.Room) * Mathf.Exp(-dt / 900f);
            if (On && Empty) On = false;

            float heat = Mathf.InverseLerp(30, 100, Temperature);
            float sinceBoil = Time.time - boiledAt;
            float loud = On ? Mathf.Lerp(.08f, .42f, heat) : sinceBoil < 4 ? Mathf.Lerp(.42f, 0, sinceBoil / 4) : 0;
            boil.volume = Mathf.MoveTowards(boil.volume, loud, dt * .5f);
            boil.pitch = Mathf.Lerp(.85f, 1.18f, heat);
            if (boil.volume > .001f && !boil.isPlaying) boil.Play();
            else if (boil.volume <= .001f && boil.isPlaying) boil.Stop();

            var em = steam.emission;
            float puff = On ? Mathf.Lerp(0, 12, Mathf.InverseLerp(75, 100, Temperature)) : sinceBoil < 25 ? Mathf.Lerp(16, 0, sinceBoil / 25) : Temperature > 80 ? 1.5f : 0;
            em.rateOverTime = puff;

            if (parts?.Lamp != null)
            {
                var glow = On ? new Color(1f, .55f, .18f) * 2.2f : Color.black;
                parts.Lamp.SetColor(Emission, glow);
            }
        }

        void ShowGauge()
        {
            if (parts?.Gauge == null) return;
            parts.Gauge.gameObject.SetActive(Level > .01f);
            parts.Gauge.localScale = new Vector3(1, Mathf.Max(.01f, Level * 112f), 1);
        }

        public override void HandPose(Camera eye, out Vector3 position, out Quaternion rotation)
        {
            // lower right, the spout towards the middle of the view
            position = InView(eye, .7f, .1f, .5f);
            rotation = Heading(eye) * Quaternion.Euler(0, -70, 0);
        }
    }

    // A cigarette out of the pocket. Held, the left button lights it (the lighter in the other hand) and then draws on
    // it; let go, the smoke comes out. It burns down by itself in about four minutes, faster while drawn on; the ash
    // grows on it and drops, or is knocked off over an ashtray.
    public sealed class B1Cigarette : B1Holdable
    {
        public enum Stage { Unlit, Lighting, Lit }
        public Stage State { get; private set; }
        public float Length { get; private set; } = 1;     // of the paper, 1 new .. 0 at the filter
        public float AshMm { get; private set; }
        public int Draws { get; private set; }
        public bool BurntDown => Length <= .05f;
        public float Mouth => mouth;
        public override bool Disposable => true;
        public override string Label => "香烟";
        public override string Status => State == Stage.Lit ? (Length > .66f ? "刚点上" : Length > .33f ? "抽了一半" : "快烧到过滤嘴了") : "还没点";
        public override string Controls => State == Stage.Lit ? "按住左键 吸一口 · 右键 掐灭" : "按住左键 点烟 · 右键 收回烟盒";

        B1HandProps.CigaretteParts parts;
        Transform lighter;
        B1HandProps.LighterParts flame;
        ParticleSystem trail;
        AudioSource crackle;
        float mouth, lighting, lighterUp, inhaled, flicker;
        bool flinted;

        public void SetUp()
        {
            parts = B1HandProps.Cigarette(transform);
            var go = new GameObject("Lighter (left hand)");
            go.transform.SetParent(transform.parent, false);
            lighter = go.transform;
            flame = B1HandProps.Lighter(lighter);
            lighter.gameObject.SetActive(false);
            trail = B1HandProps.Wisps(parts.Tip, "Smoke off the tip", new Color(.66f, .68f, .72f, .16f), .018f, .05f, 3f);
            crackle = gameObject.AddComponent<AudioSource>();
            crackle.clip = B1HandSounds.Get(B1HandSound.Crackle);
            crackle.loop = true; crackle.playOnAwake = false; crackle.volume = 0; crackle.spatialBlend = 0;
            Shape();
        }

        void OnDestroy()
        {
            if (lighter != null) Destroy(lighter.gameObject);
        }

        // Returns a line for the toast. B1Hand lets the smoke out when a draw ends.
        public float Primary(bool hold, float dt, out string line)
        {
            line = null;
            float exhale = 0;
            float udt = Time.unscaledDeltaTime;
            if (State != Stage.Lit)
            {
                lighting = hold ? lighting + udt : 0;
                State = lighting > 0 ? Stage.Lighting : Stage.Unlit;
                mouth = Mathf.MoveTowards(mouth, hold ? 1 : 0, udt * 3f);
                lighterUp = Mathf.MoveTowards(lighterUp, hold ? 1 : 0, udt * 3.4f);
                if (lighting > .42f && !flinted) { flinted = true; B1Hand.Instance?.Play(B1HandSound.Flint, .6f); B1Hand.Instance?.Play(B1HandSound.Flame, .35f); }
                if (!hold) flinted = false;
                if (lighting > 1.15f)
                {
                    State = Stage.Lit; lighting = 0; flinted = false; inhaled = .8f;
                    line = "点着了。";
                }
            }
            else
            {
                lighterUp = Mathf.MoveTowards(lighterUp, 0, udt * 3.4f);
                mouth = Mathf.MoveTowards(mouth, hold ? 1 : 0, udt * 2.6f);
                if (hold && mouth > .85f) { inhaled = Mathf.Min(2.6f, inhaled + dt); Burn(dt / 45f); }
                if (!hold && inhaled > .25f && mouth < .7f)
                {
                    exhale = inhaled; inhaled = 0; Draws++;
                }
                Burn(dt / 260f);
            }
            float draw = State == Stage.Lit && hold && mouth > .85f ? 1 : 0;
            crackle.volume = Mathf.MoveTowards(crackle.volume, draw * .32f, udt * 2);
            if (crackle.volume > .001f && !crackle.isPlaying) crackle.Play(); else if (crackle.volume <= .001f && crackle.isPlaying) crackle.Stop();
            flicker = Mathf.Lerp(flicker, State == Stage.Lit ? (draw > 0 ? 3.6f : .9f + .25f * Mathf.PerlinNoise(Time.time * 3, 0)) : 0, udt * 6);
            Shape();
            return exhale;
        }

        void Burn(float amount)
        {
            float before = Length;
            Length = Mathf.Max(0, Length - amount);
            AshMm += (before - Length) * B1HandProps.PaperLength * 1000;
            if (AshMm > 11) { B1Hand.Instance?.DropAsh(parts.Tip.position, false); AshMm = 1.5f; }
        }

        // Stubbed out: the ember dies, the lighter goes back in the pocket.
        public void PutOut()
        {
            State = Stage.Unlit;
            flicker = 0; mouth = 0; lighterUp = 0; inhaled = 0; AshMm = 0;
            if (crackle != null) crackle.Stop();
            if (lighter != null) Destroy(lighter.gameObject);
            if (parts?.Grip != null) parts.Grip.gameObject.SetActive(false);
            Shape();
            // bent where it was pressed down
            if (parts != null) parts.Paper.localScale = new Vector3(1.15f, .7f, Mathf.Max(.01f, Length * .8f));
        }

        // Knocked off over the ashtray.
        public bool Flick()
        {
            if (State != Stage.Lit || AshMm < 1.2f) return false;
            B1Hand.Instance?.DropAsh(parts.Tip.position, true);
            AshMm = 0;
            Shape();
            return true;
        }

        void Shape()
        {
            if (parts == null) return;
            float paper = Mathf.Max(.0005f, Length * B1HandProps.PaperLength);
            parts.Paper.localScale = new Vector3(1, 1, Mathf.Max(.01f, Length));
            float end = B1HandProps.FilterLength + paper;
            parts.Ember.localPosition = new Vector3(0, 0, end);
            parts.Ember.gameObject.SetActive(State == Stage.Lit);
            bool ash = State == Stage.Lit && AshMm > .3f;
            parts.Ash.gameObject.SetActive(ash);
            parts.Ash.localPosition = new Vector3(0, 0, end + .0012f);
            parts.Ash.localScale = new Vector3(1, 1, Mathf.Max(.3f, AshMm));
            parts.Tip.localPosition = new Vector3(0, 0, end + .0015f + (ash ? AshMm * .001f : 0));
            var e = new Color(1f, .36f, .08f) * flicker;
            parts.EmberMat.SetColor("_EmissionColor", e);
            var em = trail.emission;
            em.rateOverTime = State == Stage.Lit ? (mouth > .5f ? 3 : 9) : 0;
        }

        public override void HandPose(Camera eye, out Vector3 position, out Quaternion rotation)
        {
            var cam = eye.transform;
            // down by the hip-pocket side, pointing ahead and a little up; to the lips while lighting and drawing
            var low = InView(eye, .67f, .16f, .3f);
            var lowRot = cam.rotation * Quaternion.Euler(-14, -38, 0);
            float near = Mathf.Max(eye.nearClipPlane + .012f, .03f);
            var lips = cam.position + cam.forward * near - cam.up * .062f + cam.right * .008f;
            var lipsRot = cam.rotation * Quaternion.Euler(-13, -7, 0);
            float m = Mathf.SmoothStep(0, 1, mouth);
            position = Vector3.Lerp(low, lips, m);
            rotation = Quaternion.Slerp(lowRot, lipsRot, m);
        }

        protected override void LateUpdate()
        {
            base.LateUpdate();
            var eye = B1Hand.Eye;
            if (lighter == null || eye == null) return;
            bool show = lighterUp > .01f && Held;
            if (lighter.gameObject.activeSelf != show) lighter.gameObject.SetActive(show);
            if (!show) return;
            var cam = eye.transform;
            // from below the bottom left up to under the tip, the flame once the wheel has gone round
            var tip = parts.Paper.TransformPoint(new Vector3(0, 0, .06f));
            var under = tip - Vector3.up * .088f - cam.forward * .004f;
            var away = InView(eye, .38f, -.15f, .28f);
            float u = Mathf.SmoothStep(0, 1, lighterUp);
            lighter.SetPositionAndRotation(Vector3.Lerp(away, under, u), Quaternion.LookRotation(Vector3.ProjectOnPlane(cam.forward, Vector3.up), Vector3.up) * Quaternion.Euler(0, 20, 6));
            bool lit = flinted && State == Stage.Lighting;
            if (flame.Flame.gameObject.activeSelf != lit) flame.Flame.gameObject.SetActive(lit);
            if (lit)
            {
                float f = .85f + .3f * Mathf.PerlinNoise(Time.time * 17, 1);
                flame.Flame.localScale = new Vector3(1, f, 1);
                flame.Light.intensity = .7f + .4f * f;
            }
        }
    }

    public enum B1TargetKind { Deck, KettleSwitch, TeaTin, Ashtray, Bin, Handheld }

    // A fixed thing the crosshair can rest on for the hand: the bedside deck's keys, the kettle base's switch, the tea
    // tin, the ashtray, the waste bin. What the left button does with each depends on what is in the hand (B1Hand).
    public sealed class B1HandTarget : MonoBehaviour
    {
        public B1TargetKind kind;
        public Func<B1Holdable, string> Hint;    // what the left button would do, for what is in the hand (null: nothing)
        public Func<B1Holdable, string> Use;     // does it; returns a line for the toast or null
        public B1Kettle Kettle;                  // for the switch
        readonly List<GameObject> butts = new List<GameObject>();

        public static readonly List<B1HandTarget> All = new List<B1HandTarget>();
        void OnEnable() => All.Add(this);
        void OnDisable() => All.Remove(this);

        // Already one of this kind here (the hand scans each scene as it loads).
        public static bool Near(B1TargetKind kind, Vector3 at)
        {
            foreach (var t in All) if (t != null && t.kind == kind && (t.Area.center - at).sqrMagnitude < .04f) return true;
            return false;
        }

        void OnDestroy()
        {
            foreach (var b in butts) if (b != null) Destroy(b);
        }

        // A stubbed-out cigarette left in the ashtray (the oldest goes when there are six).
        public void Keep(GameObject butt)
        {
            butts.Add(butt);
            if (butts.Count > 6) { if (butts[0] != null) Destroy(butts[0]); butts.RemoveAt(0); }
        }

        public Bounds Area
        {
            get
            {
                var c = GetComponent<Collider>();
                return c != null ? c.bounds : new Bounds(transform.position, Vector3.one * .1f);
            }
        }
    }
}
