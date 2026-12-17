using System.Collections.Generic;
using BorderRepair.Controls;
using BorderRepair.FirstOrder;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace BorderRepair.RepairProps
{
    // The street's snow keeps what the player does to it. A map laid flat over the street (world x/z, one texel about
    // 7 cm) holds two things: R where feet went (the snow trodden down, the ground showing through a little), G where the
    // shovel went (cleared to the wet ground, with a rim of pushed snow along its edges). The district's Surface shader
    // reads it on the pavements, the road and the packed-snow relief.
    //
    // The snow is also there as geometry (Berth04SnowLayer.cs): a layer up to 9 cm deep standing on the street's ground,
    // as deep as the ground's shading has it, that the same map cuts: footprints are pressed into it, the blade leaves a
    // trench down to the ground with a low ridge along each side, and both fill back in as it snows.
    //
    // The shovel at the stairhead can be taken (aim at it, left click), carried (hold left to put the blade down and walk
    // to push), and put down (G, or it is left at the stairhead when the player goes back down into the B1). What the
    // blade gathers goes on a heap where the push ends; heaps near each other grow into one, and can be walked into.
    //
    // Snow keeps falling: what is trodden or cleared fills back in, footprints in about three minutes, a cleared strip in
    // about ten. The blade scrapes while it moves, a heap thumps down (sounds made in code, no assets); boots crunch where the snow takes a print.
    [DefaultExecutionOrder(1000)]
    public sealed partial class Berth04Snow : MonoBehaviour
    {
        public static Berth04Snow Current { get; private set; }

        static readonly int TrackMapId = Shader.PropertyToID("_SnowTrackMap"), TrackRectId = Shader.PropertyToID("_SnowTrackRect");
        const float Texel = .07f, HalfExtent = 34f;
        const int MaxSize = 2048;
        // Settled snow is about this deep where it is full (what a push gathers per square metre cleared).
        const float Depth = .08f;
        const float BladeWidth = .34f;

        Berth04Join join;
        FirstPersonWalker walker;
        CharacterController body;

        Texture2D map;
        byte[] px;               // RG8 pairs, row-major from (rect.x, rect.y)
        int w, h;
        Vector2 corner;
        bool dirty;
        float applyAt;

        Transform shovel, blade, handleT;
        // The copies' poses in the shovel as it stands at rest (put back on every put-down).
        Vector3 bladeRestPos, handleRestPos; Quaternion bladeRestRot, handleRestRot;
        float handleRadius, handleRestLength, bladeHalfHeight;
        readonly List<Collider> shovelColliders = new List<Collider>();
        Vector3 homePos; Quaternion homeRot;
        Vector3 bladeNow, handNow, normalNow;
        bool posed;
        Transform load;          // the snow riding on the blade
        float carried;           // m3 on the blade
        Vector3 lastBlade; bool pushedLast;
        Vector3 lastStep; bool stepLeft;

        Material heapMat, ownHeapMat;
        Mesh heapMesh;
        readonly List<(Transform t, float volume)> heaps = new List<(Transform, float)>();

        GameObject hintBox; Text hint;
        readonly RaycastHit[] hits = new RaycastHit[16];

        // Filling in: the marked rows are swept a slice a frame, one sweep per FillPeriod; each sweep takes a step off
        // the trodden channel and every other sweep a step off the cleared one (150 x 1.2 s = 3 min, 255 x 2.4 s = 10 min).
        const float FillPeriod = 1.2f;
        int markMin = int.MaxValue, markMax = -1, fillRow = -1, sweeps;
        float fillOwed; bool fillAny;

        const int Rate = 22050;
        AudioSource sfx, scrapeLoop;
        AudioClip flump, knock, bootStep;
        readonly List<AudioClip> ownClips = new List<AudioClip>();
        float scrapeLevel;

        public bool Holding { get; private set; }
        public bool Pushing { get; private set; }
        /// <summary>Tests: hold the blade down without the mouse.</summary>
        public bool ScriptedPush { get; set; }
        public bool Ready => map != null;
        public Transform Shovel => shovel;
        public Vector3 ShovelHome => homePos;
        public int HeapCount => heaps.Count;
        public float HeapVolume { get { float v = 0; foreach (var e in heaps) v += e.volume; return v; } }
        public float Carried => carried;
        /// <summary>Square metres cleared to the ground so far.</summary>
        public float ClearedArea { get; private set; }
        public Rect MapRect => new Rect(corner, new Vector2(w * Texel, h * Texel));
        public string HintText => hintBox != null && hintBox.activeSelf ? hint.text : null;
        /// <summary>The scrape loop's level now (0 when the blade is still).</summary>
        public float ScrapeLevel => scrapeLevel;

        public void Bind(Scene district, Berth04Join j)
        {
            Current = this;
            join = j;
            walker = j.Walker;
            body = walker != null ? walker.GetComponent<CharacterController>() : null;

            Renderer handle = null, bladeR = null;
            Material snowGround = null;
            var snowBounds = new Bounds(); bool any = false;
            foreach (var root in district.GetRootGameObjects())
                foreach (var r in root.GetComponentsInChildren<Renderer>(true))
                {
                    if (r.name == "Snow shovel handle" && handle == null) handle = r;
                    else if (r.name == "Snow shovel blade" && bladeR == null) bladeR = r;
                    var m = r.sharedMaterial;
                    if (m == null) continue;
                    if (heapMat == null && Named(m, "Shovelled snow")) heapMat = m;
                    if (m.shader == null || m.shader.name != "BorderRepair/Exterior/Surface" || !m.HasProperty("_Kind")) continue;
                    float k = m.GetFloat("_Kind");
                    if (k > .5f && k < 2.5f || k > 3.5f && k < 4.5f)
                    {
                        if (snowGround == null) snowGround = m;
                        if (!any) { snowBounds = r.bounds; any = true; } else snowBounds.Encapsulate(r.bounds);
                    }
                    else if (heapMat == null && k < .5f && Named(m, "Snow - caps")) heapMat = m;
                }
            if (heapMat == null && snowGround != null)
            {
                // Shovelled snow: the street's snow on every face, a shade greyer with the grit it took off the ground.
                heapMat = ownHeapMat = new Material(snowGround) { name = "Shovelled snow (runtime)" };
                heapMat.SetFloat("_Kind", 0);
                heapMat.SetTexture("_BaseMap", snowGround.GetTexture("_SnowMap"));
                heapMat.SetTexture("_NormalMap", snowGround.GetTexture("_SnowNormal"));
                heapMat.SetFloat("_Scale", snowGround.GetFloat("_SnowScale"));
                heapMat.SetColor("_BaseColor", snowGround.GetColor("_SnowColor") * new Color(.8f, .8f, .82f, 1));
                heapMat.SetFloat("_TopSnow", 0);
            }

            if (handle != null && bladeR != null) TakeShovel(handle.transform, bladeR.transform);
            if (!any) { Debug.LogWarning("[Berth04Snow] no snow surfaces in the district"); return; }

            // The map covers the street's snow ground as the district lists it (all of the street, the lane, the alley and
            // the cross street), or without the list the snow around the stairhead, as far as the street is walked.
            Berth04SnowGround ground = null;
            foreach (var root in district.GetRootGameObjects())
                if (ground == null) ground = root.GetComponentInChildren<Berth04SnowGround>(true);
            Vector3 c = shovel != null ? homePos : (join.Outdoor != null ? join.Outdoor.respawn : snowBounds.center);
            float minX = Mathf.Max(snowBounds.min.x, c.x - HalfExtent), maxX = Mathf.Min(snowBounds.max.x, c.x + HalfExtent);
            float minZ = Mathf.Max(snowBounds.min.z, c.z - HalfExtent), maxZ = Mathf.Min(snowBounds.max.z, c.z + HalfExtent);
            if (ground != null && ground.area.width > 1 && ground.area.height > 1)
            {
                minX = ground.area.xMin; maxX = ground.area.xMax; minZ = ground.area.yMin; maxZ = ground.area.yMax;
            }
            w = Mathf.Clamp(Mathf.CeilToInt((maxX - minX) / Texel) + 2, 8, MaxSize);
            h = Mathf.Clamp(Mathf.CeilToInt((maxZ - minZ) / Texel) + 2, 8, MaxSize);
            corner = new Vector2(minX - Texel, minZ - Texel);
            px = new byte[w * h * 2];
            map = new Texture2D(w, h, TextureFormat.RG16, false, true)
            {
                name = "Snow tracks (runtime)", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, anisoLevel = 0,
            };
            map.SetPixelData(px, 0); map.Apply(false);
            Shader.SetGlobalTexture(TrackMapId, map);
            Shader.SetGlobalVector(TrackRectId, new Vector4(corner.x, corner.y, 1f / (w * Texel), 1f / (h * Texel)));
            if (walker != null) lastStep = walker.transform.position;
            if (ground != null) BuildLayer(ground, district);
            BuildUi();
            BuildSounds();
        }

        // Saved materials are named after their files ("Snow_-_caps"); the pass named them with spaces.
        static bool Named(Material m, string name) => m.name.Replace('_', ' ').StartsWith(name);

        void OnDestroy()
        {
            if (Current == this) Current = null;
            Shader.SetGlobalVector(TrackRectId, Vector4.zero);
            if (map != null) Destroy(map);
            if (heapMesh != null) Destroy(heapMesh);
            if (ownHeapMat != null) Destroy(ownHeapMat);
            if (hintBox != null) Destroy(hintBox.transform.parent.gameObject);
            foreach (var c in ownClips) if (c != null) Destroy(c);
            DestroyLayer();
        }

        // ------------------------------------------------------------------------------------------------ the shovel
        void TakeShovel(Transform handle, Transform bladeT)
        {
            // The district's shovel is static-batched (it cannot move), so it is swapped for a loose copy of the same
            // two parts under one pivot: at the blade's centre, up along the handle, forward along the blade's face.
            var axis = handle.up;
            if (Vector3.Dot(axis, handle.position - bladeT.position) < 0) axis = -axis;
            var face = Vector3.ProjectOnPlane(bladeT.forward, axis).normalized;
            if (face.sqrMagnitude < .1f) face = Vector3.ProjectOnPlane(Vector3.forward, axis).normalized;
            shovel = new GameObject("Snow shovel (can be carried)").transform;
            SceneManager.MoveGameObjectToScene(shovel.gameObject, bladeT.gameObject.scene);
            shovel.SetPositionAndRotation(bladeT.position, Quaternion.LookRotation(face, axis));
            homePos = shovel.position; homeRot = shovel.rotation;
            handleT = Copy(handle, PrimitiveType.Cylinder);
            blade = Copy(bladeT, PrimitiveType.Cube);
            handleRadius = handleT.localScale.x; handleRestLength = handleT.localScale.y;
            bladeHalfHeight = blade.localScale.y * .5f;
            bladeRestPos = blade.localPosition; bladeRestRot = blade.localRotation;
            handleRestPos = handleT.localPosition; handleRestRot = handleT.localRotation;
            load = GameObject.CreatePrimitive(PrimitiveType.Cube).transform;
            load.name = "Snow on the blade";
            Destroy(load.GetComponent<Collider>());
            if (heapMat != null) load.GetComponent<Renderer>().sharedMaterial = heapMat;
            load.SetParent(shovel, false);
            load.gameObject.SetActive(false);
        }

        Transform Copy(Transform original, PrimitiveType shape)
        {
            var go = GameObject.CreatePrimitive(shape);
            go.name = original.name + " (loose)";
            var t = go.transform;
            t.SetPositionAndRotation(original.position, original.rotation);
            t.localScale = original.lossyScale;
            t.SetParent(shovel, true);
            var r = original.GetComponent<Renderer>();
            go.GetComponent<Renderer>().sharedMaterial = r.sharedMaterial;
            r.enabled = false;
            foreach (var c in original.GetComponents<Collider>()) c.enabled = false;
            shovelColliders.Add(go.GetComponent<Collider>());
            return t;
        }

        public bool PickUp()
        {
            if (shovel == null || Holding) return false;
            Holding = true; posed = false; carried = 0; pushedLast = false;
            foreach (var c in shovelColliders) if (c != null) c.enabled = false;
            Play(knock, .3f, 1.05f);
            return true;
        }

        /// <summary>Puts the shovel down where the player stands (leaning as it was), or back at the stairhead.</summary>
        public void PutDown(bool home)
        {
            if (!Holding || shovel == null) return;
            EndPush();
            Holding = false; Pushing = false;
            Vector3 pos = homePos; Quaternion rot = homeRot;
            if (!home && walker != null)
            {
                var f = Flat(walker.Eye.forward);
                var at = walker.transform.position + f * .55f;
                float y = GroundAt(at, out _);
                // As it stood at the stairhead, turned to the player's heading.
                float turn = Vector3.SignedAngle(Flat(homeRot * Vector3.forward), f, Vector3.up);
                rot = Quaternion.AngleAxis(turn, Vector3.up) * homeRot;
                pos = new Vector3(at.x, y + (homePos.y - GroundAt(homePos, out _)), at.z);
            }
            shovel.SetPositionAndRotation(pos, rot);
            blade.SetLocalPositionAndRotation(bladeRestPos, bladeRestRot);
            handleT.SetLocalPositionAndRotation(handleRestPos, handleRestRot);
            handleT.localScale = new Vector3(handleRadius, handleRestLength, handleRadius);
            if (load != null) load.gameObject.SetActive(false);
            foreach (var c in shovelColliders) if (c != null) c.enabled = true;
            if (scrapeLoop != null) { scrapeLevel = 0; scrapeLoop.volume = 0; scrapeLoop.Stop(); }
            if (!home) Play(knock, .35f, .95f);
        }

        static Vector3 Flat(Vector3 v) { v.y = 0; return v.sqrMagnitude > 1e-6f ? v.normalized : Vector3.forward; }

        float GroundAt(Vector3 p, out Collider on)
        {
            on = null;
            int n = Physics.RaycastNonAlloc(p + Vector3.up * 1.2f, Vector3.down, hits, 4f, ~0, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue, y = p.y;
            for (int i = 0; i < n; i++)
            {
                var c = hits[i].collider;
                if (c is CharacterController || c.gameObject.layer == 2 || c.GetComponent<FirstPersonBlocker>() != null) continue;
                if (shovel != null && c.transform.IsChildOf(shovel)) continue;
                if (hits[i].distance < best) { best = hits[i].distance; y = hits[i].point.y; on = c; }
            }
            return y;
        }

        // (From where the eye is, not the join's last render: the same test, without waiting for a frame to be drawn.)
        bool Outdoors => walker != null && walker.Eye != null && Berth04Join.Blend(walker.Eye.position) > .95f;

        void Update()
        {
            if (walker == null || map == null) return;
            if (shovel == null) { Holding = Pushing = false; }
            bool aiming = walker.Aiming && walker.Eye != null;

            if (Holding)
            {
                // Not into the B1 with it: it is left at the stairhead, where it was.
                if (!Outdoors) { PutDown(true); Show(null); }
                else
                {
                    var kb = Keyboard.current;
                    if (aiming && kb != null && kb.gKey.wasPressedThisFrame && !FirstOrderInput.TextInputFocused) { PutDown(false); Show(null); }
                    else
                    {
                        bool down = ScriptedPush || aiming && RepairInput.LeftHeld && !walker.ClickConsumedThisFrame;
                        if (Pushing && !down) EndPush();
                        Pushing = down;
                        Show(aiming ? (Pushing ? "推雪中 · 松开左键把雪堆在这里" : "按住左键推雪 · G 放下雪铲") : null);
                    }
                }
            }
            else if (aiming && shovel != null && Outdoors)
            {
                bool at = AimedAtShovel(out float d);
                if (at && d <= walker.Reach + .4f)
                {
                    Show("左键：拿起雪铲");
                    if (RepairInput.LeftPressed && !walker.ClickConsumedThisFrame) PickUp();
                }
                else Show(at ? "够不着：走近一点" : null);
            }
            else Show(null);

            Footsteps();
            Fill(Time.deltaTime);
            LayerDetail();
            if (dirty && Time.unscaledTime >= applyAt)
            {
                dirty = false; applyAt = Time.unscaledTime + 1f / 15;
                map.SetPixelData(px, 0); map.Apply(false);
            }
        }

        bool AimedAtShovel(out float distance)
        {
            distance = 0;
            int n = Physics.RaycastNonAlloc(walker.Eye.position, walker.Eye.forward, hits, 5, ~0, QueryTriggerInteraction.Collide);
            float best = float.MaxValue; bool on = false;
            for (int i = 0; i < n; i++)
            {
                var c = hits[i].collider;
                if (c is CharacterController || c.GetComponent<FirstPersonBlocker>() != null) continue;
                bool mine = c.transform.IsChildOf(shovel);
                if (!mine && (c.isTrigger || c.gameObject.layer == 2)) continue;
                if (hits[i].distance < best) { best = hits[i].distance; on = mine; }
            }
            distance = best;
            return on;
        }

        // Held: the blade and the handle are posed apart. Pushing, the blade stands on the ground a step ahead, its face
        // forward; carried, it is held out low with its face turned up toward the eye. The handle runs from the blade's
        // top edge to the hands at the waist, a little past them.
        void LateUpdate()
        {
            if (!Holding || shovel == null || walker == null || walker.Eye == null) return;
            var eye = walker.Eye;
            var f = Flat(eye.forward);
            var right = Vector3.Cross(Vector3.up, f);
            var feet = walker.transform.position;
            Vector3 bladeTo, handTo, normalTo;
            if (Pushing)
            {
                var b = feet + f * 1.0f + right * .08f;
                b.y = GroundAt(b, out _) + bladeHalfHeight;
                bladeTo = b;
                normalTo = (f + Vector3.up * .25f).normalized;
                handTo = eye.position + f * .3f + right * .22f - Vector3.up * .78f;
            }
            else
            {
                bladeTo = eye.position + f * 1.05f + right * .25f - Vector3.up * .88f;
                normalTo = (Vector3.up * .9f - f * .45f).normalized;
                handTo = eye.position + f * .28f + right * .26f - Vector3.up * .72f;
            }
            float k = posed ? 1 - Mathf.Exp(-Time.deltaTime * 14) : 1;
            if (!posed) normalNow = normalTo;
            bladeNow = Vector3.Lerp(bladeNow, bladeTo, k); handNow = Vector3.Lerp(handNow, handTo, k);
            normalNow = Vector3.Slerp(normalNow, normalTo, k);
            posed = true;
            shovel.SetPositionAndRotation(bladeNow, Quaternion.identity);
            var plateUp = Vector3.Cross(normalNow, right).normalized;
            blade.SetPositionAndRotation(bladeNow, Quaternion.LookRotation(normalNow, plateUp));
            var neck = bladeNow + plateUp * bladeHalfHeight;
            var along = handNow - neck;
            float len = along.magnitude + .18f;
            var dir = along / Mathf.Max(along.magnitude, 1e-4f);
            handleT.SetPositionAndRotation(neck + dir * len * .5f, Quaternion.FromToRotation(Vector3.up, dir));
            handleT.localScale = new Vector3(handleRadius, len * .5f, handleRadius);

            float speed = 0;
            if (Pushing)
            {
                var edge = new Vector3(bladeNow.x, 0, bladeNow.z) + f * .02f;
                if (pushedLast) { speed = Vector3.Distance(lastBlade, edge) / Mathf.Max(Time.deltaTime, 1e-4f); Scrape(lastBlade, edge, right); }
                lastBlade = edge; pushedLast = true;
            }
            ScrapeSound(speed);
            if (load != null)
            {
                bool show = carried > .002f;
                if (load.gameObject.activeSelf != show) load.gameObject.SetActive(show);
                if (show)
                {
                    // Pushed ahead of the face, sitting on the blade's lower part.
                    float s = Mathf.Clamp01(carried / .06f);
                    float hgt = .05f + .15f * s, dep = .05f + .17f * s;
                    load.localScale = new Vector3(.3f, hgt, dep);
                    load.SetPositionAndRotation(bladeNow + normalNow * (dep * .5f + .012f) - plateUp * (bladeHalfHeight - hgt * .5f),
                        Quaternion.LookRotation(normalNow, plateUp));
                }
            }
        }

        // The blade's edge from a to b clears a strip as wide as the blade; what was there rides on it.
        void Scrape(Vector3 a, Vector3 b, Vector3 right)
        {
            if ((b - a).sqrMagnitude < 1e-6f) return;
            float gathered = 0;
            float half = BladeWidth * .5f;
            float len = Vector3.Distance(a, b);
            int steps = Mathf.Max(1, Mathf.CeilToInt(len / (Texel * .5f)));
            for (int s = 1; s <= steps; s++)
            {
                var p = Vector3.Lerp(a, b, s / (float)steps);
                gathered += Stamp(p, right, half, Texel * 1.2f, 1, 255);
            }
            if (gathered > 0) { carried += gathered * Depth; ClearedArea += gathered; }
        }

        void EndPush()
        {
            pushedLast = false;
            if (carried < .004f || walker == null) { carried = 0; return; }
            var f = Flat(walker.Eye.forward);
            var at = new Vector3(bladeNow.x, 0, bladeNow.z) + f * .22f;
            Heap(at, carried);
            Play(flump, Mathf.Lerp(.25f, .6f, Mathf.Clamp01(carried / .06f)), 1);
            carried = 0;
        }

        // Footprints: every ~0.32 m outdoors on the ground, a print a little to the side of the line walked.
        void Footsteps()
        {
            if (body == null || !Outdoors || !body.isGrounded) { if (walker != null) lastStep = walker.transform.position; return; }
            var p = walker.transform.position;
            var d = new Vector3(p.x - lastStep.x, 0, p.z - lastStep.z);
            if (d.sqrMagnitude < .32f * .32f) return;
            var f = d.normalized;
            var right = Vector3.Cross(Vector3.up, f);
            stepLeft = !stepLeft;
            if (stepLeft && d.sqrMagnitude < 1f) Play(bootStep,.38f, UnityEngine.Random.Range(.91f,1.07f));
            var foot = p + right * (stepLeft ? -.11f : .11f);
            Stamp(foot, right, .07f, .13f, 0, 150);
            lastStep = p;
        }

        // Raises channel ch to at least `value` over a rectangle (half-width along `right`, half-length along its normal)
        // centred on p, with a soft edge one texel wide. Returns the area (m2) newly cleared on G.
        float Stamp(Vector3 p, Vector3 right, float halfW, float halfL, int ch, int value)
        {
            var fwd = Vector3.Cross(right, Vector3.up);
            float reach = Mathf.Max(halfW, halfL) + Texel;
            int x0 = Mathf.FloorToInt((p.x - reach - corner.x) / Texel), x1 = Mathf.CeilToInt((p.x + reach - corner.x) / Texel);
            int z0 = Mathf.FloorToInt((p.z - reach - corner.y) / Texel), z1 = Mathf.CeilToInt((p.z + reach - corner.y) / Texel);
            x0 = Mathf.Max(x0, 1); z0 = Mathf.Max(z0, 1); x1 = Mathf.Min(x1, w - 2); z1 = Mathf.Min(z1, h - 2);
            float area = 0;
            for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                {
                    float wx = corner.x + (x + .5f) * Texel - p.x, wz = corner.y + (z + .5f) * Texel - p.z;
                    float u = Mathf.Abs(wx * right.x + wz * right.z), v = Mathf.Abs(wx * fwd.x + wz * fwd.z);
                    float o = Mathf.Min(Mathf.Clamp01((halfW + Texel * .5f - u) / Texel), Mathf.Clamp01((halfL + Texel * .5f - v) / Texel));
                    if (o <= 0) continue;
                    int i = (z * w + x) * 2 + ch;
                    int now = px[i], want = Mathf.RoundToInt(value * o);
                    if (want <= now) continue;
                    if (ch == 1) area += (want - now) / 255f * Texel * Texel;
                    px[i] = (byte)want;
                    dirty = true;
                    if (z < markMin) markMin = z;
                    if (z > markMax) markMax = z;
                }
            return area;
        }

        /// <summary>What the map holds at a world point: x trodden, y cleared (0..1).</summary>
        public Vector2 TrackAt(Vector3 world)
        {
            if (px == null) return Vector2.zero;
            int x = Mathf.FloorToInt((world.x - corner.x) / Texel), z = Mathf.FloorToInt((world.z - corner.y) / Texel);
            if (x < 0 || z < 0 || x >= w || z >= h) return Vector2.zero;
            int i = (z * w + x) * 2;
            return new Vector2(px[i] / 255f, px[i + 1] / 255f);
        }

        // A slice of the marked rows a frame; the map is sent to the GPU once a sweep (a step of 1/255 is not seen).
        void Fill(float dt)
        {
            if (markMax < 0 || px == null) return;
            if (fillRow < markMin || fillRow > markMax) { fillRow = markMin; fillAny = false; }
            int span = markMax - markMin + 1;
            fillOwed = Mathf.Min(fillOwed + dt / FillPeriod * span, span);
            int rows = Mathf.Min((int)fillOwed, markMax - fillRow + 1);
            if (rows <= 0) return;
            fillOwed -= rows;
            if (Lower(fillRow, fillRow + rows - 1, 1, (sweeps & 1) == 0 ? 1 : 0)) fillAny = true;
            fillRow += rows;
            if (fillRow > markMax)
            {
                sweeps++; dirty = true;
                if (!fillAny) { markMin = int.MaxValue; markMax = -1; }
                fillRow = -1;
            }
        }

        // Takes dr off trodden and dg off cleared over rows z0..z1; true while anything is left there.
        bool Lower(int z0, int z1, int dr, int dg)
        {
            bool left = false;
            for (int i = z0 * w * 2, end = (z1 + 1) * w * 2; i < end; i += 2)
            {
                int r = px[i], g = px[i + 1];
                if ((r | g) == 0) continue;
                r = r > dr ? r - dr : 0; g = g > dg ? g - dg : 0;
                px[i] = (byte)r; px[i + 1] = (byte)g;
                if ((r | g) != 0) left = true;
            }
            return left;
        }

        /// <summary>Tests: as if this many seconds of snowfall had passed at once.</summary>
        public void Settle(float seconds)
        {
            if (markMax < 0 || px == null) return;
            int n = Mathf.FloorToInt(seconds / FillPeriod);
            if (!Lower(markMin, markMax, n, n / 2)) { markMin = int.MaxValue; markMax = -1; }
            fillRow = -1; dirty = true; applyAt = 0;
        }

        // ------------------------------------------------------------------------------------------------ heaps
        void Heap(Vector3 at, float volume)
        {
            at.y = GroundAt(at, out _);
            for (int i = 0; i < heaps.Count; i++)
            {
                var e = heaps[i];
                if (e.t == null) continue;
                var d = e.t.position - at; d.y = 0;
                if (d.magnitude < .45f + Radius(e.volume) * .6f)
                {
                    e.volume += volume;
                    heaps[i] = e;
                    Size(e.t, e.volume);
                    return;
                }
            }
            if (heapMesh == null) heapMesh = BuildHeapMesh();
            var go = new GameObject("Shovelled heap (runtime)", typeof(MeshFilter), typeof(MeshRenderer));
            SceneManager.MoveGameObjectToScene(go, shovel != null ? shovel.gameObject.scene : gameObject.scene);
            go.GetComponent<MeshFilter>().sharedMesh = heapMesh;
            var mr = go.GetComponent<MeshRenderer>();
            if (heapMat != null) mr.sharedMaterial = heapMat;
            go.transform.SetPositionAndRotation(at, Quaternion.Euler(0, Random.Range(0f, 360f), 0));
            // Solid: a low one is stepped over, a big one is walked around (the collider follows its scale).
            var mc = go.AddComponent<MeshCollider>();
            mc.sharedMesh = heapMesh; mc.convex = true;
            heaps.Add((go.transform, volume));
            Size(go.transform, volume);
        }

        // A low heap: as high as half its radius; its volume is about a third of r2 h pi (with the lumps).
        static float Radius(float volume) => Mathf.Pow(volume * 6f / Mathf.PI, 1f / 3f);

        static void Size(Transform t, float volume)
        {
            float r = Radius(volume);
            t.localScale = new Vector3(r, r * .5f, r * (.85f + .15f * Mathf.PerlinNoise(t.position.x, t.position.z)));
        }

        // Unit heap (radius 1, height 1): rings of jittered radii, sunk a little at the foot.
        static Mesh BuildHeapMesh()
        {
            float[] radius = { 1.05f, .92f, .68f, .38f }, height = { -.12f, .36f, .75f, .97f };
            const int segs = 12;
            var v = new List<Vector3>(); var t = new List<int>();
            var rnd = new System.Random(7);
            for (int k = 0; k < radius.Length; k++)
                for (int s = 0; s < segs; s++)
                {
                    float a = s * Mathf.PI * 2 / segs, r = radius[k] * (.86f + .28f * (float)rnd.NextDouble());
                    v.Add(new Vector3(Mathf.Cos(a) * r, height[k] + .05f * (float)rnd.NextDouble(), Mathf.Sin(a) * r));
                }
            v.Add(new Vector3(0, 1.02f, 0));
            for (int k = 0; k + 1 < radius.Length; k++)
                for (int s = 0; s < segs; s++)
                {
                    int a = k * segs + s, b = k * segs + (s + 1) % segs, c = a + segs, d = b + segs;
                    t.AddRange(new[] { a, c, b, b, c, d });
                }
            int top = v.Count - 1, last = (radius.Length - 1) * segs;
            for (int s = 0; s < segs; s++) t.AddRange(new[] { last + s, top, last + (s + 1) % segs });
            var m = new Mesh { name = "Shovelled heap (runtime)" };
            m.SetVertices(v); m.SetTriangles(t, 0);
            m.RecalculateNormals(); m.RecalculateBounds();
            return m;
        }

        // ------------------------------------------------------------------------------------------------ sounds
        void BuildSounds()
        {
            sfx = gameObject.AddComponent<AudioSource>();
            sfx.playOnAwake = false; sfx.spatialBlend = 0;
            scrapeLoop = gameObject.AddComponent<AudioSource>();
            scrapeLoop.playOnAwake = false; scrapeLoop.spatialBlend = 0; scrapeLoop.loop = true; scrapeLoop.volume = 0;
            scrapeLoop.clip = Clip("Shovel scrape", SynthScrape());
            bootStep = Resources.Load<AudioClip>("SnowBootStep");
            flump = Clip("Snow heap", SynthFlump());
            knock = Clip("Shovel knock", SynthKnock());
        }

        AudioClip Clip(string name, float[] d)
        {
            var c = AudioClip.Create(name + " (runtime)", d.Length, 1, Rate, false);
            c.SetData(d, 0);
            ownClips.Add(c);
            return c;
        }

        // (One-shots share the source: a pitch set for one also bends whatever is still ringing; they are short.)
        void Play(AudioClip c, float volume, float pitch)
        {
            if (sfx == null || c == null) return;
            sfx.pitch = pitch;
            sfx.PlayOneShot(c, volume);
        }

        // The loop follows the blade: silent standing, louder and a little higher the faster it is pushed.
        void ScrapeSound(float speed)
        {
            if (scrapeLoop == null) return;
            float want = Pushing ? Mathf.Clamp01(speed / 1.3f) * .42f : 0;
            scrapeLevel = Mathf.MoveTowards(scrapeLevel, want, Time.deltaTime * (want > scrapeLevel ? 2.5f : 1.6f));
            scrapeLoop.volume = scrapeLevel;
            scrapeLoop.pitch = .9f + .2f * Mathf.Clamp01(speed / 1.3f);
            if (scrapeLevel > .005f) { if (!scrapeLoop.isPlaying) scrapeLoop.Play(); }
            else if (scrapeLoop.isPlaying) scrapeLoop.Stop();
        }

        static float[] Normalized(float[] d, float peak)
        {
            float m = 1e-5f;
            foreach (var x in d) m = Mathf.Max(m, Mathf.Abs(x));
            for (int i = 0; i < d.Length; i++) d[i] *= peak / m;
            return d;
        }

        // The blade along the ground under snow: a dull band of hiss, slowly uneven, catching grit now and then. The
        // tail is cross-faded into the head so it loops without a click.
        static float[] SynthScrape()
        {
            var rng = new System.Random(53);
            int n = Rate * 8 / 5, fade = Rate / 5;
            var d = new float[n + fade];
            float lp = 0, lp2 = 0;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate, x = (float)rng.NextDouble() * 2 - 1;
                lp += (x - lp) * .25f; lp2 += (lp - lp2) * .25f;
                float grit = rng.NextDouble() < .004 ? x * 2.5f : 0;
                d[i] = (lp - lp2) * (.7f + .3f * Mathf.PerlinNoise(t * 7, .5f)) + lp2 * .5f + grit * .3f;
            }
            var o = new float[n];
            for (int i = 0; i < n; i++) o[i] = i < fade ? d[i] * (i / (float)fade) + d[n + i] * (1 - i / (float)fade) : d[i];
            return Normalized(o, .7f);
        }

        // A load tipped off the blade: a low, soft thump of noise.
        static float[] SynthFlump()
        {
            var rng = new System.Random(71);
            var d = new float[(int)(Rate * .35f)];
            float lp = 0, lp2 = 0;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate;
                lp += ((float)rng.NextDouble() * 2 - 1 - lp) * .08f; lp2 += (lp - lp2) * .2f;
                d[i] = lp2 * Mathf.Clamp01(t / .012f) * Mathf.Exp(-t * 11);
            }
            return Normalized(d, .8f);
        }

        // The shovel's shaft against the ground or a hand: a short hollow knock.
        static float[] SynthKnock()
        {
            var rng = new System.Random(89);
            var d = new float[(int)(Rate * .15f)];
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate;
                d[i] = (Mathf.Sin(t * 2 * Mathf.PI * 410) * .7f + Mathf.Sin(t * 2 * Mathf.PI * 1270) * .3f) * Mathf.Exp(-t * 38)
                       + ((float)rng.NextDouble() * 2 - 1) * .5f * Mathf.Exp(-t * 400);
            }
            return Normalized(d, .7f);
        }

        // ------------------------------------------------------------------------------------------------ hint
        void Show(string text)
        {
            if (hintBox == null) return;
            bool show = text != null;
            if (hintBox.activeSelf != show) hintBox.SetActive(show);
            if (!show || hint.text == text) return;
            hint.text = text;
            ((RectTransform)hintBox.transform).sizeDelta = new Vector2(hint.preferredWidth + 24, 28);
        }

        void BuildUi()
        {
            var canvasGo = new GameObject("Snow shovel hint", typeof(Canvas), typeof(CanvasScaler));
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 31;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1600, 900); scaler.matchWidthOrHeight = .5f;
            hintBox = new GameObject("Hint", typeof(RectTransform), typeof(Image));
            hintBox.transform.SetParent(canvasGo.transform, false);
            var rect = (RectTransform)hintBox.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(.5f, .5f); rect.pivot = new Vector2(.5f, 1f); rect.anchoredPosition = new Vector2(0, -22);
            rect.sizeDelta = new Vector2(240, 28);
            var back = hintBox.GetComponent<Image>(); back.raycastTarget = false; back.color = new Color(0, 0, 0, .62f);
            var label = new GameObject("Text", typeof(RectTransform), typeof(global::BorderRepair.LocalizedText));
            label.transform.SetParent(hintBox.transform, false);
            var lr = (RectTransform)label.transform;
            lr.anchorMin = Vector2.zero; lr.anchorMax = Vector2.one; lr.offsetMin = lr.offsetMax = Vector2.zero;
            hint = label.GetComponent<Text>();
            hint.font = Font.CreateDynamicFontFromOSFont(new[] { "Microsoft YaHei", "Microsoft YaHei UI", "SimHei", "PingFang SC", "Noto Sans CJK SC", "Arial" }, 16);
            hint.fontSize = 15; hint.alignment = TextAnchor.MiddleCenter; hint.raycastTarget = false;
            hint.horizontalOverflow = HorizontalWrapMode.Overflow;
            hint.color = new Color(.6f, .9f, .95f);
            hintBox.SetActive(false);
        }
    }
}
