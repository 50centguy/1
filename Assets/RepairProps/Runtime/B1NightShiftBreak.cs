using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BorderRepair.RepairProps
{
    // The bedside listening corner in the back room: a portable cassette deck and the enamel mug on its cork coaster
    // (NightShiftProps). Both work with the hand's buttons (B1Hand): a left click on the deck plays or pauses the tape
    // whatever the hand holds; the mug is taken with a left click, drunk from by holding the left button and put back
    // on its coaster (or any free place on a top) with the right. It starts with half a cup of cold tea left from
    // earlier; the thermos, the kettle and the dispenser fill it up again.
    public sealed class B1NightShiftBreak : MonoBehaviour
    {
        NightShiftProps props;
        AudioSource music;
        B1Vessel mug;
        B1ActivitySpot coaster;
        readonly List<Renderer> retired = new List<Renderer>();
        readonly List<Collider> retiredColliders = new List<Collider>();
        bool tapeStarted;

        public bool MusicPlaying => music != null && music.isPlaying;
        public bool CupHeld => mug != null && mug.Held;
        public int SipCount => mug != null ? mug.Sips : 0;
        public B1Vessel Mug => mug;
        public B1ActivitySpot CoasterSpot => coaster;
        public Transform Deck => props.Deck;
        public Transform Cup => props.Cup;
        public Transform Coaster => props.Coaster;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Register()
        {
            SceneManager.sceneLoaded -= InstallRoom;
            SceneManager.sceneLoaded += InstallRoom;
        }

        static void InstallRoom(Scene scene, LoadSceneMode mode)
        {
            if (scene.path != Berth04Playable.InteriorArtScene &&
                (scene.path != Berth04Playable.DistrictScene || Berth04Playable.IsInteriorArtLoaded)) return;
            foreach (var root in scene.GetRootGameObjects())
            foreach (var table in root.GetComponentsInChildren<Transform>(true))
            {
                if (table.name != "Bedside top" || !table.gameObject.activeInHierarchy) continue;
                var host = new GameObject("Night shift listening corner");
                host.transform.SetParent(table.parent, false);
                host.AddComponent<B1NightShiftBreak>().Install(table);
                return;
            }
        }

        void Install(Transform table)
        {
            var bounds = table.GetComponent<Renderer>().bounds;
            transform.SetPositionAndRotation(new Vector3(bounds.center.x, bounds.max.y, bounds.center.z), table.rotation);
            foreach (Transform child in table.parent)
            {
                if (child.gameObject.activeSelf && (child.name == "Enamel cup" || child.name == "Tea" || child.name == "Cup handle"))
                {
                    foreach (var r in child.GetComponents<Renderer>())
                        if (!r.forceRenderingOff) { r.forceRenderingOff = true; retired.Add(r); }
                    foreach (var c in child.GetComponents<Collider>())
                        if (c.enabled) { c.enabled = false; retiredColliders.Add(c); }
                }
            }
            props = gameObject.AddComponent<NightShiftProps>();
            props.Build();
            Deck.localPosition = new Vector3(.112f, 0, -.085f);
            Deck.localRotation = Quaternion.Euler(0, 201, 0);
            Coaster.localPosition = new Vector3(-.10f, 0, -.10f);
            float coasterHeight = 0;
            foreach (var r in Coaster.GetComponentsInChildren<Renderer>())
                coasterHeight = Mathf.Max(coasterHeight, r.bounds.max.y - Coaster.position.y);

            coaster = Coaster.gameObject.AddComponent<B1ActivitySpot>();
            coaster.place = B1ActivityPlace.Coaster;
            coaster.lift = coasterHeight;
            mug = Cup.gameObject.AddComponent<B1Vessel>();
            // turned on the coaster as it was dressed, the handle a little towards the bed
            mug.SetUp(B1VesselKind.Mug, 330, .085f, props.SetWater, props.SetLiquidColour, props.SetGripped, -15);
            mug.StartWith(.5f, B1Vessel.Room + 2, .8f);
            mug.HomeOn(coaster);

            music = Deck.gameObject.AddComponent<AudioSource>();
            music.playOnAwake = false;
            music.loop = true;
            music.clip = Resources.Load<AudioClip>("NightShift/NightFerry");
            music.volume = .36f;
            music.spatialBlend = 1;
            music.dopplerLevel = 0;
            music.minDistance = .65f;
            music.maxDistance = 7f;
            music.rolloffMode = AudioRolloffMode.Linear;

            var keys = Deck.gameObject.AddComponent<B1HandTarget>();
            keys.kind = B1TargetKind.Deck;
            keys.Hint = held => music.clip == null ? null : MusicPlaying ? "左键：停播 · 夜渡 / A 面" : "左键：播放 · 夜渡 / A 面";
            keys.Use = held => { TogglePlay(); return null; };
            B1Hand.Ensure();
        }

        public void TogglePlay()
        {
            if (music == null || music.clip == null) return;
            if (MusicPlaying) music.Pause();
            else if (tapeStarted) music.UnPause();
            else { music.Play(); tapeStarted = true; }
            props.SetPlaying(MusicPlaying);
            B1Hand.Instance?.PlayAt(B1HandSound.Switch, Deck.position, .45f);
        }

        void OnDestroy()
        {
            foreach (var r in retired) if (r != null) r.forceRenderingOff = false;
            foreach (var c in retiredColliders) if (c != null) c.enabled = true;
        }
    }
}
