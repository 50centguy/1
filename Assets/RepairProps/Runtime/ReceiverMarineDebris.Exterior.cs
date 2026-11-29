using System.Collections.Generic;
using BorderRepair.Cleaning;
using UnityEngine;
using UnityEngine.Rendering;

namespace BorderRepair.RepairProps
{
    public sealed partial class ReceiverMarineDebris
    {
        Transform exterior, mountedCover;

        void BuildExterior(CleanableSurface cover)
        {
            mountedCover = cover.Target.transform;
            var skin = ExteriorSkin(cover.CleaningMesh);
            assets.Add(skin);
            exterior = new GameObject("RX_OuterCoverPatina").transform;
            exterior.SetParent(mountedCover, false);
            exterior.gameObject.layer = mountedCover.gameObject.layer;

            var patina = Material("Weathered saltwater line", Color.white, .13f);
            patina.SetTexture("_BaseMap", Resources.Load<Texture2D>("ReceiverOuterWaterline"));
            patina.SetFloat("_Surface", 1);
            patina.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            patina.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            patina.SetFloat("_ZWrite", 0);
            patina.SetOverrideTag("RenderType", "Transparent");
            patina.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            // Draw under the removable dust, grease and glue overlays.
            patina.renderQueue = (int)RenderQueue.Transparent - 10;
            var stain = Render("RX_ExteriorWaterline", exterior, skin, patina);
            stain.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            BuildBarnacles(skin);
        }

        // Work in cover space, on the exposed -Z faces only. The UVs stay attached as the cover flips.
        Mesh ExteriorSkin(Mesh cover)
        {
            var vertices = cover.vertices;
            var triangles = cover.triangles;
            var bounds = cover.bounds;
            var uvs = new Vector2[vertices.Length];
            for (int i = 0; i < vertices.Length; i++)
            {
                Vector3 v = vertices[i];
                uvs[i] = new Vector2((v.x - bounds.min.x) / bounds.size.x, (v.y - bounds.min.y) / bounds.size.y);
                vertices[i].z -= .00012f;
            }
            var outside = new List<int>();
            for (int i = 0; i < triangles.Length; i += 3)
            {
                int a = triangles[i], b = triangles[i+1], c = triangles[i+2];
                var normal = Vector3.Cross(vertices[b] - vertices[a], vertices[c] - vertices[a]).normalized;
                if (normal.z > -.65f || (vertices[a].z + vertices[b].z + vertices[c].z) / 3f > bounds.center.z) continue;
                outside.Add(a);
                outside.Add(b);
                outside.Add(c);
            }
            var mesh = new Mesh { name = "Rear cover outside", vertices = vertices, uv = uvs };
            mesh.SetTriangles(outside, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        // Choose the outermost hit at this point. This also works while the parked collider is disabled.
        static bool ExteriorPoint(Mesh skin, Vector2 uv, out Vector3 point)
        {
            point = default;
            var bounds = skin.bounds;
            Vector2 xy = new Vector2(Mathf.Lerp(bounds.min.x, bounds.max.x, uv.x), Mathf.Lerp(bounds.min.y, bounds.max.y, uv.y));
            var vertices = skin.vertices;
            var triangles = skin.triangles;
            float lowest = float.PositiveInfinity;
            for (int i = 0; i < triangles.Length; i += 3)
            {
                Vector3 a = vertices[triangles[i]], u = vertices[triangles[i+1]]-a, v = vertices[triangles[i+2]]-a;
                float det = u.x*v.y - u.y*v.x;
                if (Mathf.Abs(det) < 1e-12f) continue;
                float s = ((xy.x-a.x)*v.y - (xy.y-a.y)*v.x)/det;
                float t = (u.x*(xy.y-a.y) - u.y*(xy.x-a.x))/det;
                if (s >= 0 && t >= 0 && s+t <= 1f) lowest = Mathf.Min(lowest, a.z + s*u.z + t*v.z);
            }
            if (float.IsPositiveInfinity(lowest)) return false;
            point = new Vector3(xy.x, xy.y, lowest);
            return true;
        }
    }
}
