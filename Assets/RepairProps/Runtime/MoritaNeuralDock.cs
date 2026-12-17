using UnityEngine;

namespace BorderRepair.RepairProps
{
    // Physical operator station. The linked camera, cursor and command state are
    // owned by SurgeryCloseupRuntime, including link interruption and re-entry.
    internal sealed class MoritaNeuralDock : MonoBehaviour
    {
        Material finish;
        Renderer lens;
        MaterialPropertyBlock indicator;
        int lastState = -1;

        public static void Install(SurgeryTableV2Runtime table)
        {
            var source = Resources.Load<GameObject>("MoritaService/MoritaNeuralDock");
            if (source == null) return;
            var dock = new GameObject("Bedside neural coupler");
            dock.transform.SetParent(table.transform, false);
            var foot = table.Floor - table.Right * .56f - table.HeadDir * .66f;
            dock.transform.SetPositionAndRotation(foot, Quaternion.LookRotation(table.Right, Vector3.up));
            var model = Instantiate(source, dock.transform);
            SurgeryTableV2Runtime.AlignToBed(model, foot, table.Right);
            var control = dock.AddComponent<SurgeryTableControl>();
            control.Configure(SurgeryControlKind.NeuralDock, "神经接入座");
            // Limit the pick surface to the head so clicks beside the stem can reach the bed.
            var target = dock.AddComponent<BoxCollider>();
            target.center = new Vector3(0, .865f, .002f);
            target.size = new Vector3(.225f, .082f, .248f);
            dock.AddComponent<MoritaNeuralDock>().SetUp(model);
        }

        void SetUp(GameObject model)
        {
            finish = MoritaArmSkin.CreateFinish();
            foreach (var renderer in model.GetComponentsInChildren<MeshRenderer>())
            {
                if (finish != null) renderer.sharedMaterial = finish;
                if (renderer.name == "StatusLens") lens = renderer;
            }
            indicator = new MaterialPropertyBlock();
        }

        void LateUpdate()
        {
            if (lens == null) return;
            bool linked = SurgeryCloseupRuntime.Current != null && SurgeryCloseupRuntime.Current.Active;
            bool ready = SurgeryPatientRuntime.Current?.PhaseNow == SurgeryPatientRuntime.Phase.Secured;
            int state = linked ? 2 : ready ? 1 : 0;
            if (state == lastState) return;
            lastState = state;
            var color = linked ? new Color(.15f,.88f,.77f) : ready ? new Color(.94f,.60f,.16f) : new Color(.12f,.14f,.14f);
            indicator.SetColor("_BaseColor", color);
            indicator.SetColor("_Color", color);
            lens.SetPropertyBlock(indicator);
        }

        void OnDestroy()
        {
            if (finish != null) Destroy(finish);
        }
    }
}
