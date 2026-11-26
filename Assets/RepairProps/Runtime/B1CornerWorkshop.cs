using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace BorderRepair.RepairProps
{
    [AddComponentMenu("")]
    public sealed class B1CornerWorkshop : MonoBehaviour
    {
        public Transform PaintBooth { get; private set; }
        public Renderer FilterFace { get; private set; }
        public Renderer Turntable { get; private set; }

        readonly List<UnityEngine.Object> owned = new List<UnityEngine.Object>();
        Material steel, enamel, graphite, rubber, bulb, liner;
        Transform workshop;
        CanvasGroup benchSign;
        float originalSignAlpha;

        internal void Build(Transform bench, IEnumerable<Renderer> originalBench)
        {
            var model = bench.GetComponentsInChildren<MeshRenderer>();
            var top = model.First(r => r.name == "BV2_Top");
            // The original clinic bench still holds tileable painted metal textures. The
            // V2 FBX uses an atlas, so preserve its authored UVs on the copied parts.
            var materials = originalBench.SelectMany(r => r.sharedMaterials)
                .Where(m => m != null).Distinct().ToArray();
            Material Stock(string name, Color tint, float metallic, float smooth)
            {
                var source = materials.FirstOrDefault(m => m.name.StartsWith("M_WB_" + name, StringComparison.Ordinal));
                var m = new Material(source != null ? source : top.sharedMaterial);
                owned.Add(m);
                if (source == null) m.mainTexture = null;
                m.name = "B1 Workshop " + name;
                m.color = tint;
                m.SetFloat("_Metallic", metallic);
                m.SetFloat("_Smoothness", smooth);
                m.DisableKeyword("_EMISSION");
                return m;
            }

            steel = Stock("Steel", new Color(.70f,.70f,.68f), .65f,.40f);
            enamel = Stock("PaintGreen", new Color(.43f,.48f,.40f), .36f,.32f);
            graphite = Stock("DarkSteel", new Color(.46f,.48f,.49f), .30f,.35f);
            rubber = Stock("Rubber", new Color(.21f,.21f,.20f), .05f,.23f);
            liner = Stock("Ivory", new Color(.74f,.72f,.64f), .4f,.39f);
            bulb = Stock("LampWarm", new Color(1f,.90f,.72f), .05f,.43f);
            bulb.EnableKeyword("_EMISSION");
            bulb.SetColor("_EmissionColor", new Color(1.7f,1.22f,.74f));

            workshop = Node(transform, "B1 Corner Workshop", Vector3.zero);
            float surface = top.bounds.max.y;
            float thick = top.bounds.size.y;
            float joint = top.bounds.max.z;
            float mid = surface - thick * .5f;
            FitModel(workshop, "B1 Long Worktop Extension", top,
                new Vector3(-1.505f,mid,(1.90f+joint)*.5f), new Vector3(.80f,thick,1.90f-joint), 0);
            FitModel(workshop, "B1 Rear Worktop", top,
                new Vector3(-.98f,mid,2.25f), new Vector3(1.85f,thick,.70f), 90);

            // Aprons follow only the two exposed edges of the inside corner.
            Box(workshop,"Long apron", -1.125f,mid-.025f,(joint+1.90f)*.5f, .034f,.065f,1.90f-joint,steel);
            Box(workshop,"Return apron", -.58f,mid-.025f,1.92f, 1.05f,.065f,.034f,steel);
            float underside = surface-thick;
            Box(workshop,"B1 Corner Drawer Pedestal",-1.48f,underside*.5f,2.245f,.64f,underside,.57f,enamel,true);
            var drawer = model.First(r => r.name == "BV2_Drawer_2");
            for (int i=0; i<3; i++)
                FitModel(workshop,"Pedestal drawer " + (i+1),drawer,new Vector3(-1.48f,.14f+(underside-.18f)*(i+.5f)/3,1.974f),
                    new Vector3(.605f,(underside-.18f)/3-.009f,.09f),90,false);
            foreach (float z in new[]{1.96f,2.54f})
                Box(workshop,"End frame leg",-.105f,underside*.5f,z,.042f,underside,.042f,graphite,true);
            Box(workshop,"End frame stretcher",-.105f,.12f,2.25f,.035f,.038f,.58f,graphite,true);
            AddPegboard(model.First(r => r.name == "BV2_Pegboard").bounds);
            PaintBooth = Node(workshop,"B1 Paint Booth",new Vector3(-.60f,1.10f,2.26f));
            MakeBooth(surface - PaintBooth.position.y);
        }

        IEnumerator Start()
        {
            // ClinicSignageRuntime builds the projection after the scene's station kits load.
            var signage = ClinicSignageRuntime.Current;
            if (signage == null || signage.gameObject.scene != gameObject.scene) yield break;
            while (signage != null)
            {
                var sign = signage.SignRoot("PJ_Workbench");
                if (sign != null)
                {
                    benchSign = sign.GetComponentInChildren<CanvasGroup>(true);
                    if (benchSign != null)
                    {
                        originalSignAlpha = benchSign.alpha;
                        benchSign.alpha = originalSignAlpha * .38f;
                    }
                    yield break;
                }
                if (signage.SignNames.Count > 0) yield break;
                yield return null;
            }
        }

        static Transform Node(Transform parent,string name,Vector3 local)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent,false);
            t.localPosition = local;
            return t;
        }

        static void FitModel(Transform parent,string name,MeshRenderer source,Vector3 center,Vector3 size,float yaw,bool solid=true)
        {
            var holder = Node(parent,name,center);
            var t = Node(holder,"Authored mesh",Vector3.zero);
            t.rotation = Quaternion.Euler(0,yaw,0)*source.transform.rotation;
            t.localScale = source.transform.lossyScale;
            t.gameObject.AddComponent<MeshFilter>().sharedMesh = source.GetComponent<MeshFilter>().sharedMesh;
            var r = t.gameObject.AddComponent<MeshRenderer>();
            r.sharedMaterials = source.sharedMaterials;
            var b = r.bounds;
            t.position += holder.position-b.center;
            holder.localScale = new Vector3(size.x/b.size.x,size.y/b.size.y,size.z/b.size.z);
            if (solid) holder.gameObject.AddComponent<BoxCollider>().size = b.size;
        }

        static MeshRenderer Piece(Transform parent,string name,PrimitiveType shape,Vector3 at,Vector3 scale,Material material,bool solid)
        {
            var go = GameObject.CreatePrimitive(shape);
            go.name = name;
            go.transform.SetParent(parent,false);
            go.transform.localPosition = at;
            go.transform.localScale = scale;
            var collider = go.GetComponent<Collider>();
            if (!solid) { collider.enabled = false; Destroy(collider); }
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = material;
            return r;
        }

        static MeshRenderer Box(Transform p,string name,float x,float y,float z,float w,float h,float d,Material m,bool solid=false)
            => Piece(p,name,PrimitiveType.Cube,new Vector3(x,y,z),new Vector3(w,h,d),m,solid);

        static MeshRenderer Disc(Transform p,string name,Vector3 center,float radius,float height,Material material)
            => Piece(p,name,PrimitiveType.Cylinder,center,new Vector3(2*radius,height*.5f,2*radius),material,false);

        // Quads carry their own normals across folds. Coordinates on each face are in metres.
        sealed class Sheet
        {
            readonly List<Vector3> vertices = new List<Vector3>();
            readonly List<Vector2> uv = new List<Vector2>();
            readonly List<int> indices = new List<int>();
            public void Triangle(Vector3 a,Vector3 b,Vector3 c)
            {
                int i = vertices.Count;
                vertices.Add(a); vertices.Add(b); vertices.Add(c);
                uv.Add(new Vector2(a.z,a.y)); uv.Add(new Vector2(b.z,b.y)); uv.Add(new Vector2(c.z,c.y));
                indices.Add(i); indices.Add(i+1); indices.Add(i+2);
            }
            public void Quad(Vector3 a,Vector3 b,Vector3 c,Vector3 d)
            {
                int i = vertices.Count;
                vertices.Add(a); vertices.Add(b); vertices.Add(c); vertices.Add(d);
                float u = Vector3.Distance(a,b)*2, v = Vector3.Distance(a,d)*2;
                uv.Add(Vector2.zero); uv.Add(new Vector2(u,0)); uv.Add(new Vector2(u,v)); uv.Add(new Vector2(0,v));
                indices.Add(i); indices.Add(i+1); indices.Add(i+2); indices.Add(i); indices.Add(i+2); indices.Add(i+3);
            }
            public Mesh Make(string name)
            {
                var mesh = new Mesh {name=name};
                if (vertices.Count>65535) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                mesh.SetVertices(vertices); mesh.SetUVs(0,uv); mesh.SetTriangles(indices,0);
                mesh.RecalculateNormals(); mesh.RecalculateTangents();
                return mesh;
            }
        }

        MeshRenderer Mount(Transform p,string name,Sheet sheet,Material material)
        {
            var t = Node(p,name,Vector3.zero);
            var mesh = sheet.Make(name);
            owned.Add(mesh);
            t.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = t.gameObject.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            return r;
        }

        void AddPegboard(Bounds original)
        {
            // The existing rack and hanging tools stay in front of the thin replacement facing.
            float face = original.max.x+.0015f;
            var panel = Node(workshop,"B1 Graphite Pegboard",new Vector3(face,original.center.y,original.min.z));
            panel.localRotation = Quaternion.Euler(0,-90,0); // sheet -Z faces the aisle (+X)
            float width = 2.50f-original.min.z, height = original.size.y;
            Box(panel,"Recess behind perforations",width*.5f,0,.006f,width,height,.010f,rubber);
            int nx = Mathf.Max(1,Mathf.RoundToInt(width/.034f)), ny = Mathf.Max(1,Mathf.RoundToInt(height/.034f));
            float dx = width/nx, dy = height/ny;
            var sheet = new Sheet();
            var ring = new Vector3[8];
            var rim = new Vector3[8];
            for (int k=0;k<8;k++)
            {
                float a = k*Mathf.PI/4;
                var v = new Vector3(Mathf.Cos(a),Mathf.Sin(a),0);
                ring[k] = v*.0052f;
                rim[k] = Vector3.Scale(v/Mathf.Max(Mathf.Abs(v.x),Mathf.Abs(v.y)),new Vector3(dx/2,dy/2,1));
            }
            for (int x=0;x<nx;x++)
                for (int y=0;y<ny;y++)
                {
                    var c = new Vector3((x+.5f)*dx,(y+.5f)*dy-height*.5f,0);
                    for (int k=0;k<8;k++)
                    {
                        int j = (k+1)%8;
                        sheet.Quad(c+rim[k],c+ring[k],c+ring[j],c+rim[j]);
                    }
                }
            Mount(panel,"Graphite punched face",sheet,graphite);
            foreach (float y in new[]{-height*.5f,height*.5f})
                Box(panel,"Folded pegboard rim",width*.5f,y,-.002f,width,.013f,.012f,steel);
            Box(panel,"Corner strip housing",width-.42f,height*.5f+.035f,-.064f,.82f,.047f,.085f,graphite);
            Box(panel,"Warm corner strip",width-.42f,height*.5f+.009f,-.064f,.76f,.009f,.04f,bulb);
        }

        void MakeBooth(float baseY)
        {
            var b = Node(PaintBooth,"Paint Booth Shell",Vector3.up*baseY);
            Box(b,"Spill pan",0,.012f,0,.90f,.024f,.56f,steel,true);
            Box(b,"Rear plenum",0,.29f,.25f,.90f,.55f,.06f,liner,true);
            // Section in Y/Z: a deep lower splash wing steps back to the overhead canopy.
            Vector2[] section = {new Vector2(.02f,.25f),new Vector2(.55f,.25f),
                new Vector2(.55f,-.19f),new Vector2(.42f,-.19f),new Vector2(.02f,-.28f)};
            foreach (float x in new[]{-.435f,.435f})
            {
                string side = x<0 ? "Left" : "Right";
                var wall = Profile(b,side+" splash cheek",x-.015f,x+.015f,section,liner);
                wall.gameObject.AddComponent<MeshCollider>().sharedMesh = wall.GetComponent<MeshFilter>().sharedMesh;
                Node(b,"Opening "+side+" Inner Edge",new Vector3(Mathf.Sign(x)*.42f,.25f,-.19f));
            }
            Vector2[] canopy = {new Vector2(.51f,-.21f),new Vector2(.51f,.28f),new Vector2(.64f,.22f),
                new Vector2(.64f,-.115f),new Vector2(.55f,-.21f)};
            var hood = Profile(b,"Folded exhaust canopy",-.45f,.45f,canopy,steel);
            hood.gameObject.AddComponent<MeshCollider>().sharedMesh = hood.GetComponent<MeshFilter>().sharedMesh;
            AddFilter(b);
            Disc(b,"Turntable bearing",new Vector3(0,.044f,-.038f),.075f,.040f,graphite);
            Turntable = Disc(b,"Paint Booth Turntable",new Vector3(0,.073f,-.038f),.185f,.022f,rubber);
            var platter = Turntable.gameObject.AddComponent<MeshCollider>();
            platter.sharedMesh = Turntable.GetComponent<MeshFilter>().sharedMesh;
            Disc(b,"Turntable inset",new Vector3(0,.085f,-.038f),.168f,.003f,steel);
            for (int i=-1;i<=1;i+=2)
            {
                Box(b,"Recessed lamp bezel",i*.19f,.505f,-.09f,.315f,.022f,.082f,graphite);
                Box(b,"Warm diffuser",i*.19f,.491f,-.09f,.29f,.010f,.056f,bulb);
            }
            var light = Node(b,"Paint Booth Warm Task Light",new Vector3(0,.475f,-.09f)).gameObject.AddComponent<Light>();
            light.type=LightType.Spot; light.color=new Color(1f,.84f,.66f);
            light.intensity=2.8f; light.range=1.15f; light.spotAngle=99; light.innerSpotAngle=56;
            light.transform.localRotation=Quaternion.LookRotation(new Vector3(0,-.31f,.26f));
            AddDuct(b);
        }

        // The polygon is counterclockwise in (Z,Y). Extrude with closed ends.
        MeshRenderer Profile(Transform parent,string name,float left,float right,Vector2[] polygon,Material material)
        {
            Vector3 At(float x,int i) => new Vector3(x,polygon[i].x,polygon[i].y);
            var sheet = new Sheet();
            for (int i=0;i<polygon.Length;i++)
            {
                int j=(i+1)%polygon.Length;
                sheet.Quad(At(left,i),At(right,i),At(right,j),At(left,j));
            }
            // Each outline starts at a corner with a clear line to the entire profile.
            for (int i=1;i<polygon.Length-1;i++)
            {
                sheet.Triangle(At(left,0),At(left,i),At(left,i+1));
                sheet.Triangle(At(right,0),At(right,i+1),At(right,i));
            }
            return Mount(parent,name,sheet,material);
        }

        void AddFilter(Transform b)
        {
            const float left=-.353f,right=.353f,bottom=.076f,top=.452f;
            var pleats=new Sheet();
            const int folds=42;
            for (int i=0;i<folds*2;i++)
            {
                float x0=Mathf.Lerp(left,right,i/(2f*folds)),x1=Mathf.Lerp(left,right,(i+1)/(2f*folds));
                float z0=i%2==0 ? .197f : .210f, z1=i%2==0 ? .210f : .197f;
                pleats.Quad(new Vector3(x0,bottom,z0),new Vector3(x0,top,z0),new Vector3(x1,top,z1),new Vector3(x1,bottom,z1));
            }
            FilterFace=Mount(b,"Paint Booth Filter Face",pleats,graphite);
            var guard=new Sheet();
            float width=right-left,height=top-bottom;
            // Two diagonal wire runs, clipped at the edges of the cassette.
            for (int direction=-1;direction<=1;direction+=2)
                for (float offset=-height+.0165f;offset<width;offset+=.033f)
                {
                    float lo=Mathf.Max(0,-offset),hi=Mathf.Min(height,width-offset);
                    float X(float y) => direction==1 ? left+offset+y : right-offset-y;
                    float z=direction==1 ? .190f : .193f;
                    var a=new Vector3(X(lo),bottom+lo,z);
                    var c=new Vector3(X(hi),bottom+hi,z);
                    var half=Vector3.right*.00135f;
                    guard.Quad(a-half,c-half,c+half,a+half);
                }
            Mount(b,"Diamond filter guard",guard,steel);
            foreach (float x in new[]{left,right})
                Box(b,"Filter side channel",x,(bottom+top)/2,.19f,.014f,height+.014f,.018f,steel);
            foreach (float y in new[]{top,bottom})
                Box(b,"Filter retaining lip",0,y,.19f,width,.014f,.018f,steel);
        }

        void AddDuct(Transform b)
        {
            // Spun sheet-metal elbow. Bend from vertical into the wall, with raised swaged seams.
            const float radius=.075f,bend=.132f;
            Vector3 Path(float a) => new Vector3(0,.715f+bend*Mathf.Sin(a),.105f+bend*(1-Mathf.Cos(a)));
            Vector3 Tangent(float a) => new Vector3(0,Mathf.Cos(a),Mathf.Sin(a));
            void Sleeve(string name,Vector3 start,Vector3 end,float r,Material material)
            {
                var t=Disc(b,name,(start+end)*.5f,r,Vector3.Distance(start,end),material).transform;
                t.localRotation=Quaternion.FromToRotation(Vector3.up,(end-start).normalized);
            }
            Sleeve("Exhaust spigot",new Vector3(0,.635f,.105f),Path(0),radius,steel);
            var shell=new Sheet();
            Vector3 Skin(float a,int k)
            {
                float roll=k*2*Mathf.PI/24;
                return Path(a)+radius*(Vector3.right*Mathf.Cos(roll)+Vector3.Cross(Vector3.right,Tangent(a))*Mathf.Sin(roll));
            }
            for (int j=0;j<8;j++)
            {
                float a=j*Mathf.PI/16f,c=(j+1)*Mathf.PI/16f;
                for (int k=0;k<24;k++) shell.Quad(Skin(a,k),Skin(c,k),Skin(c,k+1),Skin(a,k+1));
            }
            Mount(b,"Exhaust elbow",shell,steel);
            var end=Path(Mathf.PI*.5f);
            Sleeve("Exhaust wall sleeve",end,new Vector3(0,end.y,.34f),radius,steel);
            Sleeve("Exhaust wall flange",new Vector3(0,end.y,.332f),new Vector3(0,end.y,.353f),.108f,graphite);
            for (int j=0;j<=4;j++)
            {
                float a=j*Mathf.PI/8f;
                Sleeve("Rolled duct seam",Path(a)-Tangent(a)*.004f,Path(a)+Tangent(a)*.004f,radius+.004f,graphite);
            }
        }

        void OnDestroy()
        {
            if (benchSign != null) benchSign.alpha = originalSignAlpha;
            if (workshop != null) Destroy(workshop.gameObject);
            foreach (var asset in owned) if (asset != null) Destroy(asset);
        }
    }
}

