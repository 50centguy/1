using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace BorderRepair.RepairProps
{
    // The night-shift L desk as approved in concept 16: an intake crate of radios waiting for repair, the soldering
    // corner behind the mat, instrument cases and an opened carton on the upper shelf, parts bins under the shelf and
    // a paint-mixing corner. Everything is low-poly dressing built from blocks or reused bench meshes; nothing here can
    // be picked, and the mat front row stays clear for the hand tools. Positions use the "B1 desk accessories" frame:
    // metres from the mat centre, +Z towards the pegboard, Y = 0 on the mat.
    public sealed partial class B1CornerWorkshop
    {
        void DressConcept16()
        {
            var kit = workshop.Find("B1 desk accessories/Night shift shelf and desk dressing");
            if (!kit) return;
            var root = Node(kit, "Concept 16 dressing", Vector3.zero);

            var manila = Tint(liner, "Manila tag", new Color(.70f,.63f,.47f), 0f, .12f);
            var foil = Tint(steel, "Shielding bag foil", new Color(.36f,.38f,.40f), .75f, .62f);
            var cotton = Tint(liner, "Cotton tips", new Color(.86f,.85f,.80f), 0f, .05f);
            var clear = Tint(liner, "Clear plastic", new Color(.82f,.86f,.86f,.30f), 0f, .80f);
            SeeThrough(clear);
            LeftDeskEnd(root, clear, cotton, foil, manila);
            PartsOrganiser(root, clear);

            foreach (var mesh in root.GetComponentsInChildren<MeshFilter>(true))
                if (!mesh.GetComponent<Collider>()) mesh.gameObject.AddComponent<BoxCollider>().enabled = false;
        }

        void LeftDeskEnd(Transform root, Material clear, Material cotton, Material foil, Material tag)
        {
            var jar = Node(root, "Cotton swab jar", new Vector3(-1.035f,0,.415f));
            Disc(jar,"Jar",new Vector3(0,.042f,0),.028f,.084f,clear);
            Disc(jar,"Jar base",new Vector3(0,.002f,0),.028f,.004f,graphite);
            for (int i = 0; i < 9; i++)
            {
                float a = i * 2.4f, r = .006f + .012f * (i % 3) / 2f;
                var stick = Node(jar,"Swab",new Vector3(r*Mathf.Cos(a),.004f,r*Mathf.Sin(a)));
                stick.localRotation = Quaternion.Euler(Mathf.Sin(a)*9,0,-Mathf.Cos(a)*9);
                Box(stick,"Swab stick",0,.050f+.004f*(i%2),0,.003f,.100f,.003f,cotton);
                Box(stick,"Swab tip",0,.102f+.008f*(i%2),0,.007f,.013f,.007f,cotton);
            }
            Reuse(root,"Pen cup",new Vector3(-1.03f,0,.255f),-20,.92f,"BV2_Mug");

            // A shielding bag of new parts dropped at the front, clear of the tool row.
            var bag = Node(root,"Shielding bag of parts",new Vector3(-.80f,0,-.14f));
            bag.localRotation = Quaternion.Euler(0,18,0);
            Box(bag,"Bag body",0,.003f,0,.145f,.006f,.195f,foil);
            Box(bag,"Bag lump",.01f,.0065f,-.02f,.07f,.004f,.08f,foil);
            Box(bag,"Zip seal",0,.0035f,.092f,.145f,.0065f,.010f,steel);
            Box(bag,"Bag label",-.035f,.0063f,.03f,.045f,.0004f,.035f,tag);
        }

        // Replaces the black divided tray, which read as a keyboard from the corner.
        void PartsOrganiser(Transform root, Material clear)
        {
            var box = Node(root,"Clear parts organiser",new Vector3(.655f,0,.125f));
            box.localRotation = Quaternion.Euler(0,-5,0);
            const float w = .20f, d = .13f, h = .034f;
            Box(box,"Organiser base",0,.003f,0,w,.006f,d,traySteel);
            foreach (float s in new[]{-1f,1f})
            {
                Box(box,"Organiser wall",0,h*.5f,s*(d*.5f-.0015f),w,h,.003f,clear);
                Box(box,"Organiser wall",s*(w*.5f-.0015f),h*.5f,0,.003f,h,d-.006f,clear);
            }
            foreach (float x in new[]{-.05f,0f,.05f})
                Box(box,"Divider",x,h*.45f,0,.002f,h*.8f,d-.006f,clear);
            Box(box,"Divider",0,h*.45f,0,w-.006f,h*.8f,.002f,clear);
            var stock = new[]{ new Color(.55f,.33f,.18f), new Color(.60f,.50f,.25f), new Color(.15f,.15f,.15f), new Color(.46f,.17f,.13f),
                new Color(.74f,.73f,.69f), new Color(.24f,.36f,.27f), new Color(.40f,.40f,.42f), new Color(.55f,.33f,.18f) };
            for (int i = 0; i < 8; i++)
            {
                var m = Tint(liner,"Small parts "+i,stock[i],i==2||i==6 ? .5f : .2f,.35f);
                Box(box,"Small parts",-.075f+.05f*(i%4),.008f+.002f*(i%3),(i<4 ? -1 : 1)*.032f,.036f,.006f+.002f*(i%2),.042f,m);
            }
            var lid = Node(box,"Lid hinge",new Vector3(0,h,d*.5f));
            lid.localRotation = Quaternion.Euler(-104,0,0);
            Box(lid,"Clear lid",0,.0015f,d*.5f,w,.003f,d,clear);
        }

        Material Tint(Material from, string name, Color color, float metallic, float smooth, bool keepTexture = false)
        {
            var m = new Material(from) { name = "B1 " + name, color = color };
            if (!keepTexture) m.mainTexture = null;
            m.SetFloat("_Metallic", metallic);
            m.SetFloat("_Smoothness", smooth);
            owned.Add(m);
            return m;
        }

        static void SeeThrough(Material m)
        {
            m.SetFloat("_Surface", 1);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            m.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.SetOverrideTag("RenderType", "Transparent");
            m.renderQueue = (int)RenderQueue.Transparent;
        }

        // Copies retired bench meshes with their relative poses and seats the group's lowest vertex at the foot.
        Transform Reuse(Transform parent, string name, Vector3 foot, float yaw, float scale, params string[] meshNames)
        {
            var retired = transform.Find("Retired B1 desk dressing");
            if (!retired) return null;
            var stock = retired.GetComponentsInChildren<MeshRenderer>(true);
            var holder = Node(parent, name, foot);
            var arts = new List<MeshRenderer>();
            foreach (var key in meshNames)
            {
                var source = System.Array.Find(stock, r => r.name == key);
                if (!source) continue;
                var art = new GameObject(key).transform;
                art.SetParent(holder, false);
                art.SetPositionAndRotation(source.transform.position, source.transform.rotation);
                art.localScale = source.transform.lossyScale;
                art.gameObject.AddComponent<MeshFilter>().sharedMesh = source.GetComponent<MeshFilter>().sharedMesh;
                var r = art.gameObject.AddComponent<MeshRenderer>();
                r.sharedMaterials = source.sharedMaterials;
                arts.Add(r);
            }
            if (arts.Count == 0) return holder;
            var b = LocalBounds(holder, arts);
            var shift = holder.TransformVector(new Vector3(-b.center.x, -b.min.y, -b.center.z));
            foreach (var r in arts) r.transform.position += shift;
            holder.localScale = Vector3.one * scale;
            holder.localRotation = Quaternion.Euler(0, yaw, 0);
            return holder;
        }

        // Vertex bounds in the space of 'frame'; falls back to renderer bounds for unreadable meshes.
        static Bounds LocalBounds(Transform frame, IEnumerable<MeshRenderer> renderers)
        {
            bool any = false;
            var b = new Bounds();
            void Add(Vector3 p) { if (any) b.Encapsulate(p); else { b = new Bounds(p, Vector3.zero); any = true; } }
            foreach (var r in renderers)
            {
                var mesh = r.GetComponent<MeshFilter>().sharedMesh;
                if (mesh && mesh.isReadable)
                    foreach (var v in mesh.vertices) Add(frame.InverseTransformPoint(r.transform.TransformPoint(v)));
                else
                {
                    var w = r.bounds;
                    for (int i = 0; i < 8; i++)
                        Add(frame.InverseTransformPoint(w.center + Vector3.Scale(w.extents,
                            new Vector3((i & 1) * 2 - 1, ((i >> 1) & 1) * 2 - 1, ((i >> 2) & 1) * 2 - 1))));
                }
            }
            return b;
        }
    }
}
