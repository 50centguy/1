using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace BorderRepair.RepairTraces
{
    /// <summary>
    /// 测试场景的操作（挂在摄像机上）：
    ///   鼠标右键按住 / F 切换 = 扫描灯，灯跟着鼠标指的方向
    ///   鼠标左键按住 = 擦锈
    ///   滚轮 = 放大镜（缩放视野）    A/D W/S = 绕着物品转
    ///   1~4 = 切换实验条件    P = 刻字深度开关    G = 边缘光开关    R = 重来    H = 隐藏说明
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public class TraceInspector : MonoBehaviour
    {
        public Transform target;
        public TraceScanner scanner;
        public TraceExperiment experiment;
        public float distance = 0.75f;
        public float yaw = 0f;
        public float pitch = 20f;
        public Vector2 fovRange = new Vector2(14f, 45f);

        Camera cam;
        bool scanToggle;
        bool showHelp = true;
        bool parallaxOn = true;
        bool edgeOn = true;
        string lastFound = "";
        float lastFoundTime = -10f;
        readonly List<TraceSurface> hooked = new List<TraceSurface>();

        void Awake() => cam = GetComponent<Camera>();

        void Start()
        {
            if (experiment != null)
                foreach (var s in experiment.surfaces)
                    if (s != null) { s.Discovered += OnFound; hooked.Add(s); }
            if (experiment != null && experiment.conditions.Count > 0) { age = experiment.Current.useAge; hand = experiment.Current.handedness; }
        }

        float age = 1f, hand = 1f;

        /// <summary>别的界面告诉我"鼠标在我上面"，这时不扫描、不擦。</summary>
        public static Func<Vector2, bool> PointerOverPanel;
        /// <summary>每擦一下发一次（掉渣特效、界面用）。</summary>
        public static event Action<TraceSurface, RaycastHit> Wiped;
        [Tooltip("用旧的文字界面（有 TraceHud 时会自动关掉）")]
        public bool drawGui = true;
        /// <summary>玩家现在是不是在擦（界面的准星用）。</summary>
        public bool IsWiping { get; private set; }

        void OnDestroy()
        {
            foreach (var s in hooked) if (s != null) s.Discovered -= OnFound;
        }

        void OnFound(TraceSurface s, TraceInfo info)
        {
            lastFound = info.label + (string.IsNullOrEmpty(info.story) ? "" : "\n" + info.story);
            lastFoundTime = Time.time;
        }

        void Update()
        {
            var mouse = Mouse.current;
            var keys = Keyboard.current;
            if (mouse == null || keys == null) return;
            float dt = Time.deltaTime;

            // 视角
            if (keys.aKey.isPressed) yaw += 60f * dt;
            if (keys.dKey.isPressed) yaw -= 60f * dt;
            if (keys.wKey.isPressed) pitch = Mathf.Min(70f, pitch + 40f * dt);
            if (keys.sKey.isPressed) pitch = Mathf.Max(-10f, pitch - 40f * dt);
            float scroll = mouse.scroll.ReadValue().y;
            if (Mathf.Abs(scroll) > 0.01f)
                cam.fieldOfView = Mathf.Clamp(cam.fieldOfView - Mathf.Sign(scroll) * 2.5f, fovRange.x, fovRange.y);
            if (target != null)
            {
                var rot = Quaternion.Euler(pitch, yaw, 0f);
                transform.position = target.position + rot * new Vector3(0f, 0f, -distance);
                transform.rotation = rot;
            }

            // 实验条件
            if (experiment != null)
            {
                for (int i = 0; i < experiment.conditions.Count && i < 9; i++)
                    if (keys[(Key)((int)Key.Digit1 + i)].wasPressedThisFrame) { experiment.Apply(i); parallaxOn = edgeOn = true; age = experiment.Current.useAge; hand = experiment.Current.handedness; }
                if (keys.pKey.wasPressedThisFrame) { parallaxOn = !parallaxOn; experiment.Tweak("_ParallaxDepth", parallaxOn ? experiment.Current.parallaxDepth : 0f); }
                if (keys.gKey.wasPressedThisFrame) { edgeOn = !edgeOn; experiment.Tweak("_EdgeWidth", edgeOn ? experiment.Current.edgeWidth : 0f); }
                if (keys.rKey.wasPressedThisFrame) experiment.Apply(experiment.current);
                // ③ [ ] 调使用时间，④ L 切换惯用手（不重置，只改画面；会写进 CSV）
                if (keys.leftBracketKey.wasPressedThisFrame) { age = Mathf.Clamp01(Mathf.Round(age * 10f - 1f) / 10f); experiment.Tweak("_UseAge", age); }
                if (keys.rightBracketKey.wasPressedThisFrame) { age = Mathf.Clamp01(Mathf.Round(age * 10f + 1f) / 10f); experiment.Tweak("_UseAge", age); }
                if (keys.lKey.wasPressedThisFrame) { hand = hand > 0.5f ? 0f : 1f; experiment.Tweak("_Handedness", hand); }
            }
            if (keys.hKey.wasPressedThisFrame) showHelp = !showHelp;
            if (keys.fKey.wasPressedThisFrame) scanToggle = !scanToggle;
            if (keys.uKey.wasPressedThisFrame && scanner != null)
            {
                scanner.uvMode = !scanner.uvMode;
                if (experiment != null) experiment.Log(scanner.uvMode ? "uv_lamp_on" : "uv_lamp_off", 0, "");
            }
            // 鼠标在别的界面（比如故障开关面板）上：不扫描、不擦
            bool overUi = PointerOverPanel != null && PointerOverPanel(mouse.position.ReadValue());

            // 鼠标指向的那条射线
            Ray ray = cam.ScreenPointToRay(mouse.position.ReadValue());

            // ① 扫描灯：从摄像机旁边照向鼠标指的地方
            if (scanner != null)
            {
                scanner.scanning = scanToggle || (mouse.rightButton.isPressed && !overUi);
                scanner.transform.position = transform.position + transform.right * 0.06f - transform.up * 0.04f;
                Vector3 aim = Physics.Raycast(ray, out var aimHit, 5f) ? aimHit.point : ray.GetPoint(distance);
                scanner.transform.rotation = Quaternion.LookRotation(aim - scanner.transform.position);
            }

            // ② 擦锈
            IsWiping = false;
            if (mouse.leftButton.isPressed && !overUi && Physics.Raycast(ray, out var hit, 5f))
            {
                // 一个零件可能挂了两个 TraceSurface（两个材质）：用打到的三角形找对的那个
                foreach (var surface in hit.collider.GetComponents<TraceSurface>())
                    if (surface.Owns(hit.triangleIndex))
                    {
                        surface.Wipe(hit.textureCoord, surface.brushRate * dt);
                        IsWiping = true;
                        Wiped?.Invoke(surface, hit);
                        break;
                    }
            }
        }

        void OnGUI()
        {
            if (!drawGui) return;
            var style = new GUIStyle(GUI.skin.label) { fontSize = 15, richText = true };
            float y = 10f;
            if (experiment != null)
            {
                GUI.Label(new Rect(12, y, 600, 24), $"<b>条件 {experiment.Current.name}</b>   {Time.time - experiment.ConditionStartedAt:0.0} 秒" +
                          $"   深度 {(parallaxOn ? "开" : "关")}  边缘光 {(edgeOn ? "开" : "关")}" +
                          $"   使用时间 {age:0.0}  惯用手 {(hand > 0.5f ? "右" : "左")}" +
                          $"   灯 {(scanner != null && scanner.uvMode ? "<color=#C9FF5A>紫外</color>" : "白光")}", style);
                y += 26f;
                var shown = new HashSet<int>();
                foreach (var s in experiment.surfaces)
                {
                    if (s == null) continue;
                    foreach (var t in s.traces)
                    {
                        if (!shown.Add(t.id)) continue;   // 同一个故障跨好几个零件，只列一次
                        string mark = t.found ? "<color=#7CFC7C>✔</color>" : "□";
                        string by = t.foundBy == TraceFoundBy.Scan ? "照" : t.foundBy == TraceFoundBy.UvScan ? "紫" : "擦";
                        float p = Mathf.Clamp01(t.progress / Mathf.Max(t.threshold, 0.0001f));
                        string when = t.found ? $"  {t.foundAt - experiment.ConditionStartedAt:0.0}s" : "";
                        GUI.Label(new Rect(12, y, 600, 22), $"{mark} [{by}] {(t.found ? t.label : "？？？")}  {p * 100f:0}%{when}", style);
                        y += 22f;
                    }
                }
            }
            if (Time.time - lastFoundTime < 4f)
            {
                var big = new GUIStyle(style) { fontSize = 20, alignment = TextAnchor.UpperCenter };
                GUI.Label(new Rect(0, Screen.height * 0.72f, Screen.width, 80), "<color=#FFC24A>发现：" + lastFound + "</color>", big);
            }
            if (showHelp)
            {
                GUI.Label(new Rect(12, Screen.height - 100, 1100, 96),
                    "右键按住 / F = 扫描灯   左键按住 = 擦锈   滚轮 = 放大   A/D W/S = 转视角\n" +
                    "1~7 = 实验条件   P = 刻字深度   G = 边缘光   R = 重来   H = 隐藏说明\n" +
                    "[ ] = 使用时间 -/+   L = 切换左右手   U = 紫外灯" +
                    (experiment != null && experiment.LogPath != null ? "\n记录：" + experiment.LogPath : ""), style);
            }
        }
    }
}
