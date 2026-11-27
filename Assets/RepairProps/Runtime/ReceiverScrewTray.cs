using System.Collections.Generic;
using UnityEngine;

namespace BorderRepair.RepairProps
{
    public sealed partial class RepairPropBenchPresentation
    {
        const int TrayColumns = 3;
        const float TrayBase = .0025f;
        const float LooseScrewScale = 1.45f;
        const float TrayRim = .002f;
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
        Material trayMaterial;
        Renderer[] trayShell;
        Vector2 trayPitch;
        RepairPropStationBridge bathOwner;
        Transform bathBubbles;
        Renderer cycleLamp;
        MaterialPropertyBlock lampBlock;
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
            trayMaterial = new Material(Shader.Find("Universal Render Pipeline/Lit"))
                { name = "RX tray enamel", hideFlags = HideFlags.DontSave };
            trayMaterial.SetFloat("_Metallic", .35f);
            trayMaterial.SetFloat("_Smoothness", .54f);
            trayPitch = Vector2.Max(trayPitch + Vector2.one * .009f, new Vector2(.036f, .029f));
            float width = TrayColumns * trayPitch.x + .008f;
            float depth = Mathf.CeilToInt(trayScrews.Count / (float)TrayColumns) * trayPitch.y + .008f;
            const float lip = .005f;
            screwTray = new GameObject("RX_ScrewTray").transform;
            screwTray.SetParent(parkingRoot.transform, false);
            var steel = new Color(.75f, .79f, .82f);
            AddTrayVisual("Floor", PrimitiveType.Cube, screwTray, Vector3.up * (TrayBase / 2),
                new Vector3(width, TrayBase, depth), new Color(.49f, .55f, .59f));
            foreach (int sign in new[] { -1, 1 })
            {
                float midY = TrayBase + lip / 2;
                AddTrayVisual("LongRim", PrimitiveType.Cube, screwTray,
                    new Vector3(0, midY, sign * (depth - TrayRim) / 2), new Vector3(width, lip, TrayRim), steel);
                AddTrayVisual("ShortRim", PrimitiveType.Cube, screwTray,
                    new Vector3(sign * (width - TrayRim) / 2, midY, 0), new Vector3(TrayRim, lip, depth - 2 * TrayRim), steel);
            }
            cycleLamp = AddTrayVisual("CycleLamp", PrimitiveType.Cube, screwTray,
                new Vector3(0, TrayBase + lip + .0004f, -(depth - TrayRim) / 2),
                new Vector3(width * .32f, .0008f, .003f), new Color(.12f, .23f, .22f)).GetComponent<Renderer>();
            lampBlock = new MaterialPropertyBlock();
            trayShell = screwTray.GetComponentsInChildren<Renderer>();
        }

        Transform AddTrayVisual(string label, PrimitiveType shape, Transform parent, Vector3 offset, Vector3 size, Color color)
        {
            var piece = GameObject.CreatePrimitive(shape);
            piece.name = label;
            piece.transform.SetParent(parent, false);
            piece.transform.localPosition = offset;
            piece.transform.localScale = size;
            var collider = piece.GetComponent<Collider>();
            // Keep the actual floor ray-testable with an explicit layer mask, outside ordinary pointer picking.
            if (label == "Floor") piece.layer = 2;
            else
            {
                collider.enabled = false;
                Destroy(collider);
            }
            var renderer = piece.GetComponent<Renderer>();
            renderer.sharedMaterial = trayMaterial;
            var block = new MaterialPropertyBlock();
            block.SetColor("_BaseColor", color);
            block.SetColor("_Color", color);
            renderer.SetPropertyBlock(block);
            return piece.transform;
        }

        void SeatTrayScrews()
        {
            int rows = Mathf.CeilToInt(trayScrews.Count / (float)TrayColumns);
            for (int i = 0; i < trayScrews.Count; i++)
            {
                var p = trayScrews[i];
                HomePose(p, out _, out var home);
                p.parkedRotation = screwTray.rotation * FlatRotation(p, home);
                p.proxy.rotation = p.parkedRotation;
                var bounds = VisualBounds(p.visuals);
                var seat = new Vector3((i % TrayColumns - (TrayColumns - 1) * .5f) * trayPitch.x,
                    TrayBase, (i / TrayColumns - (rows - 1) * .5f) * trayPitch.y);
                p.parkedPosition = p.proxy.position + screwTray.TransformPoint(seat) + Vector3.up * bounds.extents.y - bounds.center;
                p.proxy.position = p.parkedPosition;
                p.proxy.gameObject.SetActive(p.removed);
            }
        }

        public bool TryStartScrewBath()
        {
            if (!CanStartScrewBath) return false;
            if (bathBubbles == null)
            {
                bathBubbles = new GameObject("PulseBubbles").transform;
                bathBubbles.SetParent(screwTray, false);
            }
            int count = 0;
            foreach (var p in trayScrews)
            {
                if (!NeedsBath(p)) continue;
                bathLoad.Add(p);
                var bounds = VisualBounds(p.visuals);
                for (int j = 0; j < 3; j++, count++)
                {
                    if (count == bubbles.Count)
                        bubbles.Add(AddTrayVisual("Bubble", PrimitiveType.Sphere, bathBubbles, Vector3.zero,
                            Vector3.one * .002f, new Color(.35f, .85f, .8f)));
                    var bubble = bubbles[count];
                    var offset = screwTray.rotation * new Vector3((j - 1) * .003f, 0, j == 1 ? .002f : -.002f);
                    bubble.position = bounds.center + Vector3.up * bounds.extents.y + offset;
                    bubble.gameObject.SetActive(true);
                }
            }
            for (int i = count; i < bubbles.Count; i++) bubbles[i].gameObject.SetActive(false);
            bathStarted = Time.unscaledTime;
            ScrewBathRunning = true;
            bathBubbles.gameObject.SetActive(true);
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
            for (int i = 0; i < bubbles.Count; i++)
            {
                var bubble = bubbles[i];
                if (!bubble.gameObject.activeSelf) continue;
                float pulse = Mathf.Repeat(elapsed * 1.8f + i * .37f, 1);
                bubble.localScale = Vector3.one * (.0015f + .0035f * Mathf.Sin(Mathf.PI * pulse));
            }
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
            if (trayMaterial != null) Destroy(trayMaterial);
        }

        void SetCycleLamp(float intensity)
        {
            var color = Color.Lerp(new Color(.12f, .23f, .22f), new Color(.27f, 1f, .83f), intensity);
            lampBlock.SetColor("_BaseColor", color);
            cycleLamp.SetPropertyBlock(lampBlock);
        }

        void ResetScrewBath()
        {
            if (ScrewBathRunning && cycleLamp != null) SetCycleLamp(0);
            ScrewBathRunning = false;
            bathLoad.Clear();
            if (bathBubbles != null && bathBubbles.gameObject.activeSelf) bathBubbles.gameObject.SetActive(false);
        }
    }
}
