using System.Collections.Generic;
using BorderRepair.Cleaning;
using BorderRepair.TwoNight;
using UnityEngine;

namespace BorderRepair.RepairProps
{
    public sealed partial class ReceiverMarineDebris
    {
        const string ClothName = "BV2_Tool_WaterCloth";
        const float ClothRadius = .016f;
        static readonly int WipeMask = Shader.PropertyToID("_WipeMask");
        readonly Dictionary<Transform, Matrix4x4> waterParts = new Dictionary<Transform, Matrix4x4>();
        Bounds floodedBounds;
        WipeVolume bodyWipes, coverWipes;
        RepairBenchProp waterCloth;
        Transform lastWaterPart;
        Vector3 lastWaterPoint;

        public bool CanUseWaterCloth => waterCloth != null;

        sealed class WipeVolume
        {
            const int Size = 64;
            readonly byte[] removed = new byte[Size * Size * Size];
            readonly Vector3 cell;
            readonly Bounds bounds;
            public readonly Texture3D Texture;

            public WipeVolume(Bounds region, string name)
            {
                bounds = region;
                cell = bounds.size / Size;
                Texture = new Texture3D(Size, Size, Size, TextureFormat.R8, false)
                {
                    name = name, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp
                };
                Upload();
            }

            Vector3 Grid(Vector3 point)
            {
                var p = point - bounds.min;
                return new Vector3(p.x / cell.x, p.y / cell.y, p.z / cell.z);
            }

            public float At(Vector3 point)
            {
                var grid = Grid(point);
                return removed[Index(Bound(grid.x), Bound(grid.y), Bound(grid.z))] / 255f;
            }

            public bool Stamp(Vector3 point, Vector3 normal, float seconds)
            {
                Vector3 grid = Grid(point);
                var reach = new Vector3(ClothRadius / cell.x, ClothRadius / cell.y, ClothRadius / cell.z);
                bool changed = false;
                for (int z = Bound(grid.z - reach.z); z <= Bound(grid.z + reach.z); z++)
                for (int y = Bound(grid.y - reach.y); y <= Bound(grid.y + reach.y); y++)
                for (int x = Bound(grid.x - reach.x); x <= Bound(grid.x + reach.x); x++)
                {
                    var offset = Vector3.Scale(new Vector3(x + .5f, y + .5f, z + .5f) - grid, cell);
                    float depth = Mathf.Abs(Vector3.Dot(offset, normal));
                    if (depth > .0035f) continue;
                    float distance = offset.magnitude / ClothRadius;
                    if (distance >= 1f) continue;
                    int index = Index(x, y, z);
                    if (removed[index] == byte.MaxValue) continue;
                    float edge = Mathf.Clamp01((1f - distance) * 2.25f);
                    removed[index] = (byte)Mathf.Min(255, removed[index] + Mathf.CeilToInt(seconds * 1180f * edge));
                    changed = true;
                }
                return changed;
            }

            static int Index(int x, int y, int z) => (z * Size + y) * Size + x;
            static int Bound(float coordinate) => Mathf.Clamp(Mathf.FloorToInt(coordinate), 0, Size - 1);

            public void Upload()
            {
                Texture.SetPixelData(removed, 0);
                Texture.Apply(false, false);
            }
        }

        public float WaterlineRemovedAt(Transform part, Vector3 world)
        {
            return WaterPoint(part, world, out _, out var mask, out var point) ? mask.At(point) : 0;
        }

        bool WaterPoint(Transform part, Vector3 world, out Matrix4x4 closed, out WipeVolume mask, out Vector3 point)
        {
            bool cover = part == inside || part == mountedCover;
            mask = cover ? coverWipes : bodyWipes;
            closed = default;
            point = default;
            if (mask == null || !waterParts.TryGetValue(cover ? mountedCover : part, out closed)) return false;
            point = closed.MultiplyPoint3x4(part.InverseTransformPoint(world));
            return true;
        }

        bool TryWipeWaterline(Camera camera, Vector2 screen, float seconds,
            out ClinicCleaningController.WipeResult result, out Vector3 point)
        {
            result = ClinicCleaningController.WipeResult.None;
            point = default;
            var ray = camera.ScreenPointToRay(screen);
            if (!Physics.Raycast(ray, out var hit, 10, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ||
                !WaterPoint(hit.transform, hit.point, out var closed, out var mask, out var imprint))
            {
                if (seconds > 0) lastWaterPart = null;
                return false;
            }
            point = hit.point;
            if (imprint.y > floodedBounds.min.y + floodedBounds.size.y * .42f)
            {
                if (seconds > 0) lastWaterPart = null;
                result = ClinicCleaningController.WipeResult.AlreadyClean;
                return true;
            }
            if (seconds <= 0)
            {
                result = mask.At(imprint) < .96f ? ClinicCleaningController.WipeResult.Removed : ClinicCleaningController.WipeResult.AlreadyClean;
                return true;
            }
            var direction = closed.MultiplyVector(hit.transform.InverseTransformDirection(hit.normal)).normalized;
            float distance = lastWaterPart == hit.transform ? Vector3.Distance(lastWaterPoint, imprint) : 0f;
            int samples = distance <= 3 * ClothRadius ? Mathf.Max(1, Mathf.CeilToInt(distance / (.5f * ClothRadius))) : 1;
            bool changed = false;
            for (int i = 1; i <= samples; i++)
                changed |= mask.Stamp(Vector3.Lerp(lastWaterPoint, imprint, i / (float)samples), direction, seconds);
            lastWaterPart = hit.transform;
            lastWaterPoint = imprint;
            if (changed) mask.Upload();
            result = changed ? ClinicCleaningController.WipeResult.Removed : ClinicCleaningController.WipeResult.AlreadyClean;
            return true;
        }

        void BuildWaterCloth()
        {
            var textile = Material("Blue grey microfiber", new Color(.26f,.49f,.49f), .15f);
            textile.SetFloat("_Cull", 0);
            var cloth = Render(ClothName, bench.Bench.transform, MakeMesh(ClothName,
                new[] {
                    new Vector3(-.025f,.001f,-.018f), new Vector3(.025f,.001f,-.018f),
                    new Vector3(-.027f,.001f,.016f), new Vector3(.023f,.001f,.018f),
                    new Vector3(-.025f,.006f,-.018f), new Vector3(.025f,.006f,-.018f),
                    new Vector3(-.027f,.004f,.016f), new Vector3(.023f,.005f,.018f),
                },
                new[] { 0,4,1, 1,4,5, 1,5,3, 3,5,7, 3,7,2, 2,7,6, 2,6,0, 0,6,4, 4,6,5, 5,6,7, 0,1,2, 2,1,3 }), textile);
            var fold = Material("Microfiber folded edge", new Color(.47f,.67f,.63f), .2f);
            fold.SetFloat("_Cull", 0);
            Render("Fold", cloth, MakeMesh("Cloth fold", new[] {
                new Vector3(-.024f,.0061f,-.014f), new Vector3(.024f,.0061f,-.014f),
                new Vector3(-.024f,.0059f,-.009f), new Vector3(.024f,.0059f,-.009f) },
                new[] { 0,2,1, 1,2,3 }), fold);
            var camera = bridge.Station.Inspector.ViewCamera;
            var toward = Vector3.ProjectOnPlane(-camera.transform.forward, Vector3.up).normalized;
            var across = Vector3.Cross(Vector3.up, toward);
            var mat = bench.ServiceMatBounds;
            var rest = mountedCover.position + toward * .18f - across * .015f;
            rest.y = mat.max.y + .003f;
            cloth.SetPositionAndRotation(rest, Quaternion.LookRotation(toward, Vector3.up));
            var pick = cloth.gameObject.AddComponent<BoxCollider>();
            pick.center = Vector3.up * .006f;
            pick.size = new Vector3(.057f,.012f,.044f);
            waterCloth = cloth.gameObject.AddComponent<RepairBenchProp>();
            waterCloth.Configure(RepairBenchPropKind.Tool, "擦布", cleaner: true, method: CleanMethod.WaterCloth);
            bench.RegisterServiceTool(waterCloth);
        }
    }
}
