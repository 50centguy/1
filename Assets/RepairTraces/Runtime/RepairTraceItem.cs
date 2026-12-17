using System;
using System.Collections.Generic;
using UnityEngine;

namespace BorderRepair.RepairTraces
{
    /// <summary>故障属于哪一类（研究里按类别做 A/B 对比）。</summary>
    public enum FaultCategory
    {
        /// <summary>物主自己的故事（记号、贴纸、物主说过的事）</summary>
        Story,
        /// <summary>A 普通维修故障：前人乱修留下的痕迹</summary>
        PreviousRepair,
        /// <summary>B 修复方式选择（金继式零件、隐形修 / 留痕修）</summary>
        RepairChoice,
        /// <summary>C 赛博朋克特殊故障</summary>
        Cyber,
    }

    /// <summary>玩家怎么"发现"这个故障。</summary>
    public enum FaultDiscovery
    {
        Scan = TraceFoundBy.Scan,
        Wipe = TraceFoundBy.Wipe,
        UvScan = TraceFoundBy.UvScan,
        /// <summary>不用发现（比如只是外观，或者由别的故障触发）</summary>
        None = 100,
    }

    /// <summary>印章画到哪一层（对应 Shader 读的哪张图、哪个通道）。</summary>
    public enum StampLayer
    {
        /// <summary>痕迹遮罩 R：扫描灯显形的痕迹</summary>
        Trace,
        /// <summary>痕迹遮罩 B：可以擦掉的东西（锈、盐壳、涂层）</summary>
        Crust,
        /// <summary>痕迹遮罩 A：刻进去的字或凹痕</summary>
        Engrave,
        /// <summary>贴片图：贴在表面上的颜色（贴纸、胶带、焊点）</summary>
        Patch,
        /// <summary>涂层颜色图：Crust 那一层是什么颜色（比如黑涂层上重印的白字）</summary>
        Coat,
        /// <summary>使用痕迹遮罩 R：凸出来、会被磨亮的地方（比如拧花的螺丝头）</summary>
        Convex,
        /// <summary>使用痕迹遮罩 B / A：左手 / 右手常握的地方</summary>
        GripLeft,
        GripRight,
    }

    public enum StampShape
    {
        /// <summary>整块（矩形，边缘柔和）</summary>
        Fill,
        /// <summary>矩形框（残胶、贴纸边）</summary>
        Frame,
        /// <summary>圆环（盐渍圈、杯底圈）</summary>
        Ring,
        /// <summary>一堆随机划痕</summary>
        Scratches,
        /// <summary>从中心往外的划痕（起子打滑）</summary>
        RadialScratches,
        /// <summary>一堆小圆点（焊点、腐蚀坑）</summary>
        Dots,
        /// <summary>一条横线（水位线、刀痕）</summary>
        Line,
        /// <summary>折线裂纹</summary>
        Crack,
        /// <summary>点阵字</summary>
        Text,
        /// <summary>不规则的一团</summary>
        Blob,
        /// <summary>立体椭球（不投影，直接按 3D 距离；手握的区域）</summary>
        Volume,
    }

    /// <summary>
    /// 一个"痕迹印章"：在物品的 3D 空间里摆一个小盒子，把一个 2D 图案投影到盒子里朝向它的表面上，
    /// 再烘焙进物品 uv 图集里的遮罩。这样不用手画贴图，改位置重新烘焙就行。
    /// 坐标都是"物品根节点的本地坐标"（米）。
    /// </summary>
    [Serializable]
    public class TraceStampSpec
    {
        public StampLayer layer = StampLayer.Trace;
        public StampShape shape = StampShape.Fill;
        [Tooltip("只画在这个零件上（空 = 盒子里所有朝向它的表面都画）")]
        public string onlyPart = "";
        [Tooltip("印章中心（物品本地坐标，米）")]
        public Vector3 center;
        [Tooltip("被印的表面朝哪个方向（表面法线）。印章沿反方向投下去")]
        public Vector3 surfaceNormal = Vector3.back;
        [Tooltip("图案的'上'方向")]
        public Vector3 up = Vector3.up;
        [Tooltip("宽、高、厚（米）。厚 = 投影能穿透多深")]
        public Vector3 size = new Vector3(0.02f, 0.02f, 0.006f);
        public float strength = 1f;
        [Tooltip("Patch / Coat 的颜色")]
        public Color color = Color.white;
        [Tooltip("Text 的文字（点阵字只有 0-9 A-Z - . : / 空格）")]
        public string text = "";
        [Tooltip("划痕 / 点的数量")]
        public int count = 8;
        [Tooltip("线宽（占图案宽度的比例）")]
        public float width = 0.04f;
        [Tooltip("文字字体故意不整齐（假芯片的重印字）")]
        public bool jitter;
        public int seed = 1;
    }

    /// <summary>这条线索和物主说的话是什么关系（研究的核心：玩家能不能从痕迹里读出陈述之外 / 之下的故事）。</summary>
    public enum StatementRelation
    {
        None,
        /// <summary>印证：痕迹证明物主说的是真的</summary>
        Supports,
        /// <summary>矛盾：痕迹和物主说的对不上</summary>
        Contradicts,
        /// <summary>补充：物主没说，但痕迹告诉了你</summary>
        Adds,
    }

    /// <summary>"只在玩家做出选择后才有结果"的故障（残留记忆、金继式零件）。</summary>
    public enum FaultChoiceKind
    {
        None,
        /// <summary>C4 前主人的残留记忆：读取 / 删除</summary>
        Memory,
        /// <summary>B 金继式零件：换上别的机器的零件，再选隐形修 / 留痕修</summary>
        PartSwap,
    }

    /// <summary>物品上的一个故障 / 痕迹，以及它对应的故事线索。</summary>
    [Serializable]
    public class TraceFaultSpec
    {
        [Tooltip("故障编号 1..255，写进痕迹遮罩 G 通道。同一件物品里不能重复")]
        public int id = 1;
        public string code = "A1";
        public FaultCategory category = FaultCategory.PreviousRepair;
        public string label = "故障";
        [TextArea(2, 5)] public string clue = "";
        public FaultDiscovery discovery = FaultDiscovery.Scan;
        [Tooltip("和物主陈述的关系（结案报告里统计）")]
        public StatementRelation relation = StatementRelation.Adds;
        [Tooltip("对照的那句陈述原话（没有就空着）")]
        public string statementQuote = "";
        [Tooltip("Scan：满亮度要看多少秒；Wipe：要擦出多少比例")]
        public float threshold = 0.8f;
        [Header("A/B 实验")]
        public bool enabled = true;
        [Range(0, 1)] public float intensity = 1f;
        [Tooltip("只在紫外灯下看得见")]
        public bool uvOnly;
        [Header("选择类")]
        public FaultChoiceKind choice = FaultChoiceKind.None;
        [TextArea(2, 5)] public string memoryText = "";
        [Tooltip("记忆是不是被改过（玩家读取后才知道）")]
        public bool memoryIsFake;
        [Tooltip("PartSwap：原件、替换件的零件名")]
        public string originalPart = "";
        public string replacementPart = "";
        [Header("印章")]
        public List<TraceStampSpec> stamps = new List<TraceStampSpec>();

        public TraceInfo ToTraceInfo() => new TraceInfo
        {
            id = id, label = label, story = clue, threshold = threshold,
            foundBy = discovery == FaultDiscovery.None ? TraceFoundBy.Scan : (TraceFoundBy)(int)discovery,
        };
    }

    /// <summary>
    /// 一件物品的"修理痕迹档案"：它有哪些痕迹 / 故障、每个对应什么故事线索。
    /// 编辑器里的烘焙工具读它生成遮罩；运行时 TraceBenchSession 读它做开关和记录。
    /// </summary>
    [CreateAssetMenu(menuName = "Repair Traces/Item Traces 物品痕迹档案", fileName = "Item_Traces")]
    public class RepairTraceItem : ScriptableObject
    {
        public string itemName = "物品";
        [Tooltip("物品的 prefab（烘焙时用来找零件）")]
        public GameObject prefab;
        [TextArea(2, 5)] public string ownerStatement = "";
        public List<TraceFaultSpec> faults = new List<TraceFaultSpec>();

        public TraceFaultSpec Find(int id) => faults.Find(f => f.id == id);

        /// <summary>把每个故障的开关、强弱、紫外属性写进全局表（Shader 和判定都读它）。</summary>
        public void PushFaultTable(ICollection<int> disabled = null)
        {
            foreach (var f in faults)
            {
                bool on = f.enabled && (disabled == null || !disabled.Contains(f.id));
                TraceFaults.Set(f.id, on ? f.intensity : 0f, f.uvOnly);
            }
        }
    }
}
