using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace BorderRepair.RepairTraces
{
    /// <summary>
    /// 修理台 HUD 的"零件库"：颜色、字体、程序生成的小图（不用导入任何美术资源）、建 UI 的小函数、缓动曲线。
    /// 配色跟游戏里义眼 HUD（RepairPropCyberStyle）一致：琥珀色单色荧光，层级靠亮度不靠色相；
    /// 绿色只表示"完成 / 读出"，红色只表示"故障 / 矛盾 / 警告"，不用青、蓝、粉。
    /// 字体也是游戏里那套 Fusion Pixel 12 像素中文点阵字（在 Resources 里），找不到时退回 Unity 自带字体。
    /// </summary>
    public static class HudKit
    {
        public static readonly Color Amber = new Color(1f, .62f, .16f, 1f);
        public static readonly Color AmberDim = new Color(1f, .62f, .16f, .38f);
        public static readonly Color AmberFaint = new Color(1f, .62f, .16f, .12f);
        /// <summary>能操作的东西 / 最重要的字：同一种琥珀色，推到最亮</summary>
        public static readonly Color Hot = new Color(1f, .87f, .60f, 1f);
        public static readonly Color Ok = new Color(.84f, .93f, .52f, 1f);
        public static readonly Color Bad = new Color(1f, .30f, .22f, 1f);
        public static readonly Color BadDim = new Color(1f, .30f, .22f, .40f);
        public static readonly Color Ink = new Color(1f, .90f, .78f, 1f);
        // 可读性：灰字比游戏原值稍亮、底板稍深，压在亮的零件上面也有 4.5 倍以上对比度
        public static readonly Color Dim = new Color(.92f, .74f, .54f, .85f);
        public static readonly Color Field = new Color(.020f, .014f, .008f, .88f);
        public static readonly Color FieldDeep = new Color(.012f, .009f, .006f, .90f);
        public static readonly Color Black = new Color(0f, 0f, 0f, 1f);

        public static Color A(Color c, float a) { c.a = a; return c; }

        // ---------------- 字体 ----------------

        static Font font;
        public static Font Font
        {
            get
            {
                if (font != null) return font;
                font = Resources.Load<Font>("BorderRepairCyber/Fonts/FusionPixel12-zh_hans");
                if (font == null) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                return font;
            }
        }

        // ---------------- 程序生成的小图 ----------------

        static readonly Dictionary<string, Sprite> sprites = new Dictionary<string, Sprite>();

        /// <summary>纯色（九宫格，随便拉伸）</summary>
        public static Sprite Fill => Get("fill", 8, 2, (x, y, s) => 1f);

        /// <summary>细框，四个角加粗（像用笔画的终端框）</summary>
        public static Sprite Frame => Get("frame", 32, 9, (x, y, s) =>
        {
            bool nearX = x < 7 || x > s - 8, nearY = y < 7 || y > s - 8;
            if ((x <= 1 || x >= s - 2) && nearY || (y <= 1 || y >= s - 2) && nearX) return 1f;
            if (x == 0 || x == s - 1 || y == 0 || y == s - 1) return .62f;
            return 0f;
        });

        /// <summary>只有四个角的括号</summary>
        public static Sprite Bracket => Get("bracket", 32, 10, (x, y, s) =>
        {
            bool cx = x < 9 || x > s - 10, cy = y < 9 || y > s - 10;
            return (x <= 1 || x >= s - 2) && cy || (y <= 1 || y >= s - 2) && cx ? 1f : 0f;
        });

        /// <summary>一个 L 形的角（左上角），转 90° 就是别的角</summary>
        public static Sprite Corner => Get("corner", 16, 0, (x, y, s) => x < 2 || y >= s - 2 ? 1f : 0f, pivot: new Vector2(0f, 1f));

        /// <summary>圆环（扫描进度用 Filled 模式画成弧）</summary>
        public static Sprite Ring => Get("ring", 128, 0, (x, y, s) =>
        {
            float d = Vector2.Distance(new Vector2(x + .5f, y + .5f), new Vector2(s * .5f, s * .5f));
            return Mathf.Clamp01(1.5f - Mathf.Abs(d - (s * .5f - 4f)));
        });

        /// <summary>实心圆</summary>
        public static Sprite Disc => Get("disc", 64, 0, (x, y, s) =>
            Mathf.Clamp01(s * .5f - Vector2.Distance(new Vector2(x + .5f, y + .5f), new Vector2(s * .5f, s * .5f))));

        /// <summary>中间亮、往外慢慢变暗的光斑</summary>
        public static Sprite Glow => Get("glow", 64, 0, (x, y, s) =>
        {
            float d = Vector2.Distance(new Vector2(x + .5f, y + .5f), new Vector2(s * .5f, s * .5f)) / (s * .5f);
            return Mathf.Clamp01(1f - d) * Mathf.Clamp01(1f - d);
        });

        /// <summary>竖直方向的光带（中间亮，上下渐隐）：扫描线扫过屏幕用</summary>
        public static Sprite Band => Get("band", 64, 0, (x, y, s) =>
        {
            float t = (y + .5f) / s;
            return Mathf.Pow(Mathf.Sin(t * Mathf.PI), 6f) * .9f + (Mathf.Abs(t - .5f) < .012f ? .6f : 0f);
        });

        /// <summary>横向扫描线（平铺），面板底纹</summary>
        public static Sprite Scanlines => Get("scanlines", 4, 0, (x, y, s) => y == 0 ? 1f : 0f, tiled: true);

        /// <summary>斜线（平铺），分隔条和"已关闭"用</summary>
        public static Sprite Hatch => Get("hatch", 8, 0, (x, y, s) => (x + y) % 8 < 2 ? 1f : 0f, tiled: true);

        /// <summary>抖动噪点（平铺），报告背景</summary>
        public static Sprite Dither => Get("dither", 64, 0, (x, y, s) =>
        {
            float n = Mathf.PerlinNoise(x * .09f + 3.1f, y * .09f + 7.7f) * .7f + Mathf.PerlinNoise(x * .31f, y * .31f) * .3f;
            float bayer = new[] { 0f, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5 }[(y % 4) * 4 + (x % 4)] / 16f;
            return n - .38f > bayer * .45f ? 1f : 0f;
        }, tiled: true);

        static Sprite Get(string key, int size, int border, Func<int, int, int, float> alpha, bool tiled = false, Vector2? pivot = null)
        {
            if (sprites.TryGetValue(key, out var s) && s != null) return s;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = tiled ? FilterMode.Point : FilterMode.Bilinear,
                wrapMode = tiled ? TextureWrapMode.Repeat : TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave,
            };
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
                px[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(255f * Mathf.Clamp01(alpha(x, y, size))));
            tex.SetPixels32(px);
            tex.Apply(false, true);
            s = Sprite.Create(tex, new Rect(0, 0, size, size), pivot ?? new Vector2(.5f, .5f), 100f, 0, SpriteMeshType.FullRect,
                              new Vector4(border, border, border, border));
            s.hideFlags = HideFlags.HideAndDontSave;
            sprites[key] = s;
            return s;
        }

        // ---------------- 建 UI ----------------

        public static RectTransform Rect(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform)) { layer = 5 };
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            return rt;
        }

        /// <summary>锚点 + 轴心 + 位置 + 大小，一次设好。</summary>
        public static RectTransform Place(this RectTransform rt, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            rt.anchorMin = rt.anchorMax = anchor;
            rt.pivot = pivot;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            return rt;
        }

        /// <summary>铺满父物体（可以留边）。</summary>
        public static RectTransform Stretch(this RectTransform rt, float inset = 0f)
        {
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.pivot = new Vector2(.5f, .5f);
            rt.offsetMin = new Vector2(inset, inset); rt.offsetMax = new Vector2(-inset, -inset);
            return rt;
        }

        public static Image Img(Transform parent, string name, Sprite sprite, Color color, Image.Type type = Image.Type.Sliced)
        {
            var rt = Rect(parent, name);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = sprite;
            img.type = sprite != null && sprite.border == Vector4.zero && type == Image.Type.Sliced ? Image.Type.Simple : type;
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        public static Text Txt(Transform parent, string name, string value, int size, Color color, TextAnchor anchor = TextAnchor.MiddleLeft, bool wrap = false)
        {
            var rt = Rect(parent, name);
            var t = rt.gameObject.AddComponent<Text>();
            t.font = Font;
            t.fontSize = size;
            t.color = color;
            t.alignment = anchor;
            t.text = value;
            t.supportRichText = true;
            t.horizontalOverflow = wrap ? HorizontalWrapMode.Wrap : HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.lineSpacing = 1.15f;
            t.raycastTarget = false;
            return t;
        }

        /// <summary>深色底 + 细框的盒子。返回底图（框是它的子物体 "Frame"）。</summary>
        public static Image Box(Transform parent, string name, Color fill, Color frame, bool brackets = false)
        {
            var bg = Img(parent, name, Fill, fill);
            var lines = Img(bg.transform, "Frame", brackets ? Bracket : Frame, frame);
            lines.rectTransform.Stretch();
            return bg;
        }

        /// <summary>估算一行字有多宽：点阵字里中文是一个字宽，英文数字半个字宽。</summary>
        public static float TextWidth(string s, int size)
        {
            float w = 0f;
            foreach (char c in s) w += c < 0x2E80 ? size * .5f : size;
            return w;
        }

        // ---------------- 缓动曲线（t 从 0 到 1） ----------------

        public static float Linear(float t) => Mathf.Clamp01(t);
        public static float OutCubic(float t) { t = Mathf.Clamp01(t); return 1f - (1f - t) * (1f - t) * (1f - t); }
        public static float InCubic(float t) { t = Mathf.Clamp01(t); return t * t * t; }
        public static float InOutCubic(float t) { t = Mathf.Clamp01(t); return t < .5f ? 4f * t * t * t : 1f - Mathf.Pow(-2f * t + 2f, 3f) / 2f; }
        /// <summary>冲过头一点再回来（弹出来的感觉）</summary>
        public static float OutBack(float t) { t = Mathf.Clamp01(t); const float c1 = 1.70158f, c3 = c1 + 1f; return 1f + c3 * Mathf.Pow(t - 1f, 3f) + c1 * Mathf.Pow(t - 1f, 2f); }
        /// <summary>像弹簧一样来回晃几下停住</summary>
        public static float OutElastic(float t)
        {
            t = Mathf.Clamp01(t);
            if (t <= 0f || t >= 1f) return t;
            return Mathf.Pow(2f, -10f * t) * Mathf.Sin((t * 10f - .75f) * (2f * Mathf.PI / 3f)) + 1f;
        }

        /// <summary>稳定的伪随机 (0..1)：闪烁、抖动用。</summary>
        public static float Noise(float x) => Mathf.Repeat(Mathf.Sin(x * 12.9898f) * 43758.5453f, 1f);
    }

    /// <summary>
    /// 极简补间动画：HudTween.Run(钥匙, 时长, t => {...}, 缓动, 延迟, 结束回调)。
    /// 同一把"钥匙"再 Run 会先停掉旧的，避免两个动画抢同一个东西。用不受暂停影响的真实时间。
    /// 动画里访问到已经销毁的 UI 会抛异常，这里直接把那条动画丢掉。
    /// </summary>
    public static class HudTween
    {
        sealed class Job
        {
            public object key;
            public float start, duration;
            public Action<float> step;
            public Func<float, float> ease;
            public Action done;
        }

        static readonly List<Job> jobs = new List<Job>();
        static readonly List<Job> tick = new List<Job>();
        static Runner runner;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetOnPlay() { jobs.Clear(); runner = null; }

        public static void Run(object key, float duration, Action<float> step, Func<float, float> ease = null, float delay = 0f, Action done = null)
        {
            if (key != null) Kill(key);
            if (runner == null)
            {
                var go = new GameObject("HudTween") { hideFlags = HideFlags.HideInHierarchy };
                UnityEngine.Object.DontDestroyOnLoad(go);
                runner = go.AddComponent<Runner>();
            }
            jobs.Add(new Job { key = key, start = Time.unscaledTime + delay, duration = Mathf.Max(duration, 1e-4f), step = step, ease = ease ?? HudKit.OutCubic, done = done });
        }

        public static void Kill(object key) => jobs.RemoveAll(j => Equals(j.key, key));
        public static bool Running(object key) => jobs.Exists(j => Equals(j.key, key));

        /// <summary>等 seconds 秒后调用（也是一条"动画"，可以用钥匙取消）。</summary>
        public static void After(object key, float seconds, Action action) => Run(key, .0001f, _ => { }, null, seconds, action);

        sealed class Runner : MonoBehaviour
        {
            void Update()
            {
                float now = Time.unscaledTime;
                tick.Clear();
                tick.AddRange(jobs);
                foreach (var j in tick)
                {
                    if (now < j.start || !jobs.Contains(j)) continue;
                    float t = Mathf.Clamp01((now - j.start) / j.duration);
                    bool ok = true;
                    try { j.step(j.ease(t)); }
                    catch (MissingReferenceException) { ok = false; }          // UI 已经被销毁：安静地丢掉
                    catch (NullReferenceException) { ok = false; }
                    catch (Exception e) { ok = false; Debug.LogException(e); }  // 真的写错了：要报出来
                    if (!ok || t >= 1f)
                    {
                        jobs.Remove(j);
                        if (ok) try { j.done?.Invoke(); } catch (Exception e) { Debug.LogException(e); }
                    }
                }
            }
        }
    }
}
