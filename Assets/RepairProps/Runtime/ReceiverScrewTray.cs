using System.Collections.Generic;
using UnityEngine;

namespace BorderRepair.RepairProps
{
    public sealed partial class RepairPropBenchPresentation
    {
        const int TrayColumns = 2;
        const float TrayBase = .0025f;
        const float LooseScrewScale = 1.45f;
        const float BathSeconds = 2.4f;

        readonly List<Part> trayScrews = new List<Part>();
        // The base material slot belongs to the fastener. Labels and inspector overlays use other renderers/slots.
        sealed class FastenerFinish
        {
            public Renderer original, visual;
            public Material authored, instance;
        }

        readonly Dictionary<Part, FastenerFinish> finishes = new Dictionary<Part, FastenerFinish>();
        readonly List<Part> bathLoad = new List<Part>();
        readonly HashSet<Part> treated = new HashSet<Part>();
        Transform screwTray;
        Vector3[] seatOffsets;
        Renderer[] trayShell;
        Vector2 trayPitch;
        RepairPropStationBridge bathOwner;
        Transform bathBubbles;
        Renderer cycleLamp;
        readonly List<Transform> bubbles = new List<Transform>();
        float bathStarted;

        public bool ScrewBathRunning { get; private set; }
        public bool ScrewBathFinished => !ScrewBathRunning && treated.Count > 0 && trayScrews.Exists(LooseInTray)
            && !trayScrews.Exists(NeedsBath);
        public bool CanStartScrewBath => BathAtBench && bathOwner.CanInteract &&
            bathOwner.Gesture?.Busy != true && !ScrewBathRunning &&
            !trayScrews.Exists(p => p.moving) && trayScrews.Exists(NeedsBath);

        // Cleaning the parked cover may continue while the bath runs.
        bool BathAtBench => isActiveAndEnabled && laidOut && screwTray != null && OnBench &&
            clinic.ConsoleOpen && !clinic.Station.InputLocked && !clinic.Counter.DialogueVisible &&
            bathOwner != null && bathOwner.WorkspaceVisible &&
            (bathOwner.CanInteract || clinic.Station.CleaningActive) &&
            bathOwner.ContextPanel?.AppearanceOpen != true &&
            RepairBenchV2Runtime.Current?.Manual?.ReaderOpen != true &&
            RepairPropLauncher.Current?.MenuOpen != true && ClinicCallRuntime.Current?.Active != true &&
            flow.GetState("power") == 0 && flow.GetState("fixture") == 0;

        bool LooseInTray(Part p) => p.removed && !p.moving && IsRemoved(p.node)
            && p.proxy.gameObject.activeInHierarchy && flow.InventoryVisible(p.node);

        bool NeedsBath(Part p) => LooseInTray(p) && !treated.Contains(p);

        void InitializeScrewTray()
        {
            if (screwTray != null || !ReceiverRestorationBench) return;
            foreach (var p in parts)
            {
                var name = p.node.objectName;
                if (!name.StartsWith("RX_CoverScrew_", System.StringComparison.Ordinal) &&
                    !name.StartsWith("RX_RFScrew_", System.StringComparison.Ordinal)) continue;
                HomePose(p, out _, out var home);
                p.parkedRotation = FlatRotation(p, home);
                p.proxy.rotation = p.parkedRotation;
                p.proxy.localScale = p.homeScale * LooseScrewScale;
                var size = VisualBounds(p.visuals).size;
                trayPitch = Vector2.Max(trayPitch, new Vector2(size.x, size.z));
                trayScrews.Add(p);
            }
            if (trayScrews.Count == 0) return;
            bathOwner = GetComponent<RepairPropStationBridge>();
            foreach (var p in trayScrews) PrepareFastenerFinish(p);
            trayPitch = Vector2.Max(trayPitch + Vector2.one * .006f, new Vector2(.024f, .025f));
            BuildBathHardware();
            seatOffsets = new Vector3[trayScrews.Count];
        }

        void SeatTrayScrews()
        {
            for (int i = 0; i < trayScrews.Count; i++)
            {
                var p = trayScrews[i];
                HomePose(p, out _, out var home);
                p.parkedRotation = screwTray.rotation * FlatRotation(p, home);
                p.proxy.rotation = p.parkedRotation;
                var bounds = VisualBounds(p.visuals);
                seatOffsets[i] = p.proxy.position - bounds.center + Vector3.up * bounds.extents.y;
                p.parkedPosition = drySeats[i].position + seatOffsets[i];
                p.proxy.position = p.parkedPosition;
                p.proxy.gameObject.SetActive(p.removed);
            }
        }

        public bool TryStartScrewBath()
        {
            if (!CanStartScrewBath) return false;
            for (int i = 0; i < trayScrews.Count; i++)
            {
                var p = trayScrews[i];
                if (!NeedsBath(p)) continue;
                bathLoad.Add(p);
                // Keep the original owner, marker, materials and picking mesh throughout the transfer.
                p.proxy.SetParent(wetSeats[i], true);
            }
            bathStarted = Time.unscaledTime;
            ScrewBathRunning = true;
            bathBubbles.gameObject.SetActive(true);
            UpdateBathMotion(0);
            SetCycleLamp(1);
            return true;
        }

        void TickScrewBath()
        {
            if (!ScrewBathRunning) return;
            if (!BathAtBench || bathLoad.Exists(p => !LooseInTray(p))) { ResetScrewBath(); return; }
            float elapsed = Time.unscaledTime - bathStarted;
            if (elapsed >= BathSeconds)
            {
                foreach (var p in bathLoad)
                {
                    treated.Add(p);
                    if (finishes.TryGetValue(p, out var finish))
                        SetMetalFinish(finish.instance, new Color(.9f, .94f, .97f), .57f, .64f);
                }
                ResetScrewBath();
                return;
            }
            SetCycleLamp(.55f + .45f * Mathf.Cos(elapsed * Mathf.PI * 3));
            UpdateBathMotion(elapsed);
        }

        void UpdateBathMotion(float elapsed)
        {
            // Lift out, load the captured batch, immerse, drain, unload, then seat the empty basket.
            float lift = Ramp(0, .13f) - Ramp(.36f, .56f) + Ramp(1.85f, 2.03f) - Ramp(2.28f, BathSeconds);
            basket.localPosition = basketDatum + Vector3.up * ((BasketHigh - BasketLow) * lift);
            float transfer = Ramp(.09f, .36f) - Ramp(2.03f, 2.28f);
            // Lift vertically before crossing the steel rim, then lower vertically over the assigned seat.
            float pickup = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0, .20f, transfer));
            float traverse = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.20f, .80f, transfer));
            float lower = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.80f, 1, transfer));
            bool immersed = elapsed >= .56f && elapsed < 1.85f;
            var waterBase = Vector3.up * (TankBase + .0016f);
            water.localPosition = waterBase + Vector3.up * (immersed ? .0003f * Mathf.Sin(elapsed * 17f) : 0);

            for (int i = 0; i < trayScrews.Count; i++)
            {
                var p = trayScrews[i];
                bool loaded = bathLoad.Contains(p);
                if (loaded)
                {
                    var dry = drySeats[i].position;
                    var wet = wetSeats[i].position;
                    var seat = Vector3.Lerp(dry, wet, traverse);
                    float clearance = Mathf.Max(dry.y, wet.y + BasketBack) + .004f;
                    seat.y = Mathf.Lerp(Mathf.Lerp(dry.y, clearance, pickup), wet.y, lower);
                    p.parkedPosition = seat + seatOffsets[i];
                    p.proxy.position = p.parkedPosition;
                }
                for (int j = 0; j < 3; j++)
                {
                    int k = i * 3 + j;
                    var bubble = bubbles[k];
                    bool show = loaded && immersed;
                    if (bubble.gameObject.activeSelf != show) bubble.gameObject.SetActive(show);
                    if (!show) continue;
                    // Each plume starts beside its actual screw and breaks at the separate water surface.
                    float phase = Mathf.Repeat((elapsed - .56f) * 1.75f + k * .373f, 1);
                    var seat = bathBubbles.InverseTransformPoint(wetSeats[i].position);
                    float angle = j * Mathf.PI * (2f / 3f) + i;
                    var drift = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * (.004f + phase * .002f);
                    seat.y = Mathf.Lerp(seat.y + .0025f, WaterLine - .0005f, phase);
                    bubble.localPosition = seat + drift;
                    bubble.localScale = Vector3.one * (.0012f + .0022f * Mathf.Sin(Mathf.PI * phase));
                }
            }
            float Ramp(float start, float end) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(start, end, elapsed));
        }

        void PrepareFastenerFinish(Part p)
        {
            int i = System.Array.FindIndex(p.originals, r => r.transform == p.source);
            if (i < 0 || p.originals[i].sharedMaterial == null) return;
            var authored = p.originals[i].sharedMaterial;
            var instance = new Material(authored) { name = p.node.objectName + "_Finish", hideFlags = HideFlags.DontSave };
            if (p.node.objectName.StartsWith("RX_CoverScrew_", System.StringComparison.Ordinal))
                SetMetalFinish(instance, new Color(.64f, .27f, .105f), .05f, .19f);
            var finish = new FastenerFinish { original = p.originals[i], visual = p.visuals[i], authored = authored, instance = instance };
            finishes.Add(p, finish);
            ReplaceBaseMaterial(finish.original, authored, instance);
            ReplaceBaseMaterial(finish.visual, authored, instance);
        }

        static void SetMetalFinish(Material material, Color tint, float metallic, float smoothness)
        {
            material.SetColor("_BaseColor", tint);
            if (material.HasProperty("_Metallic")) material.SetFloat("_Metallic", metallic);
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", smoothness);
        }

        static void ReplaceBaseMaterial(Renderer renderer, Material expected, Material replacement)
        {
            if (renderer == null) return;
            var slots = renderer.sharedMaterials;
            if (slots.Length == 0 || slots[0] != expected) return;
            slots[0] = replacement;
            renderer.sharedMaterials = slots;
        }

        void ReleaseTrayMaterials()
        {
            foreach (var finish in finishes.Values)
            {
                ReplaceBaseMaterial(finish.original, finish.instance, finish.authored);
                ReplaceBaseMaterial(finish.visual, finish.instance, finish.authored);
                Destroy(finish.instance);
            }
            foreach (var asset in bathAssets)
                if (asset != null) Destroy(asset);
            bathAssets.Clear();
        }

        void SetCycleLamp(float intensity)
        {
            var color = Color.Lerp(new Color(.34f, .19f, .055f), new Color(1f, .59f, .10f), intensity);
            indicator.SetColor("_BaseColor", color);
            indicator.SetColor("_EmissionColor", color * intensity * 1.5f);
        }

        void ResetScrewBath()
        {
            if (!ScrewBathRunning) return;
            if (cycleLamp != null) SetCycleLamp(0);
            foreach (var p in bathLoad)
            {
                if (p.proxy == null) continue;
                int i = trayScrews.IndexOf(p);
                p.proxy.SetParent(parkingRoot.transform, true);
                p.parkedPosition = drySeats[i].position + seatOffsets[i];
                // Synchronize captures the current position for an interrupted reinstall animation.
                if (IsRemoved(p.node)) p.proxy.position = p.parkedPosition;
            }
            if (basket != null) basket.localPosition = basketDatum;
            if (water != null) water.localPosition = Vector3.up * (TankBase + .0016f);
            ScrewBathRunning = false;
            bathLoad.Clear();
            if (bathBubbles != null && bathBubbles.gameObject.activeSelf) bathBubbles.gameObject.SetActive(false);
        }
    }
}
