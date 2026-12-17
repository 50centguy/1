using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace BorderRepair.RepairProps
{
    // A refit of the existing B1 parts computer, mounted behind its original keyboard.
    internal sealed class B1PartsDisplay : MonoBehaviour
    {
        readonly List<Material> finishes = new List<Material>();

        public Transform Fit(Transform bench, Transform oldGlass, Vector3 front)
        {
            var oldCenter = oldGlass.GetComponent<Renderer>().bounds.center;
            var right = Vector3.Cross(front, Vector3.up).normalized;
            var top = bench.Find("BV2_Top");
            float deskHeight = top ? top.GetComponent<Renderer>().bounds.max.y
                : oldCenter.y - .15f;
            foreach (var r in bench.GetComponentsInChildren<MeshRenderer>(true))
            {
                if ((r.name == "BV2_Crt" || r.name.StartsWith("BV2_Crt_")) && r.name != "BV2_Crt_Keyboard")
                {
                    r.enabled = false;
                    foreach (var collider in r.GetComponents<Collider>()) collider.enabled = false;
                }
            }
            var normal = (front - .37f * right).normalized;
            transform.SetPositionAndRotation(new Vector3(oldCenter.x, deskHeight, oldCenter.z) - right * .135f - front * .18f,
                Quaternion.LookRotation(-normal, Vector3.up));
            var graphite = Finish("Powder coat", new Color(.095f,.11f,.115f));
            var alloy = Finish("Edge rails", new Color(.23f,.25f,.25f));
            var rubber = Finish("Screen gasket", new Color(.028f,.036f,.032f));
            var glass = new Material(Shader.Find("Universal Render Pipeline/Unlit")) {name="Phosphor glass",color=new Color(.012f,.037f,.022f)};
            finishes.Add(glass);
            Box(transform,"Mount shoe",.08f,.009f,.04f,.09f,.018f,.085f,graphite);
            Box(transform,"Rear mast",.08f,.126f,.054f,.025f,.228f,.029f,alloy);
            Box(transform,"Hinge",.047f,.254f,.040f,.099f,.032f,.048f,graphite);
            var panel = new GameObject("Slim service terminal").transform;
            panel.SetParent(transform,false);
            panel.localPosition = new Vector3(0,.266f,0);
            panel.localRotation = Quaternion.Euler(-5,0,0);
            Box(panel,"Pressed casing",0,0,.006f,.324f,.201f,.032f,graphite);
            Box(panel,"Recessed bezel",0,0,-.012f,.310f,.184f,.008f,rubber);
            foreach (float side in new[]{-1f,1f})
                Box(panel,"Edge protector",side*.159f,0,-.006f,.007f,.150f,.022f,alloy);
            var face = Box(panel,"B1 parts terminal glass",0,.003f,-.017f,.291f,.160f,.003f,glass,true);
            var cable = gameObject.AddComponent<LineRenderer>();
            cable.useWorldSpace=false; cable.sharedMaterial=rubber; cable.widthMultiplier=.006f;
            cable.numCornerVertices=4; cable.numCapVertices=2;
            var points = new[]{new Vector3(.11f,.233f,.022f),new Vector3(.125f,.148f,.04f),
                new Vector3(.119f,.070f,.046f),new Vector3(.104f,.033f,.047f),new Vector3(.082f,.027f,.046f)};
            cable.positionCount=points.Length; cable.SetPositions(points);
            return face;
        }

        Material Finish(string label, Color tint)
        {
            var m=new Material(Shader.Find("Universal Render Pipeline/Lit")) {name=label,color=tint};
            m.SetFloat("_Smoothness",.24f);
            finishes.Add(m);
            return m;
        }

        static Transform Box(Transform parent,string label,float x,float y,float z,float w,float h,float d,Material material,bool pick=false)
        {
            var go=GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name=label; go.transform.SetParent(parent,false);
            go.transform.localPosition=new Vector3(x,y,z);
            go.transform.localScale=new Vector3(w,h,d);
            go.GetComponent<Renderer>().sharedMaterial=material;
            go.GetComponent<BoxCollider>().enabled=pick;
            return go.transform;
        }

        public static void Format(RectTransform surface, Text body)
        {
            var strip=new GameObject("Terminal status band",typeof(RectTransform),typeof(Image));
            var rect=(RectTransform)strip.transform;
            rect.SetParent(surface,false);
            rect.anchorMin=new Vector2(0,1);rect.anchorMax=Vector2.one;
            rect.offsetMin=new Vector2(11,-40);rect.offsetMax=new Vector2(-11,-12);
            var bar=strip.GetComponent<Image>();
            bar.color=new Color(.15f,.72f,.34f);bar.raycastTarget=false;
            var title=new GameObject("Terminal identifier",typeof(RectTransform),typeof(global::BorderRepair.LocalizedText));
            var t=(RectTransform)title.transform;t.SetParent(rect,false);
            t.anchorMin=Vector2.zero;t.anchorMax=Vector2.one;t.offsetMin=new Vector2(6,0);t.offsetMax=Vector2.zero;
            var label=title.GetComponent<Text>();
            label.font=body.font;label.fontSize=20;label.alignment=TextAnchor.MiddleLeft;
            label.color=new Color(.015f,.065f,.027f);label.raycastTarget=false;label.text="B1 / SERVICE     04     LOCAL";
            body.rectTransform.offsetMin=new Vector2(15,9);body.rectTransform.offsetMax=new Vector2(-12,-50);
            body.fontSize=26;body.lineSpacing=1.10f;body.color=new Color(.26f,.95f,.46f);
        }

        void OnDestroy()
        {
            if (!Application.isPlaying) return;
            foreach(var m in finishes) if(m) Destroy(m);
        }
    }
}

