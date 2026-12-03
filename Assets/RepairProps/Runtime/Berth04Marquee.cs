using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace BorderRepair.RepairProps
{
    public sealed class Berth04Marquee : MonoBehaviour
    {
        static readonly Color Cyan = new Color(.24f, .81f, .73f);
        static readonly Color Amber = new Color(1f, .60f, .19f);
        Material hologram, beam, lens;
        Text arrow;
        Transform patrol;
        float pulseTime;
        bool approachingFromEast;

        public static Berth04Marquee Install(Scene district)
        {
            foreach (var root in district.GetRootGameObjects())
                foreach (var glow in root.GetComponentsInChildren<Light>(true))
                {
                    var roof = glow.transform.parent;
                    if (glow.name != "Lightbox glow light" || !roof || roof.name != "Covered stair - roof and lit sign") continue;
                    var face = roof.Find("Lightbox face");
                    var casing = roof.Find("Lightbox case");
                    var shader = Resources.Load<Shader>("BorderRepairCyber/HoloPanel");
                    var beamShader = Resources.Load<Shader>("BorderRepairCyber/CyberBeam");
                    var font = RepairPropCyberStyle.SignKana;
                    if (!face || !casing || !shader || !beamShader || !font) break;

                    var sign = new GameObject("B1 projected street sign").AddComponent<Berth04Marquee>();
                    sign.transform.SetParent(roof, false);
                    sign.transform.localPosition = face.localPosition;
                    sign.Build(font, shader, beamShader, casing.GetComponent<Renderer>().sharedMaterial);
                    foreach (Transform part in roof)
                    {
                        // The upper snow cap belongs to the lightbox, the lower one to the roof.
                        if (part == face || part == casing || part == glow.transform || part.name == "Lightbox leg" ||
                            (part.name == "Snow cap" && part.localPosition.y > face.localPosition.y))
                            part.gameObject.SetActive(false);
                    }
                    // A regular district visit uses the authored eastbound patrol. The opening
                    // explicitly re-arms the same sign for its westbound flyover.
                    foreach (var districtRoot in district.GetRootGameObjects())
                    {
                        var motion = districtRoot.GetComponentInChildren<DistrictMotion>();
                        if (!motion) continue;
                        foreach (var flyer in motion.flyers)
                            if (flyer.body && flyer.body.name == "Craft - NSP patrol skimmer")
                            {
                                sign.FollowPass(flyer.body);
                                sign.approachingFromEast = flyer.body.position.x >= sign.transform.position.x;
                                break;
                            }
                        if (sign.patrol) break;
                    }
                    return sign;
                }
            Debug.LogWarning("B1 street projection could not locate its lightbox or projection assets.");
            return null;
        }

        void Build(Font font, Shader shader, Shader beamShader, Material steel)
        {
            hologram = new Material(shader) { name = "B1 street hologram" };
            hologram.SetFloat("_GlitchRate", 0);
            hologram.SetFloat("_Intensity", .95f);
            beam = new Material(beamShader);
            beam.SetColor("_Color", new Color(Cyan.r, Cyan.g, Cyan.b, .13f));
            lens = new Material(beamShader);
            lens.SetColor("_Color", new Color(.45f, 1f, .85f, 2f));

            var screen = new GameObject("Suspended lettering", typeof(RectTransform), typeof(Canvas));
            screen.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            var rect = (RectTransform)screen.transform;
            rect.SetParent(transform, false);
            rect.localPosition = new Vector3(0, .015f, -.025f);
            rect.sizeDelta = new Vector2(1100, 275);
            rect.localScale = Vector3.one * .002f;
            Text Label(string value, Vector2 offset, Vector2 size, int pixels, Color color)
            {
                var text = new GameObject(value, typeof(RectTransform)).AddComponent<Text>();
                text.rectTransform.SetParent(rect, false);
                text.rectTransform.sizeDelta = size;
                text.rectTransform.anchoredPosition = offset;
                text.font = font;
                text.fontSize = pixels;
                text.text = value;
                text.color = color;
                text.alignment = TextAnchor.MiddleCenter;
                text.horizontalOverflow = HorizontalWrapMode.Overflow;
                text.verticalOverflow = VerticalWrapMode.Overflow;
                text.material = hologram;
                text.raycastTarget = false;
                return text;
            }
            Label("義体修理", new Vector2(115, 0), new Vector2(875, 260), 202, Cyan);
            Label("B1", new Vector2(-438, 62), new Vector2(200, 108), 99, Amber);
            arrow = Label("↓", new Vector2(-438, -58), new Vector2(160, 142), 127, Amber * .68f);
            Projector(-1, steel);
            Projector(1, steel);
            enabled = false;
        }

        void Projector(int side, Material steel)
        {
            var socket = new Vector3(side * 1.06f, -.29f, .075f);
            var target = new Vector3(side * .67f, -.06f, -.02f);
            var aim = (target - socket).normalized;
            var barrel = Quaternion.FromToRotation(Vector3.up, aim);
            void Part(string name, PrimitiveType type, Vector3 at, Quaternion orientation, Vector3 size, Material material)
            {
                var part = GameObject.CreatePrimitive(type);
                part.name = name;
                part.transform.SetParent(transform, false);
                part.transform.SetLocalPositionAndRotation(at, orientation);
                part.transform.localScale = size;
                part.GetComponent<Collider>().enabled = false;
                part.GetComponent<Renderer>().sharedMaterial = material;
            }
            Part("Mounting shoe", PrimitiveType.Cube, socket + Vector3.down * .055f, Quaternion.identity,
                new Vector3(.16f, .065f, .16f), steel);
            Part("Projector barrel", PrimitiveType.Cylinder, socket, barrel, new Vector3(.105f, .085f, .105f), steel);
            var tip = socket + aim * .087f;
            Part("Optical lens", PrimitiveType.Cylinder, tip, barrel, new Vector3(.077f, .004f, .077f), lens);

            var fan = new GameObject("Projection beam").AddComponent<LineRenderer>();
            fan.transform.SetParent(transform, false);
            fan.useWorldSpace = false;
            fan.sharedMaterial = beam;
            fan.startWidth = .038f;
            fan.endWidth = .17f;
            fan.positionCount = 2;
            fan.SetPosition(0, tip);
            fan.SetPosition(1, target);
            fan.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            fan.receiveShadows = false;
        }

        public void FollowPass(Transform craft)
        {
            patrol = craft;
            approachingFromEast = true;
            pulseTime = 0;
            enabled = true;
        }

        void LateUpdate()
        {
            // DistrictMotion has already moved the westbound craft for this frame.
            if (patrol)
            {
                if (!patrol.gameObject.activeInHierarchy) return;
                float offset = patrol.position.x - transform.position.x;
                if (approachingFromEast ? offset > 0 : offset < 0) return;
                patrol = null;
            }
            pulseTime += Time.deltaTime;
            float rise = Mathf.SmoothStep(0, 1, pulseTime / .12f);
            float fade = 1f - Mathf.SmoothStep(0, 1, (pulseTime - .12f) / .55f);
            arrow.color = Color.Lerp(Amber * .68f, new Color(1f, .88f, .50f), rise * fade);
            if (pulseTime >= .67f) enabled = false;
        }

        void OnDestroy()
        {
            Destroy(hologram);
            Destroy(beam);
            Destroy(lens);
        }
    }
}
