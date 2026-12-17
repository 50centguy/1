using UnityEngine;

namespace BorderRepair.RepairProps
{
    public enum SurgeryControlKind { Pendant, Strap, Tray, Arms, Lamp, Patient, Inhaler, OfferInhaler, NeuralDock }

    /// <summary>A clickable part of the V2 surgery table (aimed at with the room crosshair, within reach), or the
    /// patient's surgery site (Patient: the operation's next step).</summary>
    [DisallowMultipleComponent]
    public sealed class SurgeryTableControl : MonoBehaviour
    {
        [SerializeField] SurgeryControlKind kind;
        [SerializeField] string label;
        public SurgeryControlKind Kind => kind;
        public string Label => label;
        public void Configure(SurgeryControlKind kind, string label) { this.kind = kind; this.label = label; }

        public string Hint
        {
            get
            {
                var table = SurgeryTableV2Runtime.Current;
                switch (kind)
                {
                    case SurgeryControlKind.Pendant:
                        if (table != null && table.FittedChair != null && SurgeryPatientRuntime.Current?.Busy == true)
                            return label + " · 诊疗椅随森田姿势联动";
                        return label + " · 左键：" + (table != null && table.ChairPose ? "放平" : "升起背板");
                    case SurgeryControlKind.Arms: return label + " · 左键：" + (SurgeryGantryV2Runtime.Current != null && SurgeryGantryV2Runtime.Current.ArmsDeployed ? "收回机械臂" : "展开机械臂");
                    case SurgeryControlKind.Lamp: return label + " · 左键：" + (SurgeryGantryV2Runtime.Current != null && SurgeryGantryV2Runtime.Current.LampOn ? "关灯" : "开灯");
                    case SurgeryControlKind.NeuralDock:
                        return SurgeryPatientRuntime.Current?.PhaseNow == SurgeryPatientRuntime.Phase.Secured
                            ? "神经接入座 · 左键接管维修臂" : "神经接入座 · 等待森田固定";
                    case SurgeryControlKind.Patient: return SurgeryProcedureRuntime.Current != null ? label + " · " + SurgeryProcedureRuntime.Current.ClickHint : label;
                    case SurgeryControlKind.Inhaler: return SurgeryPatientRuntime.PickupHint;
                    case SurgeryControlKind.OfferInhaler: return SurgeryPatientRuntime.OfferHint;
                    case SurgeryControlKind.Strap:
                        if (table?.FittedChair != null && SurgeryPatientRuntime.Current?.UsedInhaler == true) return "已使用止痛吸入器";
                        if (table?.FittedChair != null && table.StrapClosed(this) && SurgeryProcedureRuntime.Current?.Complete != true)
                            return "胸带已扣紧";
                        if (table?.FittedChair != null && !table.StrapClosed(this) && table.CanCloseStraps)
                            return "扣紧胸带 · 免费，不使用止痛剂";
                        if (table != null && !table.StrapClosed(this) && !table.CanCloseStraps) return label + " · 等森田躺平后扣上";
                        return label + " · 左键：" + (table != null && table.StrapClosed(this) ? "解开" : "扣上");
                    default: return label + " · 左键：" + (table != null && table.TrayOut ? "收回" : "摆出");
                }
            }
        }
    }
}
