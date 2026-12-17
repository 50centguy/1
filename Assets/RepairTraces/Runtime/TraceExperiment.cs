using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace BorderRepair.RepairTraces
{
    /// <summary>一组实验条件：每个效果的开关 / 强弱。</summary>
    [Serializable]
    public class TraceCondition
    {
        public string name = "C";
        [Tooltip("痕迹浓度：0 = 没有痕迹")]
        [Range(0, 1)] public float traceStrength = 1f;
        [Tooltip("0 = 痕迹一直看得见；1 = 只有扫描灯照到才显形")]
        [Range(0, 1)] public float scanOnly = 1f;
        [Range(0, 1)] public float traceAmbient = 0.06f;
        [Range(0, 1)] public float rustAmount = 1f;
        [Tooltip("刻字深度（视差）：0 = 关掉")]
        [Range(0, 0.08f)] public float parallaxDepth = 0.03f;
        [Tooltip("溶解边缘宽度：0 = 没有边缘发光")]
        [Range(0, 0.3f)] public float edgeWidth = 0.05f;

        [Header("③ 使用时间")]
        [Tooltip("0 = 全新，1 = 用了很多年")]
        [Range(0, 1)] public float useAge = 1f;
        [Range(0, 1)] public float edgeWear = 1f;
        [Range(0, 1)] public float dirt = 1f;
        [Tooltip("使用时间对锈量的影响：0 = 不影响")]
        [Range(0, 1)] public float ageRust = 0.6f;

        [Header("④ 手垢")]
        [Range(0, 1)] public float grime = 1f;
        [Tooltip("0 = 左撇子，1 = 右手，0.5 = 两只手都用")]
        [Range(0, 1)] public float handedness = 1f;

        [Header("故障开关")]
        [Tooltip("这个条件下关掉哪些故障（编号）")]
        public List<int> disabledFaults = new List<int>();
    }

    /// <summary>
    /// A/B 对比实验：切换条件，并把"什么时候发现了哪个痕迹"写进 CSV。
    /// CSV 在 Application.persistentDataPath/RepairTraces/ 下，一次运行一个文件。
    /// </summary>
    public class TraceExperiment : MonoBehaviour
    {
        public List<TraceSurface> surfaces = new List<TraceSurface>();
        [Tooltip("没有挂 TraceSurface、但也用 RepairTraces 材质的零件：使用时间、手垢这些参数也要改它们")]
        public List<Renderer> lookOnly = new List<Renderer>();
        [Tooltip("物品痕迹档案：有的话，切换条件时按它设置每个故障的开关")]
        public RepairTraceItem item;
        public List<TraceCondition> conditions = new List<TraceCondition>
        {
            new TraceCondition { name = "A 无痕迹", traceStrength = 0f },
            new TraceCondition { name = "B 常显", scanOnly = 0f },
            new TraceCondition { name = "C 扫描显形" },
            new TraceCondition { name = "D 扫描显形·淡", traceStrength = 0.45f },
            new TraceCondition { name = "E 几乎全新", useAge = 0.1f },
            new TraceCondition { name = "F 左撇子", handedness = 0f },
            new TraceCondition { name = "G 没有使用痕迹", edgeWear = 0f, dirt = 0f, ageRust = 0f, grime = 0f },
        };
        public int current = 2;
        public bool writeCsv = true;

        public TraceCondition Current => conditions[Mathf.Clamp(current, 0, conditions.Count - 1)];
        public string LogPath { get; private set; }
        public float ConditionStartedAt { get; private set; }

        readonly StringBuilder pending = new StringBuilder();

        void Start()
        {
            foreach (var s in surfaces) if (s != null) s.Discovered += OnDiscovered;
            if (writeCsv)
            {
                string dir = Path.Combine(Application.persistentDataPath, "RepairTraces");
                Directory.CreateDirectory(dir);
                LogPath = Path.Combine(dir, "session_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".csv");
                File.WriteAllText(LogPath, "time,condition,event,trace_id,trace,seconds_since_condition_start\n", new UTF8Encoding(true));
            }
            Apply(current);
        }

        void OnDestroy()
        {
            foreach (var s in surfaces) if (s != null) s.Discovered -= OnDiscovered;
            Flush();
        }

        /// <summary>切到第 index 个条件：所有物品重置（锈回来、记录清空），重新计时。</summary>
        public void Apply(int index)
        {
            current = Mathf.Clamp(index, 0, conditions.Count - 1);
            var c = Current;
            foreach (var s in surfaces)
            {
                if (s == null) continue;
                s.ResetSurface();
                s.SetFloat("_TraceStrength", c.traceStrength);
                s.SetFloat("_ScanOnly", c.scanOnly);
                s.SetFloat("_TraceAmbient", c.traceAmbient);
                s.SetFloat("_RustAmount", c.rustAmount);
                s.SetFloat("_ParallaxDepth", c.parallaxDepth);
                s.SetFloat("_EdgeWidth", c.edgeWidth);
                s.SetFloat("_UseAge", c.useAge);
                s.SetFloat("_EdgeWearAmount", c.edgeWear);
                s.SetFloat("_DirtAmount", c.dirt);
                s.SetFloat("_AgeRust", c.ageRust);
                s.SetFloat("_GrimeAmount", c.grime);
                s.SetFloat("_Handedness", c.handedness);
            }
            foreach (var r in lookOnly)
            {
                TraceProps.SetFloat(r, -1, "_UseAge", c.useAge);
                TraceProps.SetFloat(r, -1, "_EdgeWearAmount", c.edgeWear);
                TraceProps.SetFloat(r, -1, "_DirtAmount", c.dirt);
                TraceProps.SetFloat(r, -1, "_GrimeAmount", c.grime);
                TraceProps.SetFloat(r, -1, "_Handedness", c.handedness);
                TraceProps.SetFloat(r, -1, "_TraceStrength", c.traceStrength);
                TraceProps.SetFloat(r, -1, "_ScanOnly", c.scanOnly);
                TraceProps.SetFloat(r, -1, "_TraceAmbient", c.traceAmbient);
            }
            if (item != null) item.PushFaultTable(c.disabledFaults);
            ConditionStartedAt = Time.time;
            Log("condition_start", 0, "");
        }

        /// <summary>单独改一个参数（不重置），比如运行中按键开关视差。</summary>
        public void Tweak(string property, float value)
        {
            foreach (var s in surfaces) if (s != null) s.SetFloat(property, value);
            foreach (var r in lookOnly) TraceProps.SetFloat(r, -1, property, value);
            Log("tweak " + property + "=" + value.ToString(CultureInfo.InvariantCulture), 0, "");
        }

        void OnDiscovered(TraceSurface surface, TraceInfo info)
        {
            // 同一个故障可能跨好几个零件（比如撬痕在外壳缝和卡扣上）：一处发现，全部算发现，只记一次
            foreach (var s in surfaces) if (s != null && s != surface) s.MarkFoundSilently(info.id);
            Log("discovered", info.id, info.label);
        }

        /// <summary>A/B 实验：运行中单独开关一个故障（会写进 CSV）。</summary>
        public void SetFault(int id, bool on)
        {
            var f = item != null ? item.Find(id) : null;
            if (f == null) return;
            TraceFaults.Set(id, on ? f.intensity : 0f, f.uvOnly);
            Log(on ? "fault_on" : "fault_off", id, f.label);
        }

        public void Log(string evt, int id, string label)
        {
            if (!writeCsv || LogPath == null) return;
            float t = Time.time;
            pending.Append(t.ToString("0.00", CultureInfo.InvariantCulture)).Append(',')
                .Append(Csv(Current.name)).Append(',').Append(Csv(evt)).Append(',')
                .Append(id).Append(',').Append(Csv(label)).Append(',')
                .Append((t - ConditionStartedAt).ToString("0.00", CultureInfo.InvariantCulture)).Append('\n');
            Flush();
        }

        void Flush()
        {
            if (pending.Length == 0 || LogPath == null) return;
            File.AppendAllText(LogPath, pending.ToString(), Encoding.UTF8);
            pending.Clear();
        }

        static string Csv(string s) => s.IndexOfAny(new[] { ',', '"', '\n' }) < 0 ? s : "\"" + s.Replace("\"", "\"\"") + "\"";
    }
}
