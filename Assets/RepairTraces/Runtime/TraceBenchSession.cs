using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace BorderRepair.RepairTraces
{
    /// <summary>
    /// 修理台测试场景的"一单"：拿一件物品（RepairTraceItem），把它所有的故障放在台子上实验。
    ///   C = 拆 / 装后盖（动画：螺丝一颗颗转出来，后盖抬起、翻面、放到旁边）
    ///       拧花的螺丝（A1）第一次会打滑拧不动 → 再按一次 C 换取丝器，慢慢取出来
    ///   T = 故障开关面板（A/B 实验：单独开关某个故障）
    ///   Y / N = 残留记忆：读取 / 删除（扫描发现记忆芯片之后）
    ///   K = 换上别的机器的零件（金继式）   V = 留痕修 / 隐形修（金边慢慢出现 / 消失）
    /// 所有操作和选择都写进 TraceExperiment 的 CSV。
    /// </summary>
    public class TraceBenchSession : MonoBehaviour
    {
        public RepairTraceItem item;
        public TraceExperiment experiment;
        public Transform itemRoot;

        [Header("拆后盖")]
        [Tooltip("后盖本体（翻面放在台子上）")]
        public Transform cover;
        [Tooltip("拆后盖时要一起拿掉的螺丝等")]
        public List<GameObject> coverFasteners = new List<GameObject>();
        [Tooltip("后盖拆下来放在哪（世界坐标，后盖中心）")]
        public Vector3 parkPoint;
        [Tooltip("拧花的螺丝（A1）：第一次拧会打滑，要换取丝器")]
        public Transform strippedScrew;
        [Tooltip("A1 故障的编号（关掉这个故障时螺丝就是好的）")]
        public int strippedFaultId = 3;

        [Header("金继式零件")]
        public GameObject originalPart;
        public GameObject replacementPart;

        [Header("界面")]
        [Tooltip("用旧的文字界面（有 TraceHud 时会自动关掉）")]
        public bool drawGui = true;

        public bool Disassembled { get; private set; }
        public bool Swapped { get; private set; }
        public bool SeamVisible { get; private set; } = true;
        /// <summary>残留记忆：null = 还没选；true = 读了；false = 删了</summary>
        public bool? MemoryRead { get; private set; }
        public bool MemoryPrompt { get; private set; }
        /// <summary>正在播拆装 / 换件动画（这时不接受新的操作）</summary>
        public bool Busy { get; private set; }
        /// <summary>拆后盖动画里，已经取出几颗螺丝</summary>
        public int ScrewsOut { get; private set; }
        public int ScrewCount => coverFasteners.Count;
        /// <summary>拧花的螺丝已经试过一次、知道要换取丝器了</summary>
        public bool ExtractorReady { get; private set; }
        public TraceFaultSpec MemoryFault => memoryFault;
        public TraceFaultSpec SwapFault => swapFault;

        /// <summary>给界面的通知：cover_start / screw_out / screw_stripped / extractor / cover_off / cover_on / swap / restore / seam</summary>
        public event Action<string> Notice;

        Vector3 coverPos; Quaternion coverRot;
        readonly List<(Vector3 pos, Quaternion rot)> fastenerHome = new List<(Vector3, Quaternion)>();
        Vector3 originalHome, replacementHome;
        float seamValue = 1f;
        bool showPanel;
        string message = "";
        float messageTime = -10f;
        TraceFaultSpec memoryFault, swapFault;
        Rect panelRect;

        void Start()
        {
            if (item != null)
            {
                item.PushFaultTable();
                memoryFault = item.faults.Find(f => f.choice == FaultChoiceKind.Memory);
                swapFault = item.faults.Find(f => f.choice == FaultChoiceKind.PartSwap);
            }
            if (cover != null) { coverPos = cover.position; coverRot = cover.rotation; }
            foreach (var f in coverFasteners) fastenerHome.Add(f != null ? (f.transform.position, f.transform.rotation) : default);
            if (originalPart != null) originalHome = originalPart.transform.position;
            if (replacementPart != null) replacementHome = replacementPart.transform.position;
            if (experiment != null)
                foreach (var s in experiment.surfaces) if (s != null) s.Discovered += OnDiscovered;
            if (drawGui) TraceInspector.PointerOverPanel = p => showPanel && panelRect.Contains(new Vector2(p.x, Screen.height - p.y));
            ApplySeam(SeamVisible ? 1f : 0f);
        }

        void OnDestroy()
        {
            if (experiment != null)
                foreach (var s in experiment.surfaces) if (s != null) s.Discovered -= OnDiscovered;
            if (drawGui) TraceInspector.PointerOverPanel = null;
        }

        void OnDiscovered(TraceSurface s, TraceInfo info)
        {
            if (memoryFault != null && info.id == memoryFault.id && MemoryRead == null) MemoryPrompt = true;
        }

        void Update()
        {
            var keys = Keyboard.current;
            if (keys == null) return;
            if (keys.cKey.wasPressedThisFrame) ToggleCover();
            if (keys.tKey.wasPressedThisFrame) showPanel = !showPanel;
            if (MemoryPrompt && keys.yKey.wasPressedThisFrame) ChooseMemory(true);
            if (MemoryPrompt && keys.nKey.wasPressedThisFrame) ChooseMemory(false);
            if (keys.kKey.wasPressedThisFrame) SwapPart(!Swapped);
            if (keys.vKey.wasPressedThisFrame && Swapped) SetSeamVisible(!SeamVisible);
        }

        /// <summary>物品"朝外"的方向（后盖外面），世界坐标。</summary>
        Vector3 Outward => itemRoot != null ? -itemRoot.forward : Vector3.up;

        // ---------------- 拆后盖 ----------------

        bool StrippedScrewActive =>
            strippedScrew != null && TraceFaults.Gain(strippedFaultId) > 0f && item != null && item.Find(strippedFaultId) != null;

        /// <summary>C 键：拆 / 装。拧花的螺丝第一次会打滑。</summary>
        public void ToggleCover()
        {
            if (Busy || cover == null) return;
            if (Disassembled) { StartCoroutine(Refit()); return; }
            if (StrippedScrewActive && !ExtractorReady) { StartCoroutine(Stuck()); return; }
            StartCoroutine(Remove(StrippedScrewActive));
        }

        /// <summary>直接拆 / 装（测试和工具用，不经过"螺丝打滑"）。instant = 不播动画。</summary>
        public void SetDisassembled(bool off, bool instant = false)
        {
            if (cover == null || off == Disassembled || Busy) return;
            if (!instant) { StartCoroutine(off ? Remove(false) : Refit()); return; }
            for (int i = 0; i < coverFasteners.Count; i++)
                if (coverFasteners[i] != null)
                {
                    coverFasteners[i].SetActive(!off);
                    coverFasteners[i].transform.SetPositionAndRotation(fastenerHome[i].pos, fastenerHome[i].rot);
                }
            if (off) { var (p, r) = ParkPose(); cover.SetPositionAndRotation(p, r); ScrewsOut = coverFasteners.Count; }
            else { cover.SetPositionAndRotation(coverPos, coverRot); ScrewsOut = 0; }
            Disassembled = off;
            Log(off ? "cover_removed" : "cover_refitted", 0, "");
            Notice?.Invoke(off ? "cover_off" : "cover_on");
        }

        /// <summary>拆下来后的位置：内侧朝上（绕自己的中心翻面），放到 parkPoint。</summary>
        (Vector3, Quaternion) ParkPose()
        {
            Vector3 inward = itemRoot != null ? itemRoot.forward : Vector3.forward;
            var r = Quaternion.FromToRotation(inward, Vector3.up);
            var center = CoverCenter();
            return (parkPoint + r * (coverPos - center), r * coverRot);
        }

        Vector3 CoverCenter()
        {
            var keep = (cover.position, cover.rotation);
            cover.SetPositionAndRotation(coverPos, coverRot);
            var rend = cover.GetComponent<Renderer>();
            var c = rend != null ? rend.bounds.center : cover.position;
            cover.SetPositionAndRotation(keep.position, keep.rotation);
            return c;
        }

        /// <summary>螺丝打滑：起子在十字槽里转了几下，螺丝只晃不出来。</summary>
        IEnumerator Stuck()
        {
            Busy = true;
            Notice?.Invoke("screw_stripped");
            Log("screw_stripped_blocked", strippedFaultId, "普通起子打滑");
            var t = strippedScrew;
            var home = (t.position, t.rotation);
            float d = 0.9f;
            for (float e = 0f; e < d; e += Time.unscaledDeltaTime)
            {
                float k = e / d;
                // 来回小幅扭动 + 轻微抖动：拧不动
                float twist = Mathf.Sin(k * Mathf.PI * 9f) * 14f * (1f - k);
                t.SetPositionAndRotation(home.position + Outward * (Mathf.Abs(Mathf.Sin(k * 40f)) * 0.0004f),
                                         Quaternion.AngleAxis(twist, Outward) * home.rotation);
                yield return null;
            }
            t.SetPositionAndRotation(home.position, home.rotation);
            ExtractorReady = true;
            Busy = false;
        }

        IEnumerator Remove(bool useExtractor)
        {
            Busy = true;
            ScrewsOut = 0;
            Notice?.Invoke(useExtractor ? "extractor" : "cover_start");
            if (useExtractor) Log("extractor_used", strippedFaultId, "换用取丝器");
            int running = 0;
            for (int i = 0; i < coverFasteners.Count; i++)
            {
                var f = coverFasteners[i];
                if (f == null || !f.activeSelf) { ScrewsOut++; continue; }
                bool slow = useExtractor && strippedScrew != null && f.transform == strippedScrew;
                running++;
                StartCoroutine(ScrewOut(f, i, slow, () => { running--; ScrewsOut++; Notice?.Invoke("screw_out"); }));
                yield return Wait(0.12f);
            }
            while (running > 0) yield return null;

            // 后盖：先往外抬一点，再沿着弧线翻面、放到旁边，落地时轻轻一弹
            var lift = coverPos + Outward * 0.022f;
            yield return Move(cover, coverPos, coverRot, lift, coverRot, 0.25f, 0f);
            var (park, parkRot) = ParkPose();
            yield return Move(cover, lift, coverRot, park + Vector3.up * 0.004f, parkRot, 0.7f, 0.08f);
            yield return Move(cover, park + Vector3.up * 0.004f, parkRot, park, parkRot, 0.12f, 0f);
            Disassembled = true;
            Busy = false;
            Log("cover_removed", 0, "");
            Notice?.Invoke("cover_off");
        }

        IEnumerator Refit()
        {
            Busy = true;
            var lift = coverPos + Outward * 0.022f;
            yield return Move(cover, cover.position, cover.rotation, lift, coverRot, 0.7f, 0.08f);
            yield return Move(cover, lift, coverRot, coverPos, coverRot, 0.22f, 0f);
            int running = 0;
            for (int i = 0; i < coverFasteners.Count; i++)
            {
                var f = coverFasteners[i];
                if (f == null) continue;
                running++;
                StartCoroutine(ScrewIn(f, i, () => { running--; ScrewsOut--; }));
                yield return Wait(0.1f);
            }
            while (running > 0) yield return null;
            ScrewsOut = 0;
            Disassembled = false;
            Busy = false;
            Log("cover_refitted", 0, "");
            Notice?.Invoke("cover_on");
        }

        /// <summary>一颗螺丝转出来：边转边往外升，最后收起来。取丝器更慢、转得更多。</summary>
        IEnumerator ScrewOut(GameObject f, int i, bool slow, Action done)
        {
            var (pos, rot) = fastenerHome[i];
            float d = slow ? 1.3f : 0.45f, turns = slow ? 4f : 2f;
            for (float e = 0f; e < d; e += Time.unscaledDeltaTime)
            {
                float k = Ease(e / d);
                f.transform.SetPositionAndRotation(pos + Outward * (0.014f * k), Quaternion.AngleAxis(-360f * turns * k, Outward) * rot);
                yield return null;
            }
            f.SetActive(false);
            f.transform.SetPositionAndRotation(pos, rot);
            done();
        }

        IEnumerator ScrewIn(GameObject f, int i, Action done)
        {
            var (pos, rot) = fastenerHome[i];
            f.SetActive(true);
            float d = 0.4f;
            for (float e = 0f; e < d; e += Time.unscaledDeltaTime)
            {
                float k = Ease(e / d);
                f.transform.SetPositionAndRotation(pos + Outward * (0.014f * (1f - k)), Quaternion.AngleAxis(-720f * (1f - k), Outward) * rot);
                yield return null;
            }
            f.transform.SetPositionAndRotation(pos, rot);
            done();
        }

        /// <summary>从 a 移到 b（位置 + 旋转），arc = 中间往上拱多高（米）。</summary>
        IEnumerator Move(Transform t, Vector3 a, Quaternion ra, Vector3 b, Quaternion rb, float d, float arc)
        {
            for (float e = 0f; e < d; e += Time.unscaledDeltaTime)
            {
                float k = e / d;
                float s = k < 0.5f ? 4f * k * k * k : 1f - Mathf.Pow(-2f * k + 2f, 3f) / 2f;   // 先慢后快再慢
                t.SetPositionAndRotation(Vector3.Lerp(a, b, s) + Vector3.up * (arc * Mathf.Sin(s * Mathf.PI)), Quaternion.Slerp(ra, rb, s));
                yield return null;
            }
            t.SetPositionAndRotation(b, rb);
        }

        static IEnumerator Wait(float seconds)
        {
            for (float e = 0f; e < seconds; e += Time.unscaledDeltaTime) yield return null;
        }

        static float Ease(float t) { t = Mathf.Clamp01(t); return 1f - (1f - t) * (1f - t) * (1f - t); }

        // ---------------- C4 残留记忆 ----------------

        public void ChooseMemory(bool read)
        {
            if (memoryFault == null || MemoryRead != null) return;
            MemoryRead = read;
            MemoryPrompt = false;
            if (read)
                Say("读取记忆：\n" + memoryFault.memoryText +
                    (memoryFault.memoryIsFake ? "\n<color=#FF6A4A>校验：时间戳和机器记录对不上——这段记忆被人编辑过。</color>" : "\n校验：和机器记录一致。"), 9f);
            else Say("记忆已删除。以后再也没法核对它是真是假。", 5f);
            Log(read ? "memory_read" : "memory_deleted", memoryFault.id, memoryFault.label);
        }

        // ---------------- B 金继式零件 ----------------

        /// <summary>换上别的机器的零件（颜色、材质明显不同）。instant = 不播动画。</summary>
        public void SwapPart(bool swap, bool instant = false)
        {
            if (originalPart == null || replacementPart == null || swap == Swapped || Busy) return;
            Swapped = swap;
            Log(swap ? "part_swapped" : "part_restored", swapFault != null ? swapFault.id : 0, swapFault != null ? swapFault.label : "");
            Notice?.Invoke(swap ? "swap" : "restore");
            if (instant)
            {
                originalPart.SetActive(!swap);
                replacementPart.SetActive(swap);
                ApplySeam(SeamVisible ? 1f : 0f);
                return;
            }
            StartCoroutine(SwapAnim(swap ? originalPart : replacementPart, swap ? replacementPart : originalPart,
                                    swap ? originalHome : replacementHome, swap ? replacementHome : originalHome));
        }

        /// <summary>旧件抬起、往旁边滑走；新件从上面落下来，轻轻一弹。</summary>
        IEnumerator SwapAnim(GameObject outPart, GameObject inPart, Vector3 outHome, Vector3 inHome)
        {
            Busy = true;
            var side = itemRoot != null ? itemRoot.right : Vector3.right;
            var rot = outPart.transform.rotation;
            yield return Move(outPart.transform, outHome, rot, outHome + Outward * 0.012f, rot, 0.22f, 0f);
            yield return Move(outPart.transform, outHome + Outward * 0.012f, rot, outHome + Outward * 0.03f + side * 0.05f, rot, 0.3f, 0f);
            outPart.SetActive(false);
            outPart.transform.position = outHome;
            inPart.transform.position = inHome + Outward * 0.035f;
            inPart.SetActive(true);
            ApplySeam(0f);
            float d = 0.45f;
            for (float e = 0f; e < d; e += Time.unscaledDeltaTime)
            {
                float k = e / d;
                // 落下 + 过冲回弹（OutBack）
                const float c1 = 1.9f, c3 = c1 + 1f;
                float s = 1f + c3 * Mathf.Pow(k - 1f, 3f) + c1 * Mathf.Pow(k - 1f, 2f);
                inPart.transform.position = Vector3.LerpUnclamped(inHome + Outward * 0.035f, inHome, s);
                yield return null;
            }
            inPart.transform.position = inHome;
            Busy = false;
            // 新件放好以后，金边才慢慢出现
            if (Swapped) yield return FadeSeam(SeamVisible ? 1f : 0f, 0.7f);
        }

        /// <summary>B2 留痕修（换色 + 金边，让下一个人看得出这里修过）/ 隐形修（看起来和原件一样）。</summary>
        public void SetSeamVisible(bool visible)
        {
            SeamVisible = visible;
            if (seamRoutine != null) StopCoroutine(seamRoutine);
            seamRoutine = StartCoroutine(FadeSeam(visible ? 1f : 0f, 0.6f));
            Log(visible ? "repair_visible" : "repair_invisible", swapFault != null ? swapFault.id : 0, swapFault != null ? swapFault.label : "");
            Notice?.Invoke("seam");
        }

        Coroutine seamRoutine;

        /// <summary>金边的强度在 Shader 里是 PartSwap × SeamStyle：把 SeamStyle 从现在的值慢慢推到目标值。</summary>
        IEnumerator FadeSeam(float target, float d)
        {
            float from = seamValue;
            for (float e = 0f; e < d; e += Time.unscaledDeltaTime)
            {
                ApplySeam(Mathf.Lerp(from, target, Ease(e / d)));
                yield return null;
            }
            ApplySeam(target);
        }

        void ApplySeam(float seam)
        {
            seamValue = seam;
            if (replacementPart == null) return;
            var r = replacementPart.GetComponent<Renderer>();
            TraceProps.SetFloat(r, -1, "_PartSwap", Swapped ? 1f : 0f);
            TraceProps.SetFloat(r, -1, "_SeamStyle", seam);
        }

        // ---------------- 公共 ----------------

        void Log(string evt, int id, string label)
        {
            if (experiment != null) experiment.Log(evt, id, label);
        }

        void Say(string text, float seconds)
        {
            message = text;
            messageTime = Time.time + seconds;
        }

        bool summaryWritten;

        /// <summary>
        /// 研究用：这一单结束时（退出 Play / 换场景），把每个故障"发现了 / 没发现"各写一行进 CSV，
        /// 事件名 summary_found / summary_missed，方便直接按条件统计发现率。
        /// </summary>
        public void WriteSummary()
        {
            if (summaryWritten || item == null || experiment == null) return;
            summaryWritten = true;
            foreach (var f in item.faults)
            {
                if (f.discovery == FaultDiscovery.None) continue;
                bool found = false;
                foreach (var s in experiment.surfaces)
                    if (s != null) foreach (var t in s.traces) if (t.id == f.id && t.found) found = true;
                bool off = TraceFaults.Gain(f.id) <= 0f;
                experiment.Log(off ? "summary_disabled" : found ? "summary_found" : "summary_missed", f.id, $"[{f.code}] {f.label}");
            }
        }

        void OnDisable() => WriteSummary();

        void OnGUI()
        {
            if (!drawGui) return;
            var style = new GUIStyle(GUI.skin.label) { fontSize = 15, richText = true, wordWrap = true };
            var box = new GUIStyle(GUI.skin.box) { fontSize = 15, richText = true, wordWrap = true, alignment = TextAnchor.UpperLeft };

            GUI.Label(new Rect(Screen.width - 520, 10, 510, 48),
                $"后盖 {(Disassembled ? "已拆" : "装着")} (C)   零件 {(Swapped ? (SeamVisible ? "别家件·留痕修" : "别家件·隐形修") : "原件")} (K/V)   故障面板 (T)", style);

            if (MemoryPrompt && memoryFault != null)
                GUI.Box(new Rect(Screen.width * 0.5f - 300, Screen.height * 0.55f, 600, 70),
                    $"<b>{memoryFault.label}</b>：芯片里还留着前主人的记忆片段。\nY = 读取（可能是假的）    N = 删除", box);

            if (Time.time < messageTime)
                GUI.Box(new Rect(Screen.width * 0.5f - 320, Screen.height * 0.30f, 640, 130), message, box);

            if (showPanel && item != null)
            {
                panelRect = new Rect(Screen.width - 430, 64, 420, 30 + item.faults.Count * 26);
                GUI.Box(panelRect, "");
                float y = panelRect.y + 6;
                GUI.Label(new Rect(panelRect.x + 8, y, 400, 22), "<b>故障开关（A/B 实验，会写进记录）</b>", style);
                y += 24;
                foreach (var f in item.faults)
                {
                    bool on = TraceFaults.Gain(f.id) > 0f;
                    bool now = GUI.Toggle(new Rect(panelRect.x + 8, y, 400, 22), on, $" [{f.code}] {f.label}");
                    if (now != on && experiment != null) experiment.SetFault(f.id, now);
                    y += 26;
                }
            }
        }
    }
}
