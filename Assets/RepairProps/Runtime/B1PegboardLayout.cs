using UnityEngine;

namespace BorderRepair.RepairProps
{
    public static class B1PegboardLayout
    {
        public const string RootName = "B1 pegboard 18";
        public const string KitPath = "B1 desk accessories/Night shift shelf and desk dressing";

        internal static UnityEngine.UI.Text CreateReadout(Transform meter)
        {
            var face = new GameObject("Current display", typeof(RectTransform), typeof(Canvas), typeof(UnityEngine.UI.Image));
            var rect = (RectTransform)face.transform;
            rect.SetParent(meter,false);
            rect.localPosition = new Vector3(-.011f,.055f,-.046f);
            rect.localScale = Vector3.one * .0005f;
            rect.sizeDelta = new Vector2(461,113);
            face.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            var glass = face.GetComponent<UnityEngine.UI.Image>();
            glass.color = new Color(.024f,.045f,.052f);
            glass.raycastTarget = false;
            var digits = new GameObject("DC amps",typeof(RectTransform),typeof(UnityEngine.UI.Text));
            var area = (RectTransform)digits.transform;
            area.SetParent(rect,false);
            area.anchorMin = Vector2.zero;
            area.anchorMax = Vector2.one;
            area.offsetMin = area.offsetMax = Vector2.zero;
            var text = digits.GetComponent<UnityEngine.UI.Text>();
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize = 83;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = new Color(.47f,.93f,.98f);
            text.raycastTarget = false;
            text.text = "STBY";
            return text;
        }

        // Offsets are metres in the service mat frame. The steel shelf is already part of the desk.
        public static bool Install(Transform bench)
        {
            var surface = bench ? bench.Find(B1WorkshopAuthoring.SurfaceName) : null;
            var kit = surface ? surface.Find(KitPath) : null;
            if (!kit || kit.Find(RootName)) return false;
            var root = new GameObject(RootName).transform;
            root.SetParent(kit, false);
            var shelf = kit.Find("Upper steel shelf").GetComponent<Renderer>().sharedMaterial;

            void Move(string path, float x, float y, float z)
            {
                var item = kit.Find(path);
                if (item) item.localPosition = new Vector3(x,y,z);
            }
            void Retire(Transform parent, string name)
            {
                if (!parent) return;
                foreach (Transform item in parent)
                    if (item.name == name) item.gameObject.SetActive(false);
            }
            Transform Model(string key, float x, float y, float z, float tilt=0)
            {
                var asset = Resources.Load<GameObject>("B1Pegboard18/"+key);
                if (!asset) throw new System.InvalidOperationException("Missing B1 pegboard model "+key);
                var holder = new GameObject(key).transform;
                holder.SetParent(root,false);
                var model = Object.Instantiate(asset,holder,false).transform;
                holder.rotation = Quaternion.identity;
                model.localRotation = Quaternion.Euler(0,180,0) * model.localRotation;
                var meshes = model.GetComponentsInChildren<MeshRenderer>();
                var b = meshes[0].bounds;
                foreach (var mesh in meshes)
                {
                    b.Encapsulate(mesh.bounds);
                    if (!mesh.TryGetComponent<Collider>(out _)) mesh.gameObject.AddComponent<BoxCollider>().enabled=false;
                }
                model.position += holder.position-new Vector3(b.center.x,b.min.y,b.center.z);
                holder.localRotation = Quaternion.Euler(0,0,tilt);
                holder.localPosition = new Vector3(x,y,z);
                return holder;
            }
            Transform Metal(string name, Vector3 pos, Vector3 size, Transform parent)
            {
                var obj = GameObject.CreatePrimitive(PrimitiveType.Cube);
                obj.name = name;
                obj.transform.SetParent(parent,false);
                obj.transform.localPosition = pos;
                obj.transform.localScale = size;
                obj.GetComponent<Collider>().enabled=false;
                obj.GetComponent<Renderer>().sharedMaterial=shelf;
                return obj.transform;
            }
            void Peg(float x,float y)
            {
                Metal("Peg",new Vector3(x,y,.529f),new Vector3(.009f,.009f,.05f),root);
            }

            var store=kit.Find("Shift supplies");
            foreach (string old in new[]{"W40 D22","W40 D23","Pegboard tool clip"}) Retire(kit.parent,old);
            var tape=kit.parent.Find("Masking tape roll");
            if (tape) tape.localPosition=new Vector3(-.384f,.249f,.521f);
            foreach (string old in new[]{"10-parts-chest","W40 D22","W40 D23"}) Retire(kit,old);
            foreach (string old in new[]{"v16-01-intake-bin","Retired cartridge reader","v16-04-instrument-bag","v16-11-caliper-case",
                "v16-10-parts-rail","Socket strip","calibration-slip","concert-stub","Spare mains lead","Cable hook","Cable plug"})
                Retire(store,old);
            Move("W40 D11",-.224f,.760f,.422f);
            Move("Shift supplies/v16-05-foam-carton",.923f,.760f,.423f);
            Move("Shift supplies/v16-12-plier-rack",-.846f,.376f,.505f);
            Move("08-test-leads",-.215f,.318f,.516f);
            Move("07-driver-rack",-.689f,.159f,.504f);
            Move("Afterimage concert print",.124f,.513f,.531f);

            Model("01-ammeter",-.672f,.760f,.403f);
            Model("10-stackable-instrument-case",.425f,.760f,.403f);
            Model("10-stackable-instrument-case",.425f,.8665f,.403f);
            Model("04-vernier",-.597f,.338f,.523f);
            Peg(-.597f,.552f);
            Model("05-wrench",-.495f,.422f,.524f,-3);
            Peg(-.486f,.553f);
            Model("06-cable-reel",-.365f,.371f,.519f);
            Peg(-.365f,.551f);
            Model("03-cloth-charm",-.066f,.441f,.52f);
            Peg(-.066f,.552f);
            Model("08-admit-ticket",.096f,.320f,.529f,7);
            Model("09-postcard",.365f,.372f,.53f,-5);
            // The lower lip supports the keepsakes behind the soldering and repair zones.
            Metal("Keepsake ledge",new Vector3(.023f,.091f,.471f),new Vector3(.315f,.014f,.143f),root);
            Model("02-idol",-.050f,.098f,.463f);
            Model("07-holo-equalizer",.098f,.098f,.465f).gameObject.AddComponent<B1AudioSpectrum>();
            Metal("Basket rail",new Vector3(-.911f,.118f,.488f),new Vector3(.245f,.012f,.114f),root);
            Model("11-pegboard-bottle-basket",-.911f,.124f,.484f);

            // Keep the simulation's original fixture nodes for state/animation bindings.
            var fixture=surface.Find("外部测试仪");
            if (fixture)
            {
                foreach (var r in fixture.GetComponentsInChildren<Renderer>(true)) r.forceRenderingOff=true;
                foreach (var c in fixture.GetComponentsInChildren<Collider>(true)) c.enabled=false;
            }
            return true;
        }
    }
}
