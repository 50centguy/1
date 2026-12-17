using System;
using System.Collections.Generic;
using System.Linq;
using BorderRepair.Controls;
using BorderRepair.TwoNight;
using BorderRepair.UI;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace BorderRepair.RepairProps
{
    // Puts the V2 repair bench (Resources/RepairBenchV2, built by RepairBenchV2Builder) into the four-prop desktop
    // scene at play time and retires the primitive WorkbenchArea bench it replaces. Nothing in the scene asset changes:
    // old renderers are switched off with forceRenderingOff (their bounds stay valid, so the clinic still measures the
    // bench top from Bench_Top), their colliders are disabled, and everything is restored if this object is destroyed.
    // It also drives the bench's tool rack, the task lamp and the CRT readout.
    [AddComponentMenu("")]
    public sealed class RepairBenchV2Runtime : MonoBehaviour
    {
        public const string ScenePath = "Assets/RepairProps/Scenes/RepairProps_Clinic.unity";
        /// <summary>The Berth 04 playable copy of the clinic (stations moved into the B1); every clinic runtime installs there too.</summary>
        public const string PlayableClinicPath = "Assets/RepairProps/Scenes/Berth04_Playable_Clinic.unity";

        public static bool IsClinicScene(string path) =>
            string.Equals(path, ScenePath, StringComparison.OrdinalIgnoreCase) || string.Equals(path, PlayableClinicPath, StringComparison.OrdinalIgnoreCase);
        public const string PrefabResource = "RepairBenchV2";
        // Everything WorkbenchArea still draws: the bench itself, its desk clutter and (wall pass) the pegboard, upper
        // shelf, parts bins and the papers pinned above the bench, all rebuilt in the V2 asset.
        static readonly string[] HiddenPrefixes = { "Bench_", "Diag_", "Lamp_", "Toolbox_", "Tray_", "Placeholder_", "Box_",
            "Clutter_", "Records_", "Storage_", "Wall_" };
        // The room's wall-mounted monitor arm over the bench doubles the V2 bench's CRT.
        const string MonitorArm = "UC_MonitorArm";

        public static RepairBenchV2Runtime Current { get; private set; }

        readonly List<Renderer> hidden = new List<Renderer>();
        readonly List<Collider> disabled = new List<Collider>();
        readonly List<Light> darkened = new List<Light>();
        readonly List<RepairBenchProp> props = new List<RepairBenchProp>();
        GameObject bench;
        Transform displayScreen;
        Transform benchTop;
        Vector3 benchFront;
        bool placementCompleted;
        Light lamp;
        Text crt;
        float nextCrt;
        Text shelfAmps;
        float nextAmpSample;
        UnifiedClinicDirector clinic;
        Transform fixtureNeedleV, fixtureNeedleA;
        Quaternion needleRestV, needleRestA;
        Vector3 needleAxisV, needleAxisA;
        Renderer fixtureLedPower, fixtureLedLink;
        float needleV, needleA;
        Vector2 rightPress;
        bool rightArmed;
        ClinicCleaningController cleaning;

        /// <summary>The tool out of the tray and in the player's hand, following the pointer; null when empty-handed.</summary>
        public RepairBenchProp HeldTool { get; private set; }

        Transform koi, puck, catArm;
        Quaternion koiRest, catRest;
        Vector3 koiOffset, catAxis;

        public Transform FixtureNeedleV => fixtureNeedleV;
        public Transform HoloKoi => koi;
        public Transform LuckyCatArm => catArm;
        public bool FixturePowerLamp => fixtureLedPower != null && fixtureLedPower.enabled;
        public bool FixtureLinkLamp => fixtureLedLink != null && fixtureLedLink.enabled;

        public GameObject Bench => bench;
        readonly List<Bounds> toolHomeBounds = new List<Bounds>();
        internal IReadOnlyList<Bounds> ToolHomeBounds => toolHomeBounds;
        public Bounds ServiceMatBounds { get; private set; }
        public ReceiverServiceManual Manual { get; private set; }
        public int StaticRenderers { get; private set; }
        public IReadOnlyList<RepairBenchProp> Props => props;
        /// <summary>The tools as they lie in the tray, left to right on screen: the order of their number keys (null until
        /// the bench has been seen once with empty hands).</summary>
        public IReadOnlyList<RepairBenchProp> TrayOrder => trayOrder;
        List<RepairBenchProp> trayOrder;
        /// <summary>Number key of a tray tool (1-based), or 0.</summary>
        public int KeyOf(RepairBenchProp prop) => trayOrder != null ? trayOrder.IndexOf(prop) + 1 : 0;
        public int HiddenCount => hidden.Count;
        public Light Lamp => lamp;
        public string CrtText => crt != null ? crt.text : "";
        /// <summary>The bench CRT's screen surface (its readout canvas).</summary>
        public RectTransform CrtScreen => crt != null ? (RectTransform)crt.transform.parent : null;
        public RepairBenchProp FindProp(string objectName) => props.FirstOrDefault(p => p.name == objectName);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetHooks() { SceneManager.sceneLoaded -= OnSceneLoaded; Current = null; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Install() => SceneManager.sceneLoaded += OnSceneLoaded;

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (!RepairBenchV2Runtime.IsClinicScene(scene.path)) return;
            var host = new GameObject("RepairBenchV2 (runtime only)");
            SceneManager.MoveGameObjectToScene(host, scene);
            host.AddComponent<RepairBenchV2Runtime>();
        }

        void Awake()
        {
            Current = this;
            var prefab = Resources.Load<GameObject>(PrefabResource);
            benchTop = gameObject.scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Transform>(true)).FirstOrDefault(t => t.name == "Bench_Top");
            if (prefab == null || benchTop == null)
            {
                Debug.LogWarning("[RepairBenchV2] " + (prefab == null ? "Resources/" + PrefabResource + " missing (run Border Repair > Repair Props > Build Repair Bench V2)" : "no Bench_Top in scene") + "; keeping the old bench.");
                return;
            }
            bench = Instantiate(prefab);
            bench.name = "RepairBenchV2";
            SceneManager.MoveGameObjectToScene(bench, gameObject.scene);
            AlignToBenchTop(bench.transform, benchTop);
            HideOldBench();
            bool isB1 = gameObject.scene.path == PlayableClinicPath;
            displayScreen = isB1 ? BuildB1Visuals(bench.transform, transform, hidden) : Find(bench.transform, "BV2_Crt_Screen");
            clinic = FindFirstObjectByType<UnifiedClinicDirector>();
            if (isB1 && clinic != null) clinic.BeginWorkbenchLayout();
            if (!isB1 || Berth04Playable.Current == null)
                CompleteB1Placement(SceneManager.GetSceneByPath(Berth04Playable.InteriorArtScene));
        }

        public static void AlignToBenchTop(Transform bench, Transform top)
        {
            var reference = Find(bench, "Ref_BenchTopOrigin");
            bench.rotation = top.rotation * Quaternion.Inverse(reference.rotation) * bench.rotation;
            bench.position += top.position - reference.position;
        }

        static Vector3 FrontOf(Transform bench) => Vector3.ProjectOnPlane(
            Find(bench, "BV2_TopLip").position - Find(bench, "Ref_BenchTopOrigin").position, Vector3.up).normalized;

        public static Transform BuildB1Visuals(Transform bench, Transform host, IEnumerable<Renderer> originals)
        {
            var front = FrontOf(bench);
            var mat = Find(bench, "BV2_Mat").GetComponent<Renderer>();
            var defaultMat = mat.bounds;
            B1CornerWorkshop.ArrangeServiceDesk(bench, host, front);
            var optics = new GameObject("B1 optical instruments").AddComponent<B1BenchOptics>();
            optics.transform.SetParent(bench, false);
            optics.Fit(bench, defaultMat, front, host);
            WorkbenchToolModels.Install(bench);

            var terminal = new GameObject("B1 wall-side parts terminal").AddComponent<B1PartsDisplay>();
            terminal.transform.SetParent(bench, false);
            var screen = terminal.Fit(bench, Find(bench, "BV2_Crt_Screen"), front);
            var workshop = host.gameObject.AddComponent<B1CornerWorkshop>();
            workshop.Build(bench, originals);

            var surface = new GameObject(B1WorkshopAuthoring.SurfaceName).transform;
            surface.SetParent(bench, false);
            surface.SetPositionAndRotation(Find(bench, "BV2_Top").GetComponent<Renderer>().bounds.center,
                Quaternion.LookRotation(-front, Vector3.up));
            var benchPieces = bench.Cast<Transform>().Where(t => t.name == "BV2_Top" ||
                t.name == "BV2_TopLip" || t.name == "Ref_BenchTopOrigin" || t.name == "BV2_HazardTape" ||
                t.name == "BV2_Organizer" || t.name.StartsWith("BV2_Tool", StringComparison.Ordinal) ||
                t.name == "Task lamp mounting" || t.name == "Cutting mat footprint").ToArray();
            foreach (var piece in benchPieces) piece.SetParent(surface, true);
            optics.transform.SetParent(surface, true);
            terminal.transform.SetParent(surface, true);
            var desk = host.Find("B1 Corner Workshop/B1 desk accessories");
            if (desk != null) desk.SetParent(surface, true);
            var fixture = new GameObject("外部测试仪").transform;
            fixture.SetParent(surface, false);
            fixture.position = Find(bench, "BV2_Fixture").position;
            foreach (var part in bench.Cast<Transform>().Where(t => t.name.StartsWith("BV2_Fixture", StringComparison.Ordinal)).ToArray())
                part.SetParent(fixture, true);
            var bulb = Find(bench, "BV2_Lamp_Bulb");
            if (bulb != null) CreateLamp(bulb, mat.transform.position, .42f);
            return screen;
        }

        internal void CompleteB1Placement(Scene art)
        {
            if (!bench || placementCompleted) return;
            placementCompleted = true;
            bool isB1 = gameObject.scene.path == PlayableClinicPath;
            var mat = Find(bench.transform, "BV2_Mat").GetComponent<Renderer>();
            var liveTop = Find(bench.transform, "BV2_Top").GetComponent<Renderer>();
            var fixture = Find(bench.transform, "外部测试仪");
            var fixtureFront = fixture != null ? fixture.InverseTransformDirection(FrontOf(bench.transform)) : Vector3.zero;
            var authored = isB1 && art.isLoaded ? B1WorkshopAuthoring.FindInScene(art) : null;
            if (isB1)
            {
                var surface = bench.transform.Find(B1WorkshopAuthoring.SurfaceName);
                var corner = transform.Find("B1 Corner Workshop");
                var oldPose = new Pose(surface.position, surface.rotation);
                float oldTop = liveTop.bounds.max.y;
                bool fitted = B1LDeskFurniture.Install(bench.transform, corner, false);
                if (authored && authored.HasPreview) authored.ApplyToRuntime(bench.transform, transform);
                if (fitted && (!authored || !authored.HasPreview ||
                    !B1LDeskFurniture.HasBody(authored.transform.Find("维修台本体/" + B1WorkshopAuthoring.SurfaceName))))
                    B1LDeskFurniture.SeatInRoom(bench.transform, corner);
                var turn = surface.rotation * Quaternion.Inverse(oldPose.rotation);
                var oldToNew = Matrix4x4.TRS(surface.position, surface.rotation, Vector3.one) *
                    Matrix4x4.TRS(oldPose.position, oldPose.rotation, Vector3.one).inverse;
                if (clinic != null) clinic.RelocateWorkbench(oldToNew, turn, liveTop, liveTop.bounds.max.y - oldTop);
                foreach (var collider in benchTop.GetComponents<Collider>().Where(c => c.enabled))
                {
                    collider.enabled = false;
                    disabled.Add(collider);
                }
                var workshop = GetComponent<B1CornerWorkshop>();
                workshop.SeatQueueOnFurniture(surface.Find(B1LDeskFurniture.BodyName));
                workshop.PoseAirbrush(null, null);
            }
            if (isB1)
            {
                B1CornerWorkshop.SeatWorkingInstruments(bench.transform);
                B1PegboardLayout.Install(bench.transform);
                if (authored) authored.ApplyPegboardToRuntime(bench.transform);
                var meter = Find(bench.transform, "01-ammeter");
                if (meter) shelfAmps = B1PegboardLayout.CreateReadout(meter);
            }
            benchFront = FrontOf(bench.transform);
            ServiceMatBounds = mat.bounds;
            SetupProps(benchFront);
            SetupCrt(benchFront, displayScreen, isB1);
            SetupFixture(fixture != null ? fixture.TransformDirection(fixtureFront) : benchFront);
            koi = Find(bench.transform, "BV2_Holo_Koi");
            puck = Find(bench.transform, "BV2_HoloPuck");
            catArm = Find(bench.transform, "BV2_LuckyCat_Arm");
            if (koi != null && puck != null) { koiRest = koi.rotation; koiOffset = koi.position - puck.position; }
            if (catArm != null) { catRest = catArm.localRotation; catAxis = Quaternion.Inverse(catArm.rotation) * Vector3.Cross(Vector3.up, benchFront).normalized; }
            if (art.isLoaded)
            {
                var rests = art.GetRootGameObjects()
                    .Select(root => root.GetComponentInChildren<B1BenchToolRestPoints>(true))
                    .FirstOrDefault(points => points != null);
                if (rests != null)
                    foreach (var prop in props)
                    {
                        if (prop.Kind != RepairBenchPropKind.Tool || !rests.TryGetPoint(prop.name, out var point)) continue;
                        var desk = mat.transform.parent.parent.Find("B1 desk accessories");
                        if (isB1 && desk) B1CornerWorkshop.SeatHandTool(desk, prop, point);
                        var pose = new Pose(point.position,point.rotation);
                        var assembly = prop.CradledLoupe ? prop.transform.parent : prop.transform;
                        assembly.SetPositionAndRotation(pose.position, pose.rotation);
                        if (prop.CradledLoupe) B1BenchOptics.RestOnMat(prop, ServiceMatBounds.max.y);
                        prop.Initialize(benchFront);
                    }
            }
            if (isB1)
            {
                var reference = Find(bench.transform, "Ref_BenchTopOrigin");
                Manual = bench.AddComponent<ReceiverServiceManual>();
                if (Manual.Install(reference.position, benchFront)) props.Add(Manual.DeskProp);
                else { Destroy(Manual); Manual = null; }
            }
            SetupLeads();
            if (isB1)
            {
                GetComponent<B1CornerWorkshop>().ReserveRepairQueue(toolHomeBounds);
                ReserveServiceTools(mat.transform.parent.parent.Find("B1 desk accessories"));
                // Record parked visuals before staging can hide a cleaner or move a tool into the hand.
                foreach (var tool in props.Where(p => p.Kind == RepairBenchPropKind.Tool))
                {
                    var meshes = tool.GetComponentsInChildren<MeshRenderer>(true)
                        .Where(m => m.enabled && !m.forceRenderingOff).ToArray();
                    if (meshes.Length == 0) continue;
                    var bounds = meshes[0].bounds;
                    foreach (var mesh in meshes) bounds.Encapsulate(mesh.bounds);
                    if (bounds.min.y <= ServiceMatBounds.max.y + .10f)
                        toolHomeBounds.Add(bounds);
                }
            }
            StaticRenderers = V2StaticBatch.Combine(bench, t => t.GetComponent<RepairBenchProp>() != null
                || t.name.StartsWith("BV2_Tool_Meter_Probe", StringComparison.Ordinal)
                || t.name.StartsWith("BV2_Fixture_Needle", StringComparison.Ordinal) || t == koi || t == catArm);
            if (isB1 && clinic != null) clinic.EndWorkbenchLayout();
        }

        public static bool UpgradeLDeskPreview(Transform bench, Transform corner)
        {
            var surface = bench.Find(B1WorkshopAuthoring.SurfaceName);
            if (B1LDeskFurniture.HasBody(surface)) return B1LDeskFurniture.AttachSurfaceGuides(surface);
            if (!B1LDeskFurniture.Install(bench, corner, true)) return false;
            B1LDeskFurniture.SeatInRoom(bench, corner);
            return true;
        }

        public static IEnumerable<Renderer> OldBenchRenderers(Transform benchTop)
        {
            var root = benchTop;
            while (root.parent != null && !root.name.StartsWith("WorkbenchArea", StringComparison.Ordinal)) root = root.parent;
            var arm = benchTop.gameObject.scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Transform>(true))
                .FirstOrDefault(t => t.name == MonitorArm);
            var candidates = root.GetComponentsInChildren<Renderer>(true).Where(r => HiddenPrefixes.Any(p => r.name.StartsWith(p, StringComparison.Ordinal)));
            return arm == null ? candidates : candidates.Concat(arm.GetComponentsInChildren<Renderer>(true));
        }

        void HideOldBench()
        {
            // The old task lamp's light (soft shadows) would double up with the V2 lamp: retire it with its mesh.
            // (It lives in the scene's lighting rig, not under the bench.)
            foreach (var light in gameObject.scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Light>(true)))
                if (light.enabled && light.name.StartsWith("Bench_WorkLamp", StringComparison.Ordinal)) { light.enabled = false; darkened.Add(light); }
            foreach (var renderer in OldBenchRenderers(benchTop))
            {
                if (renderer.forceRenderingOff) continue;
                renderer.forceRenderingOff = true;
                hidden.Add(renderer);
                if (renderer.transform == benchTop) continue; // the clinic measures and parks on Bench_Top
                foreach (var collider in renderer.GetComponents<Collider>())
                    if (collider.enabled && !collider.isTrigger) { collider.enabled = false; disabled.Add(collider); }
            }
        }

        void SetupProps(Vector3 front)
        {
            var deskShell = bench.transform.Find(B1WorkshopAuthoring.SurfaceName + "/" + B1LDeskFurniture.BodyName);
            foreach (var mesh in bench.GetComponentsInChildren<MeshFilter>(true))
                // No collider on the 4 mm service mat: parked parts rest on the bench top through it (as with the old mat).
                if (mesh.GetComponent<Collider>() == null && mesh.sharedMesh != null &&
                    (!deskShell || !mesh.transform.IsChildOf(deskShell) || mesh.GetComponentInParent<RepairBenchProp>()) &&
                    mesh.name != "BV2_Mat" && mesh.GetComponent<MeshRenderer>() is { enabled: true })
                    mesh.gameObject.AddComponent<MeshCollider>().sharedMesh = mesh.sharedMesh;
            var bulb = Find(bench.transform, "BV2_Lamp_Bulb");
            if (bulb != null)
            {
                lamp = bulb.GetComponentInChildren<Light>() ??
                    CreateLamp(bulb, Find(bench.transform, "BV2_Mat")?.position ?? benchTop.position, 2f);
            }
            foreach (var prop in bench.GetComponentsInChildren<RepairBenchProp>(true))
            {
                if (!prop.enabled) continue;
                if (prop.Kind == RepairBenchPropKind.Door && (!deskShell || !prop.transform.IsChildOf(deskShell)))
                {
                    // Swing the free edge toward the player, whichever way the bench is turned.
                    var far = prop.GetComponentInChildren<Renderer>().bounds.center;
                    var probe = Quaternion.AngleAxis(-90, Vector3.up) * (far - prop.transform.position);
                    if (Vector3.Dot(probe, front) < 0) prop.Configure(RepairBenchPropKind.Door, prop.Label, null, 0, 100);
                }
                prop.Initialize(front, prop.Kind == RepairBenchPropKind.Lamp ? lamp : null);
                if (prop.CradledLoupe) prop.SetLensFloor(ServiceMatBounds.max.y);
                props.Add(prop);
            }
        }

        static Light CreateLamp(Transform bulb, Vector3 target, float intensity)
        {
            var light = new GameObject("BV2_LampLight").AddComponent<Light>();
            light.transform.SetParent(bulb, false);
            light.type = LightType.Spot; light.color = new Color(1f, .8f, .55f); light.intensity = intensity; light.range = 2.2f;
            light.spotAngle = 80; light.innerSpotAngle = 35; light.shadows = LightShadows.Hard; light.shadowStrength = .55f;
            light.transform.rotation = Quaternion.LookRotation(target - bulb.position, Vector3.up);
            return light;
        }

        /// <summary>The tester's slack leads (null when the bench model has no separate probes).</summary>
        public RepairBenchLeads Leads { get; private set; }

        void SetupLeads()
        {
            var meter = FindProp("BV2_Tool_Meter");
            var tray = Find(bench.transform, "BV2_ToolTray");
            var renderer = meter != null ? meter.GetComponentInChildren<Renderer>() : null;
            if (meter == null || tray == null || renderer == null || Find(bench.transform, "BV2_Tool_Meter_ProbeRed") == null) return;
            Leads = bench.AddComponent<RepairBenchLeads>();
            Leads.Initialize(meter, bench.transform, Find(bench.transform, "Ref_BenchTopOrigin").position.y,
                tray.GetComponent<Renderer>().bounds, renderer.sharedMaterial);
            if (Leads.Count == 0) { Destroy(Leads); Leads = null; }
        }

        void SetupFixture(Vector3 front)
        {
            fixtureNeedleV = Find(bench.transform, "BV2_Fixture_NeedleV");
            fixtureNeedleA = Find(bench.transform, "BV2_Fixture_NeedleA");
            if (fixtureNeedleV == null || fixtureNeedleA == null) { fixtureNeedleV = null; return; }
            needleRestV = fixtureNeedleV.localRotation; needleRestA = fixtureNeedleA.localRotation;
            // The dial faces the player: swing about the world "toward the player" axis, expressed in each needle's parent.
            needleAxisV = Quaternion.Inverse(fixtureNeedleV.rotation) * -front;
            needleAxisA = Quaternion.Inverse(fixtureNeedleA.rotation) * -front;
            fixtureLedPower = Find(bench.transform, "BV2_Fixture_LedPower")?.GetComponent<Renderer>();
            fixtureLedLink = Find(bench.transform, "BV2_Fixture_LedLink")?.GetComponent<Renderer>();
        }

        void SetupCrt(Vector3 front, Transform screen, bool refit)
        {
            if (screen == null) return;
            // The bench computer is where parts are ordered: a click on its screen opens the parts shop.
            if (screen.GetComponent<RepairBenchProp>() == null)
            {
                if (screen.GetComponent<Collider>() == null) screen.gameObject.AddComponent<BoxCollider>();
                var terminal = screen.gameObject.AddComponent<RepairBenchProp>();
                terminal.Configure(RepairBenchPropKind.Terminal, "配件电脑");
                terminal.Initialize(front);
                props.Add(terminal);
            }
            // The screen is a flat quad (it may be turned toward the work area): its thinnest local axis is the normal.
            var mesh = screen.GetComponent<MeshFilter>().sharedMesh;
            var size = Vector3.Scale(mesh.bounds.size, screen.lossyScale);
            int thin = size.x <= size.y && size.x <= size.z ? 0 : size.y <= size.z ? 1 : 2;
            var axes = new[] { screen.right, screen.up, screen.forward };
            var normal = axes[thin];
            if (Vector3.Dot(normal, front) < 0) normal = -normal;
            int a = (thin + 1) % 3, b = (thin + 2) % 3;
            int upAxis = Mathf.Abs(Vector3.Dot(axes[a], Vector3.up)) > Mathf.Abs(Vector3.Dot(axes[b], Vector3.up)) ? a : b;
            float height = size[upAxis], width = size[upAxis == a ? b : a];
            var center = screen.TransformPoint(mesh.bounds.center);
            var canvasObject = new GameObject("BV2_CrtReadout", typeof(RectTransform));
            canvasObject.transform.SetParent(bench.transform, false);
            var canvas = canvasObject.AddComponent<Canvas>(); canvas.renderMode = RenderMode.WorldSpace;
            var rect = (RectTransform)canvasObject.transform;
            const float unit = .0005f;
            rect.sizeDelta = new Vector2(width / unit, height / unit);
            rect.localScale = Vector3.one * unit;
            rect.SetPositionAndRotation(center + normal * .003f, Quaternion.LookRotation(-normal, Vector3.up));
            var textObject = new GameObject("Text", typeof(RectTransform));
            textObject.transform.SetParent(rect, false);
            var textRect = (RectTransform)textObject.transform;
            textRect.anchorMin = Vector2.zero; textRect.anchorMax = Vector2.one; textRect.offsetMin = new Vector2(14, 10); textRect.offsetMax = new Vector2(-14, -10);
            crt = textObject.AddComponent<global::BorderRepair.LocalizedText>();
            crt.font = RepairPropCyberStyle.UiFontOr(UIFontProvider.GetCjkFont(Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf")));
            crt.fontSize = 22; crt.lineSpacing = .95f; crt.color = new Color(.45f, 1f, .62f); crt.alignment = TextAnchor.UpperLeft;
            crt.horizontalOverflow = HorizontalWrapMode.Wrap; crt.verticalOverflow = VerticalWrapMode.Truncate; crt.raycastTarget = false;
            crt.text = "BRS-07 DIAG\n> 待机";
            if (refit) B1PartsDisplay.Format(rect, crt);
            crtSize = crt.fontSize;
        }

        // The tube cannot grow: its type steps down until the longest line fits, whichever language is on.
        void FitCrt()
        {
            string shown = ((global::BorderRepair.LocalizedText)crt).DisplayText;
            float room = crt.rectTransform.rect.width;
            if (shown == crtShown && Mathf.Abs(room - crtRoom) < .5f) return;
            crtShown = shown; crtRoom = room;
            crt.fontSize = crtSize;
            float wide = crt.preferredWidth;
            if (wide > room && room > 1) crt.fontSize = Mathf.Max(14, Mathf.FloorToInt(crtSize * room / wide));
        }
        int crtSize = 22;
        float crtRoom;
        string crtShown;

        void Update()
        {
            if (bench == null) return;
            if (clinic == null) clinic = FindFirstObjectByType<UnifiedClinicDirector>();
            if (cleaning == null) cleaning = FindFirstObjectByType<ClinicCleaningController>();
            // The cleaning tool is in the tray here, so its on-screen bar is not needed.
            if (cleaning != null && !cleaning.ControlsHidden && props.Any(p => p.IsCleaner)) cleaning.ControlsHidden = true;
            if (Manual != null) Manual.BindClinic(clinic);
            var station = clinic != null ? clinic.Station : null;
            var item = station != null && station.Inspector != null ? station.Inspector.CurrentItem : null;
            var bridge = item != null ? item.GetComponent<RepairPropStationBridge>() : null;
            bool atBench = bridge != null && bridge.WorkspaceVisible;
            ShowCleaningTools();
            if (Manual != null) Manual.TrackBenchTime(atBench ? bridge : null);
            foreach (var prop in props)
                // Nothing is in hand while the cleaning tool, the paint brush or the parts terminal has the hands
                // The cleaner is the tool in hand exactly while cleaning.
                // The paint can stands out while the appearance editor is open.
                if (prop.Kind == RepairBenchPropKind.Tool)
                    prop.SetSelected(atBench && (prop.IsCleaner ? Cleaning && cleaning.Method == prop.Method
                        : prop.IsPainter ? bridge.ContextPanel != null && bridge.ContextPanel.AppearanceOpen
                        : !station.BenchInputOccupied && bridge.ShownTool == prop.Tool));
            DriveHand(bridge, atBench && (Manual == null || !Manual.ReaderOpen), station);
            TrayKeys(bridge, atBench, station);
            if (crt != null && Time.unscaledTime >= nextCrt)
            {
                nextCrt = Time.unscaledTime + .25f;
                crt.text = CrtLines(bridge);
                FitCrt();
            }
            DriveFixture(bridge);
            AnimateTrinkets();
        }

        // The selected tool is in the hand, not just marked in the tray: it follows the pointer over the work, its tip on
        // the spot a left click would work on (the tester, which has no tip, waits beside the spot). Over the panel or a
        // window it stays where it was; during a hand motion it stays on the part. A right click without dragging (a
        // right drag turns the item) puts it back in the tray.
        bool Cleaning => cleaning != null && cleaning.Cleaning;
        public bool StagedCleaning => cleaning != null && cleaning.StagedCleaning;

        // Late-appearing marine tools need guaranteed homes even when the rear cover is already parked.
        readonly Dictionary<BorderRepair.Cleaning.CleanMethod, Pose> serviceHomes =
            new Dictionary<BorderRepair.Cleaning.CleanMethod, Pose>();

        void ReserveServiceTools(Transform desk)
        {
            void Reserve(BorderRepair.Cleaning.CleanMethod method, float x, float z, float width, float depth, float yaw)
            {
                var center = desk.TransformPoint(new Vector3(x, 0, z));
                center.y = ServiceMatBounds.max.y;
                serviceHomes[method] = new Pose(center, desk.rotation * Quaternion.Euler(0, yaw, 0));
                var across = desk.right * width;
                var back = desk.forward * depth;
                toolHomeBounds.Add(new Bounds(center, new Vector3(Mathf.Abs(across.x) + Mathf.Abs(back.x),
                    .03f, Mathf.Abs(across.z) + Mathf.Abs(back.z))));
            }
            Reserve(BorderRepair.Cleaning.CleanMethod.Tweezers, -.052f,-.234f,.136f,.039f,90);
            Reserve(BorderRepair.Cleaning.CleanMethod.WaterCloth, .064f,-.206f,.068f,.059f,0);
        }

        internal void RegisterServiceTool(RepairBenchProp prop)
        {
            if (serviceHomes.TryGetValue(prop.Method, out var home))
            {
                prop.transform.rotation = home.rotation;
                Physics.SyncTransforms();
                var hit = prop.GetComponent<Collider>().bounds;
                var mesh = prop.GetComponent<MeshRenderer>().bounds;
                prop.transform.position += home.position - new Vector3(hit.center.x,mesh.min.y-.0006f,hit.center.z);
                Physics.SyncTransforms();
            }
            prop.Initialize(benchFront);
            props.Add(prop);
            trayOrder = null;
        }

        internal void UnregisterServiceTool(RepairBenchProp prop)
        {
            props.Remove(prop);
            trayOrder = null;
        }

        void ShowCleaningTools()
        {
            if (cleaning == null) return;
            foreach (var prop in props)
            {
                if (!prop.IsCleaner) continue;
                bool visible = cleaning.CanUseMethod(prop.Method);
                if (visible == prop.gameObject.activeSelf) continue;
                if (!visible) prop.PutBack(true);
                prop.gameObject.SetActive(visible);
                trayOrder = null;
            }
        }

        // The tray is the tool selector: its tools are numbered left to right, and the number key takes (or puts back)
        // the tool exactly as a click on it does.
        void TrayKeys(RepairPropStationBridge bridge, bool atBench, RepairStationController station)
        {
            if (!atBench || Manual != null && Manual.ReaderOpen) return;
            var camera = station.Inspector.ViewCamera;
            if (trayOrder == null && HeldTool == null && camera != null)
            {
                trayOrder = props.Where(p => p.Kind == RepairBenchPropKind.Tool && p.gameObject.activeInHierarchy && p.GetComponentInChildren<Renderer>() != null)
                    .OrderBy(p => camera.WorldToScreenPoint(p.GetComponentInChildren<Renderer>().bounds.center).x).ToList();
            }
            int digit = RepairInput.DigitPressed;
            if (digit == 0 || trayOrder == null || digit > trayOrder.Count || !bridge.CanInteract) return;
            if (ClinicCallRuntime.Current != null && ClinicCallRuntime.Current.Active) return;   // the call window owns the number keys
            var focus = UnityEngine.EventSystems.EventSystem.current != null ? UnityEngine.EventSystems.EventSystem.current.currentSelectedGameObject : null;
            if (focus != null && focus.GetComponent<UnityEngine.UI.InputField>() != null) return;
            trayOrder[digit - 1].Activate(bridge);
        }

        void DriveHand(RepairPropStationBridge bridge, bool atBench, RepairStationController station)
        {
            RepairBenchProp held = null;
            if (atBench && Cleaning) held = props.FirstOrDefault(p => p.IsCleaner && p.Method == cleaning.Method) ?? props.FirstOrDefault(p => p.IsCleaner);
            else if (atBench && !station.BenchInputOccupied && bridge.ShownTool.HasValue)
                held = props.FirstOrDefault(p => p.Kind == RepairBenchPropKind.Tool && !p.IsCleaner && !p.IsPainter && p.Tool == bridge.ShownTool);
            else if (atBench && bridge.CanInteract)
                held = props.FirstOrDefault(p => p.LoupeRequested);
            foreach (var prop in props)
                if (prop.Kind == RepairBenchPropKind.Tool && prop != held) prop.PutBack(held != null);
            HeldTool = held;
            if (held == null) { rightArmed = false; return; }
            var camera = station.Inspector.ViewCamera;
            var gesture = bridge.Gesture;
            if (held.StationaryMeter && gesture != null && gesture.Busy)
            {
                rightArmed = false;
                if (camera != null && gesture.TryGetProbeSpot(camera, out var spot))
                {
                    held.Spot = spot;
                    held.Hold(spot, Vector3.up);
                }
                return;
            }
            var pointer = RepairInput.PointerPosition;
            bool overUi = RepairInput.PointerOverUI || bridge.ContextPanel != null && bridge.ContextPanel.ContainsScreenPoint(pointer);
            if (RepairInput.RightPressed && !overUi) { rightPress = pointer; rightArmed = true; }
            if (rightArmed && !RepairInput.RightHeld)
            {
                rightArmed = false;
                if ((pointer - rightPress).magnitude < 6f)
                {
                    if (held.IsCleaner) cleaning.SetCleaning(false); else bridge.SelectToolFromPanel(null);
                    if (held.IsCleaner ? !Cleaning : !station.ActiveTool.HasValue) { held.PutBack(); HeldTool = null; return; }
                }
            }
            // While cleaning the item takes every left press, so the tray is handled here: a click on a tool puts the
            // cleaner back, and takes that tool instead unless it was the cleaner itself.
            if (held.IsCleaner && RepairInput.LeftPressed && !overUi && camera != null)
            {
                Physics.SyncTransforms();
                var other = Physics.Raycast(camera.ScreenPointToRay(pointer), out var trayHit, 10, ~0, QueryTriggerInteraction.Ignore)
                    ? trayHit.transform.GetComponentInParent<RepairBenchProp>() : null;
                if (other != null && other.IsCleaner && other != held) { other.Activate(bridge); return; }   // swap cleaning tools
                if (other != null && other.Kind == RepairBenchPropKind.Tool)
                {
                    cleaning.SetCleaning(false);
                    if (!Cleaning) { held.PutBack(true); HeldTool = null; other.Activate(bridge); return; }
                }
            }
            bool busy = bridge.Gesture != null && bridge.Gesture.Busy;
            if (overUi || busy || camera == null || !camera.pixelRect.Contains(pointer)) return;
            Hold(held, camera, camera.ScreenPointToRay(pointer), station.Inspector.CurrentItem != null ? station.Inspector.CurrentItem.transform : null,
                ServiceMatBounds.max.y);
        }

        /// <summary>Puts <paramref name="tool"/>'s working end where <paramref name="ray"/> meets the work. Nothing of the
        /// tool goes below <paramref name="floorY"/> (the bench top): over the bench the handle stands up instead of
        /// sinking into the table, and the tester floats above it.</summary>
        public static void Hold(RepairBenchProp tool, Camera camera, Ray ray, Transform item, float floorY = float.NegativeInfinity)
        {
            Physics.SyncTransforms();
            Vector3 spot, normal;
            if (Physics.Raycast(ray, out var hit, 10, ~0, QueryTriggerInteraction.Ignore)) { spot = hit.point; normal = hit.normal; }
            else
            {
                float depth = item != null ? Vector3.Dot(item.position - ray.origin, ray.direction) : .5f;
                spot = ray.GetPoint(Mathf.Max(.2f, depth)); normal = -ray.direction;
            }
            var view = camera.transform;
            if (Vector3.Dot(normal, -ray.direction) < 0) normal = -normal;
            tool.Spot = spot;
            // Same size on screen wherever it is held: a tool carried toward the camera does not balloon, one over the far
            // edge of the mat does not shrink (the item's distance is the reference).
            if (item != null)
            {
                float reference = Vector3.Distance(camera.transform.position, item.position);
                tool.HoldScale = reference > .01f ? Mathf.Clamp(Vector3.Distance(camera.transform.position, spot) / reference, .7f, 1.4f) : 1f;
            }
            if (tool.CradledLoupe)
            {
                tool.HoldLens(spot - view.forward * .05f, view.rotation);
            }
            else if (tool.HasTip)
            {
                // Held like a pen in the right hand: the handle leans back toward the viewer and off to the right, and
                // always upward enough that its far end clears the bench by the thickness of a handle.
                var tip = spot + normal * .006f;
                var shaft = (view.right * .7f - view.up * .25f - ray.direction * .65f).normalized;
                float need = Mathf.Clamp((floorY + .035f - tip.y) / Mathf.Max(.05f, tool.Reach), .42f, .97f);
                for (int i = 0; i < 12 && shaft.y < need; i++) shaft = (shaft + Vector3.up * .25f).normalized;
                tool.Hold(tip, shaft);
            }
            else
            {
                var at = spot + view.right * .11f + Vector3.up * .07f;
                at.y = Mathf.Max(at.y, floorY + .07f);
                tool.Hold(at, (-ray.direction * .5f + Vector3.up * .85f).normalized);   // beside the spot, face up toward the viewer
            }
        }

        // The desk's cheap toys: a holographic koi circling its projector puck, and the lucky cat's waving paw.
        void AnimateTrinkets()
        {
            float time = Time.unscaledTime;
            if (koi != null)
            {
                float a = time * 50f;
                var orbit = Quaternion.AngleAxis(a, Vector3.up);
                koi.position = puck.position + orbit * koiOffset + Vector3.up * (.006f * Mathf.Sin(time * 1.7f));
                koi.rotation = orbit * Quaternion.AngleAxis(8f * Mathf.Sin(time * 6f), Vector3.up) * koiRest;
            }
            if (catArm != null) catArm.localRotation = catRest * Quaternion.AngleAxis(28f * Mathf.Sin(time * 3.2f), catAxis);
        }

        // The leased test fixture on the riser shows the flow's own state: PWR lamp and the volts needle follow test
        // power, the LINK lamp follows the external test connection, the milliamps needle swings while a load is applied.
        // Needles rest pegged left; the swing is about the panel normal (toward the player).
        void DriveFixture(RepairPropStationBridge bridge)
        {
            if (fixtureNeedleV == null) return;
            var flow = bridge != null ? bridge.Flow : null;
            bool power = flow != null && flow.GetState("power") != 0;
            bool link = flow != null && flow.GetState("fixture") != 0;
            float t = 1f - Mathf.Exp(-6f * Time.unscaledDeltaTime);
            needleV = Mathf.Lerp(needleV, power ? 1 : 0, t);
            float load = power && link ? .55f + .08f * Mathf.Sin(Time.unscaledTime * 2.3f) + .03f * Mathf.Sin(Time.unscaledTime * 11f) : 0f;
            needleA = Mathf.Lerp(needleA, load, t);
            if (shelfAmps && Time.unscaledTime >= nextAmpSample)
            {
                nextAmpSample = Time.unscaledTime + .2f;
                shelfAmps.text = power ? (link ? needleA : 0f).ToString("0.000", System.Globalization.CultureInfo.InvariantCulture) + " A" : "STBY";
            }
            fixtureNeedleV.localRotation = needleRestV * Quaternion.AngleAxis(Mathf.Lerp(-45, 35, needleV), needleAxisV);
            fixtureNeedleA.localRotation = needleRestA * Quaternion.AngleAxis(Mathf.Lerp(-45, 45, needleA), needleAxisA);
            if (fixtureLedPower != null) fixtureLedPower.enabled = power;
            if (fixtureLedLink != null) fixtureLedLink.enabled = link;
        }

        static string CrtLines(RepairPropStationBridge bridge)
        {
            if (bridge == null || bridge.Flow == null || bridge.Flow.Definition == null) return "BRS-07 DIAG\n> 待机 · 无工件\n> 收件后上台连接\n> 点屏幕 · 配件采购";
            var flow = bridge.Flow;
            if (bridge.Face?.OriginalRecordVisible == true)
            {
                var identity = flow.Definition.FindTest("identity");
                var check = identity == null ? RepairPropTestStatus.NotRun : RepairPropWorkflowStatus.TestStatus(flow, identity, bridge.TestJournal);
                string stamp = check == RepairPropTestStatus.Passed || check == RepairPropTestStatus.Normal ? "[ OK ]" : "[ -- ]";
                return $"原调谐记录  ·  只读\n{ReceiverIntake.ChannelLabel}\n{ReceiverIntake.ScheduleLabel}  {ReceiverIntake.CallTime}\n" +
                    $"{ReceiverIntake.LastSignal}\n{stamp} 原记录身份核对\n> 点屏幕 · 配件采购";
            }
            var lines = new List<string> { "BRS-07 DIAG  " + RepairPropText.Item(flow.Definition.kind), "> 阶段 " + RepairPropWorkflowStatus.Label(RepairPropWorkflowStatus.Phase(flow)) };
            foreach (var test in flow.Definition.tests)
            {
                var status = RepairPropWorkflowStatus.TestStatus(flow, test, bridge.TestJournal);
                string tag = status == RepairPropTestStatus.Passed || status == RepairPropTestStatus.Normal ? "[ OK ]"
                    : status == RepairPropTestStatus.ExpectedFault || status == RepairPropTestStatus.RetestFailed ? "[FAIL]" : "[ -- ]";
                lines.Add(tag + " " + test.label);
            }
            lines.Add("PWR " + (flow.GetState("power") != 0 ? "ON " : "OFF") + "  FIX " + (flow.GetState("fixture") != 0 ? "ON" : "OFF"));
            lines.Add(bridge.NeedsPurchase ? "!! 缺件 · 点屏幕采购" : "> 点屏幕 · 配件采购");
            return string.Join("\n", lines);
        }

        static Transform Find(Transform root, string name) =>
            root.name == name ? root : root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == name);

        void OnDestroy()
        {
            foreach (var renderer in hidden) if (renderer != null) renderer.forceRenderingOff = false;
            foreach (var collider in disabled) if (collider != null) collider.enabled = true;
            foreach (var light in darkened) if (light != null) light.enabled = true;
            hidden.Clear(); disabled.Clear(); darkened.Clear();
            if (bench != null) Destroy(bench);
            if (Current == this) Current = null;
        }
    }
}
