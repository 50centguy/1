using System.Linq;
using UnityEngine;

namespace BorderRepair.RepairProps
{
    public sealed partial class B1CornerWorkshop
    {
        // The service accessory parent is carried by the movable L desk. All positions are
        // metres from the mat centre, with positive Z pointing towards the perforated wall.
        void DressApprovedDesk()
        {
            var desk = workshop.Find("B1 desk accessories");
            var kit = Node(desk, "Night shift shelf and desk dressing", Vector3.zero);
            var retired = transform.Find("Retired B1 desk dressing");
            var stock = retired.GetComponentsInChildren<MeshRenderer>(true);
            foreach (Transform part in desk)
                if (part.name == "Power supply shelf" || part.name == "Shelf bracket" ||
                    part.name == "Hand tool rail" || part.name == "Tester and drawer plinth" || part.name == "W40 D11" || part.name == "W40 D20" || part.name == "W40 D28")
                    part.gameObject.SetActive(false);

            const float shelfY = .76f;
            Box(kit,"Upper steel shelf", .09f,shelfY-.012f,.416f, 2.17f,.024f,.267f,graphite);
            Box(kit,"Folded front edge",.09f,shelfY-.023f,.286f,2.17f,.043f,.009f,enamel);
            foreach(float x in new[]{-.89f,.32f,1.08f})
            {
                Box(kit,"Wall fixing",x,shelfY-.084f,.539f,.026f,.17f,.014f,steel);
                var brace=Box(kit,"Shelf diagonal",x,shelfY-.081f,.436f,.018f,.018f,.247f,enamel);
                brace.transform.localRotation=Quaternion.Euler(34,0,0);
            }
            Box(kit,"Strip housing",-.18f,shelfY-.031f,.323f,.98f,.024f,.038f,graphite);
            Box(kit,"Warm diffuser",-.18f,shelfY-.045f,.323f,.95f,.011f,.027f,bulb);
            var glow=Node(kit,"Shelf working light",new Vector3(-.15f,shelfY-.055f,.32f)).gameObject.AddComponent<Light>();
            glow.type=LightType.Spot;
            glow.color=new Color(1f,.84f,.66f);
            glow.intensity=2.8f;
            glow.range=1.9f;
            glow.spotAngle=110;
            glow.innerSpotAngle=72;
            glow.transform.localRotation=Quaternion.LookRotation(new Vector3(0,-1,-.38f));
            Place(kit,"D11",new Vector3(-.78f,shelfY,.424f),new Vector3(.273f,.145f,.174f),new Vector3(0,177,0));

            Transform Stock(string meshName,string name,Vector3 foot,float yaw=0,float scale=1)
            {
                var source=System.Array.Find(stock,r=>r.name==meshName);
                if(!source) return null;
                var holder=Node(kit,name,foot);
                var mesh=Node(holder,meshName+" visual",Vector3.zero);
                mesh.rotation=source.transform.rotation;
                mesh.localScale=source.transform.lossyScale*scale;
                mesh.gameObject.AddComponent<MeshFilter>().sharedMesh=source.GetComponent<MeshFilter>().sharedMesh;
                var renderer=mesh.gameObject.AddComponent<MeshRenderer>();
                renderer.sharedMaterials=source.sharedMaterials;
                var b=renderer.bounds;
                mesh.position+=holder.position-new Vector3(b.center.x,b.min.y,b.center.z);
                holder.localRotation=Quaternion.Euler(0,yaw,0);
                return holder;
            }

            PlaceDeskModel(kit, "10-parts-chest", new Vector3(.944f,shelfY,.423f), new Vector3(.278f,.195f,.151f), 2);
            PlaceDeskModel(kit, "07-driver-rack", new Vector3(-.70f,.127f,.512f), new Vector3(.171f,.222f,.044f), 0);
            PlaceDeskModel(kit, "08-test-leads", new Vector3(-.42f,.25f,.515f), new Vector3(.132f,.362f,.045f), 0);
            Place(kit,"D22",new Vector3(-.805f,.415f,.52f),new Vector3(.157f,.024f,.026f),new Vector3(0,0,-80));
            Place(kit,"D23",new Vector3(-.716f,.430f,.52f),new Vector3(.148f,.014f,.016f),new Vector3(0,0,82));
            Stock("BV2_TapeAndSpool","Tape and wire",new Vector3(-.27f,.001f,.222f),9,.75f);
            Stock("BV2_ScrewBowl","Magnetic bowl",new Vector3(.49f,.001f,.042f),0,.83f);
            var photo=Node(kit,"Afterimage concert print",new Vector3(-.135f,.481f,.53f));
            photo.localRotation=Quaternion.Euler(0,0,5);
            var print=Resources.Load<Material>("B1DeskDressing/Afterimage photo");
            if(print)
            {
                var portrait = new Material(print) {name="Afterimage concert photo crop"};
                portrait.mainTextureScale = new Vector2(1f,.50f);
                portrait.mainTextureOffset = new Vector2(0,.48f);
                owned.Add(portrait);
                Box(photo,"Print border",0,0,0,.253f,.191f,.003f,liner);
                Piece(photo,"Idol portrait",PrimitiveType.Quad,Vector3.back*.002f,new Vector3(.244f,.180f,1),portrait,false);
                Box(photo,"Photo clip",.012f,.095f,-.004f,.021f,.014f,.008f,steel);
            }
            PlaceDeskModel(kit,"09-short-beer",new Vector3(-1.265f,.051f,.01f),new Vector3(.048f,.158f,.048f),-15);
            PlaceDeskModel(kit,"01-night-ration",new Vector3(-1.60f,.062f,-.11f),new Vector3(.165f,.043f,.110f),-16);
            PlaceDeskModel(kit,"02-dessert-tin",new Vector3(-1.46f,.062f,-.17f),new Vector3(.060f,.054f,.060f),12);
            foreach(var mesh in kit.GetComponentsInChildren<MeshFilter>(true))
            {
                // Decorative meshes do not participate in repair picking.
                if(!mesh.GetComponent<Collider>()) mesh.gameObject.AddComponent<BoxCollider>().enabled=false;
            }
        }

        // Bind the new lamp housing to the existing switch and move the twin-needle instrument as a unit.
        internal static void SeatWorkingInstruments(Transform bench)
        {
            var surface = bench.Find(B1WorkshopAuthoring.SurfaceName);
            var desk = surface.Find("B1 desk accessories");
            var stand = surface.Find("Task lamp mounting");
            if (stand)
            {
                foreach (var shell in stand.GetComponentsInChildren<MeshRenderer>(true)) shell.enabled = false;
                foreach (var collider in stand.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
                foreach (var lampSwitch in stand.GetComponentsInChildren<RepairBenchProp>(true))
                    if (lampSwitch.Kind == RepairBenchPropKind.Lamp) lampSwitch.enabled = false;
                var emitter = stand.GetComponentsInChildren<Light>(true).FirstOrDefault(l => l.name == "BV2_LampLight");
                if (emitter)
                {
                    emitter.transform.position = desk.TransformPoint(new Vector3(-.155f,.237f,.101f));
                    emitter.transform.LookAt(desk.TransformPoint(new Vector3(-.03f,0,-.025f)));
                    emitter.color = new Color(1f,.74f,.45f);
                }
            }

            var fixture = surface.Find("外部测试仪");
            var face = fixture ? fixture.Find("BV2_Fixture") : null;
            if (face && Vector3.Distance(desk.InverseTransformPoint(fixture.position), new Vector3(-.435f,.036f,.407f)) < .005f)
            {
                var b = face.GetComponent<Renderer>().bounds;
                fixture.position += desk.TransformPoint(new Vector3(-.384f,.76f,.421f))
                    - new Vector3(b.center.x,b.min.y,b.center.z);
            }
            foreach (var r in surface.GetComponentsInChildren<MeshRenderer>())
                if (r.name == "BV2_ToolTray" || r.name == "BV2_ToolTray_Tag" || r.name == "BV2_Organizer")
                    r.enabled = false;
        }

        // Upgrade the previous standard rail layout. A moved or rotated artist-authored home takes precedence.
        internal static void SeatHandTool(Transform desk, RepairBenchProp tool, Transform point)
        {
            Vector3 previous, position, oldUp = Vector3.forward;
            float yaw;
            switch (tool.name)
            {
                case "BV2_Tool_Screwdriver":
                    previous=new Vector3(-.317f,.01262f,.216f); position=new Vector3(-.356f,0,-.213f);
                    oldUp=new Vector3(.122f,0,.993f); yaw=-5; break;
                case "BV2_Tool_Spudger":
                    previous=new Vector3(-.292f,.0125f,.223f); position=new Vector3(-.305f,0,-.213f); yaw=2; break;
                case "BV2_Tool_Cleaner":
                    previous=new Vector3(-.245f,.0115f,.237f); position=new Vector3(-.250f,0,-.208f); yaw=-7; break;
                case "BV2_Tool_Scraper":
                    previous=new Vector3(-.198f,.012f,.272f); position=new Vector3(-.193f,0,-.199f);
                    oldUp=Vector3.left; yaw=86; break;
                default: return;
            }
            var rotation = desk.rotation * Quaternion.LookRotation(Vector3.up,oldUp);
            if (Vector3.Distance(point.position,desk.TransformPoint(previous)) > .002f ||
                Quaternion.Angle(point.rotation,rotation) > 1f) return;
            point.SetPositionAndRotation(desk.TransformPoint(position), Quaternion.AngleAxis(yaw,desk.up)*point.rotation);
            tool.transform.SetPositionAndRotation(point.position,point.rotation);
            var visible = tool.GetComponentsInChildren<MeshRenderer>().Where(m=>m.enabled && !m.forceRenderingOff).ToArray();
            if (visible.Length > 0) point.position += Vector3.up * (desk.position.y + .0006f - visible.Min(m=>m.bounds.min.y));
        }

        Transform PlaceDeskModel(Transform parent,string key,Vector3 foot,Vector3 size,float turn)
        {
            var prefab=Resources.Load<GameObject>("B1DeskDressing/"+key);
            if(!prefab) return null;
            var holder=Node(parent,key,foot);
            var model=Instantiate(prefab,holder,false).transform;
            foreach(var collider in model.GetComponentsInChildren<Collider>(true)) collider.enabled=false;
            Material finish = null;
            var texture=Resources.Load<Texture2D>("B1DeskDressing/"+key+"-color");
            if(texture)
            {
                finish=new Material(graphite){name=key+" wrapper",mainTexture=texture,color=Color.white};
                finish.mainTextureScale=Vector2.one;
                finish.mainTextureOffset=Vector2.zero;
                finish.SetFloat("_Metallic",.08f);
                finish.SetFloat("_Smoothness",.32f);
                owned.Add(finish);
            }
            var meshes=model.GetComponentsInChildren<MeshRenderer>();
            foreach(var r in meshes)
                if(r.name.Contains("Convex") || r.name.StartsWith("UCX_")) r.enabled=false;
            var visible=meshes.Where(r=>r.enabled).ToArray();
            if(visible.Length==0) return holder;
            holder.rotation=Quaternion.identity;
            var b=visible[0].bounds;
            foreach(var r in visible)
            {
                b.Encapsulate(r.bounds);
                if(finish) r.sharedMaterial=finish;
            }
            model.position+=holder.position-new Vector3(b.center.x,b.min.y,b.center.z);
            holder.localScale=new Vector3(size.x/b.size.x,size.y/b.size.y,size.z/b.size.z);
            holder.localRotation=Quaternion.Euler(0,turn,0);
            return holder;
        }
    }
}
