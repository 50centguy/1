using System.Collections.Generic;
using System.Linq;
using BorderRepair.Core;
using UnityEngine;

namespace BorderRepair.RepairProps
{
    // Reshine-style payoff on the bench, purely visual: it never writes flow state.
    //  - every committed step pops a burst and a tick at the part it touched; a finished phase gets a banner;
    //  - the verified retest plays an exploded view of the item, which then snaps back together piece by piece;
    //  - a before/after card compares the item as it arrived on the bench with the finished one, from the same view.
    [DefaultExecutionOrder(1100)]
    public sealed partial class RepairPropShowcase : MonoBehaviour
    {
        // Scene tests that need an untouched screen can switch this off.
        public static bool Enabled = true;

        const int ShotWidth = 768, ShotHeight = 432;
        const float ExplodeSeconds = .55f, HoldSeconds = .9f, ReturnSeconds = .26f, ReturnStagger = .085f;
        // While apart the whole item is scaled so the diagram fills this much of the screen height (a camera
        // pulling back from, or leaning into, an exploded drawing).
        const float ExplodedScreenHeight = .62f, ExplodedScreenWidth = .62f;
        float explodedScale = 1f;
        Vector3 diagramShiftLocal;

        sealed class Piece
        {
            public Transform t;
            public Vector3 localPosition, worldPosition, offset, spinAxis, anchorPosition, anchorOffset, anchorSpinAxis;
            public Quaternion localRotation, worldRotation, anchorRotation;
            public float spin, returnAt;
            public bool landed;
            public string name;
        }

        RepairPropStationBridge bridge;
        RepairPropFlow flow;
        Transform root;
        RenderTexture before, after;
        Vector3 shotLocalPosition;
        Quaternion shotLocalRotation;
        bool hasShotPose, beforeTaken, showcaseDone;
        float mountedAt, startedAt;
        int stillFrames;
        Vector3 lastSeenPosition;
        Quaternion lastSeenRotation;
        int seenHistory;
        RepairPropPhase lastPhase;
        readonly HashSet<BorderRepair.Cleaning.CleanableSurface> watched = new HashSet<BorderRepair.Cleaning.CleanableSurface>();
        int surfacesCleaned;
        float nextSurfaceScan;

        // Exploded view
        readonly List<Piece> pieces = new List<Piece>();
        bool exploding;
        float explodeStart;
        Transform anchor;
        Vector3 rootLocalPosition, rootLocalScale, centerLocal;
        float lastReturnAt;
        Bounds itemBounds;

        public bool BeforeCaptured => beforeTaken;
        public bool ShowcasePlaying => exploding;
        public bool ComparisonOpen => compare != null && compare.gameObject.activeSelf;
        public int PieceCount => pieces.Count;
        public Texture BeforeShot => before;
        public Texture AfterShot => after;
        public int StepBursts { get; private set; }
        public int PhaseBanners { get; private set; }

        Camera ViewCamera => bridge != null && bridge.Station != null && bridge.Station.Inspector != null ? bridge.Station.Inspector.ViewCamera : null;

        public void Initialize(RepairPropStationBridge owner)
        {
            bridge = owner;
            flow = owner.Flow;
            root = flow.GetObject(flow.Definition.rootObjectName) ?? owner.transform;
            mountedAt = startedAt = Time.unscaledTime;
            seenHistory = flow.History.Count;
            lastPhase = RepairPropWorkflowStatus.Phase(flow);
            flow.Changed += OnChanged;
            BuildHud();
        }

        bool OnBench
        {
            get
            {
                var inspector = bridge != null && bridge.Station != null ? bridge.Station.Inspector : null;
                return inspector != null && inspector.CurrentItem == bridge.gameObject && bridge.transform.parent == inspector.ItemAnchor;
            }
        }

        void Update()
        {
            if (flow == null || !Enabled) return;
            if (!beforeTaken && OnBench)
            {
                // The arrival picture waits until the inspector has seated the item and it holds still.
                var item = bridge.transform;
                bool still = (item.position - lastSeenPosition).sqrMagnitude < 1e-7f && Quaternion.Angle(item.rotation, lastSeenRotation) < .05f;
                stillFrames = still ? stillFrames + 1 : 0;
                lastSeenPosition = item.position; lastSeenRotation = item.rotation;
                if (bridge.CanInteract && stillFrames >= 8 && Time.unscaledTime - mountedAt > .5f) CaptureBefore();
            }
            if (Time.unscaledTime >= nextSurfaceScan) { nextSurfaceScan = Time.unscaledTime + 1f; WatchSurfaces(); }
            TickHud();
            if (compare != null && compare.gameObject.activeSelf && !OnBench) CloseComparison();
        }

        void LateUpdate()
        {
            if (exploding) TickExplode();
        }

        // ---------- steps ----------

        void OnChanged()
        {
            if (!Enabled || flow == null) return;
            if (!beforeTaken && OnBench && bridge.CanInteract) CaptureBefore();
            var history = flow.History;
            for (int i = seenHistory; i < history.Count; i++)
            {
                var id = history[i];
                if (id == "complete") continue;
                var c = flow.Definition.FindCommand(id);
                if (c == null) continue;
                // A failed retest is a warning, not progress.
                if (c.kind == PropCommandKind.Test && !flow.LastTestPassed) continue;
                StepBurst(TargetPoint(c.target), StepLabel(c));
            }
            seenHistory = history.Count;
            var phase = RepairPropWorkflowStatus.Phase(flow);
            if (phase > lastPhase && lastPhase != RepairPropPhase.Intake && !flow.Completed)
                PhaseBanner(RepairPropWorkflowStatus.Label(lastPhase) + "完成", "下一步：" + RepairPropWorkflowStatus.Label(phase));
            lastPhase = phase;
            if (flow.Completed && !showcaseDone) BeginShowcase();
        }

        static string StepLabel(PropCommand c)
        {
            if (!string.IsNullOrEmpty(c.label)) return c.label;
            return c.kind == PropCommandKind.Measure ? "测量完成" : c.kind == PropCommandKind.Test ? "测试通过" : "完成";
        }

        Vector3 TargetPoint(string target)
        {
            var t = string.IsNullOrEmpty(target) ? null : flow.GetObject(target);
            var parked = bridge.BenchPresentation != null && !string.IsNullOrEmpty(target) ? bridge.BenchPresentation.ParkedVisual(target) : null;
            if (parked != null && parked.gameObject.activeInHierarchy) t = parked;
            if (t == null) t = root;
            var renderers = t.GetComponentsInChildren<Renderer>().Where(r => r.enabled && r is MeshRenderer).ToArray();
            if (renderers.Length == 0) return t.position;
            var b = renderers[0].bounds;
            foreach (var r in renderers) b.Encapsulate(r.bounds);
            return b.center;
        }

        void WatchSurfaces()
        {
            if (root == null) return;
            foreach (var s in bridge.GetComponentsInChildren<BorderRepair.Cleaning.CleanableSurface>(true))
            {
                if (!watched.Add(s)) continue;
                var surface = s;
                if (surface.IsClean) continue;
                surface.Cleaned += () =>
                {
                    if (!Enabled || this == null) return;
                    surfacesCleaned++;
                    var r = surface.GetComponent<Renderer>();
                    StepBurst(r != null ? r.bounds.center : root.position, "表面清洁完成");
                };
            }
        }

        // ---------- before / after ----------

        Bounds ItemBounds()
        {
            var renderers = bridge.GetComponentsInChildren<Renderer>()
                .Where(r => r.enabled && r.gameObject.activeInHierarchy && (r is MeshRenderer || r is SkinnedMeshRenderer) && r.name != OmamoriCord.VisualName).ToArray();
            if (renderers.Length == 0) return new Bounds(root.position, Vector3.one * .2f);
            var b = renderers[0].bounds;
            foreach (var r in renderers) b.Encapsulate(r.bounds);
            return b;
        }

        void CaptureBefore()
        {
            var cam = ViewCamera;
            if (cam == null) return;
            var b = ItemBounds();
            var forward = (b.center - cam.transform.position).normalized;
            if (forward.sqrMagnitude < .5f) forward = cam.transform.forward;
            const float fov = 28f;
            float radius = Mathf.Max(b.extents.magnitude, .05f);
            float distance = radius / Mathf.Sin(fov * .5f * Mathf.Deg2Rad) * 1.02f;
            var position = b.center - forward * distance;
            var rotation = Quaternion.LookRotation(forward, Vector3.up);
            shotLocalPosition = bridge.transform.InverseTransformPoint(position);
            shotLocalRotation = Quaternion.Inverse(bridge.transform.rotation) * rotation;
            hasShotPose = true;
            before = Shoot("RepairBefore");
            beforeTaken = before != null;
        }

        RenderTexture Shoot(string name)
        {
            var view = ViewCamera;
            if (view == null || !hasShotPose) return null;
            var go = new GameObject("RepairShowcaseCamera");
            go.hideFlags = HideFlags.HideAndDontSave;
            var cam = go.AddComponent<Camera>();
            cam.CopyFrom(view);
            cam.enabled = false;
            cam.fieldOfView = 28f;
            cam.nearClipPlane = .01f;
            cam.farClipPlane = 30f;
            cam.cullingMask = view.cullingMask & ~(1 << 5);
            cam.transform.SetPositionAndRotation(bridge.transform.TransformPoint(shotLocalPosition), bridge.transform.rotation * shotLocalRotation);
            var rt = new RenderTexture(ShotWidth, ShotHeight, 24, RenderTextureFormat.ARGB32) { name = name, antiAliasing = 4 };
            rt.Create();
            cam.targetTexture = rt;
            cam.aspect = (float)ShotWidth / ShotHeight;
            try { cam.Render(); }
            finally { cam.targetTexture = null; Destroy(go); }
            return rt;
        }

        // ---------- exploded view ----------

        void BeginShowcase()
        {
            showcaseDone = true;
            if (!OnBench || ViewCamera == null) { OpenComparisonWhenReady(); return; }
            anchor = bridge.transform.parent;
            rootLocalPosition = bridge.transform.localPosition;
            rootLocalScale = bridge.transform.localScale;
            itemBounds = ItemBounds();
            centerLocal = anchor.InverseTransformPoint(itemBounds.center);
            CollectPieces();
            if (pieces.Count < 2) { OpenComparisonWhenReady(); return; }
            exploding = true;
            explodeStart = Time.unscaledTime;
            HideBenchPanels(true);
            ClearBanners();
            PlayWhoosh();
        }

        void CollectPieces()
        {
            pieces.Clear();
            var d = flow.Definition;
            var chosen = new List<Transform>();
            foreach (var node in d.nodes)
            {
                if (node.objectName == d.rootObjectName || !string.IsNullOrEmpty(node.visibleKey)) continue;
                var t = flow.GetObject(node.objectName);
                if (t == null || t == root || !t.gameObject.activeInHierarchy || !t.IsChildOf(bridge.transform)) continue;
                if (!t.GetComponentsInChildren<MeshRenderer>().Any(r => r.enabled)) continue;
                if (!chosen.Contains(t)) chosen.Add(t);
            }
            // Items authored with few flow parts still come apart along their top-level meshes.
            if (chosen.Count < 3)
                foreach (Transform child in root)
                    if (!chosen.Contains(child) && child.gameObject.activeInHierarchy && child.GetComponentsInChildren<MeshRenderer>().Any(r => r.enabled))
                        chosen.Add(child);
            var cam = ViewCamera;
            var camForward = cam.transform.forward;
            var camUp = cam.transform.up;
            var center = itemBounds.center;
            float size = Mathf.Max(itemBounds.extents.magnitude, .05f);
            var infos = chosen.Select(t =>
            {
                var renderers = t.GetComponentsInChildren<MeshRenderer>().Where(r => r.enabled).ToArray();
                var b = renderers[0].bounds;
                foreach (var r in renderers) b.Encapsulate(r.bounds);
                return (t, b, fastener: IsFastener(t.name));
            }).ToList();
            // An exploded diagram stacks the parts along the way they come out: the axis of the largest loose part
            // (the cover), turned towards the screen plane so the stack reads from the player's seat.
            var largest = infos.Where(i => !i.fastener).OrderByDescending(i => i.b.size.sqrMagnitude).FirstOrDefault();
            var axis = largest.t != null ? largest.b.center - center : camUp;
            axis -= Vector3.Project(axis, camForward) * .8f;
            if (axis.sqrMagnitude < 1e-6f) axis = camUp;
            axis.Normalize();
            if (Vector3.Dot(axis, Vector3.up) < -.2f) axis = Vector3.Reflect(axis, Vector3.up);
            Vector3 Lateral(Vector3 v) { v -= axis * Vector3.Dot(v, axis); return v - Vector3.Project(v, camForward) * .8f; }
            float spacing = size * .42f;
            var targets = new Dictionary<Transform, Vector3>();
            var layered = infos.Where(i => !i.fastener).OrderBy(i => Vector3.Dot(i.b.center - center, axis)).ToList();
            for (int i = 0; i < layered.Count; i++)
            {
                var rel = layered[i].b.center - center;
                targets[layered[i].t] = axis * (Vector3.Dot(rel, axis) * .3f + spacing * (i + 1)) + Lateral(rel) * 1.5f;
            }
            foreach (var f in infos.Where(i => i.fastener))
            {
                var rel = f.b.center - center;
                if (layered.Count == 0) { targets[f.t] = axis * spacing + Lateral(rel) * 1.8f; continue; }
                // A fastener floats just above the part it holds, spread out from its hole.
                var host = layered.OrderBy(h => (h.b.center - f.b.center).sqrMagnitude).First();
                var hostRel = host.b.center - center;
                targets[f.t] = targets[host.t] + axis * spacing * .55f + Lateral(rel - hostRel) * 1.8f;
            }
            // One scale for the whole diagram keeps its proportions and fits it to the screen.
            float fit = 1f;
            var points = new List<Vector3>();
            for (int i = 0; i < 8; i++)
                points.Add(center + Vector3.Scale(itemBounds.extents, new Vector3((i & 1) * 2 - 1, ((i >> 1) & 1) * 2 - 1, ((i >> 2) & 1) * 2 - 1)));
            foreach (var i in infos)
            {
                var exploded = center + targets[i.t];
                points.Add(exploded + Vector3.Scale(i.b.extents, Vector3.one));
                points.Add(exploded - Vector3.Scale(i.b.extents, Vector3.one));
            }
            var viewport = points.Select(q => cam.WorldToViewportPoint(q)).ToList();
            float height = Mathf.Max(.02f, viewport.Max(v => v.y) - viewport.Min(v => v.y));
            float width = Mathf.Max(.02f, viewport.Max(v => v.x) - viewport.Min(v => v.x));
            explodedScale = Mathf.Clamp(Mathf.Min(ExplodedScreenHeight / height, ExplodedScreenWidth / width), .45f, 1.7f);
            // Never push the item into the lens.
            var toCam = cam.transform.position - center;
            explodedScale = Mathf.Min(explodedScale, toCam.magnitude * .55f / Mathf.Max(size, .01f));
            var span = new Bounds(points[0], Vector3.zero);
            foreach (var q in points) span.Encapsulate(q);
            // Centre the diagram where the item sat: the stack grows both ways instead of off the top of the screen.
            diagramShiftLocal = anchor.InverseTransformVector(span.center - center);
            int index = 0;
            foreach (var info in infos)
            {
                var t = info.t;
                var rel = info.b.center - center;
                var offset = (targets[t] - rel) * fit;
                var dir = offset.sqrMagnitude > 1e-8f ? offset.normalized : axis;
                pieces.Add(new Piece
                {
                    t = t, name = t.name,
                    localPosition = t.localPosition, localRotation = t.localRotation,
                    worldPosition = t.position, worldRotation = t.rotation,
                    offset = offset,
                    spinAxis = Vector3.Cross(dir, camForward).sqrMagnitude > 1e-4f ? Vector3.Cross(dir, camForward).normalized : camUp,
                    spin = info.fastener ? 0f : 6f + 4f * (index % 3)
                });
                index++;
            }
            foreach (var p in pieces)
            {
                p.anchorPosition = anchor.InverseTransformPoint(p.worldPosition);
                p.anchorOffset = anchor.InverseTransformVector(p.offset);
                p.anchorRotation = Quaternion.Inverse(anchor.rotation) * p.worldRotation;
                p.anchorSpinAxis = anchor.InverseTransformDirection(p.spinAxis);
            }
            // Parent pieces must be posed before their children, which are posed in world space after them.
            pieces.Sort((a, b) => Depth(a.t).CompareTo(Depth(b.t)));
            // Reassembly: inner parts first, the cover next, fasteners last.
            var order = pieces.OrderBy(p => IsFastener(p.name) ? 1 : 0).ThenBy(p => Vector3.Dot(p.offset, axis)).ToList();
            for (int i = 0; i < order.Count; i++) order[i].returnAt = ExplodeSeconds + HoldSeconds + i * ReturnStagger;
            lastReturnAt = order.Count > 0 ? order[order.Count - 1].returnAt + ReturnSeconds : ExplodeSeconds + HoldSeconds;
        }

        int Depth(Transform t) { int n = 0; for (var p = t; p != null && p != bridge.transform; p = p.parent) n++; return n; }
        static bool IsFastener(string name) => name.IndexOf("screw", System.StringComparison.OrdinalIgnoreCase) >= 0;

        void TickExplode()
        {
            // The player carried it away or it moved: put everything back at once.
            // Everything is posed in the inspector anchor's frame, which keeps re-seating the item while the player looks on.
            if (!OnBench || bridge.transform.parent != anchor) { RestorePieces(); exploding = false; HideBenchPanels(false); return; }
            float t = Time.unscaledTime - explodeStart;
            float firstReturn = ExplodeSeconds + HoldSeconds;
            float g = t < ExplodeSeconds ? Mathf.SmoothStep(0f, 1f, t / ExplodeSeconds)
                : t < firstReturn ? 1f : 1f - Mathf.SmoothStep(0f, 1f, (t - firstReturn) / Mathf.Max(.01f, lastReturnAt - firstReturn));
            float s = Mathf.Lerp(1f, explodedScale, g);
            var c = centerLocal;
            bridge.transform.localScale = rootLocalScale * s;
            bridge.transform.localPosition = c + (rootLocalPosition - c) * s - diagramShiftLocal * (g * s);
            bool allLanded = true;
            foreach (var p in pieces)
            {
                float k;
                if (t < ExplodeSeconds) k = OutBack(t / ExplodeSeconds);
                else if (t < p.returnAt) k = 1f + .025f * Mathf.Sin((t - ExplodeSeconds) * 5f + p.spin);
                else
                {
                    float u = Mathf.Clamp01((t - p.returnAt) / ReturnSeconds);
                    k = 1f - u * u * u;
                    if (u >= 1f && !p.landed)
                    {
                        p.landed = true;
                        PlayClick(pieces.Count(x => x.landed));
                        LandBurst(p.t.position);
                    }
                }
                if (!p.landed) allLanded = false;
                p.t.SetPositionAndRotation(anchor.TransformPoint(c + (p.anchorPosition - c + p.anchorOffset * k) * s - diagramShiftLocal * (g * s)),
                    anchor.rotation * (Quaternion.AngleAxis(p.spin * Mathf.Clamp01(k), p.anchorSpinAxis) * p.anchorRotation));
            }
            if (t < ExplodeSeconds + HoldSeconds) ExplodeLabel(t);
            if (!allLanded) return;
            RestorePieces();
            exploding = false;
            FinishBurst(anchor != null ? anchor.TransformPoint(centerLocal) : itemBounds.center);
            OpenComparisonWhenReady();
        }

        static float OutBack(float x)
        {
            const float c1 = 1.70158f, c3 = c1 + 1f;
            x = Mathf.Clamp01(x) - 1f;
            return 1f + c3 * x * x * x + c1 * x * x;
        }

        void RestorePieces()
        {
            // Local poses are independent of each other, so the order does not matter.
            if (pieces.Count > 0 && bridge != null) { bridge.transform.localScale = rootLocalScale; bridge.transform.localPosition = rootLocalPosition; }
            foreach (var p in pieces)
                if (p.t != null) { p.t.localPosition = p.localPosition; p.t.localRotation = p.localRotation; }
            HideExplodeLabel();
        }

        void OpenComparisonWhenReady()
        {
            if (!OnBench) { HideBenchPanels(false); return; }
            if (before == null) { HideBenchPanels(false); FinishBanner(); return; }
            after = Shoot("RepairAfter");
            OpenComparison();
        }

        void OnDisable()
        {
            if (exploding) { RestorePieces(); exploding = false; }
            HideBenchPanels(false);
        }

        void OnDestroy()
        {
            if (exploding) RestorePieces();
            HideBenchPanels(false);
            if (flow != null) flow.Changed -= OnChanged;
            if (hud != null) Destroy(hud.gameObject);
            if (before != null) { before.Release(); Destroy(before); }
            if (after != null) { after.Release(); Destroy(after); }
        }

        // ---------- test hooks ----------

        /// <summary>Plays the exploded view and the comparison now, as the verified retest would.</summary>
        public void PlayShowcaseNow()
        {
            showcaseDone = false;
            if (!beforeTaken && OnBench) CaptureBefore();
            BeginShowcase();
        }

        public string StepsSummary => "步骤 " + flow.History.Count(h => h != "complete") + " 项 · 清洁 " + surfacesCleaned + " 面 · 用时 " +
            FormatSeconds(Time.unscaledTime - startedAt);

        static string FormatSeconds(float s)
        {
            int total = Mathf.Max(0, Mathf.RoundToInt(s));
            return (total / 60).ToString("00") + ":" + (total % 60).ToString("00");
        }
    }
}
