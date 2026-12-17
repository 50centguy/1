using UnityEngine;
using UnityEngine.UI;

namespace BorderRepair.RepairProps
{
    // Sits on a label of a fixed-height HUD widget (button, row, chip, section tab) and lets the widget grow when the words,
    // in whichever language is on, need more than one line at the widget's width. A single line keeps the authored height.
    [DisallowMultipleComponent]
    public sealed class HudFitBox : MonoBehaviour
    {
        Text text;
        LayoutElement box;
        HudFitFloor floor;
        HorizontalLayoutGroup row;
        string shown;
        float width = -1, need;
        int size;

        void Start()
        {
            text = GetComponent<Text>();
            // In a layout group the label is its own box; stretched over a button or chip, that is the box.
            var parent = transform.parent;
            box = parent != null && parent.GetComponent<LayoutGroup>() == null ? parent.GetComponent<LayoutElement>() : GetComponent<LayoutElement>();
            if (text == null || box == null) { enabled = false; return; }
            floor = box.GetComponent<HudFitFloor>();
            if (floor == null) { floor = box.gameObject.AddComponent<HudFitFloor>(); floor.Height = Mathf.Max(box.minHeight, box.preferredHeight); }
            row = box.transform.parent != null ? box.transform.parent.GetComponent<HorizontalLayoutGroup>() : null;
        }

        void LateUpdate()
        {
            string now = text is global::BorderRepair.LocalizedText localized ? localized.DisplayText : text.text;
            float wide = text.rectTransform.rect.width;
            if (wide < 2 || now == shown && Mathf.Abs(wide - width) < .5f && size == text.fontSize) return;
            shown = now; width = wide; size = text.fontSize;
            float tall = text.preferredHeight;
            bool lines = text.horizontalOverflow == HorizontalWrapMode.Wrap && text.cachedTextGeneratorForLayout.lineCount > 1;
            float inset = box.gameObject != gameObject ? Mathf.Max(0, -text.rectTransform.sizeDelta.y) : 0;   // stretched label: its margins
            need = lines ? Mathf.Ceil(tall + inset) : 0;
            Apply();
        }

        void OnDisable()
        {
            need = 0; width = -1;
        }

        void Apply()
        {
            float most = floor.Height;
            foreach (var other in box.GetComponentsInChildren<HudFitBox>()) if (other.box == box) most = Mathf.Max(most, other.need);
            if (Mathf.Abs(box.preferredHeight - most) < .5f) return;
            box.minHeight = box.preferredHeight = most;
            floor.Grown = most > floor.Height;
            if (row == null) return;
            // The neighbours in the row stand as tall.
            bool any = false;
            foreach (Transform child in row.transform) { var f = child.GetComponent<HudFitFloor>(); any |= f != null && f.Grown; }
            if (!floor.RowKnown) { floor.RowKnown = true; floor.RowExpands = row.childForceExpandHeight; }
            row.childForceExpandHeight = any || floor.RowExpands;
        }
    }
}
