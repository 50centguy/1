using UnityEngine;
using UnityEngine.UI;

namespace BorderRepair.RepairProps
{
    // The receiver's hologram: with the top strip deployed and the set powered, the light curtain above it shows a live,
    // larger view of the page the LCD is on: the spectrum around channel 07-B with the lock marker (page 1), the call
    // schedule on a 24 h line with the original call time marked (page 2), the battery and running time (page 3). The baked curtain
    // pictures (a fixed "LOCK" or "NO SIGNAL") are hidden while it runs. Symptoms only, like the LCD.
    public sealed partial class ReceiverFace
    {
        const int HW = 200, Cols = 60;
        const float GX = 12, GY = 30, GW = 176, GH = 104;   // graph area
        static readonly Color HoloCyan = new Color(.42f, .88f, .91f), HoloAmber = new Color(1f, .72f, .3f);
        static Texture2D hazeTex;

        Canvas holo;
        CanvasGroup holoGroup;
        Material holoMat;
        Renderer[] bakedCurtains;
        int HH;
        RectTransform[] pageGroups;
        Text hTitle, hRight, hBig, hState, hFoot;
        readonly Image[] traceDot = new Image[Cols], traceFill = new Image[Cols];
        Image marker, bootBar, batteryFill, scanSweep;
        Text callLabel, battLabel;
        float holoNextText;
        string hShownTitle, hShownRight, hShownBig, hShownState, hShownFoot;

        public bool HoloLit => holo != null && holo.enabled;
        public string HoloText => HoloLit ? hTitle.text + " | " + hRight.text + " | " + hBig.text + " | " + hState.text + " | " + hFoot.text : "";

        // On the curtain's plane, facing the same way as the receiver's face, a hair in front of the baked picture.
        void BuildHolo()
        {
            var curtain = Find(transform, "RX_LightCurtain_Locked") ?? Find(transform, "RX_LightCurtain_Noise");
            var filter = curtain != null ? curtain.GetComponent<MeshFilter>() : null;
            if (filter == null || filter.sharedMesh == null) return;
            var b = filter.sharedMesh.bounds;
            Vector3[] axes = { Vector3.right, Vector3.up, Vector3.forward };
            Vector3 size = b.size;
            int thin = size.x < size.y ? (size.x < size.z ? 0 : 2) : (size.y < size.z ? 1 : 2);
            int a1 = (thin + 1) % 3, a2 = (thin + 2) % 3;
            Vector3 w1 = curtain.TransformVector(axes[a1] * size[a1]), w2 = curtain.TransformVector(axes[a2] * size[a2]);
            Vector3 up = transform.up;
            bool firstIsUp = Mathf.Abs(Vector3.Dot(w1.normalized, up)) > Mathf.Abs(Vector3.Dot(w2.normalized, up));
            Vector3 vUp = firstIsUp ? w1 : w2, vAcross = firstIsUp ? w2 : w1;
            if (Vector3.Dot(vUp, up) < 0) vUp = -vUp;
            Vector3 normal = curtain.TransformDirection(axes[thin]).normalized;
            if (Vector3.Dot(normal, transform.forward) < 0) normal = -normal;   // toward the viewer at the face
            float width = vAcross.magnitude, height = vUp.magnitude;
            HH = Mathf.RoundToInt(HW * height / width);

            var host = new GameObject("RX_Holo", typeof(RectTransform));
            host.layer = curtain.gameObject.layer;
            var rect = (RectTransform)host.transform;
            rect.SetParent(curtain.parent, false);
            rect.position = curtain.TransformPoint(b.center) + normal * .0006f;
            rect.rotation = Quaternion.LookRotation(-normal, vUp.normalized);
            float k = width / HW / Mathf.Max(1e-6f, curtain.parent.lossyScale.x);
            rect.localScale = new Vector3(k, k, k);
            rect.sizeDelta = new Vector2(HW, HH);
            holo = host.AddComponent<Canvas>();
            holo.renderMode = RenderMode.WorldSpace;
            holoGroup = host.AddComponent<CanvasGroup>();
            holoGroup.interactable = holoGroup.blocksRaycasts = false;
            // Brighter than 1 so the bloom picks it up, like the street's holograms.
            holoMat = new Material(Canvas.GetDefaultCanvasMaterial()) { name = "RX_Holo (UI)" };
            holoMat.SetColor("_Color", new Color(1.6f, 1.6f, 1.6f, 1f));
            var font = RepairPropCyberStyle.UiFontOr(Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"));

            if (hazeTex == null) hazeTex = MakeHaze();
            var haze = new GameObject("Haze", typeof(RectTransform), typeof(RawImage));
            haze.layer = host.layer;
            var hr = (RectTransform)haze.transform;
            hr.SetParent(rect, false);
            hr.anchorMin = Vector2.zero; hr.anchorMax = Vector2.one; hr.offsetMin = hr.offsetMax = Vector2.zero;
            var raw = haze.GetComponent<RawImage>();
            raw.texture = hazeTex; raw.color = new Color(HoloCyan.r, HoloCyan.g, HoloCyan.b, .3f); raw.raycastTarget = false;
            raw.material = holoMat;
            // Corner marks, as on the baked curtain.
            foreach (var c in new[] { new Vector2(4, 4), new Vector2(HW - 18, 4), new Vector2(4, HH - 18), new Vector2(HW - 18, HH - 18) })
            {
                HB(rect, "Corner", c.x + 6, c.y, 2, 14, HoloCyan, .9f);
                HB(rect, "Corner", c.x, c.y + 6, 14, 2, HoloCyan, .9f);
            }
            hTitle = HL(rect, font, 12, 22, 8, 110, 14, TextAnchor.UpperLeft);
            hRight = HL(rect, font, 12, HW - 132, 8, 110, 14, TextAnchor.UpperRight);
            HB(rect, "Rule", 12, 24, HW - 24, 1, HoloCyan, .45f);
            hBig = HL(rect, font, 24, 12, GY + GH + 6, HW - 24, 28, TextAnchor.UpperLeft);
            hState = HL(rect, font, 12, 12, GY + GH + 36, HW - 24, 14, TextAnchor.UpperLeft);
            hFoot = HL(rect, font, 12, 24, HH - 22, HW - 48, 14, TextAnchor.UpperLeft);

            pageGroups = new RectTransform[4];
            for (int p = 0; p < 4; p++)
            {
                var g = new GameObject("Page" + p, typeof(RectTransform));
                g.layer = host.layer;
                pageGroups[p] = (RectTransform)g.transform;
                pageGroups[p].SetParent(rect, false);
                pageGroups[p].anchorMin = Vector2.zero; pageGroups[p].anchorMax = Vector2.one;
                pageGroups[p].offsetMin = pageGroups[p].offsetMax = Vector2.zero;
            }
            // Page 1: the spectrum. A grid, the trace as dots over a faint fill, the channel marker in amber.
            var sp = pageGroups[0];
            for (int i = 0; i <= 4; i++) HB(sp, "GridH", GX, GY + i * GH / 4f, GW, 1, HoloCyan, .16f);
            for (int i = 0; i <= 6; i++) HB(sp, "GridV", GX + i * GW / 6f, GY, 1, GH, HoloCyan, .12f);
            float cw = GW / Cols;
            for (int i = 0; i < Cols; i++)
            {
                traceFill[i] = HB(sp, "Fill", GX + i * cw, GY, cw - .5f, 1, HoloCyan, .22f);
                traceDot[i] = HB(sp, "Trace", GX + i * cw, GY, cw + .5f, 2, HoloCyan, 1f);
            }
            marker = HB(sp, "Marker", GX + GW * .5f, GY, 1, GH, HoloAmber, .85f);
            scanSweep = HB(sp, "Sweep", GX, GY, 6, GH, HoloCyan, .35f);
            // Page 2: the call schedule on a 24 h line.
            var cp = pageGroups[1];
            float lineY = GY + GH * .62f;
            HB(cp, "Day", GX, lineY, GW, 2, HoloCyan, .8f);
            for (int h = 0; h <= 24; h++)
                HB(cp, "Hour", GX + GW * h / 24f - .5f, lineY - (h % 6 == 0 ? 8 : 4), 1, h % 6 == 0 ? 8 : 4, HoloCyan, h % 6 == 0 ? .8f : .45f);
            for (int h = 0; h <= 24; h += 6)
            {
                var l = HL(cp, font, 12, GX + GW * h / 24f - 12, lineY + 6, 24, 14, TextAnchor.UpperCenter);
                l.text = h.ToString("00"); l.color = new Color(HoloCyan.r, HoloCyan.g, HoloCyan.b, .7f);
            }
            float callX = GX + GW * ReceiverIntake.CallHour / 24f;
            HB(cp, "Call", callX - 1, GY + 22, 2, lineY - GY - 22, HoloAmber, .95f);
            HB(cp, "CallDot", callX - 3, lineY - 2, 6, 6, HoloAmber, 1f);
            callLabel = HL(cp, font, 12, Mathf.Clamp(callX - 2, GX, GX + GW - 90), GY + 6, 90, 14, TextAnchor.UpperLeft);
            callLabel.text = ReceiverIntake.CallTime + "  每日"; callLabel.color = HoloAmber;
            // Page 3: the battery.
            var bp = pageGroups[2];
            float bx = GX + 18, by = GY + 26, bw = 118, bh = 46;
            HB(bp, "Case", bx, by, bw, 2, HoloCyan, .9f); HB(bp, "Case", bx, by + bh - 2, bw, 2, HoloCyan, .9f);
            HB(bp, "Case", bx, by, 2, bh, HoloCyan, .9f); HB(bp, "Case", bx + bw - 2, by, 2, bh, HoloCyan, .9f);
            HB(bp, "Tip", bx + bw, by + 14, 6, bh - 28, HoloCyan, .9f);
            batteryFill = HB(bp, "Charge", bx + 5, by + 5, (bw - 10) * .71f, bh - 10, HoloCyan, .55f);
            battLabel = HL(bp, font, 12, bx + bw + 10, by + 16, 40, 14, TextAnchor.UpperLeft);
            battLabel.text = "71%";
            // Starting up: a bar that fills.
            var sg = pageGroups[3];
            HB(sg, "Track", GX + 20, GY + GH * .5f, GW - 40, 1, HoloCyan, .4f);
            bootBar = HB(sg, "Boot", GX + 20, GY + GH * .5f - 2, 0, 5, HoloCyan, .9f);

            foreach (var g in host.GetComponentsInChildren<Graphic>(true)) g.material = holoMat;
            bakedCurtains = new[] { RendererOf("RX_LightCurtain_Noise"), RendererOf("RX_LightCurtain_Locked") };
            foreach (var r in bakedCurtains) if (r != null) r.enabled = false;
            holo.enabled = false;
        }

        Renderer RendererOf(string name) { var t = Find(transform, name); return t != null ? t.GetComponent<Renderer>() : null; }

        static Image HB(RectTransform parent, string name, float x, float y, float w, float h, Color c, float alpha)
        {
            var img = Box(parent, name, x, y, w, h, new Color(c.r, c.g, c.b, alpha));
            return img;
        }

        static Text HL(RectTransform parent, Font font, int size, float x, float y, float w, float h, TextAnchor anchor)
        {
            var t = Label(parent, font, size, x, y, w, h, anchor);
            t.color = HoloCyan;
            return t;
        }

        // The haze: brightest at the foot where the strip projects it, fading toward the top, with a dim scanline every
        // fourth row.
        static Texture2D MakeHaze()
        {
            const int rows = 256;
            var tex = new Texture2D(1, rows, TextureFormat.RGBA32, false) { name = "RX_Holo_Haze", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Point };
            var px = new Color32[rows];
            for (int y = 0; y < rows; y++)
            {
                float up = y / (rows - 1f);
                float a = (.1f + .9f * (1f - up) * (1f - up)) * (y % 4 == 0 ? .4f : 1f);
                px[y] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255));
            }
            tex.SetPixels32(px); tex.Apply(false, true);
            return tex;
        }

        bool HoloShown => Powered && flow.GetState("strip") == 1 && (hingeNode == null || stripShown >= hingeNode.rotationDegrees - .5f);

        void UpdateHolo()
        {
            if (holo == null) return;
            bool flashOff = Fault == "lead" && Up > RebootPeriod - .35f;
            bool on = HoloShown && !flashOff;
            if (holo.enabled != on) { holo.enabled = on; holoNextText = 0; }
            if (!on) return;
            float now = Time.unscaledTime;
            // A hologram's shimmer, and it settles in over the first moments after power.
            holoGroup.alpha = Mathf.Clamp01(Up / .5f) * (.86f + .1f * Mathf.PerlinNoise(now * 9f, 1.3f) + (Mathf.Repeat(now, 3.7f) < .05f ? -.3f : 0f));
            int shownPage = Booting ? 3 : Page;
            for (int p = 0; p < 4; p++) if (pageGroups[p].gameObject.activeSelf != (p == shownPage)) pageGroups[p].gameObject.SetActive(p == shownPage);
            if (shownPage == 0) Spectrum(now);
            if (shownPage == 3) bootBar.rectTransform.sizeDelta = new Vector2(Mathf.Round((GW - 40) * Mathf.Clamp01(Up / 1.1f)), 5);
            if (now < holoNextText) return;
            holoNextText = now + .125f;
            string fault = Fault;
            switch (shownPage)
            {
                case 3:
                    UpdateRebootLines();
                    HSet("BRS-RX7", "启动", "自检…", rebootLine, "全息投影  校准");
                    break;
                case 0:
                    if (Scanning) { HSet("CH 07-B  147.300", "1/3 信号", "SCAN", "扫描中 " + ScanDots[Mathf.FloorToInt((scanUntil - now) * 5) % 8], "约定呼叫  " + ReceiverIntake.CallTime); break; }
                    switch (fault)
                    {
                        case "board": HSet("CH 07-B  147.300", "1/3 信号", "--- dB", "NO SIGNAL  无信号 未锁定", "约定呼叫  " + ReceiverIntake.CallTime); break;
                        case "coax":
                            bool lost = Mathf.Repeat(now, 4.2f) > 3.0f;
                            HSet("CH 07-B  147.300", "1/3 信号", Db[38 + Mathf.FloorToInt(Mathf.PerlinNoise(now * .7f, .3f) * 5)],
                                lost ? "LOST  失锁 重新搜索…" : "LOCK  信号弱 已锁定", "约定呼叫  " + ReceiverIntake.CallTime);
                            break;
                        default:
                            HSet("CH 07-B  147.300", "1/3 信号", Db[10 + Mathf.FloorToInt(Mathf.PerlinNoise(now * .5f, .7f) * 2)], "LOCK  已锁定 接收稳定", "约定呼叫  " + ReceiverIntake.CallTime);
                            break;
                    }
                    break;
                case 1:
                    if (ShowsOriginalRecord)
                        HSet(ReceiverIntake.ChannelLabel, "2/3 只读", ReceiverIntake.CallTime, ReceiverIntake.ScheduleLabel, ReceiverIntake.LastSignal);
                    else HSet("约定呼叫", "2/3 呼叫", ReceiverIntake.CallTime, "每日一次  原频段 07-B", "原时段已保留");
                    break;
                default:
                    UpdateRebootLines();
                    HSet("电源", "3/3 电源", UptimeText(), runLine, "电池  71%");
                    break;
            }
        }

        // The trace across the band: a peak on the channel when it locks (tall when sound, low and dropping out with the
        // weak signal), only noise when nothing comes in; a scan sweeps the marker across and back to the channel.
        void Spectrum(float now)
        {
            string fault = Fault;
            bool scanning = Scanning;
            bool lost = fault == "coax" && Mathf.Repeat(now, 4.2f) > 3.0f;
            float peak = scanning ? 0f : fault == "board" ? 0f : fault == "coax" ? (lost ? .06f : .42f) : .86f;
            float sweep = scanning ? 1f - Mathf.Clamp01((scanUntil - now) / 1.6f) : -1f;
            float markerU = scanning ? Mathf.PingPong(sweep * 2f, 1f) : .5f;
            float cw = GW / Cols;
            for (int i = 0; i < Cols; i++)
            {
                float u = (i + .5f) / Cols, d = (u - .5f) / .045f;
                float noise = Mathf.PerlinNoise(i * .55f, now * (fault == "board" ? 6f : 2.2f));
                float v = .1f + .04f * Mathf.Sin(u * 38f + now * 2.5f) + noise * (fault == "board" ? .28f : .08f) + peak * Mathf.Exp(-d * d);
                if (scanning && Mathf.Abs(u - markerU) < .06f) v += .3f * noise;
                float px = Mathf.Round(Mathf.Clamp01(v) * (GH - 4));
                var dot = traceDot[i].rectTransform;
                dot.anchoredPosition = new Vector2(GX + i * cw, -(GY + GH - px - 2));
                var fill = traceFill[i].rectTransform;
                fill.anchoredPosition = new Vector2(GX + i * cw, -(GY + GH - px));
                fill.sizeDelta = new Vector2(cw - .5f, Mathf.Max(1, px));
            }
            var m = marker.rectTransform;
            m.anchoredPosition = new Vector2(Mathf.Round(GX + GW * markerU), -GY);
            scanSweep.enabled = scanning;
            if (scanning) scanSweep.rectTransform.anchoredPosition = new Vector2(GX + GW * markerU - 3, -GY);
        }

        void HSet(string a, string b, string c, string d, string e)
        {
            if (a != hShownTitle) hTitle.text = hShownTitle = a;
            if (b != hShownRight) hRight.text = hShownRight = b;
            if (c != hShownBig) hBig.text = hShownBig = c;
            if (d != hShownState) hState.text = hShownState = d;
            if (e != hShownFoot) hFoot.text = hShownFoot = e;
        }

        void DestroyHolo()
        {
            if (bakedCurtains != null) foreach (var r in bakedCurtains) if (r != null) r.enabled = true;
            if (holo != null) Destroy(holo.gameObject);
            if (holoMat != null) Destroy(holoMat);
        }
    }
}
