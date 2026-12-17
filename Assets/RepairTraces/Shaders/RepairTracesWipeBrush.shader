// 擦除笔刷：把"这一下擦了多少"加进擦除记录 (RenderTexture)。
// TraceSurface.Wipe() 用 Graphics.Blit 画一次全屏，只有笔刷圆圈里的像素会加上值。
// Blend One One = 加法混合：同一个地方多擦几下，数值累积，最高到 1。
// 圆圈的衰减公式和 C# 的 TraceSurface.BrushFalloff 一样。
Shader "Hidden/RepairTraces/WipeBrush"
{
    Properties
    {
        _MainTex ("Unused", 2D) = "black" {}
    }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Blend One One

        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"

            float4 _Brush;     // xy = 笔刷中心 (uv), z = 半径 (uv), w = 这一下加多少

            fixed4 frag (v2f_img i) : SV_Target
            {
                float d = distance(i.uv, _Brush.xy);
                float f = saturate(1.0 - d / _Brush.z);
                float add = f * f * _Brush.w;
                return fixed4(add, add, add, add);
            }
            ENDCG
        }
    }
}
