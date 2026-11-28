using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BorderRepair.RepairProps
{
    public enum B1ActivityPlace { KettleBase = 0, TeaTin = 1, Shelf = 2, Coaster = 3 }

    // A place in the B1 for the first-person activities, saved in B1_InteriorArt so it can be moved in the editor (menu
    // Border Repair/Berth 04/Place B1 activity spots): where the kettle's base and the tea tin stand, and free places on
    // the tops where a mug or the kettle can be put down. The transform stands on the top it belongs to, +Z towards the
    // room. The kettle, its base and the tin are made at runtime (B1ActivityRoom); in the editor the spot draws their
    // outline. Duplicate a Shelf spot for another place to put things down.
    [SelectionBase]
    public sealed class B1ActivitySpot : MonoBehaviour
    {
        public B1ActivityPlace place = B1ActivityPlace.Shelf;
        [Tooltip("How far above this transform the thing put down stands (m): the base's top, a coaster's.")]
        public float lift;

        public static readonly List<B1ActivitySpot> All = new List<B1ActivitySpot>();

        // Where the editor menu (B1ActivitySpotsMenu) first puts them, in one group under the art scene's root: on the
        // low cabinets under the window (worktop y .894, x 1.415..3.935, z -3.405..-2.925), clear of the box files, the
        // CRT, the radio, the paper pile and the cactus. +Z faces the room: the kettle's handle and the base's switch.
        public const string ArtRoot = "B1 室内美术";
        public const string GroupName = "第一人称小动作（茶具、放置点）";
        public static readonly (string name, B1ActivityPlace place, Vector3 at, float yaw)[] Defaults =
        {
            ("电水壶（底座）", B1ActivityPlace.KettleBase, new Vector3(3.83f, .894f, -3.225f), 0),
            ("茶叶罐", B1ActivityPlace.TeaTin, new Vector3(3.84f, .894f, -2.99f), 0),
            ("放置点 - 窗下柜（报纸上）", B1ActivityPlace.Shelf, new Vector3(3.38f, .8965f, -3.15f), 0),
            ("放置点 - 窗下柜（左端）", B1ActivityPlace.Shelf, new Vector3(1.50f, .894f, -3.16f), 0),
        };
        public B1Holdable Occupant { get; internal set; }
        public Vector3 Surface => transform.position + Vector3.up * lift;
        public bool Free => Occupant == null || Occupant.Gone;

        void OnEnable() => All.Add(this);
        void OnDisable() => All.Remove(this);

        public bool Accepts(B1Holdable h)
        {
            switch (place)
            {
                case B1ActivityPlace.KettleBase: return h is B1Kettle;
                case B1ActivityPlace.Shelf: return h is B1Kettle || h is B1Vessel { Kind: B1VesselKind.Mug };
                case B1ActivityPlace.Coaster: return h is B1Vessel { Kind: B1VesselKind.Mug };
                default: return false;
            }
        }

#if UNITY_EDITOR
        void OnDrawGizmos()
        {
            Gizmos.color = new Color(1f, .7f, .3f, .9f);
            Gizmos.matrix = transform.localToWorldMatrix;
            switch (place)
            {
                case B1ActivityPlace.KettleBase:
                    Gizmos.DrawWireCube(new Vector3(0, .011f, 0), new Vector3(.168f, .022f, .168f));
                    Gizmos.DrawWireCube(new Vector3(0, .124f, .0f), new Vector3(.14f, .205f, .236f));
                    Gizmos.DrawLine(new Vector3(0, .17f, 0), new Vector3(0, .17f, -.11f));   // the spout, away from the room
                    break;
                case B1ActivityPlace.TeaTin: Gizmos.DrawWireCube(new Vector3(0, .057f, 0), new Vector3(.076f, .114f, .076f)); break;
                default: Gizmos.DrawWireCube(new Vector3(0, lift + .002f, 0), new Vector3(.09f, .004f, .09f)); break;
            }
            Gizmos.matrix = Matrix4x4.identity;
            UnityEditor.Handles.Label(transform.position + Vector3.up * .28f,
                place == B1ActivityPlace.KettleBase ? "电水壶" : place == B1ActivityPlace.TeaTin ? "茶叶罐" : "放置点");
        }
#endif
    }

    // Makes the kettle, its base and the tea tin where B1_InteriorArt's spots stand, when that scene loads.
    public sealed class B1ActivityRoom : MonoBehaviour
    {
        public B1Kettle Kettle { get; private set; }
        public B1HandTarget Tin { get; private set; }
        public B1HandTarget KettleSwitch { get; private set; }
        public static B1ActivityRoom Current { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Register()
        {
            SceneManager.sceneLoaded -= Install;
            SceneManager.sceneLoaded += Install;
        }

        static void Install(Scene scene, LoadSceneMode mode)
        {
            if (scene.path != Berth04Playable.InteriorArtScene) return;
            var spots = new List<B1ActivitySpot>();
            foreach (var root in scene.GetRootGameObjects()) spots.AddRange(root.GetComponentsInChildren<B1ActivitySpot>(false));
            if (spots.Count == 0) return;
            var host = new GameObject("B1 activities (runtime)");
            SceneManager.MoveGameObjectToScene(host, scene);
            host.AddComponent<B1ActivityRoom>().Build(spots);
        }

        void OnDestroy() { if (Current == this) Current = null; }

        void Build(List<B1ActivitySpot> spots)
        {
            Current = this;
            foreach (var spot in spots)
            {
                if (spot.place == B1ActivityPlace.KettleBase && Kettle == null)
                {
                    var stand = B1HandProps.Child(spot.transform, "Kettle base");
                    var body = new GameObject("Electric kettle").transform;
                    body.SetParent(transform, false);
                    body.gameObject.layer = spot.gameObject.layer;
                    var parts = B1HandProps.Kettle(body, stand);
                    spot.lift = parts.BaseTop;
                    Kettle = body.gameObject.AddComponent<B1Kettle>();
                    Kettle.SetUp(parts, spot);
                    KettleSwitch = parts.Switch.gameObject.AddComponent<B1HandTarget>();
                    KettleSwitch.kind = B1TargetKind.KettleSwitch;
                    KettleSwitch.Kettle = Kettle;
                    var kettle = Kettle;
                    KettleSwitch.Hint = held => held == kettle ? null : !kettle.OnBase ? "底座（壶不在上面）" : kettle.On ? "左键：关掉电水壶" : "左键：打开电水壶";
                    KettleSwitch.Use = held => held == kettle ? null : kettle.Switch();
                }
                else if (spot.place == B1ActivityPlace.TeaTin && Tin == null)
                {
                    var tin = B1HandProps.Child(spot.transform, "Tea tin");
                    B1HandProps.TeaTin(tin);
                    Tin = tin.gameObject.AddComponent<B1HandTarget>();
                    Tin.kind = B1TargetKind.TeaTin;
                }
            }
            B1Hand.Ensure();
        }
    }
}
