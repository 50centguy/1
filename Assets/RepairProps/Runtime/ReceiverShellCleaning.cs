using System.Linq;
using BorderRepair.Cleaning;
using UnityEngine;

namespace BorderRepair.RepairProps
{
    /// <summary>Places the first receiver's three stains in rear-cover model space, then bakes them into its real cleaning UV.</summary>
    internal static class ReceiverShellCleaning
    {
        static readonly Color32[] Palette = {
            new Color32(0, 0, 0, 0), new Color32(0, 0, 0, 0),
            new Color32(9, 6, 4, 0), new Color32(156, 84, 28, 0)
        };

        public static void Apply(RepairPropStationBridge owner, BorderRepair.TwoNight.UnifiedClinicDirector clinic)
        {
            // The first item is instantiated before the counter creates its trade record.
            if (clinic.gameObject.scene.path != RepairBenchV2Runtime.PlayableClinicPath ||
                owner.Flow.Definition.kind != RepairPropKind.Receiver || owner.Station.Session.CaseIndex != 0) return;
            var surfaces = owner.GetComponentsInChildren<CleanableSurface>(true);
            var cover = surfaces.FirstOrDefault(surface => surface.name == "RX_RearCover" && surface.Ready);
            if (cover == null || cover.Dirt.HasAuthoredPatches) return;
            int size = cover.Dirt.Resolution;
            var density = new byte[size * size];
            var kinds = new byte[size * size];
            Rasterize(cover.CleaningMesh, size, density, kinds);
            if (!cover.SetAuthoredPatches(density, kinds, Palette, new Color(.35f, .37f, .38f)))
            {
                Debug.LogError("[ReceiverShellCleaning] A rear-cover patch has no reachable cleaning texels.", cover);
                return;
            }
            foreach (var surface in surfaces)
                if (surface != cover && surface.Ready) surface.CleanAll();
            // The inspector can bind the item while this bridge is still being set up.
            var cleaning = Object.FindFirstObjectByType<BorderRepair.TwoNight.ClinicCleaningController>();
            if (cleaning != null && cleaning.Clinic == clinic) cleaning.RefreshMountedSurfaces();
        }

        static void Rasterize(Mesh mesh, int size, byte[] density, byte[] kinds)
        {
            var verts = mesh.vertices;
            var uv = mesh.uv2;
            var tris = mesh.triangles;
            var bounds = mesh.bounds;
            for (int i = 0; i + 2 < tris.Length; i += 3)
            {
                int a = tris[i], b = tris[i + 1], c = tris[i + 2];
                Vector3 normal = Vector3.Cross(verts[b] - verts[a], verts[c] - verts[a]).normalized;
                if (normal.z > -.70f) continue;
                if (Mathf.Max(verts[a].z, Mathf.Max(verts[b].z, verts[c].z)) > bounds.center.z) continue;
                var ua = uv[a]; var ub = uv[b]; var uc = uv[c];
                var ab = ub - ua; var ac = uc - ua;
                float det = Cross(ab, ac);
                if (Mathf.Abs(det) < .0000001f) continue;
                int xmin = Mathf.Clamp(Mathf.FloorToInt(Mathf.Min(ua.x, Mathf.Min(ub.x, uc.x)) * size), 0, size - 1);
                int xmax = Mathf.Clamp(Mathf.CeilToInt(Mathf.Max(ua.x, Mathf.Max(ub.x, uc.x)) * size), 0, size - 1);
                int ymin = Mathf.Clamp(Mathf.FloorToInt(Mathf.Min(ua.y, Mathf.Min(ub.y, uc.y)) * size), 0, size - 1);
                int ymax = Mathf.Clamp(Mathf.CeilToInt(Mathf.Max(ua.y, Mathf.Max(ub.y, uc.y)) * size), 0, size - 1);
                for (int y = ymin; y <= ymax; y++)
                for (int x = xmin; x <= xmax; x++)
                {
                    var offset = new Vector2((x + .5f) / size, (y + .5f) / size) - ua;
                    float s = Cross(offset, ac) / det, t = Cross(ab, offset) / det;
                    if (s < -.001f || t < -.001f || s+t > 1.001f) continue;
                    var local = verts[a] + (verts[b] - verts[a]) * s + (verts[c] - verts[a]) * t;
                    float nx = Mathf.InverseLerp(bounds.min.x, bounds.max.x, local.x);
                    float ny = Mathf.InverseLerp(bounds.min.y, bounds.max.y, local.y);
                    float amount = Patch(nx, ny, out var kind);
                    int index = y * size + x;
                    byte value = (byte)Mathf.RoundToInt(Mathf.Clamp01(amount) * 255);
                    if (value <= density[index]) continue;
                    density[index] = value;
                    kinds[index] = (byte)kind;
                }
            }
        }

        static float Cross(Vector2 a, Vector2 b) => a.x*b.y - a.y*b.x;

        static float Patch(float x, float y, out DirtKind kind)
        {
            // Distinct footprints survive low-resolution in-game grading: spread dust, dark oil streak, angular adhesive.
            float grain = Mathf.PerlinNoise(x * 61f + 11, y * 63f + 3);
            float dust = Feather(new Vector2((x - .295f) / .231f, (y - .608f) / .091f).magnitude, .48f)
                * (.72f + .20f * grain);
            float oil = Feather(new Vector2((x - .721f + (y - .493f) * 1.18f) / .172f, (y - .493f) / .094f).magnitude, .68f)
                * (.72f + .23f * Mathf.PerlinNoise(x * 27, y * 74));
            float glueX = Mathf.Abs(x - .709f + (y - .244f) * .15f) / .145f;
            float glueY = Mathf.Abs(y - .244f - (x - .709f) * .13f) / .077f;
            float glueShape = Mathf.Pow(glueX, 5) + Mathf.Pow(glueY, 5);
            float glue = Feather(glueShape, .57f) * (.66f + .22f * grain + .08f * Mathf.SmoothStep(.42f, .88f, Mathf.Max(glueX, glueY)));
            kind = DirtKind.Dust;
            if (oil > dust && oil >= glue) { kind = DirtKind.Oil; return oil; }
            if (glue > dust) { kind = DirtKind.Glue; return glue; }
            return dust;
        }

        static float Feather(float distance, float core) => 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(core, 1, distance));
    }
}
