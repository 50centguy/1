using System;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BorderRepair.RepairProps
{
    internal static class Berth04StreetRails
    {
        public static void Apply(Scene district)
        {
            foreach (var root in district.GetRootGameObjects())
            {
                if (root.name != "District - moved to meet the clinic door") continue;

                Transform kerb = null, works = null;
                foreach (Transform group in root.transform)
                {
                    if (group.name.StartsWith("Japan kit -", StringComparison.Ordinal))
                        kerb = group.Find("Bollards and kerb rails");
                    if (group.name.StartsWith("Kit trial -", StringComparison.Ordinal))
                        works = group.Find("East end - works");
                }
                if (!kerb) return;

                MeshCollider standard = null;
                bool westHasColliders = true;
                foreach (Transform part in kerb)
                {
                    if (part.name == "SmallBlockade 1 (kit)")
                        part.gameObject.SetActive(false); // Includes the snow cap and the metal roadblock's collider.
                    if (part.name != "Fence2 (kit)") continue;
                    var panel = part.GetComponent<MeshCollider>();
                    if (part.gameObject.activeInHierarchy && panel && panel.sharedMesh)
                    {
                        panel.enabled = true;
                        standard = panel;
                    }
                    else westHasColliders = false;
                }

                root.transform.Find("08 Exterior pass - wayfinding, life, snow and light/Street - things on the street/Bollards")?.gameObject.SetActive(false);
                if (!standard) return;
                if (westHasColliders)
                    root.transform.Find("09 Interior pass - B1 clinic/Street entrance - canopy, sign, rails, kerb/Kerb - concrete barriers")?.gameObject.SetActive(false);
                if (works) MatchWorkZoneRails(works, standard);
            }
        }

        static void MatchWorkZoneRails(Transform works, MeshCollider standard)
        {
            // The renderer may share a static batch in a player build. The collider retains the original panel mesh.
            var mesh = standard.sharedMesh;
            var appearance = standard.GetComponent<MeshRenderer>();
            if (!appearance || mesh.bounds.size.x <= 0) return;
            int originalCount = works.childCount;
            for (int i = 0; i < originalCount; ++i)
            {
                var old = works.GetChild(i);
                if (old.name != "MetalRail (kit)" || !old.gameObject.activeSelf) continue;
                var oldRenderer = old.GetComponent<MeshRenderer>();
                if (!oldRenderer) continue;
                var span = oldRenderer.bounds;

                var panel = new GameObject("Work zone kerb rail", typeof(MeshFilter), typeof(MeshRenderer), typeof(MeshCollider));
                panel.layer = old.gameObject.layer;
                var rail = panel.transform;
                // Match the width, foot and centreline of this span, keeping the original ends and passages.
                var size = standard.transform.lossyScale;
                size.x = span.size.x / mesh.bounds.size.x;
                rail.localScale = size;
                var baseCentre = mesh.bounds.center;
                baseCentre.y = mesh.bounds.min.y;
                rail.position = new Vector3(span.center.x, span.min.y, span.center.z) - Vector3.Scale(baseCentre, size);
                rail.SetParent(works, true);
                panel.GetComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = panel.GetComponent<MeshRenderer>();
                renderer.sharedMaterials = appearance.sharedMaterials;
                renderer.shadowCastingMode = appearance.shadowCastingMode;
                renderer.receiveShadows = appearance.receiveShadows;
                var collider = panel.GetComponent<MeshCollider>();
                collider.sharedMesh = mesh;
                collider.sharedMaterial = standard.sharedMaterial;
                old.gameObject.SetActive(false);
            }
        }
    }
}
