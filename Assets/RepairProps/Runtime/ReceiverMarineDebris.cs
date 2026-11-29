using System.Collections.Generic;
using System.Linq;
using BorderRepair.Cleaning;
using BorderRepair.TwoNight;
using UnityEngine;
using UnityEngine.Rendering;

namespace BorderRepair.RepairProps
{
    // Loose debris on the opened cover shares the bench's cleaning input.
    [DefaultExecutionOrder(1100)]
    public sealed partial class ReceiverMarineDebris : MonoBehaviour, IBenchCleaningDetail
    {
        const float Extraction = .18f;
        const float SaltRadius = .077f;
        static readonly Vector2 KelpEnd = new Vector2(.38f, .25f);
        static readonly Vector2 Pull = Vector2.up;
        const string ToolName = "BV2_Tool_Tweezers";
        readonly List<Object> assets = new List<Object>();
        RepairPropStationBridge bridge;
        RepairPropBenchPresentation presentation;
        RepairBenchV2Runtime bench;
        RepairBenchProp tweezers;
        MeshCollider shell;
        Transform inside, decoration, kelp;
        Mesh saltMesh;
        Bounds shellBounds;
        Vector3 kelpTip;
        Vector2 grabPoint, previousSalt;
        bool gripping, saltStroke;
        readonly List<SaltGrain> grains = new List<SaltGrain>(39);
        Vector3[] saltVertices;

        sealed class SaltGrain
        {
            public Vector3 center;
            public float size, left = 1;
        }

        public bool KelpRemoved { get; private set; }
        public int SaltRemaining => grains.Count(grain => grain.left > 0);
        public Vector3 GripPoint => inside.TransformPoint(kelpTip);
        public Vector3 PullPoint => inside.TransformPoint(kelpTip + Vector3.up * shellBounds.size.y * (Extraction + .045f));
        public Vector3 SaltPoint(int index) => inside.TransformPoint(grains[index].center);
        public Vector3 KelpDisplacement => kelp != null ? kelp.localPosition : Vector3.zero;
        public bool CanUseTweezers => InsideReady && kelp != null && !KelpRemoved;
        internal bool OwnsDecoration(Transform part) =>
            (decoration != null && part.IsChildOf(decoration)) || part == exterior ||
            bodyDecoration.Contains(part) || (chassisKelp != null && part.IsChildOf(chassisKelp));

        bool InsideReady => inside != null && shell.enabled && shell.gameObject.activeInHierarchy &&
            presentation.CanFlipReceiverCover && Vector3.Dot(inside.forward, Vector3.up) > .88f;

        public void Configure(RepairPropStationBridge owner)
        {
            bridge = owner;
            presentation = owner.BenchPresentation;
            bench = RepairBenchV2Runtime.Current;
            var proxy = presentation.ParkedVisual("RX_RearCover");
            shell = proxy != null ? proxy.GetComponentInChildren<MeshCollider>(true) : null;
            if (shell == null || shell.sharedMesh == null) return;
            inside = shell.transform;
            shellBounds = shell.sharedMesh.bounds;
            BuildAssemblyTraces();
        }

        void LateUpdate()
        {
            if (exterior != null)
            {
                var visibleCover = inside.gameObject.activeInHierarchy ? inside : mountedCover;
                if (exterior.parent != visibleCover) exterior.SetParent(visibleCover, false);
            }
            if (chassisKelp != null)
            {
                bool coverOff = inside.gameObject.activeInHierarchy;
                if (chassisKelp.gameObject.activeSelf != coverOff) chassisKelp.gameObject.SetActive(coverOff);
            }
            if (coverWipes != null && waterCloth == null && bench != null && CanOfferWaterCloth())
                BuildWaterCloth();
            if (InsideReady)
            {
                if (kelp == null) BuildDebris();
                if (tweezers == null && bench != null) BuildTool();
            }
            else ReleaseCoverDebris();
        }

        bool CanOfferWaterCloth() => inside.gameObject.activeInHierarchy && !presentation.IsAnimating;

        public void Release()
        {
            lastWaterPart = null;
            ReleaseCoverDebris();
        }

        void ReleaseCoverDebris()
        {
            gripping = saltStroke = false;
            if (!KelpRemoved && kelp != null) kelp.localPosition = Vector3.zero;
        }

        public bool TryWork(Camera camera, Vector2 screen, CleanMethod method, float seconds,
            out ClinicCleaningController.WipeResult result, out Vector3 point)
        {
            if (method == CleanMethod.WaterCloth)
                return TryWipeWaterline(camera, screen, seconds, out result, out point);
            result = ClinicCleaningController.WipeResult.None;
            point = default;
            if (!InsideReady || kelp == null) return false;
            var ray = camera.ScreenPointToRay(screen);
            if (!gripping || method != CleanMethod.Tweezers || seconds <= 0)
            {
                if (!shell.Raycast(ray, out var hit, 10) ||
                    Physics.Raycast(ray, out var blocker, Mathf.Max(0, hit.distance - .003f),
                        Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) &&
                    !blocker.transform.IsChildOf(inside.parent))
                {
                    if (seconds > 0) saltStroke = false;
                    return false;
                }
                point = hit.point;
            }

            // Pick the visible tip rather than the mesh hit under it, which can be on a raised rib.
            Vector2 coverA = camera.WorldToScreenPoint(inside.TransformPoint(shellBounds.center - Vector3.right * shellBounds.extents.x));
            Vector2 coverB = camera.WorldToScreenPoint(inside.TransformPoint(shellBounds.center + Vector3.right * shellBounds.extents.x));
            float coverPixels = Vector2.Distance(coverA, coverB);
            Vector2 tip = camera.WorldToScreenPoint(GripPoint);
            if (!KelpRemoved && (gripping || Vector2.Distance(screen, tip) <= Mathf.Max(5f, coverPixels * .066f)))
            {
                if (method != CleanMethod.Tweezers)
                {
                    result = ClinicCleaningController.WipeResult.Resisted;
                    return true;
                }
                if (seconds <= 0) { result = ClinicCleaningController.WipeResult.Removed; return true; }
                var plane = new Plane(inside.forward, GripPoint);
                if (!plane.Raycast(ray, out float distance)) { Release(); return true; }
                point = ray.GetPoint(distance);
                Vector2 uv = LocalUv(point);
                if (!gripping)
                {
                    gripping = true;
                    grabPoint = uv;
                }
                float travel = Mathf.Clamp(Vector2.Dot(uv - grabPoint, Pull), 0, Extraction);
                kelp.localPosition = new Vector3(0, travel * shellBounds.size.y, travel * .012f);
                if (travel >= Extraction)
                {
                    KelpRemoved = true;
                    kelp.gameObject.SetActive(false);
                    Release();
                    result = ClinicCleaningController.WipeResult.Removed;
                }
                return true;
            }

            bool touchedSalt = false, removed = false;
            // The rays can hit a rib in front of the grain, so measure the sweep on the
            // projected crystals. Radius still follows the real cover when the player zooms.
            float radius = Mathf.Max(6f, coverPixels * SaltRadius);
            Vector2 from = saltStroke && Vector2.Distance(screen, previousSalt) < radius * 3 ? previousSalt : screen;
            for (int i = 0; i < grains.Count; i++)
            {
                var grain = grains[i];
                if (grain.left <= 0) continue;
                Vector2 crystal = camera.WorldToScreenPoint(inside.TransformPoint(grain.center));
                float ratio = DistanceToStroke(crystal, from, screen) / radius;
                if (ratio >= 1) continue;
                touchedSalt = true;
                if (method != CleanMethod.Cloth || seconds <= 0) continue;
                grain.left = Mathf.Max(0, grain.left - seconds * Mathf.Lerp(6.5f, 1.4f, ratio));
                WriteGrain(i);
                removed = true;
            }
            if (seconds > 0)
            {
                saltStroke = method == CleanMethod.Cloth;
                previousSalt = screen;
            }
            if (removed)
            {
                saltMesh.vertices = saltVertices;
                saltMesh.RecalculateBounds();
            }
            if (!touchedSalt && method != CleanMethod.Tweezers) return false;
            result = !touchedSalt ? ClinicCleaningController.WipeResult.AlreadyClean
                : method == CleanMethod.Cloth ? ClinicCleaningController.WipeResult.Removed : ClinicCleaningController.WipeResult.Resisted;
            return true;
        }

        static float DistanceToStroke(Vector2 p, Vector2 from, Vector2 to)
        {
            Vector2 direction = to - from;
            float t = direction.sqrMagnitude > .000001f ? Mathf.Clamp01(Vector2.Dot(p - from, direction) / direction.sqrMagnitude) : 0;
            return Vector2.Distance(p, from + direction * t);
        }

        Vector2 LocalUv(Vector3 world)
        {
            var local = inside.InverseTransformPoint(world);
            return new Vector2((local.x - shellBounds.min.x) / shellBounds.size.x,
                (local.y - shellBounds.min.y) / shellBounds.size.y);
        }

        Vector3 OnShell(Vector2 uv, float lift)
        {
            var p = new Vector3(Mathf.Lerp(shellBounds.min.x, shellBounds.max.x, uv.x),
                Mathf.Lerp(shellBounds.min.y, shellBounds.max.y, uv.y), shellBounds.max.z + .04f);
            var ray = new Ray(inside.TransformPoint(p), -inside.forward);
            if (shell.Raycast(ray, out var hit, 1f)) p.z = inside.InverseTransformPoint(hit.point).z;
            else p.z = shellBounds.center.z;
            p.z += lift;
            return p;
        }

        void BuildDebris()
        {
            Physics.SyncTransforms();
            decoration = new GameObject("RX_InteriorResidue").transform;
            decoration.SetParent(inside, false);
            var kelpColor = Material("Dried kelp", new Color(.19f, .27f, .082f), .3f);
            var kelpEdge = Material("Dried kelp fold", new Color(.49f, .57f, .25f), .35f);
            var paleSalt = Material("Marine salt", new Color(.92f, .93f, .85f), .23f);
            var leaf = new[] { new Vector2(.245f,.161f), new Vector2(.28f,.185f), new Vector2(.31f,.205f),
                new Vector2(.35f,.19f), new Vector2(.37f,.22f), KelpEnd };
            kelp = Ribbon("RX_KelpStrip", decoration, leaf, new[] { .006f, .022f, .034f, .027f, .019f, .006f },
                .0042f, kelpColor, OnShell);
            Ribbon("Fold", kelp, leaf.Skip(1).ToArray(), new[] { .003f, .009f, .007f, .004f, .001f },
                .0052f, kelpEdge, OnShell);
            kelpTip = OnShell(KelpEnd, .0045f);

            var rng = new System.Random(2317);
            for (int i = 0; i < 39; i++)
            {
                float u = .45f + ((i % 13) + (float)rng.NextDouble() * .55f) * .0315f;
                float v = .151f + (i / 13) * .024f + ((float)rng.NextDouble() - .5f) * .022f;
                var uv = new Vector2(u, v);
                grains.Add(new SaltGrain { center = OnShell(uv, .0019f),
                    size = Mathf.Lerp(.0011f, .0026f, (float)rng.NextDouble()) });
            }
            saltVertices = new Vector3[grains.Count * 5];
            var triangles = new int[grains.Count * 12];
            for (int i = 0; i < grains.Count; i++)
            {
                WriteGrain(i);
                for (int j = 0; j < 4; j++)
                {
                    int offset = i * 12 + j * 3;
                    triangles[offset] = i * 5 + j;
                    triangles[offset + 1] = i * 5 + (j + 1) % 4;
                    triangles[offset + 2] = i * 5 + 4;
                }
            }
            saltMesh = MakeMesh("RX_SaltCrystals", saltVertices, triangles);
            saltMesh.MarkDynamic();
            Render("RX_SaltCrystals", decoration, saltMesh, paleSalt).GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
        }

        void WriteGrain(int index)
        {
            var grain = grains[index];
            int offset = index * 5;
            float s = grain.size * Mathf.Sqrt(grain.left);
            saltVertices[offset] = grain.center + Vector3.right * s;
            saltVertices[offset + 1] = grain.center + Vector3.up * (s * .86f);
            saltVertices[offset + 2] = grain.center - Vector3.right * s;
            saltVertices[offset + 3] = grain.center - Vector3.up * (s * .86f);
            saltVertices[offset + 4] = grain.center + Vector3.forward * (s * .82f);
        }

        Transform Ribbon(string name, Transform parent, Vector2[] line, float[] widths, float lift, Material material, System.Func<Vector2, float, Vector3> sample)
        {
            var vertices = new Vector3[line.Length * 2];
            var triangles = new List<int>();
            for (int i = 0; i < line.Length; i++)
            {
                var direction = (line[Mathf.Min(i + 1, line.Length - 1)] - line[Mathf.Max(i - 1, 0)]).normalized;
                var cross = new Vector2(-direction.y, direction.x) * widths[i];
                vertices[i * 2] = sample(line[i] - cross, lift);
                vertices[i * 2 + 1] = sample(line[i] + cross, lift);
                if (i == 0) continue;
                int j = i * 2;
                triangles.AddRange(new[] { j - 2, j, j - 1, j - 1, j, j + 1 });
            }
            return Render(name, parent, MakeMesh(name, vertices, triangles.ToArray()), material);
        }

        void BuildTool()
        {
            // A pair of spring arms with a marked tip, driven by the existing held-tool pose.
            var steel = Material("Burnished tweezers", new Color(.47f, .50f, .49f), .52f);
            steel.SetFloat("_Cull", 0);
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            foreach (float side in new[] { -1f, 1f })
            {
                int start = vertices.Count;
                vertices.AddRange(new[] {
                    new Vector3(side * .0013f - .0008f, 0, 0), new Vector3(side * .0013f + .0008f, .001f, 0),
                    new Vector3(side * .0055f - .0029f, 0, .029f), new Vector3(side * .0055f + .0029f, .002f, .029f),
                    new Vector3(side * .0020f - .0025f, 0, .107f), new Vector3(side * .0020f + .0025f, .002f, .107f)
                });
                foreach (int index in new[] { 0, 2, 1, 1, 2, 3, 2, 4, 3, 3, 4, 5 })
                    triangles.Add(start + index);
            }
            var tool = Render(ToolName, bench.Bench.transform, MakeMesh(ToolName, vertices.ToArray(), triangles.ToArray()), steel);
            var camera = bridge.Station.Inspector.ViewCamera;
            Vector3 toward = Vector3.ProjectOnPlane(-camera.transform.forward, Vector3.up).normalized;
            Vector3 across = Vector3.Cross(Vector3.up, toward);
            var mat = bench.ServiceMatBounds;
            var pivot = shell.bounds.center + toward * .105f;
            pivot.y = mat.max.y + .012f;
            tool.SetPositionAndRotation(pivot - across * .050f, Quaternion.LookRotation(across, Vector3.up));
            var box = tool.gameObject.AddComponent<BoxCollider>();
            box.center = Vector3.forward * .052f;
            box.size = new Vector3(.029f, .026f, .112f);
            new GameObject(ToolName + "_Tip").transform.SetParent(tool, false);
            tweezers = tool.gameObject.AddComponent<RepairBenchProp>();
            tweezers.Configure(RepairBenchPropKind.Tool, "镊子", cleaner: true, method: CleanMethod.Tweezers);
            bench.RegisterServiceTool(tweezers);
        }

        Material Material(string name, Color color, float smoothness)
        {
            var material = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name };
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Smoothness", smoothness);
            assets.Add(material);
            return material;
        }

        Mesh MakeMesh(string name, Vector3[] vertices, int[] triangles)
        {
            var mesh = new Mesh { name = name, vertices = vertices, triangles = triangles };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            assets.Add(mesh);
            return mesh;
        }

        static Transform Render(string name, Transform parent, Mesh mesh, Material material)
        {
            var obj = new GameObject(name);
            obj.transform.SetParent(parent, false);
            obj.layer = parent.gameObject.layer;
            obj.AddComponent<MeshFilter>().sharedMesh = mesh;
            obj.AddComponent<MeshRenderer>().sharedMaterial = material;
            return obj.transform;
        }

        void OnDestroy()
        {
            if (tweezers != null)
            {
                if (bench != null) bench.UnregisterServiceTool(tweezers);
                Destroy(tweezers.gameObject);
            }
            if (waterCloth != null)
            {
                if (bench != null) bench.UnregisterServiceTool(waterCloth);
                Destroy(waterCloth.gameObject);
            }
            foreach (var asset in assets) Destroy(asset);
        }
    }
}
