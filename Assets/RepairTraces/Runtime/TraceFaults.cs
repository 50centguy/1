using UnityEngine;

namespace BorderRepair.RepairTraces
{
    /// <summary>
    /// 每个故障编号的"开关 / 强弱 / 是不是只在紫外线下可见"，A/B 实验用。
    /// 存在一张全局表里（Shader 的 _TraceFaultInfo[256]），HLSL 用遮罩 G 通道的编号去查：
    ///   x = 关掉多少 (0 = 正常, 1 = 完全关掉)   y = 1 只在紫外线下可见
    /// 故意存"关掉多少"：表没设置时全是 0，所有故障都正常显示。
    /// C# 的判定（TraceSurface）也读这里，所以"关掉的故障"在画面上看不见，也不会被发现。
    /// </summary>
    public static class TraceFaults
    {
        public const int Count = 256;
        static readonly int InfoId = Shader.PropertyToID("_TraceFaultInfo");
        static readonly Vector4[] info = new Vector4[Count];

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetOnPlay() { System.Array.Clear(info, 0, Count); Push(); }

        /// <summary>这个故障显示多强 (0..1)。编号 0 = 不属于任何故障，总是 1。</summary>
        public static float Gain(int id) => id <= 0 || id >= Count ? 1f : 1f - Mathf.Clamp01(info[id].x);
        public static bool UvOnly(int id) => id > 0 && id < Count && info[id].y > 0.5f;

        /// <summary>设置一个故障：gain = 强弱 (0 关掉, 1 正常)，uvOnly = 只在紫外线下可见。</summary>
        public static void Set(int id, float gain, bool uvOnly)
        {
            if (id <= 0 || id >= Count) return;
            info[id] = new Vector4(1f - Mathf.Clamp01(gain), uvOnly ? 1f : 0f, 0f, 0f);
            Push();
        }

        public static void Push() => Shader.SetGlobalVectorArray(InfoId, info);
    }

    /// <summary>
    /// 往渲染器上写材质参数（MaterialPropertyBlock）。按"第几个材质"分开写，
    /// 因为有的零件有两个材质（比如后盖：外面是外壳材质，里面是内部材质）。
    /// </summary>
    public static class TraceProps
    {
        static readonly MaterialPropertyBlock block = new MaterialPropertyBlock();

        /// <summary>materialIndex = -1：这个渲染器的所有材质都改。</summary>
        public static void SetFloat(Renderer r, int materialIndex, string property, float value)
        {
            if (r == null) return;
            int n = r.sharedMaterials.Length;
            for (int i = 0; i < n; i++)
            {
                if (materialIndex >= 0 && i != materialIndex) continue;
                r.GetPropertyBlock(block, i);
                block.SetFloat(property, value);
                r.SetPropertyBlock(block, i);
            }
        }
    }
}
