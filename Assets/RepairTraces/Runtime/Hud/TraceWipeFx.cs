using UnityEngine;

namespace BorderRepair.RepairTraces
{
    /// <summary>
    /// 擦的时候掉渣：锈 / 盐壳 / 涂层的小碎屑从笔刷下面弹出来，受重力落下、慢慢变小消失。
    /// 只在"那里还有东西可擦"时才掉（读 TraceSurface.RustLeftAt，和 Shader 的溶解是同一个公式），
    /// 所以擦干净的地方再擦就不掉渣了——手感上能告诉玩家"这里已经干净了"。
    /// 颜色用那个材质的 _RustColor（外壳是锈色，里面是盐白）。
    /// </summary>
    public class TraceWipeFx : MonoBehaviour
    {
        [Tooltip("满厚度时每秒掉多少片")]
        public float flakesPerSecond = 70f;
        ParticleSystem ps;
        float carry;
        static readonly int RustColorId = Shader.PropertyToID("_RustColor");

        void OnEnable() => TraceInspector.Wiped += OnWiped;
        void OnDisable() => TraceInspector.Wiped -= OnWiped;

        void Start()
        {
            var go = new GameObject("Wipe Flakes 擦拭碎屑");
            go.transform.SetParent(transform, false);
            ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = false;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = 0.35f;
            main.maxParticles = 800;
            var emission = ps.emission; emission.enabled = false;
            var shape = ps.shape; shape.enabled = false;
            // 越到后面越小，最后消失（不透明材质没法淡出，用缩小代替）
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(0.7f, 0.8f), new Keyframe(1f, 0f)));
            // 碎屑一边落一边翻
            var rot = ps.rotationOverLifetime;
            rot.enabled = true;
            rot.z = new ParticleSystem.MinMaxCurve(-6f, 6f);
            var r = go.GetComponent<ParticleSystemRenderer>();
            var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            r.sharedMaterial = new Material(shader) { name = "Wipe Flakes", hideFlags = HideFlags.DontSave };
            r.renderMode = ParticleSystemRenderMode.Billboard;
            ps.Play();
        }

        void OnWiped(TraceSurface s, RaycastHit hit)
        {
            if (ps == null) return;
            float left = s.RustLeftAt(hit.textureCoord);
            if (left < 0.04f) return;
            carry += Time.deltaTime * flakesPerSecond * left;
            int n = Mathf.FloorToInt(carry);
            carry -= n;
            if (n <= 0) return;

            Color c = new Color(0.45f, 0.22f, 0.1f);
            var mats = s.Renderer != null ? s.Renderer.sharedMaterials : null;
            if (mats != null && mats.Length > 0)
            {
                var m = mats[Mathf.Clamp(s.materialIndex, 0, mats.Length - 1)];
                if (m != null && m.HasColor(RustColorId)) c = m.GetColor(RustColorId);
            }
            var t1 = Vector3.Cross(hit.normal, Vector3.up);
            if (t1.sqrMagnitude < 1e-4f) t1 = Vector3.Cross(hit.normal, Vector3.right);
            t1.Normalize();
            var t2 = Vector3.Cross(hit.normal, t1);
            for (int i = 0; i < n; i++)
            {
                var d = Random.insideUnitCircle;
                var ep = new ParticleSystem.EmitParams
                {
                    position = hit.point + hit.normal * 0.0006f + (t1 * d.x + t2 * d.y) * 0.003f,
                    velocity = hit.normal * Random.Range(0.02f, 0.06f) + (t1 * d.x + t2 * d.y) * 0.035f,
                    startSize = Random.Range(0.0006f, 0.0016f),
                    startLifetime = Random.Range(0.5f, 0.9f),
                    startColor = c * Random.Range(0.75f, 1.1f),
                    rotation = Random.Range(0f, 360f),
                    applyShapeToPosition = false,
                };
                ps.Emit(ep, 1);
            }
        }
    }
}
