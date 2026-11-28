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
            SceneManager.sceneLoaded += OnDistrictLoaded;
            OnDistrictLoaded(SceneManager.GetSceneByPath(Berth04Playable.DistrictScene), LoadSceneMode.Additive);
            Refresh();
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
            if (!clinic.Initialized || clinic.State == null || clinic.State.phase != TwoNightPhase.Night1Counter || session == null)
            { Display("收件窗口", "", "待机", -1); return; }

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

        static void SetText(TextMesh mesh, string value)
        {
            if (mesh.text != value) mesh.text = value;
        }

        void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnDistrictLoaded;
            foreach (var renderer in hidden) if (renderer) renderer.enabled = true;
            foreach (var renderer in covered) if (renderer) renderer.forceRenderingOff = false;
            if (staffScreen) staffScreen.SetPositionAndRotation(previousScreenPosition, previousScreenRotation);
        }
    }
}
