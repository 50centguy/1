using System.Collections;
using System.Collections.Generic;
using System.Linq;
using BorderRepair.Controls;
using BorderRepair.FirstOrder;
using BorderRepair.TwoNight;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace BorderRepair.RepairProps
{
    // The player's right hand while walking the B1 and the street: one thing at a time, the same buttons as the bench's
    // tools. Aim the crosshair and click to take or work a thing; hold the left button for what takes time (drinking,
    // drawing on a cigarette, filling under the tap, pouring from the kettle); the right button puts down what is held
    // (on the spot under the crosshair, else back where it came from), stubs a cigarette out, or crumples a paper cup.
    // Q with an empty hand takes a cigarette out of the pocket. Going to the bench or the surgery, or taking a workpiece,
    // puts it all away at once. The small things (B1Fiddle) still work with the other hand; the dispenser and the thermos
    // fill what the hand holds. The hint under the crosshair is B1FiddleRuntime's; what is in the hand shows in a strip.
    public sealed class B1Hand : MonoBehaviour
    {
        public static B1Hand Instance { get; private set; }
        public static Camera Eye => Instance != null ? Instance.eye : null;

        public B1Holdable Held { get; private set; }
        public string AimLine { get; private set; }
        public bool AimLineCan { get; private set; } = true;
        public string StripText => strip != null && strip.activeSelf ? stripText.text : null;
        public bool Flowing { get; private set; }
        public int Smoked { get; private set; }
        public float Reach => walker != null ? walker.Reach + .35f : 1.65f;

        UnifiedClinicDirector clinic;
        FirstPersonWalker walker;
        Camera eye;
        AudioSource voice, flow;
        Transform holder, stream;
        ParticleSystem breath, ash;
        GameObject strip;
        Text stripText;
        readonly RaycastHit[] hits = new RaycastHit[16];
        float nextFind;

        Collider aimCollider;
        float aimDistance;
        B1Fiddle aimFiddle;
        B1HandTarget aimTarget;
        B1Holdable aimItem;
        B1ActivitySpot aimSpot;
        bool inReach;

        B1Fiddle pressedTap;
        B1Fiddle thermos;
        B1Vessel thermosCup;
        Vector3 thermosMug;
        float thermosPour = -1, thermosPoured;

        public static B1Hand Ensure()
        {
            if (Instance != null) return Instance;
            B1FiddleRuntime.Ensure();
            return new GameObject("B1 hand - what is held, its strip").AddComponent<B1Hand>();
        }

        void Awake()
        {
            Instance = this;
            holder = new GameObject("Held things").transform;
            holder.SetParent(transform, false);
            voice = gameObject.AddComponent<AudioSource>();
            voice.playOnAwake = false; voice.spatialBlend = 0;
            flow = gameObject.AddComponent<AudioSource>();
            flow.clip = B1HandSounds.Get(B1HandSound.Stream);
            flow.loop = true; flow.playOnAwake = false; flow.spatialBlend = 0; flow.volume = 0;
            stream = B1HandProps.Stream(transform);
            breath = B1HandProps.Puffs(transform, "Breath and smoke", -.02f, 1.1f);
            ash = B1HandProps.Puffs(transform, "Ash", .45f, 0);
            BuildStrip();
            SceneManager.sceneLoaded += Scan;
            for (int i = 0; i < SceneManager.sceneCount; i++) if (SceneManager.GetSceneAt(i).isLoaded) ScanScene(SceneManager.GetSceneAt(i));
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            SceneManager.sceneLoaded -= Scan;
        }

        // ------------------------------------------------------------ fixed things the hand uses: the ashtray, the bins

        void Scan(Scene scene, LoadSceneMode mode) => ScanScene(scene);

        void ScanScene(Scene scene)
        {
            foreach (var root in scene.GetRootGameObjects())
                foreach (var r in root.GetComponentsInChildren<Renderer>(true))
                {
                    if (r.name == "Ashtray" && r.transform.parent != null && r.transform.parent.name.StartsWith("Counter - night shift"))
                        Target(scene, r, B1TargetKind.Ashtray, "Ashtray (hand)", .012f, .022f);
                    else if (r.name == "Waste bin" || r.name == "Wheelie bin")
                        Target(scene, r, B1TargetKind.Bin, r.name + " (hand)", .01f, .03f);
                }
        }

        static void Target(Scene scene, Renderer r, B1TargetKind kind, string name, float pad, float rise)
        {
            var b = r.bounds;
            if (B1HandTarget.Near(kind, b.center)) return;
            var go = new GameObject(name);
            SceneManager.MoveGameObjectToScene(go, scene);
            go.transform.position = b.center + Vector3.up * rise * .5f;
            var box = go.AddComponent<BoxCollider>();
            box.size = b.size + new Vector3(pad * 2, rise, pad * 2);
            go.AddComponent<B1HandTarget>().kind = kind;
        }

        // ------------------------------------------------------------ each frame

        void Find()
        {
            if (clinic != null && walker != null && eye != null) return;
            if (Time.unscaledTime < nextFind) return;
            nextFind = Time.unscaledTime + 1;
            if (clinic == null) clinic = FindFirstObjectByType<UnifiedClinicDirector>();
            if (clinic == null || !clinic.Initialized) return;
            var rig = clinic.Robot != null && clinic.Robot.Flow != null ? clinic.Robot.Flow.Rig : null;
            if (rig == null) return;
            eye = rig.Cam;
            walker = rig.Walker;
        }

        void Update()
        {
            if (Held == null) Held = null;   // destroyed with its scene
            Find();
            bool ready = clinic != null && clinic.Initialized && walker != null && eye != null;
            bool away = !ready || !clinic.RoomWalking || clinic.HandlingWorkItem;
            if (away && Held != null) Stow();
            bool roaming = !away && clinic.CanAimAtWorkSurface && RepairPropLauncher.Current?.MenuOpen != true && ClinicCallRuntime.Current?.Active != true;
            Aim(roaming);
            bool flowing = false, hold = false;
            if (thermosPour >= 0) { ThermosPour(); flowing = thermosPour >= 0 && thermos != null && thermos.PourFlow > 0; }
            if (roaming) flowing |= Act(out hold);
            if (!flowing) StopFlow();
            Flowing = flowing;
            Tick(hold);
            ShowStrip();
        }

        void Aim(bool roaming)
        {
            aimCollider = null; aimFiddle = null; aimTarget = null; aimItem = null; aimSpot = null; inReach = false; aimDistance = 0;
            if (!roaming) { AimLine = null; AimLineCan = true; return; }
            var from = walker.Eye;
            int n = Physics.RaycastNonAlloc(from.position, from.forward, hits, 6, ~0, QueryTriggerInteraction.Ignore);
            System.Array.Sort(hits, 0, n, HitOrder.Instance);
            for (int i = 0; i < n; i++)
            {
                var c = hits[i].collider;
                if (c is CharacterController || c.gameObject.layer == 2 || c.GetComponent<FirstPersonBlocker>() != null) continue;
                if (c.transform.IsChildOf(holder) || (Held != null && c.transform.IsChildOf(Held.transform))) continue;
                aimCollider = c;
                aimDistance = hits[i].distance;
                break;
            }
            if (aimCollider != null)
            {
                inReach = aimDistance <= Reach;
                aimFiddle = aimCollider.GetComponentInParent<B1Fiddle>();
                if (aimFiddle == null)
                {
                    aimTarget = aimCollider.GetComponentInParent<B1HandTarget>();
                    aimItem = aimCollider.GetComponentInParent<B1Holdable>();
                    if (aimItem == Held) aimItem = null;
                }
            }
            aimSpot = SpotUnderCrosshair();
            AimLine = Hint(out bool can);
            AimLineCan = can;
        }

        sealed class HitOrder : IComparer<RaycastHit>
        {
            public static readonly HitOrder Instance = new HitOrder();
            public int Compare(RaycastHit a, RaycastHit b) => a.distance.CompareTo(b.distance);
        }

        // A free place for what is held, near the line of sight and within reach.
        B1ActivitySpot SpotUnderCrosshair()
        {
            if (Held == null || Held.Disposable) return null;
            var o = walker.Eye.position;
            var f = walker.Eye.forward;
            B1ActivitySpot best = null;
            float bestOff = float.MaxValue;
            foreach (var s in B1ActivitySpot.All)
            {
                if (s == null || !s.Accepts(Held) || !s.Free) continue;
                var v = s.Surface + Vector3.up * .03f - o;
                float along = Vector3.Dot(v, f);
                if (along < .1f || v.magnitude > Reach + .1f) continue;
                float off = (v - f * along).magnitude;
                if (off > Mathf.Max(.09f, along * .1f) || off >= bestOff) continue;
                bestOff = off;
                best = s;
            }
            return best;
        }

        string Hint(out bool can)
        {
            can = true;
            if (aimFiddle != null || thermosPour >= 0) return null;   // B1FiddleRuntime words the fiddles (HintFor)
            if (Held == null)
            {
                if (aimItem != null && aimItem.Resting)
                {
                    if (!inReach) { can = false; return "够不着：走近一点"; }
                    return "左键：拿起" + aimItem.Label;
                }
                if (aimTarget == null) return null;
                if (aimTarget.kind == B1TargetKind.TeaTin) { can = false; return "茶叶罐（拿着杯子来放茶包）"; }
                var h = aimTarget.Hint?.Invoke(null);
                if (h == null) return null;
                if (!inReach) { can = false; return "够不着：走近一点"; }
                if (h.StartsWith("底座")) can = false;
                return h;
            }
            if (aimTarget != null && inReach)
            {
                switch (aimTarget.kind)
                {
                    case B1TargetKind.TeaTin:
                        if (Held is B1Vessel { Kind: B1VesselKind.Mug } m)
                        {
                            if (m.TeaBag) { can = false; return "杯里已经有茶包了"; }
                            return "左键：往杯里放一个茶包";
                        }
                        break;
                    case B1TargetKind.Ashtray:
                        if (Held is B1Cigarette c && c.State == B1Cigarette.Stage.Lit) return "左键：弹烟灰 · 右键：在烟灰缸里掐灭";
                        break;
                    case B1TargetKind.Bin:
                        if (Held is B1Vessel { Kind: B1VesselKind.PaperCup }) return "左键 / 右键：扔进垃圾桶";
                        break;
                    default:
                        var h = aimTarget.Hint?.Invoke(Held);
                        if (h != null) { if (h.StartsWith("底座")) can = false; return h; }
                        break;
                }
            }
            if (aimItem != null && aimItem.Resting && inReach)
            {
                if (Held is B1Kettle k && aimItem is B1Vessel { Kind: B1VesselKind.Mug } cup)
                {
                    if (k.Empty) { can = false; return "壶里没水"; }
                    if (cup.Full) { can = false; return "杯子满了"; }
                    return "按住左键：往杯里倒" + (k.Temperature > 90 ? "开水" : k.Temperature > 50 ? "热水" : "凉水") + $"（{k.Temperature:0}°C）";
                }
                can = false;
                return "手上拿着" + Held.Label;
            }
            if (aimSpot != null)
                return aimSpot.place == B1ActivityPlace.KettleBase ? "右键：放回底座" : aimSpot.place == B1ActivityPlace.Coaster ? "右键：放回杯垫" : "右键：放在这里";
            return null;
        }

        // For B1FiddleRuntime: what the dispenser and the thermos do for what is in the hand.
        public string HintFor(B1Fiddle f, out bool can)
        {
            can = true;
            if (f == null) return null;
            if (f.kind == B1FiddleKind.WaterDispenser)
            {
                if (Held == null) return "左键：抽个纸杯接水";
                if (Held is IB1Fillable fill)
                {
                    if (fill.Full) { can = false; return Held.Label + "满了"; }
                    return Held is B1Kettle ? "按住左键：往壶里接水" : "按住左键：接凉水";
                }
                can = false;
                return "手上拿着" + Held.Label;
            }
            if (f.kind == B1FiddleKind.Thermos && Held is B1Vessel { Kind: B1VesselKind.Mug } mug)
            {
                if (thermosPour >= 0) return null;
                if (mug.Full) { can = false; return "杯子满了"; }
                return "左键：往杯里倒保温瓶里的茶";
            }
            return null;
        }

        public bool Claims(B1Fiddle f) => f != null &&
            (f.kind == B1FiddleKind.WaterDispenser || (f.kind == B1FiddleKind.Thermos && Held is B1Vessel { Kind: B1VesselKind.Mug }));

        bool Act(out bool primary)
        {
            primary = false;
            bool left = RepairInput.LeftPressed && !walker.ClickConsumedThisFrame;
            bool hold = RepairInput.LeftHeld;
            bool right = RepairInput.RightPressed;
            var kb = Keyboard.current;
            bool q = kb != null && !FirstOrderInput.TextInputFocused && kb.qKey.wasPressedThisFrame;

            if (Held == null)
            {
                if (left && inReach)
                {
                    if (aimFiddle != null) { if (aimFiddle.kind == B1FiddleKind.WaterDispenser) TakePaperCup(aimFiddle); }
                    else if (aimItem != null && aimItem.Resting) Take(aimItem);
                    else if (aimTarget != null && aimTarget.Use != null) Say(aimTarget.Use(null));
                }
                if (q && Held == null) TakeCigarette();
                return false;
            }

            bool flowing = false, busy = thermosPour >= 0;
            if (!busy && inReach && aimFiddle != null)
            {
                busy = true;
                if (aimFiddle.kind == B1FiddleKind.WaterDispenser && Held is IB1Fillable fill && hold && !fill.Full) flowing = FillAt(aimFiddle, fill);
                else if (aimFiddle.kind == B1FiddleKind.Thermos && Held is B1Vessel { Kind: B1VesselKind.Mug } mug && left && !mug.Full) PourFromThermos(aimFiddle, mug);
            }
            else if (!busy && inReach && aimTarget != null)
            {
                switch (aimTarget.kind)
                {
                    case B1TargetKind.TeaTin:
                        if (Held is B1Vessel { Kind: B1VesselKind.Mug } m) { busy = true; if (left) AddTeaBag(m); }
                        break;
                    case B1TargetKind.Ashtray:
                        if (Held is B1Cigarette c && c.State == B1Cigarette.Stage.Lit) { busy = true; if (left && c.Flick()) Play(B1HandSound.Stub, .15f); }
                        break;
                    case B1TargetKind.Bin:
                        if (Held is B1Vessel { Kind: B1VesselKind.PaperCup } p) { busy = true; if (left) { Toss(p, aimTarget); return false; } }
                        break;
                    default:
                        if (aimTarget.Hint?.Invoke(Held) != null) { busy = true; if (left) Say(aimTarget.Use?.Invoke(Held)); }
                        break;
                }
            }
            else if (!busy && inReach && aimItem != null && aimItem.Resting)
            {
                busy = true;
                if (Held is B1Kettle k && aimItem is B1Vessel { Kind: B1VesselKind.Mug } cup && hold && !k.Empty && !cup.Full) flowing = PourKettle(k, cup);
            }
            if (Held == null) return flowing;
            primary = !busy && hold;
            if (right) PutDown();
            else if (q && Held is B1Cigarette { State: B1Cigarette.Stage.Unlit } cig) Pocket(cig, "烟收回了烟盒。");
            return flowing;
        }

        // What is held goes on with itself: the cup comes up to the lips, the cigarette burns.
        void Tick(bool hold)
        {
            float dt = Time.deltaTime;
            switch (Held)
            {
                case B1Vessel v:
                    Say(v.Drink(hold, dt));
                    break;
                case B1Cigarette c:
                    float drawn = c.Primary(hold, dt, out var line);
                    Say(line);
                    if (drawn > 0) StartCoroutine(Exhale(drawn));
                    if (c.State == B1Cigarette.Stage.Lit && c.BurntDown)
                    {
                        Say("烟烧到过滤嘴了。");
                        StubOut(c, NearestTarget(B1TargetKind.Ashtray, 1.3f));
                    }
                    break;
            }
        }

        // ------------------------------------------------------------ taking and putting down

        void Take(B1Holdable item)
        {
            Held = item;
            item.TakeIntoHand();
        }

        void TakePaperCup(B1Fiddle dispenser)
        {
            var stack = dispenser.Stack != null ? dispenser.Stack.GetComponentInChildren<Renderer>() : null;
            var from = stack != null ? new Vector3(stack.bounds.center.x, stack.bounds.max.y - .09f, stack.bounds.center.z) : dispenser.transform.position;
            var go = new GameObject("Paper cup");
            go.transform.SetParent(holder, false);
            var parts = B1HandProps.PaperCup(go.transform);
            var cup = go.AddComponent<B1Vessel>();
            cup.SetUp(B1VesselKind.PaperCup, 200, B1HandProps.PaperCupRim,
                level =>
                {
                    parts.Liquid.gameObject.SetActive(level > .01f);
                    float y = Mathf.Lerp(4.4f, 84f, level), radius = Mathf.Lerp(26f, 34.6f, (y - 4) / 82.5f);
                    parts.Liquid.localPosition = new Vector3(0, y * .001f, 0);
                    parts.Liquid.localScale = new Vector3(radius, 1, radius);
                },
                colour => parts.LiquidMat.SetColor("_BaseColor", colour),
                grip => parts.Grip.gameObject.SetActive(grip));
            Held = cup;
            cup.TakeIntoHand(from, Quaternion.identity);
            voice.PlayOneShot(B1FiddleSounds.Get(B1FiddleSound.Rustle), .2f);
        }

        void TakeCigarette()
        {
            var go = new GameObject("Cigarette");
            go.transform.SetParent(holder, false);
            var cig = go.AddComponent<B1Cigarette>();
            cig.SetUp();
            var cam = eye.transform;
            Held = cig;
            cig.TakeIntoHand(cam.position - cam.up * .45f + cam.right * .16f + cam.forward * .12f, cam.rotation);
            voice.PlayOneShot(B1FiddleSounds.Get(B1FiddleSound.Rustle), .14f);
        }

        void PutDown()
        {
            switch (Held)
            {
                case B1Cigarette c:
                    if (c.State == B1Cigarette.Stage.Lit) StubOut(c, aimTarget != null && aimTarget.kind == B1TargetKind.Ashtray && inReach ? aimTarget : null);
                    else Pocket(c, "烟收回了烟盒。");
                    return;
                case B1Vessel { Kind: B1VesselKind.PaperCup } p:
                    Toss(p, aimTarget != null && aimTarget.kind == B1TargetKind.Bin && inReach ? aimTarget : NearestTarget(B1TargetKind.Bin, 2.6f));
                    return;
            }
            var item = Held;
            var spot = aimSpot;
            if (spot == null && item.RestSpot != null && item.RestSpot.Free && Within(item.RestSpot)) spot = item.RestSpot;
            if (spot == null && item.HomeSpot != null && item.HomeSpot.Free && Within(item.HomeSpot)) spot = item.HomeSpot;
            if (spot == null) { Say("这里放不下：对准台面上的空位，或者回到原来放它的地方。"); return; }
            Held = null;
            item.PutOn(spot, false);
        }

        bool Within(B1ActivitySpot s) => Vector3.Distance(walker.Eye.position, s.Surface) <= Reach + .1f;

        // Going to the bench or the surgery, or taking a workpiece: what is held goes back at once.
        void Stow()
        {
            var item = Held;
            Held = null;
            StopFlow();
            thermosPour = -1;
            switch (item)
            {
                case B1Cigarette c:
                    if (c.State == B1Cigarette.Stage.Lit) { Say("先把烟掐了。"); Smoked++; }
                    Remove(c);
                    return;
                case B1Vessel { Kind: B1VesselKind.PaperCup } p:
                    Remove(p);
                    return;
            }
            var spot = item.RestSpot != null && item.RestSpot.Free ? item.RestSpot
                : item.HomeSpot != null && item.HomeSpot.Free ? item.HomeSpot : item.RestSpot ?? item.HomeSpot;
            item.PutOn(spot, true);
        }

        static void Remove(B1Holdable item)
        {
            item.Discard();
            Destroy(item.gameObject);
        }

        void Pocket(B1Cigarette c, string line)
        {
            Held = null;
            Say(line);
            Remove(c);
        }

        B1HandTarget NearestTarget(B1TargetKind kind, float within)
        {
            B1HandTarget best = null;
            float d = within;
            foreach (var t in B1HandTarget.All)
            {
                if (t == null || t.kind != kind) continue;
                float e = Vector3.Distance(t.Area.center, walker != null ? walker.Eye.position : transform.position);
                if (e < d) { d = e; best = t; }
            }
            return best;
        }

        void Toss(B1Vessel cup, B1HandTarget bin)
        {
            Held = null;
            cup.Discard();
            B1HandProps.Crush(cup.transform);
            Play(B1HandSound.Crumple, .5f);
            if (bin != null)
            {
                var a = bin.Area;
                StartCoroutine(Arc(cup.transform, new Vector3(a.center.x, a.max.y - .02f, a.center.z), .45f, null));
                Say("纸杯揉成一团，扔进了垃圾桶。");
            }
            else
            {
                StartCoroutine(Arc(cup.transform, cup.transform.position - eye.transform.up * .4f + eye.transform.right * .15f, .3f, null));
                Say("纸杯揉成一团，塞进了兜里。");
            }
        }

        void StubOut(B1Cigarette c, B1HandTarget ashtray)
        {
            Held = null;
            Smoked++;
            c.PutOut();
            c.Discard();
            if (ashtray != null)
            {
                var a = ashtray.Area;
                var at = new Vector3(a.center.x + Random.Range(-.022f, .022f), a.min.y + .016f, a.center.z + Random.Range(-.022f, .022f));
                PlayAt(B1HandSound.Stub, at, .5f);
                StartCoroutine(Arc(c.transform, at, .35f, ashtray));
            }
            else
            {
                Play(B1HandSound.Stub, .35f);
                Say("在鞋底摁灭了，烟头揣进兜里。");
                Destroy(c.gameObject);
            }
        }

        IEnumerator Arc(Transform t, Vector3 to, float seconds, B1HandTarget keepIn)
        {
            var from = t.position;
            var fromRot = t.rotation;
            var lying = Quaternion.Euler(0, Random.Range(0f, 360f), 0) * Quaternion.Euler(0, 0, 0);
            for (float k = 0; k < seconds && t != null; k += Time.deltaTime)
            {
                float u = k / seconds;
                t.position = Vector3.Lerp(from, to, u) + Vector3.up * Mathf.Sin(u * Mathf.PI) * .12f;
                t.rotation = Quaternion.Slerp(fromRot, lying, u);
                if (keepIn == null) t.localScale = Vector3.one * Mathf.Lerp(1, .6f, u);
                yield return null;
            }
            if (t == null) yield break;
            if (keepIn != null)
            {
                // the butt stays in the ashtray
                t.SetParent(null, true);
                SceneManager.MoveGameObjectToScene(t.gameObject, keepIn.gameObject.scene);
                t.SetPositionAndRotation(to, lying);
                keepIn.Keep(t.gameObject);
            }
            else Destroy(t.gameObject);
        }

        // ------------------------------------------------------------ water

        bool FillAt(B1Fiddle tap, IB1Fillable fill)
        {
            var item = (B1Holdable)fill;
            var spout = tap.Spout;
            var toTap = Vector3.ProjectOnPlane(spout - walker.Eye.position, Vector3.up);
            toTap = toTap.sqrMagnitude > 1e-4f ? toTap.normalized : Vector3.forward;
            Vector3 pos;
            Quaternion rot;
            if (item is B1Kettle)
            {
                // too tall to go under the tap: tipped back with its top under the water, the spout to one side
                rot = Quaternion.LookRotation(toTap, Vector3.up) * Quaternion.Euler(50, 0, 0) * Quaternion.Euler(0, -90, 0);
                pos = spout + Vector3.down * .03f - toTap * .02f - rot * new Vector3(0, .2f, 0);
            }
            else
            {
                // just clear of the dispenser's front, the water still falling well inside the rim
                rot = Quaternion.LookRotation(toTap, Vector3.up) * Quaternion.Euler(0, -15, 0);
                pos = spout + Vector3.down * (.022f + fill.RimHeight) - toTap * .025f;
            }
            item.Override(pos, rot);
            if (pressedTap != tap) { ReleaseTap(); pressedTap = tap; tap.PressTap(true); }
            if (item.OverrideWeight < .9f) { stream.gameObject.SetActive(false); return true; }
            fill.Fill((item is B1Kettle ? 130f : 55f) * Time.deltaTime, 12f, 0);
            B1HandProps.Span(stream, spout, Below(spout, Surface(item, fill)), .0032f);
            Flow(.32f, 1);
            return true;
        }

        bool PourKettle(B1Kettle k, B1Vessel cup)
        {
            var mouth = cup.transform.TransformPoint(new Vector3(0, cup.RimHeight, 0));
            var view = Vector3.ProjectOnPlane(cup.transform.position - walker.Eye.position, Vector3.up);
            view = view.sqrMagnitude > 1e-4f ? view.normalized : Vector3.forward;
            // the kettle to the right of the cup, its spout across over the rim and tipped down
            var rot = Quaternion.LookRotation(Quaternion.Euler(0, -80, 0) * view, Vector3.up) * Quaternion.Euler(48, 0, 0);
            var pos = mouth + Vector3.up * .085f - rot * k.transform.InverseTransformPoint(k.SpoutTip);
            k.Override(pos, rot);
            if (k.OverrideWeight < .9f) { stream.gameObject.SetActive(false); return true; }
            float taken = k.Drain(70f * Time.deltaTime);
            cup.Fill(taken, k.Temperature, 0);
            B1HandProps.Span(stream, k.SpoutTip, Below(k.SpoutTip, Surface(cup, cup)), .004f);
            Flow(.3f, k.Temperature > 90 ? 1.1f : 1);
            return true;
        }

        // Water falls straight down.
        static Vector3 Below(Vector3 from, Vector3 surface) => new Vector3(from.x, Mathf.Min(surface.y, from.y - .005f), from.z);

        static Vector3 Surface(B1Holdable item, IB1Fillable fill)
        {
            float level = fill is B1Vessel v ? v.Level : fill is B1Kettle k ? k.Level : 0;
            float y = item is B1Kettle ? fill.RimHeight - .02f : Mathf.Lerp(.006f, fill.RimHeight - .004f, level);
            return item.transform.TransformPoint(new Vector3(0, y, 0));
        }

        void Flow(float volume, float pitch)
        {
            flow.pitch = pitch;
            flow.volume = Mathf.MoveTowards(flow.volume, volume, Time.unscaledDeltaTime * 2);
            if (!flow.isPlaying) flow.Play();
        }

        void StopFlow()
        {
            if (stream.gameObject.activeSelf) stream.gameObject.SetActive(false);
            ReleaseTap();
            if (flow.isPlaying)
            {
                flow.volume = Mathf.MoveTowards(flow.volume, 0, Time.unscaledDeltaTime * 3);
                if (flow.volume <= .001f) flow.Stop();
            }
        }

        void ReleaseTap()
        {
            if (pressedTap != null) pressedTap.PressTap(false);
            pressedTap = null;
        }

        void PourFromThermos(B1Fiddle flask, B1Vessel mug)
        {
            if (!flask.TipFlask(TipToward(flask), out thermosMug)) return;
            thermos = flask;
            thermosCup = mug;
            thermosPour = 0;
            thermosPoured = 0;
        }

        // Which way the flask tips: towards the player, but clear of the ashtray beside it and of its own cup set aside.
        Vector3 TipToward(B1Fiddle flask)
        {
            var at = flask.item.position;
            var toPlayer = Vector3.ProjectOnPlane(walker.Eye.position - at, Vector3.up).normalized;
            var avoid = new List<Vector3> { flask.CapAside };
            foreach (var t in B1HandTarget.All)
                if (t != null && t.kind == B1TargetKind.Ashtray && Vector3.Distance(t.Area.center, at) < .6f) avoid.Add(t.Area.center);
            Vector3 best = toPlayer;
            float bestScore = float.MinValue;
            for (int a = -75; a <= 75; a += 15)
            {
                var d = Quaternion.Euler(0, a, 0) * toPlayer;
                var mug = at + d * .23f;
                float clear = avoid.Min(p => Vector3.ProjectOnPlane(p - mug, Vector3.up).magnitude);
                float score = Mathf.Min(clear, .16f) + .02f * Vector3.Dot(d, toPlayer);
                if (score > bestScore) { bestScore = score; best = d; }
            }
            return best;
        }

        // The mug held beside the flask while it tips over it, then back in the hand.
        void ThermosPour()
        {
            if (thermos == null || thermosCup == null || Held != thermosCup) { thermosPour = -1; return; }
            thermosPour += Time.deltaTime;
            var look = Vector3.ProjectOnPlane(thermosMug - walker.Eye.position, Vector3.up);
            thermosCup.Override(thermosMug, Quaternion.LookRotation(look.sqrMagnitude > 1e-4f ? look.normalized : Vector3.forward, Vector3.up) * Quaternion.Euler(0, -15, 0));
            if (thermos.PourFlow > 0 && !thermosCup.Full)
            {
                float want = 280f * thermos.PourFlow * Time.deltaTime;
                thermosCup.Fill(want, 64f, .85f);
                thermosPoured += want;
                B1HandProps.Span(stream, thermos.FlaskMouth, Below(thermos.FlaskMouth, Surface(thermosCup, thermosCup)), .0035f);
                Flow(.22f, .9f);
            }
            else if (stream.gameObject.activeSelf) stream.gameObject.SetActive(false);
            if (!thermos.Busy && thermosPour > .3f)
            {
                thermosPour = -1;
                Say(thermosPoured > 1 ? "保温瓶里的茶倒进了杯里，还温着。" : null);
            }
        }

        void AddTeaBag(B1Vessel mug)
        {
            if (!mug.AddTeaBag()) { Say("杯里已经有茶包了。"); return; }
            Play(B1HandSound.Plop, .5f);
            Say(mug.Empty ? "放了一个茶包。去烧点开水。" : mug.Temperature > 60 ? "放了一个茶包，茶色慢慢洇开。" : "放了一个茶包。水是凉的，泡不太开。");
        }

        // ------------------------------------------------------------ smoke and breath

        IEnumerator Exhale(float drawn)
        {
            yield return new WaitForSeconds(.3f);
            if (eye == null) yield break;
            Play(B1HandSound.Exhale, .32f);
            var cam = eye.transform;
            bool outdoors = !Indoors(cam.position);
            int n = Mathf.RoundToInt(Mathf.Lerp(8, 22, drawn / 2.6f));
            var ep = new ParticleSystem.EmitParams();
            for (int i = 0; i < n; i++)
            {
                if (eye == null) yield break;
                cam = eye.transform;
                ep.position = cam.position + cam.forward * .16f - cam.up * .05f + Random.insideUnitSphere * .012f;
                ep.velocity = cam.forward * Random.Range(.35f, .7f) + Vector3.up * .05f + Random.insideUnitSphere * .07f;
                ep.startSize = Random.Range(.03f, .055f) * (outdoors ? 1.5f : 1);
                ep.startLifetime = Random.Range(1.8f, 2.9f) * (outdoors ? 1.2f : 1);
                // outside it is half breath in the cold
                ep.startColor = outdoors ? new Color(.88f, .89f, .92f, .38f) : new Color(.74f, .76f, .79f, .25f);
                ep.rotation = Random.Range(0f, 360f);
                breath.Emit(ep, 1);
                if (i % 2 == 1) yield return null;
            }
        }

        // The B1, its back room and the stair: anywhere else is the street.
        public static bool Indoors(Vector3 p) => p.x > -2.25f && p.x < 5.3f && p.z > -3.75f && p.z < 6f && p.y < 2.75f;

        public void DropAsh(Vector3 at, bool flick)
        {
            var ep = new ParticleSystem.EmitParams();
            for (int i = 0; i < (flick ? 7 : 4); i++)
            {
                ep.position = at + Random.insideUnitSphere * .003f;
                ep.velocity = (flick ? Vector3.down * .3f : Vector3.down * .05f) + Random.insideUnitSphere * .05f;
                ep.startSize = Random.Range(.004f, .009f);
                ep.startLifetime = Random.Range(.6f, 1.1f);
                ep.startColor = new Color(.5f, .5f, .5f, .9f);
                ash.Emit(ep, 1);
            }
        }

        // ------------------------------------------------------------ sound, lines, the strip

        public void Play(B1HandSound s, float volume)
        {
            if (voice != null) voice.PlayOneShot(B1HandSounds.Get(s), volume);
        }

        public void PlayAt(B1HandSound s, Vector3 at, float volume) => AudioSource.PlayClipAtPoint(B1HandSounds.Get(s), at, volume);

        static void Say(string line)
        {
            if (!string.IsNullOrEmpty(line)) B1FiddleRuntime.Instance?.Toast(line);
        }

        void ShowStrip()
        {
            bool show = Held != null && !Held.Gone;
            if (strip.activeSelf != show) strip.SetActive(show);
            if (!show) return;
            ((RectTransform)strip.transform).anchoredPosition = new Vector2(0, ClinicTutorialRuntime.Above(104));
            string text = "手上：" + Held.Label + (Held.Status != null ? "（" + Held.Status + "）" : "") + "　　" + Held.Controls;
            if (stripText.text == text) return;
            stripText.text = text;
            ((RectTransform)strip.transform).sizeDelta = new Vector2(stripText.preferredWidth + 36, 30);
        }

        void BuildStrip()
        {
            var canvasGo = new GameObject("B1 hand UI", typeof(Canvas), typeof(CanvasScaler));
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 31;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1600, 900); scaler.matchWidthOrHeight = .5f;
            strip = new GameObject("Held strip", typeof(RectTransform), typeof(Image));
            strip.transform.SetParent(canvasGo.transform, false);
            var rect = (RectTransform)strip.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(.5f, 0); rect.pivot = new Vector2(.5f, 0); rect.anchoredPosition = new Vector2(0, 104); rect.sizeDelta = new Vector2(300, 30);
            var back = strip.GetComponent<Image>(); back.raycastTarget = false; back.color = new Color(.045f, .078f, .077f, .82f);
            var label = new GameObject("Text", typeof(RectTransform), typeof(global::BorderRepair.LocalizedText));
            label.transform.SetParent(strip.transform, false);
            var lr = (RectTransform)label.transform;
            lr.anchorMin = Vector2.zero; lr.anchorMax = Vector2.one; lr.offsetMin = lr.offsetMax = Vector2.zero;
            stripText = label.GetComponent<Text>();
            stripText.font = Font.CreateDynamicFontFromOSFont(new[] { "Microsoft YaHei", "Microsoft YaHei UI", "SimHei", "PingFang SC", "Noto Sans CJK SC", "Arial" }, 15);
            stripText.fontSize = 15; stripText.alignment = TextAnchor.MiddleCenter; stripText.raycastTarget = false;
            stripText.horizontalOverflow = HorizontalWrapMode.Overflow;
            stripText.color = new Color(.93f, .89f, .74f);
            strip.SetActive(false);
        }
    }
}
