using System;

namespace BorderRepair.RepairProps
{
    // The order and the printed P numbers are shared with the illustrations.
    internal sealed class ServiceManualEdition
    {
        public readonly string Code, Folder, Title, Caption, HintCaption;
        public readonly string[] Points;
        ServiceManualEdition(string code, string folder, string title, params string[] points)
        {
            Code = code;
            Folder = folder + "ServiceManual/";
            Title = title;
            Caption = "整備資料 / " + code;
            HintCaption = Caption + "　· 提示";
            Points = points;
        }

        static readonly ServiceManualEdition Receiver = new ServiceManualEdition("RX", "Rx", "信号受信機", "同軸コネクタ", "主基板の測定点", "バッテリーリード");
        static readonly ServiceManualEdition Cartridge = new ServiceManualEdition("MC", "Mc", "メモリカートリッジ", "読出し端子", "基板ジャンパー", "元のデータコア");
        static readonly ServiceManualEdition Omamori = new ServiceManualEdition("OM", "Om", "サイバー御守", "背面と記憶コア", "内部電源プラグ", "起動ボタンとフレキ");
        static readonly ServiceManualEdition Power = new ServiceManualEdition("PS", "Ps", "整備用電源装置", "外部負荷と出力", "電池プラグ", "トレイと配線");

        public static ServiceManualEdition For(RepairPropKind kind)
        {
            switch (kind)
            {
                case RepairPropKind.Receiver: return Receiver;
                case RepairPropKind.Cartridge: return Cartridge;
                case RepairPropKind.Omamori: return Omamori;
                case RepairPropKind.Power: return Power;
                default: throw new ArgumentOutOfRangeException(nameof(kind));
            }
        }

        // Hints use observations available to the player, never the hidden fault or a replacement command.
        public static string FieldNote(RepairPropFlow flow, RepairPropPhase phase)
        {
            var kind = flow.Definition.kind;
            bool retest = phase == RepairPropPhase.Retest;
            if (phase == RepairPropPhase.Delivery)
                return "第 03 页 · 复测记录已齐。先在整件操作中确认交付，再到柜台交件。";
            if (phase == RepairPropPhase.Intake)
                return "第 01 页 · 核对工单上的保留要求，然后把整件放到维修台。";
            if (retest || phase == RepairPropPhase.InitialTest)
            {
                string page = retest ? "第 03 页 · " : "第 02 页 · ";
                if (flow.GetState("fixture") == 0)
                {
                    if (kind == RepairPropKind.Cartridge) return page + "把完整卡匣接到只读夹具，核对读头方向，保留原数据。";
                    if (kind == RepairPropKind.Omamori) return page + "把整件接到测试夹具，准备只读核对身份和观察按键响应。";
                    return page + "对照输出口接好外部测试夹具，准备比较空载与带载表现。";
                }
                if (flow.GetState("power") == 0) return page + "夹具已接入。开启测试供电，再观察整件的反应。";
                switch (kind)
                {
                    case RepairPropKind.Cartridge:
                        return page + "用只读方式核对识别是否连续、可读数据块的身份是否一致。";
                    case RepairPropKind.Omamori:
                        if (flow.GetState((retest ? "pass." : "diagnosed.") + "identity") == 0)
                            return page + "先核对原身份和记忆条目，只需读取身份记录。";
                        return page + (retest ? "逐次触发唤醒，记录三次连续响应。" : "触发一次唤醒，对照按键动作与实际响应。");
                    default:
                        return page + (flow.GetState((retest ? "pass." : "diagnosed.") + "no_load") == 0 ?
                            "先记下空载输出，作为接入标准模拟负载时的对照。" : "现在接入标准模拟负载，对照刚才的空载表现。");
                }
            }
            if (phase == RepairPropPhase.Replacement)
                return "第 01 页 · 对照装配图核对接口朝向、定位边和固定孔，保管好取下的原件。";
            if (phase == RepairPropPhase.Reassembly)
            {
                if (kind == RepairPropKind.Power) return "第 01 页 · 沿导轨检查托盘是否就位，核对线束、服务插头与侧盖固定件。";
                if (kind == RepairPropKind.Omamori) return "第 01 页 · 沿装配图检查排线、电源插头与后盖，留意插接方向。";
                return "第 01 页 · 顺着图检查板间跳线和上盖固定件，最后回到只读夹具。";
            }
            if (flow.GetState("power") != 0 || flow.GetState("fixture") != 0)
                return "第 02 页 · 先记录初测现象，关掉测试供电并解除外部连接，再开盖观察。";
            if (flow.GetState("cover") == 0) return "第 01 页 · 找到盖板的固定点，依次松开，把拆下的紧固件放在托盘里。";
            if (kind == RepairPropKind.Cartridge) return "第 02 页 · 顺着读头接口找到板间跳线，对照原数据核心的位置。";
            if (kind == RepairPropKind.Omamori) return "第 02 页 · 对照后盖内侧的供电插头与按键排线，检查前先隔离供电。";
            if (flow.GetState("isolated") == 0)
                return "第 02 页 · 对照侧盖内的电池服务插头，先隔离供电，保留密封电池盒。";
            return "第 02 页 · 顺着托盘导轨看线束和固定位置，核对抽出方向。";
        }
    }
}
