using System;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BorderRepair.RepairProps
{
    internal static class Berth04StreetDressing
    {
        public static void Apply(Scene district)
        {
            foreach (var root in district.GetRootGameObjects())
            {
                if (root.name != "District - moved to meet the clinic door") continue;

                HideParts(root.transform.Find("05 Street exterior study"),
                    "Wayfinding post", "Stairhead B1 sign", "B1", "REPAIR");
                HideParts(root.transform.Find("04 Winter street and basement stairhead"),
                    "Charger cabinet", "Meter glass", "Meter conduit");

                var wall = root.transform.Find("Street side (generated)/Clinic side - things against the wall");
                if (wall) ClearClinicWall(wall);

                foreach (Transform group in root.transform)
                {
                    if (group.name.StartsWith("Lane detail -", StringComparison.Ordinal))
                        group.Find("Banners/Banner_Moving_03 (kit)")?.gameObject.SetActive(false);
                    if (group.name.StartsWith("Japan kit -", StringComparison.Ordinal))
                    {
                        var bags = group.Find("Bins, bags and boxes");
                        if (!bags) continue;
                        bags.Find("TrashBag2 (kit)")?.gameObject.SetActive(false);
                        bags.Find("TrashBag3 (kit)")?.gameObject.SetActive(false);
                    }
                }
            }
        }

        // Both props were authored as separate siblings, including the lettering and screen.
        static void HideParts(Transform group, params string[] names)
        {
            if (!group) return;
            foreach (var name in names)
                group.Find(name)?.gameObject.SetActive(false);
        }

        static void ClearClinicWall(Transform wall)
        {
            // The three bins were built from loose sibling meshes. Keep the middle bin and its wheels.
            const float middleBinX = 11.75f;
            foreach (Transform part in wall)
            {
                switch (part.name)
                {
                    case "Wheelie bin":
                    case "Wheelie bin lid":
                    case "Snow on the lid":
                    case "Wheel":
                        if (Mathf.Abs(part.localPosition.x - middleBinX) > .375f)
                            part.gameObject.SetActive(false);
                        break;
                    case "Snow drift along the bins":
                    case "Pallet, leaning":
                    case "Snow drift at the pallet":
                        part.gameObject.SetActive(false);
                        break;
                }
            }
        }
    }
}
