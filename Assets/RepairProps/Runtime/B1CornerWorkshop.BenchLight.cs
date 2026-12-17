using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace BorderRepair.RepairProps
{
    public sealed partial class B1CornerWorkshop
    {
        // The bench reads as a pool of light on the item and a falloff around it.
        //   - Key: a narrow spot from above and in front of the worker, on the item's seat, with a soft shadow. It is the
        //     only strong light on the item; the desk lamp stays a small warm accent.
        //   - The broad pools around the mat (ceiling task pool, shelf strip, reflected shift light, the workshop batten
        //     and bounce, the inspection key) step well down, so the pegboard, tools and room sit darker than the item.
        // Some of these lights come from the saved district and some from runtimes that rebuild or re-grade them, so the
        // levels are re-asserted while the workshop lives (a rescan each second, a cheap assignment otherwise).
        static readonly (string name, float intensity, float spot)[] BenchLights =
        {
            ("BV2_LampLight", .35f, 56f),           // accent; was .42 over 80 degrees
            ("Workbench task pool", .70f, 0f),      // was 4.7
            ("Shelf working light", .45f, 70f),     // was 2.8 over 110 degrees
            ("Reflected work light", .06f, 0f),     // was .85; it lit the pegboard most
            ("InspectionKey", .12f, 0f),            // was 1.0
            ("InspectionFill", .08f, 0f),
            ("Batten - workshop light", 1.5f, 0f),  // was 2.6
            ("Warm bounce - workshop light", .20f, 0f),
        };

        public const float BenchLightRadius = 2.2f;
        public const float ItemKeyIntensity = 3.8f;
        readonly List<(Light light, int rule)> benchLights = new List<(Light, int)>();
        float nextBenchLightScan;
        Light itemKey;

        public int TunedBenchLights => benchLights.Count;
        public Light ItemKey => itemKey;

        BorderRepair.TwoNight.UnifiedClinicDirector clinicForKey;
        Vector3? keyToWorker, keySeat;
        readonly System.Diagnostics.Stopwatch lateClock = new System.Diagnostics.Stopwatch();

        // The slowest LateUpdate of this workshop since the last reset (scan, light levels, desk finish), in ms.
        public float WorstLateUpdateMs { get; private set; }
        public void ResetWorstLateUpdate() => WorstLateUpdateMs = 0f;

        // Some bench lights live in the district scene, which streams in additively: rescan in the same frame it loads,
        // so a freshly loaded light never shows (or reports) its authored level.
        void OnEnable() { UnityEngine.SceneManagement.SceneManager.sceneLoaded += RescanBenchLightsOnLoad; }
        void OnDisable() { UnityEngine.SceneManagement.SceneManager.sceneLoaded -= RescanBenchLightsOnLoad; }
        void RescanBenchLightsOnLoad(UnityEngine.SceneManagement.Scene scene, UnityEngine.SceneManagement.LoadSceneMode mode) => nextBenchLightScan = 0f;

        void LateUpdate()
        {
            if (!Application.isPlaying) return;
            lateClock.Restart();
            if (Time.unscaledTime >= nextBenchLightScan || benchLights.Exists(t => t.light == null))
            {
                nextBenchLightScan = Time.unscaledTime + 2f;
                ScanBenchLights();
            }
            foreach (var (light, rule) in benchLights)
            {
                var (name, intensity, spot) = BenchLights[rule];
                if (light.intensity != intensity) light.intensity = intensity;
                if (spot > 0f && light.type == LightType.Spot && light.spotAngle != spot)
                {
                    light.spotAngle = spot;
                    light.innerSpotAngle = Mathf.Min(light.innerSpotAngle, spot * .55f);
                }
            }
            TickDesk();
            float ms = (float)lateClock.Elapsed.TotalMilliseconds;
            if (ms > WorstLateUpdateMs) WorstLateUpdateMs = ms;
        }

        void ScanBenchLights()
        {
            benchLights.Clear();
            var bench = RepairBenchV2Runtime.Current != null ? RepairBenchV2Runtime.Current.Bench : null;
            var mat = bench != null ? Array.Find(bench.GetComponentsInChildren<MeshRenderer>(true), r => r.name == "BV2_Mat") : null;
            if (mat == null) return;
            var centre = mat.bounds.center;
            foreach (var light in FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None))   // include lights that switch on later
            {
                if (light == itemKey || Vector3.Distance(light.transform.position, centre) > BenchLightRadius + light.range) continue;
                int rule = Array.FindIndex(BenchLights, b => light.name.Equals(b.name, StringComparison.Ordinal));
                if (rule >= 0) benchLights.Add((light, rule));
            }
            PlaceItemKey(ReceiverBenchSeat ?? centre);
            deskCentre = centre;
            deskCentreKnown = true;
        }

        void PlaceItemKey(Vector3 seat)
        {
            if (itemKey == null)
            {
                itemKey = new GameObject("Bench item key").AddComponent<Light>();
                itemKey.transform.SetParent(transform, true);
                itemKey.type = LightType.Spot;
                itemKey.color = new Color(1f, .90f, .78f);
                itemKey.intensity = ItemKeyIntensity;
                itemKey.range = 1.8f;
                itemKey.spotAngle = 30f;
                itemKey.innerSpotAngle = 14f;
                itemKey.shadows = LightShadows.Soft;
                itemKey.shadowStrength = .75f;
                itemKey.shadowNearPlane = .05f;
                // Low-quality soft filtering: the cone is small and the penumbra is still soft; it halves the filter cost.
                itemKey.GetUniversalAdditionalLightData().softShadowQuality = UnityEngine.Rendering.Universal.SoftShadowQuality.Low;
            }
            // From above, a little toward the worker and to the left, so the item's front and top both model. The worker's
            // side is taken once from the bench camera; after that the key only moves if the seat does, so it stays put
            // while the camera leans in for tools.
            if (keyToWorker == null)
            {
                if (clinicForKey == null) clinicForKey = FindFirstObjectByType<BorderRepair.TwoNight.UnifiedClinicDirector>();
                var clinic = clinicForKey;
                var eye = clinic != null && clinic.Station != null && clinic.Station.Inspector != null && clinic.Station.Inspector.ViewCamera != null
                    ? clinic.Station.Inspector.ViewCamera.transform : null;
                if (eye != null)
                {
                    var flat = Vector3.ProjectOnPlane(eye.position - seat, Vector3.up);
                    keyToWorker = flat.sqrMagnitude > .0001f ? flat.normalized : Vector3.back;
                    keySeat = null;   // re-place once with the real direction
                }
            }
            if (keySeat.HasValue && (keySeat.Value - seat).sqrMagnitude < .0001f) return;
            var toWorker = keyToWorker ?? -transform.forward;
            if (keyToWorker.HasValue) keySeat = seat;
            var left = Vector3.Cross(Vector3.up, toWorker).normalized;
            var target = seat + Vector3.up * .07f;
            var position = target + Vector3.up * .78f + toWorker * .32f + left * .18f;
            itemKey.transform.SetPositionAndRotation(position, Quaternion.LookRotation(target - position, Vector3.up));
        }
    }
}
