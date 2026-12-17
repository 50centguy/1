using UnityEngine;

namespace BorderRepair.RepairTraces
{
    /// <summary>
    /// 扫描灯（放在一个 Spot Light 上）。
    /// 每帧做两件事：① 把灯的位置、方向、角度传给 Shader（画面显形）；
    /// ② 让每个 TraceSurface 用同一个公式算"痕迹被照亮了多少"，累计到判定"看到了"。
    /// </summary>
    [RequireComponent(typeof(Light))]
    public class TraceScanner : MonoBehaviour
    {
        public bool scanning;
        [Tooltip("紫外灯模式：进水痕迹、水位线这类'肉眼看不见'的东西会发荧光")]
        public bool uvMode;
        public Color uvLightColor = new Color(0.42f, 0.18f, 1f);

        Light lamp;
        Color whiteColor;

        public TraceScan State { get; private set; }

        void Awake()
        {
            lamp = GetComponent<Light>();
            lamp.type = LightType.Spot;
            whiteColor = lamp.color;
        }

        void OnDisable() => TraceScan.PushOff();

        void Update()
        {
            lamp.enabled = scanning;
            lamp.color = uvMode ? uvLightColor : whiteColor;
            State = TraceScan.FromLight(lamp, scanning, uvMode);
            State.PushGlobals();
            if (!scanning) return;
            for (int i = 0; i < TraceSurface.Active.Count; i++)
                TraceSurface.Active[i].Scan(State, Time.deltaTime);
        }
    }
}
