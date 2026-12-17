using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BorderRepair.RepairProps
{
    // The parcel drone that hovers over the street, come down to the B1's gate: a copy of it flies (the one over the
    // street is hidden meanwhile), with a hoist on a short boom so that the cargo reaches through the gate and the rotors
    // stay outside. It lives in the district scene and is gone once it has flown back up.
    [AddComponentMenu("")]
    internal sealed class CourierDrone : MonoBehaviour
    {
        const string StreetDrone = "Cyber - delivery drone";
        const float Reach = .62f, TipBelow = .08f;
        public const float CarryDrop = .25f;
        /// <summary>Over the street, in front of the canopy: where a cargo can be changed out of the room's sight.</summary>
        static readonly Vector3 Street = new Vector3(1.9f, 4.9f, -10.6f);
        static readonly Vector3[] Stairs = { new Vector3(.06f, 3.05f, -10f), new Vector3(.05f, 2.75f, -8.2f), new Vector3(.05f, 2.4f, -6.5f) };
        /// <summary>Waiting place over the landing, outside the gate.</summary>
        static readonly Vector3 Landing = new Vector3(0, 2.2f, -5.4f);

        Transform street, line, hook;
        CargoSling sling;
        Vector3 rest, at, velocity;
        float drop = CarryDrop, bank;
        Vector3 bankAxis = Vector3.right;
        AudioSource hum;
        AudioClip humClip;

        Vector3 Tip => transform.TransformPoint(0, -TipBelow, Reach);
        /// <summary>At the end of its last flight.</summary>
        public bool Waiting { get; private set; }

        static Transform Find()
        {
            var district = SceneManager.GetSceneByPath(Berth04Playable.DistrictScene);
            if (!district.isLoaded) return null;
            foreach (var root in district.GetRootGameObjects())
                foreach (var t in root.GetComponentsInChildren<Transform>(true))
                    if (t.name == StreetDrone) return t;
            return null;
        }

        /// <summary>Takes off from its place over the street. Null when there is no such drone.</summary>
        public static CourierDrone Launch()
        {
            var street = Find();
            var body = street != null ? street.Find("Drone body") : null;
            if (body == null) return null;
            var host = new GameObject("Courier drone (runtime only)");
            SceneManager.MoveGameObjectToScene(host, street.gameObject.scene);
            host.transform.position = body.position;
            var drone = host.AddComponent<CourierDrone>();
            drone.Build(street);
            return drone;
        }

        void Build(Transform from)
        {
            street = from;
            rest = at = transform.position;
            var craft = Instantiate(from.gameObject, from.position, from.rotation, transform);
            craft.SetActive(true);
            Material dark = null;
            foreach (var part in craft.GetComponentsInChildren<Transform>(true).ToArray())
            {
                if (part.name == "Tether" || part.name == "Parcel" || part.name == "Snow on parcel") { part.gameObject.SetActive(false); Destroy(part.gameObject); continue; }
                if (part.name == "Drone arm" && part.TryGetComponent<Renderer>(out var arm)) dark = arm.sharedMaterial;
            }
            // The copy starts as the join left the original: hidden and unlit while the gate is out of view.
            foreach (var r in craft.GetComponentsInChildren<Renderer>(true)) r.forceRenderingOff = false;
            foreach (var l in craft.GetComponentsInChildren<Light>(true)) l.enabled = true;
            foreach (var c in craft.GetComponentsInChildren<Collider>(true)) Destroy(c);
            Rod(transform, new Vector3(0, -.06f, -.16f), new Vector3(0, -TipBelow, Reach), .011f, dark);
            Rod(transform, new Vector3(0, .05f, .02f), new Vector3(0, -TipBelow, Reach - .05f), .004f, dark);   // stay
            line = Rod(transform, Vector3.zero, Vector3.up, .003f, dark);
            hook = Part(PrimitiveType.Cube, transform, dark);
            hook.localScale = new Vector3(.06f, .018f, .03f);
            sling = new CargoSling(transform, dark);
            from.gameObject.SetActive(false);

            humClip = Hum();
            hum = gameObject.AddComponent<AudioSource>();
            hum.clip = humClip; hum.loop = true; hum.volume = .3f; hum.spatialBlend = 1; hum.dopplerLevel = 0;
            hum.rolloffMode = AudioRolloffMode.Linear; hum.minDistance = .8f; hum.maxDistance = 11f;
            hum.Play();
        }

        void OnDestroy()
        {
            if (street != null && street.gameObject.scene.isLoaded) street.gameObject.SetActive(true);
            if (humClip != null) Destroy(humClip);
        }

        // ---- cargo -------------------------------------------------------------------------------------------------

        public void Attach(CourierCargo what, float seconds = 0) { sling.Take(what, seconds); Hang(0); }
        public void Detach() => sling.Let();

        /// <summary>The hook's height, by how far it is below the boom's tip.</summary>
        public IEnumerator Hoist(float to, float seconds)
        {
            float from = drop;
            for (float t = 0; t < seconds; t += Time.deltaTime) { drop = Mathf.Lerp(from, to, Mathf.SmoothStep(0, 1, t / seconds)); yield return null; }
            drop = to;
        }

        public float DropTo(float worldY) => Mathf.Max(.02f, Tip.y - worldY);

        // ---- flight ------------------------------------------------------------------------------------------------

        public IEnumerator Arrive() => Fly(3.2f, rest, Street, Stairs[0], Stairs[1], Stairs[2], Landing);
        public IEnumerator ReturnFromStreet() => Fly(3.2f, Street, Stairs[0], Stairs[1], Stairs[2], Landing);
        public IEnumerator BackToStreet() => Fly(3f, at, Landing, Stairs[2], Stairs[1], Stairs[0], Street);
        /// <summary>The boom's tip over a point, the drone well above it.</summary>
        public IEnumerator Over(Vector3 point) => Fly(.9f, at, new Vector3(point.x, point.y + .75f + TipBelow, point.z - Reach));

        public IEnumerator Leave()
        {
            yield return Fly(3.2f, at, Landing, Stairs[2], Stairs[1], Stairs[0], Street, rest);
            Destroy(gameObject);
        }

        IEnumerator Fly(float speed, params Vector3[] p)
        {
            Waiting = false;
            float length = 0;
            for (int i = 1; i < p.Length; i++) length += Vector3.Distance(p[i - 1], p[i]);
            float seconds = length / speed + .8f;
            for (float t = 0; t < seconds; t += Time.deltaTime)
            {
                at = Curve(p, length * Mathf.SmoothStep(0, 1, t / seconds));
                yield return null;
            }
            at = p[p.Length - 1];
            Waiting = true;
        }

        // Catmull-Rom through the points, by distance along the straight legs.
        static Vector3 Curve(Vector3[] p, float distance)
        {
            for (int i = 1; i < p.Length; i++)
            {
                float leg = Vector3.Distance(p[i - 1], p[i]);
                if (distance <= leg || i == p.Length - 1)
                {
                    float u = leg > 1e-4f ? Mathf.Clamp01(distance / leg) : 1;
                    Vector3 a = p[Mathf.Max(0, i - 2)], b = p[i - 1], c = p[i], d = p[Mathf.Min(p.Length - 1, i + 1)];
                    return .5f * (2 * b + (c - a) * u + (2 * a - 5 * b + 4 * c - d) * u * u + (3 * b - a - 3 * c + d) * u * u * u);
                }
                distance -= leg;
            }
            return p[p.Length - 1];
        }

        void LateUpdate()
        {
            float dt = Mathf.Max(Time.deltaTime, 1e-4f), time = Time.time;
            var sway = new Vector3(Mathf.Sin(time * 1.7f), Mathf.Sin(time * 2.3f), Mathf.Sin(time * 1.3f)) * .006f;
            var now = at + sway;
            velocity = Vector3.Lerp(velocity, (now - transform.position) / dt, 1 - Mathf.Exp(-5 * dt));
            var flat = new Vector3(velocity.x, 0, velocity.z);
            if (flat.sqrMagnitude > .01f) bankAxis = Vector3.Cross(Vector3.up, flat.normalized);
            bank = Mathf.Lerp(bank, Mathf.Min(flat.magnitude * 5f, 14f), 1 - Mathf.Exp(-4 * dt));
            transform.SetPositionAndRotation(now, Quaternion.AngleAxis(bank, bankAxis));
            Hang(dt);
        }

        void Hang(float dt)
        {
            Vector3 tip = Tip, end = tip + Vector3.down * drop;
            Place(line, tip, end, .003f);
            hook.SetPositionAndRotation(end, Quaternion.identity);
            sling.Tick(end, Quaternion.Euler(0, 180, 0), dt);
        }

        // ---- parts -------------------------------------------------------------------------------------------------

        internal static Transform Part(PrimitiveType type, Transform parent, Material material)
        {
            var part = GameObject.CreatePrimitive(type);
            Destroy(part.GetComponent<Collider>());
            part.transform.SetParent(parent, false);
            if (material != null) part.GetComponent<Renderer>().sharedMaterial = material;
            return part.transform;
        }

        static Transform Rod(Transform parent, Vector3 a, Vector3 b, float radius, Material material)
        {
            var rod = Part(PrimitiveType.Cylinder, parent, material);
            Place(rod, parent.TransformPoint(a), parent.TransformPoint(b), radius);
            return rod;
        }

        internal static void Place(Transform rod, Vector3 a, Vector3 b, float radius)
        {
            rod.position = (a + b) * .5f;
            var along = b - a;
            if (along.sqrMagnitude > 1e-8f) rod.up = along.normalized;
            rod.localScale = new Vector3(radius * 2, Vector3.Distance(a, b) * .5f, radius * 2);
        }

        // Four rotors a little out of tune; whole frequencies, so a second of it loops.
        static AudioClip Hum()
        {
            const int rate = 22050;
            var data = new float[rate];
            foreach (var (f, gain) in new[] { (118, .30f), (121, .26f), (236, .20f), (243, .16f), (354, .12f), (472, .08f), (708, .05f) })
                for (int i = 0; i < rate; i++) data[i] += Mathf.Sin(2 * Mathf.PI * f * i / rate) * gain;
            for (int i = 0; i < rate; i++) data[i] *= .55f + .12f * Mathf.Sin(2 * Mathf.PI * 7 * i / rate);
            var clip = AudioClip.Create("CourierDroneHum", rate, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }

    /// <summary>An item on its way: its pivot is at the middle of its underside.</summary>
    internal sealed class CourierCargo
    {
        public Transform pivot;
        public GameObject item;
        public Vector3 size, basePosition;
    }

    /// <summary>Two straps round a cargo, paid out from a grip above it and reeled back in.</summary>
    internal sealed class CargoSling
    {
        /// <summary>From the grip to the top of the cargo.</summary>
        public const float Drop = .10f;
        const float Reel = .35f, Thick = .0028f;
        readonly Transform root;
        readonly Transform[] rods = new Transform[10];
        CourierCargo cargo;
        Vector3 from;
        Quaternion fromRotation;
        float amount, blend = 1, seconds;
        bool holds, reaches;

        public CargoSling(Transform parent, Material material)
        {
            root = new GameObject("Cargo straps").transform;
            root.SetParent(parent, false);
            for (int i = 0; i < rods.Length; i++)
            {
                rods[i] = CourierDrone.Part(PrimitiveType.Cylinder, root, material);
                rods[i].GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            root.gameObject.SetActive(false);
        }

        public static Vector3 Hang(Vector3 grip, CourierCargo cargo) => grip + Vector3.down * (Drop + cargo.size.y);

        /// <summary>Holds the cargo, drawing it under the grip over some seconds.</summary>
        public void Take(CourierCargo what, float over)
        {
            if (cargo != what) amount = over > 0 ? 0 : 1;
            cargo = what; seconds = over; holds = true; reaches = false;
            blend = over > 0 ? 0 : 1;
            if (what.pivot != null) { from = what.pivot.position; fromRotation = what.pivot.rotation; }
        }

        /// <summary>Straps on, while something else moves the cargo.</summary>
        public void Reach(CourierCargo what) { if (cargo != what) amount = 0; cargo = what; holds = false; reaches = true; }
        public void Let() { holds = reaches = false; }

        public void Tick(Vector3 grip, Quaternion yaw, float dt)
        {
            bool there = cargo != null && cargo.pivot != null;
            if (there && holds)
            {
                if (blend < 1) blend = Mathf.MoveTowards(blend, 1, dt / Mathf.Max(.01f, seconds));
                float k = Mathf.SmoothStep(0, 1, blend);
                cargo.pivot.SetPositionAndRotation(Vector3.Lerp(from, Hang(grip, cargo), k), Quaternion.Slerp(fromRotation, yaw, k));
            }
            amount = Mathf.MoveTowards(amount, there && (holds || reaches) ? 1 : 0, dt / Reel);
            bool show = there && amount > 0;
            if (root.gameObject.activeSelf != show) root.gameObject.SetActive(show);
            if (!show) return;
            float x = cargo.size.x * .5f + .003f, top = cargo.size.y + .003f, k2 = Mathf.SmoothStep(0, 1, amount);
            for (int loop = 0; loop < 2; loop++)
            {
                float z = cargo.size.z * (loop == 0 ? .22f : -.22f);
                Vector3 P(float px, float py) => Vector3.Lerp(grip, cargo.pivot.TransformPoint(px, py, z), k2);
                Vector3 a = P(-x, top), b = P(-x, .002f), c = P(x, .002f), d = P(x, top);
                CourierDrone.Place(rods[loop * 5], grip, a, Thick);
                CourierDrone.Place(rods[loop * 5 + 1], a, b, Thick);
                CourierDrone.Place(rods[loop * 5 + 2], b, c, Thick);
                CourierDrone.Place(rods[loop * 5 + 3], c, d, Thick);
                CourierDrone.Place(rods[loop * 5 + 4], d, grip, Thick);
            }
        }

        public void Dispose() { if (root != null) Object.Destroy(root.gameObject); }
    }
}
