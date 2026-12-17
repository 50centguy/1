using UnityEngine;

namespace BorderRepair.RepairTraces
{
    /// <summary>
    /// 扫描灯的数据和公式。Shader 里的 RT_ScanReveal (RepairTraces.hlsl) 和这里的 Reveal 必须一模一样：
    /// 画面上"亮起来"的地方，就是玩法上"看到了"的地方。
    /// </summary>
    public struct TraceScan
    {
        public static readonly int PosId = Shader.PropertyToID("_TraceScanPos");
        public static readonly int DirId = Shader.PropertyToID("_TraceScanDir");
        public static readonly int ParamsId = Shader.PropertyToID("_TraceScanParams");

        public Vector3 position;
        public Vector3 forward;
        public float cosOuter;
        public float cosInner;
        public float range;
        public bool on;
        /// <summary>紫外灯模式：普通痕迹变淡，"只在紫外线下可见"的痕迹发荧光。</summary>
        public bool uv;

        public static TraceScan FromLight(Light light, bool on, bool uv = false)
        {
            var t = light.transform;
            return new TraceScan
            {
                position = t.position,
                forward = t.forward,
                cosOuter = Mathf.Cos(light.spotAngle * 0.5f * Mathf.Deg2Rad),
                cosInner = Mathf.Cos(Mathf.Min(light.innerSpotAngle, light.spotAngle - 0.5f) * 0.5f * Mathf.Deg2Rad),
                range = light.range,
                on = on,
                uv = uv,
            };
        }

        /// <summary>把灯的数据传给所有用 RepairTraces 着色器的材质（全局变量）。</summary>
        public void PushGlobals()
        {
            Shader.SetGlobalVector(PosId, new Vector4(position.x, position.y, position.z, on ? 1f : 0f));
            Shader.SetGlobalVector(DirId, new Vector4(forward.x, forward.y, forward.z, cosOuter));
            Shader.SetGlobalVector(ParamsId, new Vector4(cosInner, range, uv ? 1f : 0f, 0f));
        }

        public static void PushOff()
        {
            Shader.SetGlobalVector(PosId, Vector4.zero);
        }

        /// <summary>这个世界坐标点被照到多少 (0..1)。= HLSL 的 RT_ScanReveal。</summary>
        public float Reveal(Vector3 positionWS)
        {
            if (!on) return 0f;
            Vector3 toP = positionWS - position;
            float dist = toP.magnitude;
            Vector3 dir = toP / Mathf.Max(dist, 1e-4f);
            float cone = SmoothStep(cosOuter, cosInner, Vector3.Dot(dir, forward));
            float fall = Mathf.Clamp01(1f - dist / Mathf.Max(range, 1e-3f));
            return cone * fall * fall;
        }

        /// <summary>
        /// 某个故障在这盏灯下有多"看得见"的倍数。= HLSL 的 RepairTraces_Reveal：
        /// 普通痕迹：白光 1，紫外灯 0.3；只在紫外线下可见的痕迹：白光 0，紫外灯 1。
        /// </summary>
        public float ModeFactor(bool uvOnly) => uvOnly ? (uv ? 1f : 0f) : (uv ? 0.3f : 1f);

        /// <summary>和 HLSL 的 smoothstep 相同（Unity 的 Mathf.SmoothStep 参数含义不同，不能直接用）。</summary>
        public static float SmoothStep(float a, float b, float x)
        {
            float t = Mathf.Clamp01((x - a) / (b - a));
            return t * t * (3f - 2f * t);
        }
    }
}
