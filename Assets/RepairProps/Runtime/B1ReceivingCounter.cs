using System.Collections.Generic;
using BorderRepair.TwoNight;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BorderRepair.RepairProps
{
    [DisallowMultipleComponent]
    public sealed class B1ReceivingCounter : MonoBehaviour
    {
        [SerializeField] TextMesh intake, progress, bar;
        readonly List<Renderer> hidden = new List<Renderer>();
        readonly List<Renderer> covered = new List<Renderer>();
        Material readoutMaterial;
        Collider replacedCounterSolid;
        UnifiedClinicDirector clinic;
        RectTransform staffScreen;
        Vector3 previousScreenPosition;
        Quaternion previousScreenRotation;
        float nextRefresh;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Subscribe()
        {
            SceneManager.sceneLoaded -= SceneLoaded;
            SceneManager.sceneLoaded += SceneLoaded;
        }

        static void SceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (scene.path == Berth04Playable.InteriorArtScene)
            {
                var posters = Resources.Load<GameObject>("B1 Wall Posters");
                if (posters) Instantiate(posters, new InstantiateParameters { scene = scene });
                return;
            }
            if (scene.path != Berth04Playable.PlayableClinicScene) return;
            foreach (var root in scene.GetRootGameObjects())
                if (root.GetComponentInChildren<B1ReceivingCounter>(true)) return;

            var prefab = Resources.Load<GameObject>("B1ReceivingCounter");
            if (!prefab) { Debug.LogError("B1 receiving counter prefab is missing."); return; }
            Instantiate(prefab, new InstantiateParameters { scene = scene });
        }

        void Start()
        {
            if (gameObject.scene.path != Berth04Playable.PlayableClinicScene) { enabled = false; return; }
            foreach (var root in gameObject.scene.GetRootGameObjects())
            {
                clinic = root.GetComponentInChildren<UnifiedClinicDirector>();
                if (clinic) break;
            }
            var zones = ClinicZonesV2Runtime.Current;
            if (!clinic || !zones || !zones.Zones) { Debug.LogError("B1 receiving counter requires clinic and zones.", this); enabled = false; return; }
            var origin = clinic.ReceiveAnchor.position;
            origin.y = clinic.TradeSupportWorldY(clinic.ReceiveAnchor);
            transform.SetPositionAndRotation(origin, Quaternion.identity);
            var counter = zones.Zones.transform.Find("TradeCounterV2");
            foreach (var name in new[] { "ZC_Corner", "ZC_Terminal", "ZC_Terminal_Glass", "ZC_Desk", "ZC_Keyboard",
                "ZC_CashBox", "ZC_Fan", "ZC_Printer", "ZC_StatusPods", "ZC_TagStrings" })
                HideVisuals(counter.Find(name));

            if (transform.Find("Tripo V17"))
            {
                foreach (var name in new[] { "ZC_Counter", "ZC_CounterTop", "ZC_Tray_In" })
                {
                    var oldPart = counter.Find(name);
                    if (!oldPart) continue;
                    foreach (var renderer in oldPart.GetComponentsInChildren<Renderer>(true))
                    {
                        if (renderer.forceRenderingOff) continue;
                        renderer.forceRenderingOff = true;
                        covered.Add(renderer);
                    }
                }
            }

            // The fitted lower shell owns collision on both sides of the shelves.
            if (transform.Find("Tripo V17/03-under-counter"))
            {
                var oldSolid = counter.Find("ZC_Counter/ZC_Counter - solid");
                if (oldSolid && oldSolid.TryGetComponent<Collider>(out var solid) && solid.enabled)
                {
                    replacedCounterSolid = solid;
                    solid.enabled = false;
                }
            }

            // The opaque upper cabinet separates the staff terminal from the customer readout.
            staffScreen = zones.TerminalScreen;
            if (staffScreen)
            {
                previousScreenPosition = staffScreen.position;
                previousScreenRotation = staffScreen.rotation;
                var cabinet = transform.Find("Upper cabinet").GetComponent<Renderer>().bounds;
                var center = progress.transform.position;
                center.y = cabinet.center.y;
                center.z = cabinet.max.z + .005f;
                staffScreen.SetPositionAndRotation(center, Quaternion.Euler(0, 180, 0));
            }
            // All three readouts use the same font atlas. Depth testing lets the moving gate occlude each glyph.
            readoutMaterial = new Material(Resources.Load<Material>("B1CounterReadout"));
            UpdateReadoutAtlas(intake.font);
            foreach (var label in new[] { intake, progress, bar })
                label.GetComponent<MeshRenderer>().sharedMaterial = readoutMaterial;
            Font.textureRebuilt += UpdateReadoutAtlas;

            SceneManager.sceneLoaded += OnDistrictLoaded;
            OnDistrictLoaded(SceneManager.GetSceneByPath(Berth04Playable.DistrictScene), LoadSceneMode.Additive);
            Refresh();
        }

        void UpdateReadoutAtlas(Font font)
        {
            if (intake && font && font == intake.font)
                readoutMaterial.mainTexture = font.material.mainTexture;
        }

        void OnDistrictLoaded(Scene scene, LoadSceneMode mode)
        {
            if (!scene.IsValid() || !scene.isLoaded || scene.path != Berth04Playable.DistrictScene) return;
            foreach (var root in scene.GetRootGameObjects())
            {
                var rack = root.transform.Find("09 Interior pass - B1 clinic/Workshop - counter back, dock, life/Left wall - coat and calendar");
                if (!rack) continue;
                foreach (Transform child in rack)
                    switch (child.name)
                    {
                        case "Hook": case "Hook rail": case "Parka body": case "Parka hood": case "Parka sleeve":
                            HideVisuals(child);
                            break;
                    }
            }
        }

        void HideVisuals(Transform part)
        {
            if (!part) return;
            foreach (var renderer in part.GetComponentsInChildren<Renderer>(true))
            {
                if (!renderer.enabled) continue;
                renderer.enabled = false;
                hidden.Add(renderer);
            }
        }

        void Update()
        {
            if (Time.unscaledTime < nextRefresh) return;
            nextRefresh = Time.unscaledTime + .25f;
            Refresh();
        }

        void Refresh()
        {
            var session = clinic.Station.Session;
            if (clinic.MidnightCheckoutDue)
            {
                Display("24:00", "", clinic.CheckoutLabel, -1);
                return;
            }
            if (!clinic.Initialized || clinic.State == null || !clinic.State.CustomerCounterOpen || session == null)
            { Display("收件窗口", "", "待机", -1); return; }

            if (clinic.WaitingForOpening) { Display("收件窗口", "", "待机", -1); return; }
            string item = session.CurrentCase?.itemName;
            if (clinic.HasPendingCase)
            {
                int next = (clinic.State.ActiveTrade?.queueIndex ?? -1) + 1;
                if (next < session.CaseCount && next >= 0) item = session.Shift.cases[next].itemName;
                Display("待收件", item, "待接收", 0);
            }
            else if (clinic.Carrying) Display("已收件", item, "送往维修台", 0);
            else if (clinic.TradeState == ClinicTradeState.ReadyForReturn) Display("待退回", item, "退回原件", -1);
            else if (clinic.TradeState == ClinicTradeState.ReadyForDelivery) Display("待交件", item, "维修完成", 100);
            else if (clinic.TradeState == ClinicTradeState.InRepair)
            {
                var mounted = clinic.Station.Inspector.CurrentItem;
                var flow = mounted ? mounted.GetComponentInChildren<RepairPropFlow>(true) : null;
                if (!flow || flow.Session != session) { Display("在修", item, "维修中", -1); return; }
                // Each initial measurement, successful repair, valid retest and final verification is one check.
                int done = flow.FaultFixed ? 1 : 0;
                foreach (var test in flow.Definition.tests)
                {
                    done += flow.GetState("diagnosed." + test.id);
                    if (flow.RepairAttempted) done += flow.GetState("pass." + test.id);
                }
                int total = flow.Definition.tests.Count * 2 + 2;
                int percent = flow.Completed ? 100 : Mathf.RoundToInt(100f * done / total);
                Display("在修", item, RepairPropWorkflowStatus.Label(RepairPropWorkflowStatus.Phase(flow)), percent);
            }
            else Display("收件窗口", "", "待机", -1);
        }

        void Display(string status, string item, string stage, int percent)
        {
            SetText(intake, string.IsNullOrEmpty(item) ? status : status + "  ›  " + item);
            SetText(progress, percent < 0 ? stage : stage + "  " + percent + "%");
            int blocks = percent < 0 ? 0 : Mathf.RoundToInt(percent * .05f);
            SetText(bar, percent < 0 ? "" : new string('▰', blocks) + new string('▱', 5 - blocks));
        }

        readonly Dictionary<TextMesh, float> authoredSizes = new Dictionary<TextMesh, float>();

        static float TextWidth(TextMesh mesh, string value)
        {
            int size = Mathf.Max(1, mesh.fontSize);
            if (mesh.font && mesh.font.dynamic) mesh.font.RequestCharactersInTexture(value, size, mesh.fontStyle);
            float width = 0;
            foreach (char ch in value)
                width += mesh.font && mesh.font.GetCharacterInfo(ch, out var info, size, mesh.fontStyle)
                    ? info.advance : size * (ch < 128 ? .6f : 1f);
            return width;
        }

        void SetText(TextMesh mesh, string value)
        {
            var display = GameLocalization.Display(value);
            if (mesh.text == display) return;
            if (!authoredSizes.TryGetValue(mesh, out float original))
                authoredSizes[mesh] = original = mesh.characterSize;
            float scale = 1;
            if (display != value && display.Length > 0)
                scale = Mathf.Min(1, TextWidth(mesh, value) / Mathf.Max(1, TextWidth(mesh, display)));
            mesh.characterSize = original * scale;
            mesh.text = display;
        }

        void OnDestroy()
        {
            Font.textureRebuilt -= UpdateReadoutAtlas;
            if (readoutMaterial) Destroy(readoutMaterial);
            SceneManager.sceneLoaded -= OnDistrictLoaded;
            foreach (var renderer in hidden) if (renderer) renderer.enabled = true;
            foreach (var renderer in covered) if (renderer) renderer.forceRenderingOff = false;
            if (replacedCounterSolid) replacedCounterSolid.enabled = true;
            if (staffScreen) staffScreen.SetPositionAndRotation(previousScreenPosition, previousScreenRotation);
        }
    }
}
