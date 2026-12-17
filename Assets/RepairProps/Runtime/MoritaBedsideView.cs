using UnityEngine;
using UnityEngine.UI;

namespace BorderRepair.RepairProps
{
    // The drill keeps its calibrated close-up. A second lens sees the same patient and the same light.
    internal sealed class MoritaBedsideView
    {
        readonly Camera camera;
        readonly RenderTexture target;
        readonly RawImage image;

        public MoritaBedsideView(Canvas canvas)
        {
            target = new RenderTexture(480,270,16) { name = "Morita bedside feed" };
            var lens = new GameObject("Bedside patient lens");
            lens.transform.SetParent(canvas.transform,false);
            camera = lens.AddComponent<Camera>();
            camera.enabled = false;
            camera.targetTexture = target;
            camera.nearClipPlane = .025f;
            camera.farClipPlane = 5;
            camera.fieldOfView = 50;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.04f,.055f,.055f);
            var obj = new GameObject("Bedside patient feed", typeof(RectTransform), typeof(RawImage));
            var rect = (RectTransform)obj.transform;
            rect.SetParent(canvas.transform,false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0,1);
            rect.anchoredPosition = new Vector2(18,-171);
            float width = Mathf.Min(312, ((RectTransform)canvas.transform).rect.width * .265f);
            rect.sizeDelta = new Vector2(width, width * 9 / 16);
            image = obj.GetComponent<RawImage>();
            image.texture = target;
            image.raycastTarget = false;
        }

        public bool Contains(Vector2 point) => image.enabled && RectTransformUtility.RectangleContainsScreenPoint(image.rectTransform, point);

        public void Show(bool visible, SurgeryPatientRuntime patient)
        {
            camera.enabled = image.enabled = visible && patient != null;
            if (!camera.enabled) return;
            // Across the free hand: keep his face, palm resting on the pad and near knee in one frame.
            var chair = SurgeryTableV2Runtime.Current.FittedChair.transform;
            var at = chair.TransformPoint(new Vector3(-.085f,1.00f,-.065f));
            var eye = at + chair.TransformDirection(new Vector3(-.49f,.86f,.19f));
            camera.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(at-eye, Vector3.up));
        }

        public void Dispose()
        {
            camera.enabled = false;
            camera.targetTexture = null;
            target.Release();
            Object.Destroy(target);
        }
    }
}
