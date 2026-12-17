using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace BorderRepair
{
    // Serialized labels may be referenced by other components in a scene. Keep those references
    // and their source text intact while rebuilding the rendered glyphs for the selected language.
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Text))]
    public sealed class SceneTextLocalization : BaseMeshEffect
    {
        readonly UIVertex[] quad = new UIVertex[4];
        Text label;
        TextGenerator translatedGlyphs;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Install()
        {
            SceneManager.sceneLoaded -= Bind;
            SceneManager.sceneLoaded += Bind;
        }

        static void Bind(Scene scene, LoadSceneMode mode)
        {
            foreach (var root in scene.GetRootGameObjects())
            foreach (var text in root.GetComponentsInChildren<Text>(true))
            {
                if (text.GetType() != typeof(Text) || text.GetComponentInParent<InputField>(true) ||
                    text.GetComponent<SceneTextLocalization>()) continue;
                text.gameObject.AddComponent<SceneTextLocalization>();
            }
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            label = (Text)graphic;
            GameLocalization.Changed += label.SetAllDirty;
        }

        protected override void OnDisable()
        {
            if (label) GameLocalization.Changed -= label.SetAllDirty;
            base.OnDisable();
        }

        public override void ModifyMesh(VertexHelper mesh)
        {
            if (!IsActive() || label == null || label.font == null || GameLocalization.Language == GameLanguage.Chinese) return;
            string translation = GameLocalization.Display(label.text);
            if (translation == label.text) return;
            translatedGlyphs ??= new TextGenerator();
            translatedGlyphs.Populate(translation, label.GetGenerationSettings(label.rectTransform.rect.size));
            var vertices = translatedGlyphs.verts;
            mesh.Clear();
            if (vertices.Count == 0) return;
            float scale = 1f / label.pixelsPerUnit;
            Vector2 origin = (Vector2)vertices[0].position * scale;
            Vector3 offset = label.PixelAdjustPoint(origin) - origin;
            for (int i = 0; i + 3 < vertices.Count; i += 4)
            {
                for (int j = 0; j < 4; j++)
                {
                    quad[j] = vertices[i + j];
                    quad[j].position = quad[j].position * scale + offset;
                }
                mesh.AddUIVertexQuad(quad);
            }
        }
    }
}
