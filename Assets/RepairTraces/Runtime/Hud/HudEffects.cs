using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace BorderRepair.RepairTraces
{
    /// <summary>
    /// 打字机效果：文字一个一个出现，正在打的那个字更亮（"热的笔头"）。
    /// 做法是改网格：Text 每个字是一个四边形（6 个顶点），还没轮到的字把透明度设成 0。
    /// Text.text 一开始就是完整的，所以排版、换行不会跳。文字一改就自动重新打。
    /// </summary>
    [RequireComponent(typeof(Text))]
    public sealed class HudType : BaseMeshEffect
    {
        public float charsPerSecond = 80f;
        public Color head = HudKit.Hot;
        public bool retypeOnChange = true;

        float start = -100f;
        string last;
        bool done = true;
        Text text;
        readonly List<UIVertex> verts = new List<UIVertex>();

        public bool Done => done;

        protected override void OnEnable()
        {
            base.OnEnable();
            text = GetComponent<Text>();
        }

        public void Play(float delay = 0f)
        {
            start = Time.unscaledTime + delay;
            done = false;
            if (text == null) text = GetComponent<Text>();
            last = text != null ? text.text : null;
            if (graphic != null) graphic.SetVerticesDirty();
        }

        public void Finish() { start = -1000f; if (graphic != null) graphic.SetVerticesDirty(); }

        void LateUpdate()
        {
            if (text == null) return;
            if (retypeOnChange && text.text != last) Play();
            if (!done) graphic.SetVerticesDirty();
        }

        public override void ModifyMesh(VertexHelper vh)
        {
            if (!IsActive() || done) return;
            verts.Clear();
            vh.GetUIVertexStream(verts);
            int quads = verts.Count / 6;
            float shown = (Time.unscaledTime - start) * charsPerSecond;
            if (shown >= quads + 1) { done = true; return; }
            for (int q = 0; q < quads; q++)
            {
                bool hide = q >= shown;
                bool hot = !hide && q >= shown - 1.5f;
                for (int k = 0; k < 6; k++)
                {
                    var v = verts[q * 6 + k];
                    if (hide) v.color.a = 0;
                    else if (hot) { var c = (Color)v.color; v.color = new Color(head.r, head.g, head.b, c.a); }
                    verts[q * 6 + k] = v;
                }
            }
            vh.Clear();
            vh.AddUIVertexTriangleStream(verts);
        }
    }

    /// <summary>
    /// 乱码解码效果：每个字先是一堆乱跳的符号，从左到右一个个"解码"成真的字。
    /// 用在"未知痕迹 → 读出名字"、横幅标题、残留记忆这些地方。会直接改 Text.text。
    /// </summary>
    [RequireComponent(typeof(Text))]
    public sealed class HudScramble : MonoBehaviour
    {
        const string Pool = "#%&*+=<>/\\0123456789ABCDEFXZ";
        Text text;
        string target = "";
        float start, duration;
        bool running;
        float nextFlip;

        public bool Running => running;

        public void Play(string value, float seconds = .6f, float delay = 0f)
        {
            text = GetComponent<Text>();
            target = value ?? "";
            start = Time.unscaledTime + delay;
            duration = Mathf.Max(.01f, seconds);
            running = true;
            nextFlip = 0f;
            Apply();
        }

        void Update() { if (running) Apply(); }

        void Apply()
        {
            float now = Time.unscaledTime;
            float t = (now - start) / duration;
            if (t >= 1f) { text.text = target; running = false; return; }
            if (now < nextFlip) return;
            nextFlip = now + .04f;   // 乱码每 0.04 秒换一次，太快会糊
            int solid = t < 0f ? 0 : Mathf.FloorToInt(target.Length * t);
            var sb = new StringBuilder(target.Length);
            for (int i = 0; i < target.Length; i++)
            {
                char c = target[i];
                if (i < solid || c == ' ' || c == '\n') sb.Append(c);
                else sb.Append(Pool[UnityEngine.Random.Range(0, Pool.Length)]);
            }
            text.text = sb.ToString();
        }
    }

    /// <summary>
    /// 能点的界面块：鼠标移上去变亮、轻微放大，按下去缩一下，松开触发 onClick。
    /// （不用 Unity 的 Button，因为想要自己的动画。）
    /// </summary>
    public sealed class HudButton : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler, IPointerClickHandler
    {
        public Action onClick;
        public Graphic glow;
        public Color idle = HudKit.AmberFaint, hover = HudKit.A(HudKit.Amber, .32f);
        bool over;

        void Start() { if (glow != null) glow.color = idle; }

        public void OnPointerEnter(PointerEventData e) { over = true; Animate(1.04f, hover); }
        public void OnPointerExit(PointerEventData e) { over = false; Animate(1f, idle); }
        public void OnPointerDown(PointerEventData e) => Animate(.96f, HudKit.A(HudKit.Hot, .5f));
        public void OnPointerUp(PointerEventData e) => Animate(over ? 1.04f : 1f, over ? hover : idle);
        public void OnPointerClick(PointerEventData e) => onClick?.Invoke();

        void Animate(float scale, Color color)
        {
            var rt = (RectTransform)transform;
            float s0 = rt.localScale.x;
            Color c0 = glow != null ? glow.color : color;
            HudTween.Run(this, .14f, t =>
            {
                rt.localScale = Vector3.one * Mathf.Lerp(s0, scale, t);
                if (glow != null) glow.color = Color.Lerp(c0, color, t);
            });
        }
    }

    /// <summary>一闪一闪（透明度在两个值之间切换，像老终端的光标）。</summary>
    public sealed class HudBlink : MonoBehaviour
    {
        public float period = .9f;
        public float low = .25f, high = 1f;
        Graphic g;
        float baseAlpha = 1f;

        void Awake() { g = GetComponent<Graphic>(); if (g != null) baseAlpha = g.color.a; }

        void Update()
        {
            if (g == null) return;
            bool on = Mathf.Repeat(Time.unscaledTime, period) < period * .6f;
            var c = g.color; c.a = baseAlpha * (on ? high : low); g.color = c;
        }
    }
}
