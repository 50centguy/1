using UnityEngine.UI;

namespace BorderRepair
{
    // The Text generator and font atlas keep the translated value. Game systems reading
    // Text.text (including HUD mirrors) continue to receive the author's original string.
    public sealed class LocalizedText : Text
    {
        string source;
        bool generating;
        public string DisplayText => base.text;

        public override string text
        {
            get => generating ? base.text : source ?? base.text;
            set
            {
                value ??= string.Empty;
                if (source == value) return;
                source = value;
                RefreshTranslation();
            }
        }

        protected override void OnEnable()
        {
            source ??= base.text;
            base.OnEnable();
            GameLocalization.Changed += RefreshTranslation;
            RefreshTranslation();
        }

        protected override void OnDisable()
        {
            GameLocalization.Changed -= RefreshTranslation;
            base.OnDisable();
        }

        void RefreshTranslation()
        {
            string translation = GameLocalization.Display(source);
            if (font && font.dynamic && !string.IsNullOrEmpty(translation))
                font.RequestCharactersInTexture(translation, fontSize, fontStyle);
            base.text = translation;
            SetAllDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vertices)
        {
            generating = true;
            try { base.OnPopulateMesh(vertices); }
            finally { generating = false; }
        }
    }
}
