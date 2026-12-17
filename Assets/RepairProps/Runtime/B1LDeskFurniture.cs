using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace BorderRepair.RepairProps
{
    internal static class B1LDeskFurniture
    {
        internal const string Resource = "B1Desk/B1_RX_LDesk";
        internal const string BodyName = "右转 L 型维修桌";
        const string LegacyFurniture = "旧桌身（隐藏）";
        // Coordinates of the bottom centre relative to the existing service-surface control.
        static readonly Vector3 FootprintOrigin = new(.55f, -.88f, -.50f);
        static readonly HashSet<string> OriginalBody = new(StringComparer.Ordinal)
        {
            "BV2_Frame", "BV2_Feet", "BV2_Pedestal", "BV2_Cabinet", "BV2_CabinetContents",
            "BV2_CabinetDoor", "BV2_HazardTape"
        };

        internal static bool HasBody(Transform surface) => surface && surface.Find(BodyName);

        // The support and approach guides belong to the furniture even when the artist moves just the body.
        internal static bool AttachSurfaceGuides(Transform surface)
        {
            var body = surface.Find(BodyName);
            bool changed = false;
            foreach (string name in new[] { "BV2_Top", "BV2_TopLip", "Ref_BenchTopOrigin" })
            {
                var guide = surface.Find(name);
                if (!guide) continue;
                guide.SetParent(body, true);
                changed = true;
            }
            return changed;
        }

        internal static bool Install(Transform bench, Transform corner, bool editing)
        {
            var surface = bench.Find(B1WorkshopAuthoring.SurfaceName);
            if (HasBody(surface)) return false;
            var prefab = Resources.Load<GameObject>(Resource);
            if (!prefab) return false;

            var body = UnityEngine.Object.Instantiate(prefab, surface, false).transform;
            body.name = BodyName;
            body.localPosition = FootprintOrigin;
            body.localRotation = Quaternion.identity;
            body.localScale = Vector3.one;
            var old = new GameObject(LegacyFurniture).transform;
            old.SetParent(corner.parent, false);
            old.gameObject.SetActive(false);

            var legacy = bench.GetComponentsInChildren<Transform>(true)
                .Where(t => OriginalBody.Contains(t.name) || t.name.StartsWith("BV2_Drawer_", StringComparison.Ordinal))
                .ToHashSet();
            foreach (var part in legacy.Where(t => !legacy.Contains(t.parent))) part.SetParent(old, true);

            var paint = corner.Find(B1CornerWorkshop.PaintStationName);
            foreach (var part in corner.Cast<Transform>().Concat(paint.Cast<Transform>()).ToArray())
                if (part.name == "B1 Long Worktop Extension" || part.name == "Long apron" ||
                    part.name == "B1 Rear Worktop" || part.name == "Return apron" || part.name == "B1 Corner Drawer Pedestal" ||
                    part.name.StartsWith("Pedestal drawer ", StringComparison.Ordinal) || part.name.StartsWith("End frame ", StringComparison.Ordinal))
                    part.SetParent(old, true);

            // The clinic's surface-height query and approach direction both still refer to these guides.
            var support = surface.Find("BV2_Top");
            support.GetComponent<MeshRenderer>().enabled = false;
            var lip = surface.Find("BV2_TopLip");
            lip.GetComponent<MeshRenderer>().enabled = false;
            foreach (var c in lip.GetComponents<Collider>()) c.enabled = false;

            if (!editing)
            {
                // In model space the front is -Z. Separate solids leave the chair space and opening clear.
                BoxInDeskFrame(support, body, new Vector3(-.35f,.88f,.5f), new Vector3(2.30f,.04f,.80f));
                BoxInDeskFrame(body, body, new Vector3(1.15f,.88f,0), new Vector3(.70f,.04f,1.80f));
                // The drawer bank and the service door are accessible from the operator side.
                foreach (float x in new[] {-1.4745f,-.9095f})
                    BoxInDeskFrame(body,body,new Vector3(x,.4685f,.5035f),new Vector3(.017f,.783f,.763f));
                BoxInDeskFrame(body,body,new Vector3(-1.19f,.46f,.874f),new Vector3(.57f,.78f,.020f));
                BoxInDeskFrame(body,body,new Vector3(-.05f,.50f,.866f),new Vector3(1.70f,.70f,.038f));
                BoxInDeskFrame(body,body,new Vector3(1.471f,.465f,0),new Vector3(.014f,.79f,1.764f));
                BoxInDeskFrame(body,body,new Vector3(.831f,.477f,.368f),new Vector3(.014f,.766f,.994f));
                BoxInDeskFrame(body,body,new Vector3(.831f,.477f,-.845f),new Vector3(.014f,.766f,.076f));
                BoxInDeskFrame(body,body,new Vector3(1.15f,.46f,-.445f),new Vector3(.63f,.80f,.016f));
                foreach (float height in new[] {.0835f,.4555f})
                    BoxInDeskFrame(body,body,new Vector3(1.15f,height,-.66f),new Vector3(.63f,.023f,.44f));
            }

            var parts = body.GetComponentsInChildren<Transform>(true);
            for (int i = 1; i <= 4; i++)
            {
                var drawer = parts.Single(t => t.name == "Drawer0" + i);
                drawer.name = "BV2_Drawer_" + i;
                drawer.gameObject.AddComponent<RepairBenchProp>().Configure(RepairBenchPropKind.Drawer, "零件抽屉 " + i, travel:.23f);
            }
            var door = parts.Single(t => t.name == "ServiceDoor");
            door.name = "BV2_CabinetDoor";
            door.gameObject.AddComponent<RepairBenchProp>().Configure(RepairBenchPropKind.Door, "侧柜检修门", angle:85f);
            AttachSurfaceGuides(surface);
            return true;
        }

        // Run once when the existing editable workshop is upgraded. Preserve later hand-authored poses.
        internal static void SeatInRoom(Transform bench, Transform corner)
        {
            var surface = bench.Find(B1WorkshopAuthoring.SurfaceName);
            var datum = bench.TransformPoint(new Vector3(0, .55f, .86f));
            var upright = Quaternion.LookRotation(Vector3.ProjectOnPlane(bench.up, Vector3.up),Vector3.up);
            var commissioningPose = datum + upright * new Vector3(.055f,.043f,-.045f);
            if (Vector3.Distance(surface.position, commissioningPose) < .003f ||
                Vector3.Distance(surface.position, datum + Vector3.up * .02f) < .003f)
                surface.SetPositionAndRotation(datum, upright);
            else
                surface.position += Vector3.up * (datum.y - surface.position.y);

            var paint = corner.Find(B1CornerWorkshop.PaintStationName);
            var commissioningPaint = corner.TransformPoint(new Vector3(-.555f,1.10f,2.235f));
            if (Vector3.Distance(paint.position, commissioningPaint) < .003f &&
                Quaternion.Angle(paint.rotation, corner.rotation * Quaternion.Euler(0,8,0)) < .1f)
                paint.SetPositionAndRotation(corner.TransformPoint(new Vector3(-.60f,1.10f,2.26f)),corner.rotation);
            paint.position += Vector3.down * .020f;
        }

        static void BoxInDeskFrame(Transform owner, Transform desk, Vector3 center, Vector3 size)
        {
            var collider = owner.gameObject.AddComponent<BoxCollider>();
            collider.center = owner.InverseTransformPoint(desk.TransformPoint(center));
            var m = owner.worldToLocalMatrix * desk.localToWorldMatrix;
            var x = m.MultiplyVector(Vector3.right * size.x);
            var y = m.MultiplyVector(Vector3.up * size.y);
            var z = m.MultiplyVector(Vector3.forward * size.z);
            collider.size = new Vector3(Mathf.Abs(x.x)+Mathf.Abs(y.x)+Mathf.Abs(z.x),
                Mathf.Abs(x.y)+Mathf.Abs(y.y)+Mathf.Abs(z.y), Mathf.Abs(x.z)+Mathf.Abs(y.z)+Mathf.Abs(z.z));
        }
    }
}

