using UnityEngine;

namespace BorderRepair.TwoNight
{
    public enum ClinicTradeAction { Receive, Deliver, Console }

    // Attach to the art anchor, so both its proxy and item colliders resolve to this zone.
    public class ClinicTradeZone : MonoBehaviour
    {
        [SerializeField] UnifiedClinicDirector clinic;
        [SerializeField] ClinicTradeAction action;
        [SerializeField] TextMesh caption;
        string sourceLabel;

        void OnEnable()
        {
            GameLocalization.Changed += RefreshLabel;
            if (caption != null && sourceLabel == null) sourceLabel = caption.text;
            RefreshLabel();
        }

        void OnDisable() => GameLocalization.Changed -= RefreshLabel;

        void RefreshLabel()
        {
            if (caption != null && sourceLabel != null) caption.text = GameLocalization.Display(sourceLabel);
        }

        public ClinicTradeAction Action => action;
        public void Configure(UnifiedClinicDirector owner, ClinicTradeAction command) { clinic = owner; action = command; }
        public bool Activate() => clinic != null && clinic.Interact(action);
        public void ConfigureLabel(TextMesh label)
        {
            caption = label;
            sourceLabel = label != null ? label.text : null;
            RefreshLabel();
        }
        public void ShowLabel(bool on) { if (caption == null) caption = GetComponentInChildren<TextMesh>(true); if (caption != null) caption.gameObject.SetActive(on); }
        public void SetLabel(string text) { if (caption == null) caption = GetComponentInChildren<TextMesh>(); sourceLabel = text; RefreshLabel(); }
        void LateUpdate()
        {
            var camera = Camera.main;
            if (caption != null && camera != null)
                caption.transform.rotation = Quaternion.LookRotation(caption.transform.position - camera.transform.position, camera.transform.up);
        }
    }
}
