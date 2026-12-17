using System.Linq;
using BorderRepair.TwoNight;
using UnityEngine;
using UnityEngine.UI;

namespace BorderRepair.RepairProps
{
    internal sealed partial class B1BenchOptics
    {
        UnifiedClinicDirector clinic;
        RepairPropStationBridge owner;
        RepairPropFlow observed;
        GameObject boundItem;
        Text digits;
        string heldReading = "----";
        string alternatingValue, firstValue, secondValue;

        static Transform FindMarker(Transform model, string name) => model == null ? null :
            model.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == name);

        static Transform Mount(Transform panel, Transform model, string name, Vector3 fallback)
        {
            var mount = Node(panel, name + " mount", fallback);
            var marker = FindMarker(model, name);
            if (marker != null) mount.SetPositionAndRotation(marker.position, marker.rotation);
            return mount;
        }

        // Fit the complete exported hierarchy, including nested FBX transforms and non-readable meshes.
        // Work in the tool's local frame so the B1 bench's world rotation never changes the fit.
        static Transform FitExport(Transform parent, string key, Vector3 envelope, out Bounds bounds)
        {
            bounds = default;
            var asset = Resources.Load<GameObject>("WorkbenchV4/" + key);
            if (asset == null) return null;
            var holder = Node(parent, "V4 " + key, Vector3.zero);
            var model = Instantiate(asset, holder, false);
            bool found = false;
            foreach (var r in model.GetComponentsInChildren<MeshRenderer>())
            {
                var filter = r.GetComponent<MeshFilter>();
                if (!r.enabled || filter == null || filter.sharedMesh == null) continue;
                var mesh = filter.sharedMesh.bounds;
                var toParent = parent.worldToLocalMatrix * r.localToWorldMatrix;
                for (int i = 0; i < 8; i++)
                {
                    var sign = new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1);
                    var point = toParent.MultiplyPoint3x4(mesh.center + Vector3.Scale(sign, mesh.extents));
                    if (!found) { bounds = new Bounds(point, Vector3.zero); found = true; }
                    else bounds.Encapsulate(point);
                }
                // The normal bench installer adds a picking mesh to unmarked geometry. These meshes are visual only.
                if (r.GetComponent<Collider>() == null) r.gameObject.AddComponent<BoxCollider>().enabled = false;
            }
            foreach (var c in model.GetComponentsInChildren<Collider>(true)) c.enabled = false;
            var size = bounds.size;
            if (!found || size.x <= 0 || size.y <= 0 || size.z <= 0)
            {
                Debug.LogWarning("[B1 optics] No usable 3D housing in WorkbenchV4/" + key, asset);
                holder.gameObject.SetActive(false);
                if (Application.isPlaying) Destroy(holder.gameObject);
                else DestroyImmediate(holder.gameObject);
                return null;
            }
            float scale = Mathf.Min(envelope.x / size.x, Mathf.Min(envelope.y / size.y, envelope.z / size.z));
            holder.localScale = Vector3.one * scale;
            holder.localPosition = -new Vector3(bounds.center.x, bounds.min.y, bounds.center.z) * scale;
            bounds = new Bounds(Vector3.up * size.y * scale * .5f, size * scale);
            return holder;
        }

        void BuildReadout(Transform socket, float width)
        {
            float height = width * .36f;
            var glass = Finish("Dark LCD glass", new Color(.04f, .075f, .025f));
            Box(socket, "Display glass", Vector3.zero, new Vector3(width, height, .002f), glass);
            var screen = new GameObject("Meter LCD", typeof(RectTransform), typeof(Canvas), typeof(global::BorderRepair.LocalizedText));
            var rect = (RectTransform)screen.transform;
            rect.SetParent(socket, false);
            rect.localPosition = Vector3.back * .0014f;
            rect.localScale = Vector3.one * (width / 256f);
            rect.sizeDelta = new Vector2(256, 92);
            screen.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            digits = screen.GetComponent<Text>();
            digits.font = RepairPropCyberStyle.Mono != null ? RepairPropCyberStyle.Mono : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            digits.alignment = TextAnchor.MiddleCenter;
            digits.fontSize = 66;
            digits.resizeTextForBestFit = true;
            digits.resizeTextMinSize = 30;
            digits.resizeTextMaxSize = 66;
            digits.color = new Color(.68f, 1, .25f);
            digits.raycastTarget = false;
            digits.text = heldReading;
        }

        void BuildLens(Transform head, float radius)
        {
            var shader = Resources.Load<Shader>("B1LoupeGlass");
            if (shader == null) return;
            var glass = new Material(shader) { name = "B1 optical glass" };
            finishes.Add(glass);
            Shape(head, "Optical glass", PrimitiveType.Quad, Vector3.zero, new Vector3(radius * 2, radius * 2, 1), glass, false);
        }

        void LateUpdate()
        {
            if (digits == null) return;
            if (clinic == null) clinic = gameObject.scene.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<UnifiedClinicDirector>()).FirstOrDefault();
            var item = clinic != null && clinic.InspectionOnBench ? clinic.Station?.Inspector?.CurrentItem : null;
            if (!ReferenceEquals(boundItem, item))
            {
                if (observed != null) observed.Changed -= ReadCommitted;
                boundItem = item;
                owner = item != null ? item.GetComponent<RepairPropStationBridge>() : null;
                observed = owner != null ? owner.Flow : null;
                heldReading = "----";
                if (observed != null) { observed.Changed += ReadCommitted; ReadCommitted(); }
            }
            string value = heldReading;
            var gesture = owner != null ? owner.Gesture : null;
            var action = gesture != null ? gesture.Current : null;
            if (action != null && action.kind == PropCommandKind.Measure)
            {
                var probe = observed.Definition.FindProbe(action.probeId);
                value = "----";
                if (probe != null && gesture.Logic?.Contact == true)
                    value = gesture.Logic.Progress < .6f ? "..." :
                        (observed.ProbeReadsAbnormal(probe) ? probe.abnormalDisplay : probe.normalDisplay);
            }
            // An intermittent terminal alternates its two authored readings while the probes touch.
            if (string.IsNullOrEmpty(value)) value = "----";
            if (value != alternatingValue)
            {
                alternatingValue = value;
                int split = value.IndexOf('|');
                firstValue = split < 0 ? value : value.Substring(0, split);
                secondValue = split < 0 ? value : value.Substring(split + 1);
            }
            value = (Mathf.FloorToInt(Time.unscaledTime * 4) & 1) == 0 ? firstValue : secondValue;
            if (digits.text != value) digits.text = value;
        }

        void ReadCommitted()
        {
            var history = observed.History;
            if (history.Count == 0) return;
            var command = observed.Definition.FindCommand(history[history.Count - 1]);
            if (command?.kind == PropCommandKind.Measure)
            {
                var probe = observed.Definition.FindProbe(command.probeId);
                if (probe != null) heldReading = observed.Reading(probe) == 2 ? probe.abnormalDisplay : probe.normalDisplay;
            }
            else if (command?.kind == PropCommandKind.Test)
                heldReading = observed.LastTestPassed ? "PASS" : "FAIL";
        }
    }
}
