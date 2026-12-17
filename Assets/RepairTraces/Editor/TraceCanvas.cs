using System.Collections.Generic;
using UnityEngine;

namespace BorderRepair.RepairTraces.Editor
{
    /// <summary>
    /// 一张小小的灰度画布 (0..1)：把一个印章的 2D 图案画出来，烘焙时再投影到模型上。
    /// 坐标：像素 (x, y)，y = 0 在底部。所有图案都是自己用数学画的（线段距离、圆环距离、点阵字）。
    /// </summary>
    public class TraceCanvas
    {
        public readonly int W, H;
        public readonly float[] V;

        public TraceCanvas(int w, int h) { W = w; H = h; V = new float[w * h]; }

        /// <summary>按印章尺寸建画布：长边 res 像素，短边按比例。</summary>
        public static TraceCanvas ForSize(float width, float height, int res = 256)
        {
            float a = Mathf.Max(width, 1e-4f) / Mathf.Max(height, 1e-4f);
            return a >= 1f ? new TraceCanvas(res, Mathf.Max(8, Mathf.RoundToInt(res / a)))
                           : new TraceCanvas(Mathf.Max(8, Mathf.RoundToInt(res * a)), res);
        }

        public void Put(int x, int y, float v)
        {
            if (x < 0 || y < 0 || x >= W || y >= H || v <= 0f) return;
            int i = y * W + x;
            if (v > V[i]) V[i] = v;
        }

        /// <summary>双线性取值，u, v 是 0..1。</summary>
        public float Sample(float u, float v)
        {
            float fx = u * W - 0.5f, fy = v * H - 0.5f;
            int x0 = Mathf.FloorToInt(fx), y0 = Mathf.FloorToInt(fy);
            float tx = fx - x0, ty = fy - y0;
            float a = At(x0, y0), b = At(x0 + 1, y0), c = At(x0, y0 + 1), d = At(x0 + 1, y0 + 1);
            return Mathf.Lerp(Mathf.Lerp(a, b, tx), Mathf.Lerp(c, d, tx), ty);
        }

        float At(int x, int y) => x < 0 || y < 0 || x >= W || y >= H ? 0f : V[y * W + x];

        // ---------------- 形状 ----------------

        /// <summary>整块：边缘留一点柔和过渡；grain > 0 时有斑驳。</summary>
        public void Fill(float soft = 2f, float grain = 0f, int seed = 0)
        {
            for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                float d = Mathf.Min(Mathf.Min(x + 0.5f, W - x - 0.5f), Mathf.Min(y + 0.5f, H - y - 0.5f));
                float v = Mathf.Clamp01(d / Mathf.Max(soft, 0.01f));
                if (grain > 0f) v *= 1f - grain + grain * Fbm(x * 0.08f + seed, y * 0.08f, 3);
                Put(x, y, v);
            }
        }

        /// <summary>抗锯齿线段：离中心线越远越淡。</summary>
        public void Segment(float ax, float ay, float bx, float by, float width, float strength = 1f)
        {
            int x0 = (int)(Mathf.Min(ax, bx) - width - 2), x1 = (int)(Mathf.Max(ax, bx) + width + 2);
            int y0 = (int)(Mathf.Min(ay, by) - width - 2), y1 = (int)(Mathf.Max(ay, by) + width + 2);
            var a = new Vector2(ax, ay); var ab = new Vector2(bx - ax, by - ay);
            float len2 = Mathf.Max(ab.sqrMagnitude, 1e-4f);
            for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                var p = new Vector2(x + 0.5f, y + 0.5f);
                float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / len2);
                float d = Vector2.Distance(p, a + ab * t);
                Put(x, y, Mathf.Clamp01(width * 0.5f - d + 0.5f) * strength);
            }
        }

        public void Ring(float cx, float cy, float r, float width, float strength = 1f, float broken = 0f, int seed = 0)
        {
            int ext = (int)(r + width + 3);
            for (int y = (int)cy - ext; y <= (int)cy + ext; y++)
            for (int x = (int)cx - ext; x <= (int)cx + ext; x++)
            {
                float dx = x + 0.5f - cx, dy = y + 0.5f - cy;
                float d = Mathf.Abs(Mathf.Sqrt(dx * dx + dy * dy) - r);
                float gap = broken > 0f ? Mathf.Clamp01(1f - broken + Noise(Mathf.Atan2(dy, dx) * 3f + seed, 0.5f) * broken * 1.6f) : 1f;
                Put(x, y, Mathf.Clamp01(width * 0.5f - d + 0.5f) * strength * gap);
            }
        }

        public void Frame(float width)
        {
            for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                float d = Mathf.Min(Mathf.Min(x + 0.5f, W - x - 0.5f), Mathf.Min(y + 0.5f, H - y - 0.5f));
                Put(x, y, Mathf.Clamp01(width - d + 0.5f) * (0.5f + 0.5f * Noise(x * 0.15f, y * 0.15f)));
            }
        }

        /// <summary>一堆划痕：在画布里随机方向、随机长度。</summary>
        public void Scratches(int count, float width, int seed)
        {
            var rng = new System.Random(seed);
            for (int k = 0; k < count; k++)
            {
                float cx = (float)rng.NextDouble() * W, cy = (float)rng.NextDouble() * H;
                float a = (float)(rng.NextDouble() * Mathf.PI);
                float len = Mathf.Min(W, H) * (0.25f + 0.55f * (float)rng.NextDouble());
                float dx = Mathf.Cos(a) * len * 0.5f, dy = Mathf.Sin(a) * len * 0.5f;
                Segment(cx - dx, cy - dy, cx + dx, cy + dy, width, 0.6f + 0.4f * (float)rng.NextDouble());
            }
        }

        /// <summary>从中心往外的划痕：起子打滑留下的。中心空出一个洞（螺丝头的位置）。</summary>
        public void RadialScratches(int count, float width, int seed)
        {
            var rng = new System.Random(seed);
            float cx = W * 0.5f, cy = H * 0.5f, r = Mathf.Min(W, H) * 0.5f;
            for (int k = 0; k < count; k++)
            {
                float a = (float)(rng.NextDouble() * Mathf.PI * 2);
                float r0 = r * (0.28f + 0.1f * (float)rng.NextDouble()), r1 = r * (0.55f + 0.4f * (float)rng.NextDouble());
                float bend = ((float)rng.NextDouble() - 0.5f) * 0.5f;
                Segment(cx + Mathf.Cos(a) * r0, cy + Mathf.Sin(a) * r0,
                        cx + Mathf.Cos(a + bend) * r1, cy + Mathf.Sin(a + bend) * r1, width, 0.6f + 0.4f * (float)rng.NextDouble());
            }
        }

        public void Dots(int count, float radius, int seed)
        {
            var rng = new System.Random(seed);
            for (int k = 0; k < count; k++)
            {
                float cx = (0.12f + 0.76f * (float)rng.NextDouble()) * W, cy = (0.12f + 0.76f * (float)rng.NextDouble()) * H;
                float rr = radius * (0.7f + 0.6f * (float)rng.NextDouble());
                for (int y = (int)(cy - rr - 2); y <= (int)(cy + rr + 2); y++)
                for (int x = (int)(cx - rr - 2); x <= (int)(cx + rr + 2); x++)
                {
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(cx, cy));
                    Put(x, y, Mathf.Clamp01(rr - d + 0.5f));
                }
            }
        }

        /// <summary>一条横线，带一点起伏（水位线、刀痕）。</summary>
        public void Line(float width, int seed)
        {
            float prevY = H * 0.5f;
            for (int x = 0; x < W; x += 2)
            {
                float y = H * 0.5f + (Noise(x * 0.04f + seed, 3.1f) - 0.5f) * H * 0.35f;
                Segment(x - 2, prevY, x, y, width, 0.75f + 0.25f * Noise(x * 0.1f, seed));
                prevY = y;
            }
        }

        /// <summary>折线裂纹：从一边走到另一边，每段方向随机偏一点，中途分一个小叉。</summary>
        public void Crack(float width, int seed)
        {
            var rng = new System.Random(seed);
            float x = 0, y = H * (0.3f + 0.4f * (float)rng.NextDouble());
            int steps = 9;
            for (int i = 0; i < steps; i++)
            {
                float nx = x + W / (float)steps, ny = Mathf.Clamp(y + ((float)rng.NextDouble() - 0.5f) * H * 0.45f, 2, H - 2);
                Segment(x, y, nx, ny, width * (1.1f - i / (float)steps * 0.6f));
                if (i == 4) Segment(nx, ny, nx + W * 0.12f, ny + H * 0.3f, width * 0.6f);
                x = nx; y = ny;
            }
        }

        public void Blob(int seed)
        {
            for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                float ex = (x + 0.5f) / W * 2f - 1f, ey = (y + 0.5f) / H * 2f - 1f;
                float f = Fbm(x * 0.05f + seed * 3.7f, y * 0.05f, 4);
                Put(x, y, Mathf.Clamp01((1f - Mathf.Sqrt(ex * ex + ey * ey)) * 2.2f + (f - 0.5f) * 1.8f));
            }
        }

        /// <summary>
        /// 点阵字，自动排在画布中间。jitter = true：每个字的大小和高低都不一样（假芯片的重印字，字体对不上）。
        /// </summary>
        public void Text(string text, int seed, bool jitter, float strength = 1f)
        {
            if (string.IsNullOrEmpty(text)) return;
            text = text.ToUpperInvariant();
            int cols = text.Length * 6 - 1;
            float cell = Mathf.Min(W * 0.92f / cols, H * 0.8f / 7f);
            float left = (W - cols * cell) * 0.5f, top = H * 0.5f + 3.5f * cell;
            var rng = new System.Random(seed);
            for (int k = 0; k < text.Length; k++)
            {
                if (!Glyphs.TryGetValue(text[k], out var rows)) rows = Glyphs[' '];
                float sc = jitter ? 0.82f + 0.3f * (float)rng.NextDouble() : 1f;
                float oy = jitter ? ((float)rng.NextDouble() - 0.5f) * cell * 1.3f : 0f;
                float c = cell * sc;
                float x0 = left + k * 6 * cell;
                for (int r = 0; r < 7; r++)
                for (int col = 0; col < 5; col++)
                {
                    if (rows[r][col] != '1') continue;
                    float px = x0 + col * c, py = top + oy - (r + 1) * c;
                    float inset = c * 0.1f;
                    for (int y = Mathf.FloorToInt(py + inset); y < Mathf.CeilToInt(py + c - inset); y++)
                    for (int x = Mathf.FloorToInt(px + inset); x < Mathf.CeilToInt(px + c - inset); x++)
                        Put(x, y, strength);
                }
            }
            Blur(Mathf.Max(1, Mathf.RoundToInt(cell * 0.15f)));
        }

        public void Blur(int radius)
        {
            var tmp = new float[V.Length];
            float k = 1f / (radius * 2 + 1);
            for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                float s = 0;
                for (int d = -radius; d <= radius; d++) s += V[y * W + Mathf.Clamp(x + d, 0, W - 1)];
                tmp[y * W + x] = s * k;
            }
            for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                float s = 0;
                for (int d = -radius; d <= radius; d++) s += tmp[Mathf.Clamp(y + d, 0, H - 1) * W + x];
                V[y * W + x] = s * k;
            }
        }

        // ---------------- 噪声 ----------------

        static float Hash(int x, int y)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263);
                h = (h ^ (h >> 13)) * 1274126177u;
                return (h ^ (h >> 16)) / (float)uint.MaxValue;
            }
        }

        public static float Noise(float x, float y)
        {
            int ix = Mathf.FloorToInt(x), iy = Mathf.FloorToInt(y);
            float fx = x - ix, fy = y - iy;
            fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy);
            return Mathf.Lerp(Mathf.Lerp(Hash(ix, iy), Hash(ix + 1, iy), fx), Mathf.Lerp(Hash(ix, iy + 1), Hash(ix + 1, iy + 1), fx), fy);
        }

        public static float Fbm(float x, float y, int octaves)
        {
            float s = 0, amp = 0.5f, norm = 0;
            for (int o = 0; o < octaves; o++) { s += Noise(x, y) * amp; norm += amp; x *= 2.03f; y *= 2.03f; amp *= 0.5f; }
            return s / norm;
        }

        // ---------------- 5x7 点阵字 ----------------

        public static readonly Dictionary<char, string[]> Glyphs = new Dictionary<char, string[]>
        {
            { '0', new[] { "01110", "10001", "10011", "10101", "11001", "10001", "01110" } },
            { '1', new[] { "00100", "01100", "00100", "00100", "00100", "00100", "01110" } },
            { '2', new[] { "01110", "10001", "00001", "00010", "00100", "01000", "11111" } },
            { '3', new[] { "11110", "00001", "00001", "01110", "00001", "00001", "11110" } },
            { '4', new[] { "00010", "00110", "01010", "10010", "11111", "00010", "00010" } },
            { '5', new[] { "11111", "10000", "11110", "00001", "00001", "10001", "01110" } },
            { '6', new[] { "00110", "01000", "10000", "11110", "10001", "10001", "01110" } },
            { '7', new[] { "11111", "00001", "00010", "00100", "01000", "01000", "01000" } },
            { '8', new[] { "01110", "10001", "10001", "01110", "10001", "10001", "01110" } },
            { '9', new[] { "01110", "10001", "10001", "01111", "00001", "00010", "01100" } },
            { 'A', new[] { "01110", "10001", "10001", "11111", "10001", "10001", "10001" } },
            { 'B', new[] { "11110", "10001", "10001", "11110", "10001", "10001", "11110" } },
            { 'C', new[] { "01110", "10001", "10000", "10000", "10000", "10001", "01110" } },
            { 'D', new[] { "11100", "10010", "10001", "10001", "10001", "10010", "11100" } },
            { 'E', new[] { "11111", "10000", "10000", "11110", "10000", "10000", "11111" } },
            { 'F', new[] { "11111", "10000", "10000", "11110", "10000", "10000", "10000" } },
            { 'G', new[] { "01110", "10001", "10000", "10111", "10001", "10001", "01111" } },
            { 'H', new[] { "10001", "10001", "10001", "11111", "10001", "10001", "10001" } },
            { 'I', new[] { "01110", "00100", "00100", "00100", "00100", "00100", "01110" } },
            { 'J', new[] { "00111", "00010", "00010", "00010", "00010", "10010", "01100" } },
            { 'K', new[] { "10001", "10010", "10100", "11000", "10100", "10010", "10001" } },
            { 'L', new[] { "10000", "10000", "10000", "10000", "10000", "10000", "11111" } },
            { 'M', new[] { "10001", "11011", "10101", "10101", "10001", "10001", "10001" } },
            { 'N', new[] { "10001", "11001", "10101", "10011", "10001", "10001", "10001" } },
            { 'O', new[] { "01110", "10001", "10001", "10001", "10001", "10001", "01110" } },
            { 'P', new[] { "11110", "10001", "10001", "11110", "10000", "10000", "10000" } },
            { 'Q', new[] { "01110", "10001", "10001", "10001", "10101", "10010", "01101" } },
            { 'R', new[] { "11110", "10001", "10001", "11110", "10100", "10010", "10001" } },
            { 'S', new[] { "01111", "10000", "10000", "01110", "00001", "00001", "11110" } },
            { 'T', new[] { "11111", "00100", "00100", "00100", "00100", "00100", "00100" } },
            { 'U', new[] { "10001", "10001", "10001", "10001", "10001", "10001", "01110" } },
            { 'V', new[] { "10001", "10001", "10001", "10001", "10001", "01010", "00100" } },
            { 'W', new[] { "10001", "10001", "10001", "10101", "10101", "10101", "01010" } },
            { 'X', new[] { "10001", "10001", "01010", "00100", "01010", "10001", "10001" } },
            { 'Y', new[] { "10001", "10001", "01010", "00100", "00100", "00100", "00100" } },
            { 'Z', new[] { "11111", "00001", "00010", "00100", "01000", "10000", "11111" } },
            { '-', new[] { "00000", "00000", "00000", "11111", "00000", "00000", "00000" } },
            { '.', new[] { "00000", "00000", "00000", "00000", "00000", "01100", "01100" } },
            { ':', new[] { "00000", "01100", "01100", "00000", "01100", "01100", "00000" } },
            { '/', new[] { "00001", "00010", "00010", "00100", "01000", "01000", "10000" } },
            { ' ', new[] { "00000", "00000", "00000", "00000", "00000", "00000", "00000" } },
        };
    }
}
