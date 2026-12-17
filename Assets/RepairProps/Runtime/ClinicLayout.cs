using System;
using BorderRepair.TwoNight;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BorderRepair.RepairProps
{
    /// <summary>
    /// The clinic's gameplay stations rearranged into another room: the Berth 04 playable copy of the clinic carries one,
    /// with the stations where the B1 has them. The runtimes read their authored room points through it. Without one
    /// (RepairProps_Clinic itself) every point is exactly as authored.
    /// A station moves rigidly: p' = yaw * p + offset, in the clinic's own frame.
    /// </summary>
    [DefaultExecutionOrder(-32000)]
    public sealed class ClinicLayout : MonoBehaviour
    {
        public enum Station { Room, Counter, Dock, Bench, Surgery }

        [Serializable] public struct Move { public float yaw; public Vector3 offset; }
        [Serializable] public struct Pose { public string path; public Vector3 position; public Quaternion rotation; public bool active; }

        public static ClinicLayout Active { get; private set; }

        [Header("Stations (clinic frame -> this room)")]
        public Move counter, dock, bench, surgery;
        [Tooltip("This room's inside (walls to walls, floor to ceiling), clinic frame.")]
        public Bounds room = new Bounds(new Vector3(1.53f, 1.3f, -.49f), new Vector3(7.3f, 2.8f, 6.5f));
        [Tooltip("A second opening onto the street (the B1's display window), clinic frame.")]
        public Bounds window = new Bounds(new Vector3(2.67f, 2.12f, -3.45f), new Vector3(2.5f, .75f, .3f));
        [Tooltip("Underside of this room's ceiling: hanging things stop just short of it.")]
        public float ceiling = 2.55f;

        [Header("The zones prefab (counter, dock corner) child by child, world poses, parents first")]
        public Pose[] zones = new Pose[0];

        [Header("What does not come along")]
        public bool skipStorage = true, skipRoomKit = true, skipWallSigns = true;

        [Header("Routes (world points in this room)")]
        public Vector3 npcEntrance;
        public Vector3[] npcApproach = new Vector3[0];
        public Vector3[] patientIn = new Vector3[0];
        public Vector3 dockOut, westLane, eastLane, counterLane, counterHover, benchLane, benchHover;
        [Tooltip("Absolute yaw of the assistant over the counter and at the bench.")]
        public float counterYaw = 90, benchYaw = 270;

        internal bool IsPlayableB1 { get; private set; }

        const float DockShiftX = .975f;
        const float StockShiftX = .70f;
        Mesh floorStockMesh;
        static readonly Vector3 DockShift = Vector3.right * DockShiftX;
        [SerializeField, HideInInspector] bool dockPlacementBaked;

        // The stand, robot and service light are scene objects. Store their final B1
        // poses so a designer sees the same clearance in Scene view as in Play.
        public bool BakeDockPlacement(Action<Transform> recordOverride = null)
        {
            if (dockPlacementBaked) return false;
            foreach (var root in gameObject.scene.GetRootGameObjects())
            foreach (var part in root.GetComponentsInChildren<Transform>(true))
            {
                string n = part.name;
                if (n != "Unit07ServiceDock" && n != "UNIT07_RobotV4_DockReady" &&
                    n != "COL_Unit07Frame" && !n.StartsWith("Dock_ServiceLight", StringComparison.Ordinal)) continue;
                part.position += DockShift;
                recordOverride?.Invoke(part);
            }
            dock.offset += DockShift;
            dockPlacementBaked = true;
            return true;
        }

        void Awake()
        {
            Active = this;
            IsPlayableB1 = gameObject.scene.path == Berth04Playable.PlayableClinicScene;
            if (!IsPlayableB1) return;
            // Scene-authored station roots are already in B1 coordinates. The incident keys,
            // engine viewpoints and inspection fill are still in the original clinic frame.
            BakeDockPlacement();
            foreach (var root in gameObject.scene.GetRootGameObjects())
            {
                foreach (var t in root.GetComponentsInChildren<Transform>(true))
                {
                    string n = t.name;
                    if (n == "Unit07ServiceDock") FitDockSolids(t);
                    if (n == "RP_EngineBay" || n == "CamPose_Dock" ||
                             n.StartsWith("CamPose_Engine", StringComparison.Ordinal) ||
                             n.StartsWith("Dock_InspectionFill", StringComparison.Ordinal))
                        t.SetPositionAndRotation(P(Station.Dock, t.position), Q(Station.Dock) * t.rotation);
                }
                var incident = root.GetComponentInChildren<TrayIncident>(true);
                if (incident != null) incident.TransformWorldPath(Q(Station.Dock), dock.offset);
            }

            dockOut = new Vector3(.36f, 1.32f, 1.69f);
            westLane = new Vector3(.36f, 1.54f, 1.13f);
            eastLane = new Vector3(.36f, 1.72f, .15f);
            counterLane = new Vector3(.36f, 1.76f, -.56f);
            counterHover = new Vector3(.76f, 1.73f, -1.05f);
            benchLane = new Vector3(.18f, 1.76f, -.32f);
            benchHover = new Vector3(-.66f, 1.76f, -.32f);
            counterYaw = 180f;
            benchYaw = 270f;

            SceneManager.sceneLoaded += OnDistrictLoaded;
            var district = SceneManager.GetSceneByPath(Berth04Playable.DistrictScene);
            if (district.isLoaded) FitDistrictStock(district);
        }

        // B1 retired the original room-wide frame proxy. Keep the stationary base,
        // columns and tray shelf solid while the robot and its click box are out hauling.
        static void FitDockSolids(Transform dockRoot)
        {
            foreach (var part in dockRoot.GetComponentsInChildren<MeshFilter>(true))
            {
                switch (part.name)
                {
                    case "Dock_Base": case "Dock_Column": case "Dock_TrayShelf":
                    case "Dock_ShelfPost": case "Dock_SwitchPost":
                    case "Dock_Outrigger_L": case "Dock_Outrigger_R":
                        if (part.sharedMesh == null || part.GetComponent<Collider>() != null) break;
                        var solid = new GameObject(part.name + " - solid") { layer = 2 };
                        solid.transform.SetParent(part.transform, false);
                        var box = solid.AddComponent<BoxCollider>();
                        box.center = part.sharedMesh.bounds.center;
                        box.size = part.sharedMesh.bounds.size;
                        solid.AddComponent<BorderRepair.FirstOrder.FirstPersonBlocker>();
                        break;
                }
            }
        }

        static void OnDistrictLoaded(Scene scene, LoadSceneMode mode)
        {
            if (scene.path == Berth04Playable.DistrictScene) FitDistrictStock(scene);
        }

        // The low cartons are disconnected islands in the rack goods mesh. Only these
        // vertices project beyond the front of the rack. Keep the rack and its loads full-size.
        void MoveFloorStock(Transform goods)
        {
            if (!goods || !goods.gameObject.activeSelf || !goods.TryGetComponent<MeshFilter>(out var filter) || !filter.sharedMesh) return;
            floorStockMesh = filter.mesh;
            var vertices = floorStockMesh.vertices;
            var shift = goods.InverseTransformVector(Vector3.right * StockShiftX);
            for (int i = 0; i < vertices.Length; i++)
            {
                var point = goods.TransformPoint(vertices[i]);
                if (point.x < 1.65f && point.y < .60f) vertices[i] += shift;
            }
            floorStockMesh.vertices = vertices;
            floorStockMesh.RecalculateBounds();
        }

        static void FitDistrictStock(Scene scene)
        {
            foreach (var root in scene.GetRootGameObjects())
            {
                if (root.name != "District - moved to meet the clinic door") continue;
                const string interior = "09 Interior pass - B1 clinic/";
                var plank = root.transform.Find(interior + "Layout - shelving, dock corner, staff gate/Plank on blocks under the floor stock");
                var solid = root.transform.Find("B1 collision (generated)/Solid - Plank on blocks under the floor stock");
                Mesh[] loadedMeshes = null;
                if (plank != null)
                {
                    // The district marks the plank, three blocks and three core markings for
                    // static batching. Its baked draw can remain at the old world position.
                    foreach (var part in plank.GetComponentsInChildren<MeshRenderer>(true))
                        MakeMovable(part, ref loadedMeshes);
                    plank.position += Vector3.right * StockShiftX;
                }
                if (solid != null) solid.position += Vector3.right * StockShiftX;
                var rag = root.transform.Find(interior + "Workshop - counter back, dock, life/Rag drying");
                if (rag != null)
                {
                    MakeMovable(rag.GetComponent<MeshRenderer>(), ref loadedMeshes);
                    rag.position = new Vector3(1.24f, 2.25f, rag.position.z);
                }
                var fill = root.transform.Find("03 Entrance and work lights/Low dock fill");
                if (fill != null) fill.position += DockShift;
            }
        }

        // Give these eight small props their own draw. In a built static batch the mesh
        // filter can refer to a whole district buffer. Use the original bevel mesh when
        // resident, or the authored box dimensions if the build discarded that mesh.
        static void MakeMovable(MeshRenderer source, ref Mesh[] loadedMeshes)
        {
            if (source == null) return;
            var mesh = source.GetComponent<MeshFilter>().sharedMesh;
            var size = Vector3.one;
            if (source.isPartOfStaticBatch)
            {
                var spec = source.name switch
                {
                    "Plank" => ("Bevel_box_0", new Vector3(.332f, .035f, 1.52f)),
                    "Block" => ("Bevel_box_1", new Vector3(.20f, .295f, .39f)),
                    "Rag drying" => ("Bevel_box_131", new Vector3(.24f, .32f, .012f)),
                    _ => ("Cube", Vector3.one) // block-core dimensions are in its transform
                };
                size = spec.Item2;
                loadedMeshes ??= Resources.FindObjectsOfTypeAll<Mesh>();
                mesh = Array.Find(loadedMeshes, m => m.name == spec.Item1 &&
                    (m.bounds.size - spec.Item2).sqrMagnitude < .000001f);
            }

            GameObject draw;
            if (mesh != null)
            {
                draw = new GameObject(source.name + " - movable", typeof(MeshFilter), typeof(MeshRenderer));
                draw.GetComponent<MeshFilter>().sharedMesh = mesh;
                size = Vector3.one;
            }
            else
            {
                draw = GameObject.CreatePrimitive(PrimitiveType.Cube);
                draw.name = source.name + " - movable";
                var collider = draw.GetComponent<Collider>();
                collider.enabled = false;
                Destroy(collider);
            }
            draw.transform.SetParent(source.transform, false);
            draw.transform.localScale = size;
            draw.layer = source.gameObject.layer;
            var visible = draw.GetComponent<MeshRenderer>();
            visible.sharedMaterials = source.sharedMaterials;
            visible.shadowCastingMode = source.shadowCastingMode;
            visible.receiveShadows = source.receiveShadows;
            source.forceRenderingOff = true;
            source.enabled = false;
        }

        void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnDistrictLoaded;
            if (floorStockMesh != null) Destroy(floorStockMesh);
            if (Active == this) Active = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatic() => Active = null;

        Move Of(Station s) => s switch { Station.Counter => counter, Station.Dock => dock, Station.Bench => bench, Station.Surgery => surgery, _ => default };

        public static Vector3 P(Station s, Vector3 p)
        {
            if (Active == null || s == Station.Room) return p;
            var m = Active.Of(s);
            return Quaternion.Euler(0, m.yaw, 0) * p + m.offset;
        }

        public static Vector3 D(Station s, Vector3 d) => Q(s) * d;

        public static Quaternion Q(Station s) => Active == null || s == Station.Room ? Quaternion.identity : Quaternion.Euler(0, Active.Of(s).yaw, 0);

        /// <summary>Hanging things (scrim wires, projectors) end just under this room's ceiling.</summary>
        public static float Ceiling(float authored) => Active == null ? authored : Mathf.Min(authored, Active.ceiling - .03f);

        /// <summary>Puts the zones prefab's parts where this room has them (the B1 turned the racking against its
        /// partition and hung the dock corner on its back wall), and gives the racking a solid box.</summary>
        public static void ApplyZones(GameObject instance)
        {
            if (Active == null || instance == null) return;
            var root = instance.transform;
            foreach (var p in Active.zones)
            {
                var t = string.IsNullOrEmpty(p.path) ? root : root.Find(p.path);
                if (t == null) continue;
                t.SetPositionAndRotation(p.position, p.rotation);
                if (t != root && t.gameObject.activeSelf != p.active) t.gameObject.SetActive(p.active);
                // The upgraded B1 district owns these two draws. The zones batch also
                // enumerates inactive children, so release the instance mesh reference.
                if (Active.IsPlayableB1 && instance.scene == Active.gameObject.scene && !p.active &&
                    (p.path == "TradeCounterV2/ZC_Racking" || p.path == "TradeCounterV2/ZC_ShelfGoods") &&
                    t.TryGetComponent<MeshFilter>(out var retired))
                    retired.sharedMesh = null;
            }
            if (Active.IsPlayableB1)
            {
                // After ALL world poses have been restored, before the zones runtime batches
                // the meshes. Local Y on these FBX nodes is the longitudinal wall/shelf axis.
                var corner = root.Find("DockCornerV2");
                if (corner != null)
                {
                    corner.position += DockShift;
                    corner.localScale = Vector3.Scale(corner.localScale, new Vector3(1f, .56f, 1f));
                }
                Active.MoveFloorStock(root.Find("TradeCounterV2/ZC_ShelfGoods"));
                // Leave the floor in front of the B1 heater clear. Inactive meshes are still batch candidates.
                var stool = root.Find("TradeCounterV2/ZC_Stool");
                if (stool)
                {
                    stool.gameObject.SetActive(false);
                    if (stool.TryGetComponent<MeshFilter>(out var filter)) filter.sharedMesh = null;
                }
            }
            // What the player walks into: the counter (its run and the angled wing, by their own meshes, not one box round
            // the L), the stool and the racking. On Ignore Raycast, so the pointer still reaches the trays and goods.
            foreach (var r in instance.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (Array.IndexOf(Solid, r.name) < 0 || r.GetComponentInChildren<Collider>(true) != null) continue;
                var f = r.GetComponent<MeshFilter>();
                if (f == null || f.sharedMesh == null) continue;
                var go = new GameObject(r.name + " - solid") { layer = 2 };
                go.transform.SetParent(r.transform, false);
                if (r.name != "ZC_Racking" && (f.sharedMesh.isReadable || Application.isEditor))
                    go.AddComponent<MeshCollider>().sharedMesh = f.sharedMesh;
                else
                {
                    var box = go.AddComponent<BoxCollider>();
                    box.center = f.sharedMesh.bounds.center; box.size = f.sharedMesh.bounds.size;
                }
            }
        }

        static readonly string[] Solid = { "ZC_Counter", "ZC_Corner", "ZC_Stool", "ZC_Racking" };
    }
}
