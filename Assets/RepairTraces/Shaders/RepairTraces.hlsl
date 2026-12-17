// 修理痕迹 Shader 系统 · Custom Function 用的 HLSL
// Repair Traces shader system: the functions that Shader Graph's Custom Function nodes call.
//
// 一件物品最多用这几张图（全部是 uv 空间，和物品自己的贴图图集对齐）：
//
// 痕迹遮罩 Trace Mask —— 画面和玩法（C# 的 TraceSurface）读的是同一张图：
//   R = 痕迹浓度    (0 没有, 1 最浓)
//   G = 故障编号    (编号 / 255, 0 = 不属于任何故障)。Shader 用它查"这个故障开没开、是不是紫外线才看得见"
//   B = 锈 / 盐壳 / 涂层的厚度 (0 没有, 1 最厚；越厚越要多擦几下)
//   A = 刻字深度    (0 = 表面, 1 = 刻得最深)
// 擦除记录 Wipe Mask —— 运行时的 RenderTexture：R = 这里已经擦掉了多少 (0..1)。
// 使用痕迹遮罩 Age Mask —— 效果 ③ 使用时间、④ 手垢。全黑 = 什么都没有：
//   R = 边角凸度    G = 凹处 (= 1 - AO)    B = 左手常握    A = 右手常握
// 贴片图 Patch Map —— 贴在表面上的东西（贴纸、胶带、焊点颜色）：RGB = 颜色, A = 盖住多少
// 涂层颜色图 Coat Map —— B 通道那层"可以擦掉的东西"是什么颜色：RGB = 颜色, A = 用这个颜色（0 = 用材质的 Rust Color）
//                       比如假芯片的黑色涂层和上面重印的白字，擦掉就一起没了
//
// C# 里有和这里一模一样的公式 (TraceScan.Reveal / TraceSurface / TraceFaults)，改一边就要改另一边。

#ifndef REPAIR_TRACES_INCLUDED
#define REPAIR_TRACES_INCLUDED

// 扫描灯：由 TraceScanner 每帧用 Shader.SetGlobalVector 传进来（全局，不属于某个材质）
float4 _TraceScanPos;     // xyz = 灯的位置 (世界), w = 1 开 / 0 关
float4 _TraceScanDir;     // xyz = 灯照的方向, w = cos(外圈半角)
float4 _TraceScanParams;  // x = cos(内圈半角), y = 照射距离 (米), z = 0 白光 / 1 紫外灯

// 每个故障编号一格（A/B 实验用），由 C# 的 TraceFaults 用 Shader.SetGlobalVectorArray 传进来：
//   x = 关掉多少 (0 = 正常显示, 1 = 完全关掉)。故意存"关掉多少"，这样没设置时（全是 0）一切正常
//   y = 1：只有紫外灯下才看得见
float4 _TraceFaultInfo[256];

// ---------- 故障编号 ----------
// 编号不能插值（3 和 5 的中间不是 4），所以用 Load 直接读最近的那个像素，不用 Sample
float RT_FaultId(UnityTexture2D mask, float2 uv)
{
    int2 size = int2(mask.texelSize.zw);
    int2 p = clamp(int2(uv * size), int2(0, 0), size - 1);
    return round(mask.Load(int3(p, 0)).g * 255.0);
}

float RT_FaultGain(float id) { return 1.0 - saturate(_TraceFaultInfo[(int)id].x); }
float RT_FaultUvOnly(float id) { return _TraceFaultInfo[(int)id].y; }

// ---------- ① 检查模式：这个点被扫描灯照到多少 (0..1) ----------
float RT_ScanReveal(float3 positionWS)
{
    float3 toP = positionWS - _TraceScanPos.xyz;
    float dist = length(toP);
    float3 dir = toP / max(dist, 1e-4);
    // 在光锥里面 = 1，锥外 = 0，内外圈之间平滑过渡
    float cone = smoothstep(_TraceScanDir.w, _TraceScanParams.x, dot(dir, _TraceScanDir.xyz));
    // 越远越弱，到 range 为 0
    float fall = saturate(1.0 - dist / max(_TraceScanParams.y, 1e-3));
    return cone * fall * fall * _TraceScanPos.w;
}

// ---------- ③ 使用时间：东西越旧，锈越多 ----------
// 有效锈量 = 锈量 × lerp(1 - AgeRust, 1, UseAge)。UseAge = 1 时和原来一样；越新，薄锈越少。
// C# 的 TraceSurface.RustAmount 是同一个公式（擦锈判定要用）。
float RT_RustScale(float rustAmount, float useAge, float ageRust)
{
    return rustAmount * lerp(1.0 - ageRust, 1.0, useAge);
}

// 简单的值噪声：让掉漆、积灰的边缘不那么整齐（自己写的，不是从别处抄的）
float RT_Hash(float2 p)
{
    p = frac(p * float2(123.34, 456.21));
    p += dot(p, p + 45.32);
    return frac(p.x * p.y);
}

float RT_Noise(float2 p)
{
    float2 i = floor(p);
    float2 f = frac(p);
    f = f * f * (3.0 - 2.0 * f);
    float a = RT_Hash(i), b = RT_Hash(i + float2(1, 0)), c = RT_Hash(i + float2(0, 1)), d = RT_Hash(i + float2(1, 1));
    return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
}

// ---------- ② 清洁：某个 uv 上锈还剩多少 ----------
// 锈越厚 (thickness)，要擦的量 (cleaned) 越多才能去掉 → 擦出来的边缘自然不规则
float RT_RustLeft(float thickness, float cleaned, float softness)
{
    return smoothstep(0.0, softness, thickness - cleaned);
}

// 表面高度：1 = 表面，越小越深。没擦掉的锈会把刻字的槽填平。关掉的故障没有锈也没有刻槽
float RT_Height(UnityTexture2D mask, UnityTexture2D wipe, float2 uv, float2 dx, float2 dy, float rustAmount, float softness)
{
    float4 m = mask.SampleGrad(mask.samplerstate, uv, dx, dy);
    float gain = RT_FaultGain(RT_FaultId(mask, uv));
    float cleaned = wipe.SampleGrad(wipe.samplerstate, uv, dx, dy).r;
    float rust = RT_RustLeft(m.b * gain * rustAmount, cleaned, softness);
    return lerp(1.0 - m.a * gain, 1.0, rust);
}

// 视差遮蔽 (Parallax Occlusion Mapping)：沿视线往下一层层找，找到"碰到槽底"的位置，用那里的 uv。
// 这样刻字看起来真的有深度，而不只是画上去的。
// dx, dy 是 uv 的屏幕导数，在分支外面先算好传进来（分支和循环里不能算导数）
float2 RT_Parallax(UnityTexture2D mask, UnityTexture2D wipe, float2 uv, float2 dx, float2 dy, float3 viewTS, float depth,
                   float rustAmount, float softness, out float height)
{
    const int STEPS = 24;
    const float stepSize = 1.0 / STEPS;

    float3 v = normalize(viewTS);
    float2 shift = v.xy / max(v.z, 0.2) * depth;   // 从表面走到最深处，uv 一共要挪多少

    float layer = 1.0;
    float2 cur = uv;
    float h = RT_Height(mask, wipe, cur, dx, dy, rustAmount, softness);
    float2 prevUV = cur;
    float prevH = h;
    float prevLayer = layer;

    [loop]
    for (int i = 0; i < STEPS && h < layer; i++)
    {
        prevUV = cur; prevH = h; prevLayer = layer;
        layer -= stepSize;
        cur -= shift * stepSize;
        h = RT_Height(mask, wipe, cur, dx, dy, rustAmount, softness);
    }

    // 在最后两步之间插值，减少"一层层台阶"的感觉
    float after = h - layer;
    float before = prevH - prevLayer;
    float t = saturate(after / max(after - before, 1e-5));
    cur = lerp(cur, prevUV, t);
    height = RT_Height(mask, wipe, cur, dx, dy, rustAmount, softness);
    return cur;
}

// ============ 下面是 Shader Graph 里 Custom Function 节点直接调用的函数 ============
// 文件模式的 Custom Function：节点里写名字 RepairTraces_Wipe，Shader Graph 自动加 _float 后缀。

// 节点 ②「擦除溶解 + 刻字深度」
void RepairTraces_Wipe_float(UnityTexture2D TraceMask, UnityTexture2D WipeMask, float2 UV, float3 ViewTS,
                             float ParallaxDepth, float RustAmount, float Softness, float EdgeWidth,
                             float UseAge, float AgeRust,
                             out float2 SurfaceUV, out float Rust, out float RustThickness, out float Edge,
                             out float Depth, out float3 NormalTS, out float Trace, out float FaultId)
{
    RustAmount = RT_RustScale(RustAmount, UseAge, AgeRust);   // ③ 使用时间影响锈量
    float2 dx = ddx(UV);
    float2 dy = ddy(UV);
    float h = 1.0;
    SurfaceUV = UV;
    // HLSL 的 ?: 两边都会算，所以用 if：深度为 0 时整段视差都跳过（A/B 实验"没有刻字深度"组）
    [branch] if (ParallaxDepth > 0.0001)
        SurfaceUV = RT_Parallax(TraceMask, WipeMask, UV, dx, dy, ViewTS, ParallaxDepth, RustAmount, Softness, h);

    float4 m = TraceMask.SampleGrad(TraceMask.samplerstate, SurfaceUV, dx, dy);
    FaultId = RT_FaultId(TraceMask, SurfaceUV);
    float gain = RT_FaultGain(FaultId);                // 这个故障在 A/B 实验里开没开、开多强
    float cleaned = WipeMask.SampleGrad(WipeMask.samplerstate, SurfaceUV, dx, dy).r;

    RustThickness = m.b * gain * RustAmount;
    float d = RustThickness - cleaned;            // > 0：锈还在
    Rust = smoothstep(0.0, Softness, d);
    // 溶解边缘：只在玩家擦过、而且正好在"擦掉/没擦掉"交界的地方发光
    // EdgeWidth = 0 时关掉边缘光（A/B 实验用）
    Edge = (1.0 - smoothstep(0.0, max(EdgeWidth, 1e-4), abs(d))) * step(0.02, RustThickness) * step(0.001, cleaned) * step(0.001, EdgeWidth);

    Depth = m.a * gain * (1.0 - Rust);             // 锈还在 = 槽被填平
    Trace = m.r * gain;

    // 从高度差算法线（左右、上下各取一点）：刻字的槽边会有光影
    float2 e = TraceMask.texelSize.xy * 1.5;
    float hL = RT_Height(TraceMask, WipeMask, SurfaceUV - float2(e.x, 0), dx, dy, RustAmount, Softness);
    float hR = RT_Height(TraceMask, WipeMask, SurfaceUV + float2(e.x, 0), dx, dy, RustAmount, Softness);
    float hD = RT_Height(TraceMask, WipeMask, SurfaceUV - float2(0, e.y), dx, dy, RustAmount, Softness);
    float hU = RT_Height(TraceMask, WipeMask, SurfaceUV + float2(0, e.y), dx, dy, RustAmount, Softness);
    float bump = ParallaxDepth * 60.0 + Rust * RustThickness * 0.6;
    NormalTS = normalize(float3((hL - hR) * bump, (hD - hU) * bump, 1.0));
}

// 节点 ①「检查显形」：痕迹平时几乎看不见，被扫描灯照到才显出来
//   ScanOnly = 0：痕迹一直可见（A/B 实验的对照组）; 1：只有灯照到才显形
//   Ambient   ：没被照到时还剩多少可见度
//   紫外灯模式：普通痕迹只剩一点点，"只在紫外线下可见"的痕迹发出荧光 (UvGlow)
void RepairTraces_Reveal_float(float3 PositionWS, float Trace, float FaultId, float Strength, float ScanOnly, float Ambient,
                               out float Visible, out float ScanGlow, out float UvGlow)
{
    float scan = RT_ScanReveal(PositionWS);
    float uvLamp = _TraceScanParams.z;
    float uvOnly = RT_FaultUvOnly(FaultId);

    // 普通痕迹：白光下正常显形；紫外灯下只剩 30%
    float normalScan = scan * lerp(1.0, 0.3, uvLamp);
    float shown = lerp(1.0, saturate(Ambient + normalScan), ScanOnly);
    Visible = saturate(Trace * Strength * shown) * (1.0 - uvOnly);
    ScanGlow = Trace * Strength * normalScan * ScanOnly * (1.0 - uvOnly);

    // 只在紫外线下可见的痕迹：平时完全看不见（不受 ScanOnly 影响，它本来就是"肉眼看不见"的东西）
    UvGlow = Trace * Strength * scan * uvLamp * uvOnly;
}

// 节点 ③④「使用时间 + 手垢」
//   UseAge     ：0 = 全新，1 = 用了很多年。同时推动掉漆、积灰（和上面的锈量）
//   Handedness ：0 = 左撇子，1 = 右手，0.5 = 两只手都用
//   每个 Amount = 0 就关掉那一项（A/B 实验用）
void RepairTraces_Age_float(UnityTexture2D AgeMask, float2 SurfaceUV, float UseAge, float EdgeWearAmount,
                            float DirtAmount, float GrimeAmount, float Handedness,
                            out float Wear, out float Dirt, out float Grime, out float Convex)
{
    float4 m = AgeMask.Sample(AgeMask.samplerstate, SurfaceUV);
    float fine = RT_Noise(SurfaceUV * 140.0) * 0.4 + RT_Noise(SurfaceUV * 38.0) * 0.6;
    Convex = m.r;

    // 掉漆：凸度 × 噪声 超过门槛的地方露出金属。越旧门槛越低 → 掉漆从最尖的边慢慢往里扩
    float t = 1.0 - saturate(UseAge * EdgeWearAmount) * 0.8;
    Wear = smoothstep(t, t + 0.06, m.r * lerp(0.5, 1.15, fine)) * step(0.001, EdgeWearAmount);

    // 积灰：凹处最多，平面上也有一点点
    float coarse = RT_Noise(SurfaceUV * 9.0);
    Dirt = saturate(UseAge * DirtAmount * (m.g * 1.2 + coarse * 0.22));

    // 手垢：按惯用手在左右两块之间插值。新东西也会有一点（刚开始用），越旧越重
    float hand = lerp(m.b, m.a, saturate(Handedness));
    Grime = saturate(hand * GrimeAmount * lerp(0.3, 1.0, UseAge) * lerp(0.75, 1.1, fine));
}

// 节点「合成」：把油漆、贴片、积灰、手垢、掉漆、痕迹、刻字、锈、发光叠成最终的表面
//   PartSwap / SeamStyle：B「金继式零件」。这个零件是从别的机器拆来的（颜色不同）；
//                         SeamStyle = 1 留痕修（边缘描金），0 隐形修（颜色调成和原件一样）
void RepairTraces_Compose_float(UnityTexture2D BaseMap, float2 SurfaceUV, float4 BaseTint, float4 MetalColor,
                                float4 RustColor, float4 EdgeColor, float4 RevealColor,
                                float Rust, float RustThickness, float Edge, float Depth, float Visible, float ScanGlow,
                                float4 DirtColor, float4 GrimeColor, float Wear, float Dirt, float Grime,
                                UnityTexture2D BumpMap, UnityTexture2D MetallicGlossMap, UnityTexture2D OcclusionMap,
                                float SourceMaps, float3 DetailNormal,
                                UnityTexture2D PatchMap, UnityTexture2D CoatMap, float FaultId, float UvGlow, float4 UvColor,
                                float Convex, float PartSwap, float SeamStyle, float4 SwapColor, float4 SeamColor,
                                out float3 BaseColor, out float Metallic, out float Smoothness,
                                out float3 Emission, out float Occlusion, out float3 NormalTS)
{
    float gain = RT_FaultGain(FaultId);
    float3 paint = BaseMap.Sample(BaseMap.samplerstate, SurfaceUV).rgb * BaseTint.rgb;
    // 真实物件（比如接收器）自带法线、金属度、AO 贴图：SourceMaps = 1 就用它们；0 = 测试面板的固定值
    float4 mg = MetallicGlossMap.Sample(MetallicGlossMap.samplerstate, SurfaceUV);   // R 金属度, A 光滑度 (和 URP Lit 一样)
    float ao = OcclusionMap.Sample(OcclusionMap.samplerstate, SurfaceUV).g;
    float smooth = lerp(0.42, mg.a, SourceMaps);
    float metal = lerp(0.0, mg.r, SourceMaps);

    // B 金继式零件：换上来的零件颜色不一样。隐形修 = 不改颜色；留痕修 = 换色 + 边缘描金
    float visibleRepair = PartSwap * SeamStyle;
    paint = lerp(paint, paint * SwapColor.rgb * 2.0, visibleRepair);
    float seam = PartSwap * SeamStyle * smoothstep(0.35, 0.7, Convex);

    // 贴片（贴纸、胶带、焊点颜色）：贴在油漆上面，纸和胶带不反光
    float4 patch = PatchMap.Sample(PatchMap.samplerstate, SurfaceUV);
    patch.a *= gain;
    paint = lerp(paint, patch.rgb, patch.a);
    smooth = lerp(smooth, 0.22, patch.a);
    metal *= 1.0 - patch.a;

    // ③ 积灰：变暗、变涩
    paint = lerp(paint, DirtColor.rgb, Dirt * 0.85);
    smooth = lerp(smooth, 0.12, Dirt);
    // ④ 手垢：手上的油让漆面变暗，但被摸得发亮（光滑度反而变高）
    paint = lerp(paint, GrimeColor.rgb, Grime * 0.7);
    smooth = lerp(smooth, 0.68, Grime);
    // ③ 掉漆：露出底下的金属
    paint = lerp(paint, MetalColor.rgb * 0.85, Wear);
    metal = lerp(metal, 0.9, Wear);
    smooth = lerp(smooth, 0.5, Wear);

    // 痕迹：手垢、铅笔、残胶这类东西让漆面变暗、变涩；被锈盖住的地方看不见
    float vis = Visible * (1.0 - Rust);
    float3 col = lerp(paint, paint * 0.3, vis * 0.8);
    smooth = lerp(smooth, 0.22, vis);

    // 刻字：刻穿了油漆，槽里露出金属
    float groove = smoothstep(0.05, 0.3, Depth);
    col = lerp(col, MetalColor.rgb, groove);
    metal = lerp(metal, 0.85, groove);
    smooth = lerp(smooth, 0.55, groove);

    // 锈 / 盐壳 / 涂层：越厚越暗，粗糙，不是金属。Coat Map 有颜色的地方用它的颜色（比如假芯片的黑涂层和重印字）
    float4 coat = CoatMap.Sample(CoatMap.samplerstate, SurfaceUV);
    float3 crust = lerp(RustColor.rgb * lerp(1.2, 0.55, saturate(RustThickness)), coat.rgb, coat.a);
    col = lerp(col, crust, Rust);
    metal *= 1.0 - Rust;
    smooth = lerp(smooth, lerp(0.1, 0.3, coat.a), Rust);

    // 金继的金边：最后画，盖在所有东西上面
    col = lerp(col, SeamColor.rgb, seam);
    metal = lerp(metal, 1.0, seam);
    smooth = lerp(smooth, 0.75, seam);

    BaseColor = col;
    Metallic = metal;
    Smoothness = smooth;
    Occlusion = lerp(1.0, ao, SourceMaps) * (1.0 - Depth * 0.75);
    Emission = EdgeColor.rgb * Edge + RevealColor.rgb * ScanGlow * (1.0 - Rust) + UvColor.rgb * UvGlow * (1.0 - Rust);

    // 法线：原物件的法线贴图 + 擦除/刻字算出来的细节法线（Whiteout 混合）。锈/盐壳盖住的地方看不到原来的细节
    float3 nb = normalize(lerp(float3(0, 0, 1), UnpackNormal(BumpMap.Sample(BumpMap.samplerstate, SurfaceUV)), SourceMaps));
    nb = normalize(lerp(nb, float3(0, 0, 1), Rust));
    NormalTS = normalize(float3(nb.xy + DetailNormal.xy, nb.z * DetailNormal.z));
}

#endif // REPAIR_TRACES_INCLUDED
