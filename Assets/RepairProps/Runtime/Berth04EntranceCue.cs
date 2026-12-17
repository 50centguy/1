using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BorderRepair.RepairProps
{
    // Re-time the patrol already circling the harbour. Its original spline, banking, searchlight
    // and navigation lights still belong to DistrictMotion.
    public sealed class Berth04EntranceCue : MonoBehaviour
    {
        DistrictMotion motion;
        DistrictMotion.Flyer patrol;
        GameObject hours;
        bool hoursWasOn;
        AudioSource engines;
        readonly List<(Light lamp,float intensity)> lamps = new();
        readonly List<(Light lamp,float intensity)> roadLights = new();
        readonly List<(DistrictMotion.Lamp lamp,float intensity)> motionLamps = new();
        readonly List<(Renderer tube,MaterialPropertyBlock original,Color emission)> tubes = new();
        MaterialPropertyBlock block;
        float elapsed = -1;
        bool waitingForStairs;

        public void Bind()
        {
            block = new MaterialPropertyBlock();
            var scene = SceneManager.GetSceneByPath(Berth04Playable.DistrictScene);
            foreach (var root in scene.GetRootGameObjects())
            {
                motion ??= root.GetComponentInChildren<DistrictMotion>(true);
                foreach (var lamp in root.GetComponentsInChildren<Light>())
                {
                    if (lamp.name.StartsWith("Canopy batten")) lamps.Add((lamp,lamp.intensity));
                    if (lamp.name is "Aged sodium street lamp" or "Street fill" or "Reflected window light")
                    {
                        roadLights.Add((lamp,lamp.intensity));
                        lamp.intensity *= .72f;
                    }
                }
                foreach (var r in root.GetComponentsInChildren<MeshRenderer>())
                {
                    if (r.name == "Batten tube" && Vector3.Distance(r.transform.position,new Vector3(0,3,-6)) < 5)
                    {
                        var saved = new MaterialPropertyBlock();
                        r.GetPropertyBlock(saved);
                        var m = r.sharedMaterial;
                        if (m && m.HasProperty("_EmissionColor"))
                            tubes.Add((r,saved,m.GetColor("_EmissionColor")));
                    }
                }
                foreach (var node in root.GetComponentsInChildren<Transform>(true))
                    if (node.name == "Holo - shop hours 24H")
                    {
                        hours = node.gameObject;
                        hoursWasOn = hours.activeSelf;
                        hours.SetActive(false);
                    }
            }
            if (motion)
                foreach (var animated in motion.lamps)
                    if (animated.light && animated.light.name == "Aged sodium street lamp")
                    {
                        motionLamps.Add((animated,animated.intensity));
                        animated.intensity *= .72f;
                    }
            if (motion) patrol = System.Array.Find(motion.flyers,
                f => f.body && f.body.name == "Craft - NSP patrol skimmer");
        }

        public void PassOverShop()
        {
            waitingForStairs = true;
            if (patrol == null) return;
            // From the east entrance the visible pass must lead west, over B1 and on to the harbour.
            // Reverse a private copy so the authored traffic asset is never edited in play mode.
            var westbound = (Vector3[])patrol.path.Clone();
            System.Array.Reverse(westbound);
            patrol.path = westbound;
            patrol.phase = 9.1f - Time.time;
            motion.Evaluate(Time.time);
            if (Berth04Playable.Current.Marquee) Berth04Playable.Current.Marquee.FollowPass(patrol.body);
            engines = patrol.body.gameObject.AddComponent<AudioSource>();
            engines.spatialBlend = .85f;
            engines.minDistance = 9; engines.maxDistance = 48;
            engines.rolloffMode = AudioRolloffMode.Linear;
            engines.volume = .65f;
            engines.PlayOneShot(Resources.Load<AudioClip>("PatrolFlyby"));
        }

        void Update()
        {
            if (waitingForStairs && Berth04Playable.Current?.Join?.Walker is { } walker &&
                (walker.transform.position-new Vector3(0,1.4f,-7.0f)).sqrMagnitude < 11f*11f)
            {
                waitingForStairs = false;
                elapsed = 0;
            }
            if (elapsed < 0) return;
            elapsed += Time.deltaTime;
            // The canopy tubes catch the eye on approach from the eastern shopfronts.
            float dim = Mathf.Min(Dip(.24f,.26f),Dip(1.0f,.36f));
            foreach (var pair in lamps) if (pair.lamp) pair.lamp.intensity = pair.intensity*dim;
            foreach (var pair in tubes)
            {
                if (!pair.tube) continue;
                pair.tube.GetPropertyBlock(block);
                block.SetColor("_EmissionColor",pair.emission*dim);
                block.SetColor("_BaseColor",Color.white*dim);
                pair.tube.SetPropertyBlock(block);
            }
            if (elapsed > 1.6f) ResetLamps();
        }

        float Dip(float start,float length)
        {
            float u = Mathf.Clamp01((elapsed-start)/length);
            return 1f - .89f*Mathf.Sin(u*Mathf.PI);
        }

        void ResetLamps()
        {
            elapsed = -1;
            foreach (var pair in lamps) if (pair.lamp) pair.lamp.intensity = pair.intensity;
            foreach (var pair in tubes) if (pair.tube) pair.tube.SetPropertyBlock(pair.original);
        }
        public void OpenForBusiness() { if (hours) hours.SetActive(hoursWasOn); }
        void OnDestroy()
        {
            if (elapsed >= 0) ResetLamps();
            foreach (var road in roadLights) if (road.lamp) road.lamp.intensity = road.intensity;
            foreach (var road in motionLamps) road.lamp.intensity = road.intensity;
            OpenForBusiness();
            if (engines) Destroy(engines);
        }
    }
}
