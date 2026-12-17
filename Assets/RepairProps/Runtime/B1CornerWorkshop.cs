using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace BorderRepair.RepairProps
{
    [AddComponentMenu("")]
    public sealed partial class B1CornerWorkshop : MonoBehaviour
    {
        public const string PaintStationName = "喷绘台总成";
        public Transform PaintBooth { get; private set; }
        public Renderer FilterFace { get; private set; }
        public Renderer Turntable { get; private set; }
        public Renderer UniversalCarrier { get; private set; }
        public Bounds BoothClearance => new Bounds(boothShell.TransformPoint(new Vector3(0,.218f,-.038f)), new Vector3(.40f,.394f,.40f));

        readonly List<UnityEngine.Object> owned = new List<UnityEngine.Object>();
        Material steel, enamel, graphite, rubber, bulb, liner;
        Material traySteel;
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
            liner = Stock("Ivory", new Color(.45f,.47f,.43f), .18f,.28f);
            bulb = Stock("LampWarm", new Color(1f,.90f,.72f), .05f,.43f);
            bulb.EnableKeyword("_EMISSION");
            bulb.SetColor("_EmissionColor", new Color(1.7f,1.22f,.74f));
            traySteel = new Material(graphite) { name = "Blued tray steel", mainTexture = null, color = new Color(.14f,.16f,.15f) };
            owned.Add(traySteel);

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
            // The twin-gauge tester sits on the lower riser beneath the new supply shelf.
            var gauges = model.Where(r => r.name.StartsWith("BV2_Fixture",StringComparison.Ordinal)).Select(r => r.transform).ToHashSet();
            foreach (var gauge in gauges)
                if (!gauge.GetComponentsInParent<Transform>(true).Skip(1).Any(gauges.Contains))
                    gauge.position += new Vector3(.03f,-.122f,0);
            AddPegboard(model.First(r => r.name == "BV2_Pegboard").bounds);
            PaintBooth = Node(workshop,"B1 Paint Booth",new Vector3(-.60f,1.10f,2.26f));
            MakeBooth(surface - PaintBooth.position.y);
            // Use the booth pivot so rotating the complete station keeps the supporting worktop with it.
            var paintStation = Node(workshop, PaintStationName, PaintBooth.localPosition);
            var supports = workshop.Cast<Transform>().Where(t => t == PaintBooth || t.name == "B1 Rear Worktop" ||
                t.name == "Return apron" || t.name == "B1 Corner Drawer Pedestal" ||
                t.name.StartsWith("Pedestal drawer ", StringComparison.Ordinal) ||
                t.name.StartsWith("End frame ", StringComparison.Ordinal)).ToArray();
            foreach (var part in supports) part.SetParent(paintStation, true);
            var cuttingMat = model.First(r => r.name == "BV2_Mat");
            var matPrint = Resources.Load<Texture2D>("B1DeskDressing/B1BlackRepairMat");
            if (matPrint != null)
            {
                var rubber = new Material(cuttingMat.sharedMaterial)
                {
                    name = "B1 printed rubber mat",
                    color = Color.white,
                    mainTexture = matPrint
                };
                owned.Add(rubber);
                cuttingMat.sharedMaterial = rubber;
            }
            DressServiceBench(cuttingMat.bounds);
            DressApprovedDesk();
            FillServiceWall();
            DressConcept16();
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
            if (!solid)
            {
                collider.enabled = false;
                if (Application.isPlaying) Destroy(collider);
                else DestroyImmediate(collider);
            }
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
        }

        Transform boothShell, airbrush, airbrushDock, hoseSocket;
        LineRenderer airHose;
        public void PoseAirbrush(Camera camera, Vector3? surface)
        {
            if (airbrush == null) return;
            if (camera != null && surface.HasValue)
            {
                var from = camera.transform;
                var nozzle = surface.Value + from.right*.026f - from.up*.011f - from.forward*.040f;
                var aim = (surface.Value-nozzle).normalized;
                var rotation = Quaternion.LookRotation(Vector3.Cross(aim,from.up),Vector3.Cross(Vector3.Cross(aim,from.up),aim));
                airbrush.SetPositionAndRotation(nozzle - rotation*(Vector3.right*(.0725f*airbrush.lossyScale.x)),rotation);
            }
            else airbrush.SetPositionAndRotation(airbrushDock.position,airbrushDock.rotation);
            UpdateAirHose(airHose, hoseSocket, airbrush);
        }

        public static void UpdateAirHose(LineRenderer airHose, Transform hoseSocket, Transform airbrush)
        {
            var start = hoseSocket.position;
            var end = airbrush.TransformPoint(new Vector3(-.00133f,-.04317f,0));
            Vector3 floor = hoseSocket.position - Vector3.up*.034f;
            for(int i=0;i<airHose.positionCount;i++)
            {
                float t=(float)i/(airHose.positionCount-1);
                var point=Vector3.Lerp(start,end,t);
                if(i>0 && i<airHose.positionCount-1)
                    point.y=Mathf.Max(floor.y+.002f,point.y-.075f*4*t*(1-t));
                point+=hoseSocket.forward*.018f*Mathf.Sin(t*Mathf.PI);
                var vertex = airHose.useWorldSpace ? point : airHose.transform.InverseTransformPoint(point);
                if ((airHose.GetPosition(i) - vertex).sqrMagnitude > 1e-12f) airHose.SetPosition(i,vertex);
            }
        }

        void MakeBooth(float baseY)
        {
            var b = boothShell = Node(PaintBooth,"Paint Booth Shell",Vector3.up*baseY);
            var shell = Place(b,"P10",Vector3.zero,new Vector3(.95f,.501f,.56f),new Vector3(0,180f,0),keepPartNames:true);
            if (shell != null)
            {
                foreach (var panel in shell.GetComponentsInChildren<MeshFilter>())
                {
                    if (panel.name.EndsWith("splash cheek", StringComparison.Ordinal))
                        panel.name = panel.GetComponent<Renderer>().bounds.center.x < b.position.x ? "Left splash cheek" : "Right splash cheek";
                    panel.gameObject.AddComponent<MeshCollider>().sharedMesh = panel.sharedMesh;
                }
            }
            AddFilter(b);
            var brushAsset=Resources.Load<GameObject>("WorkbenchV4/airbrush");
            if(brushAsset!=null)
            {
                airbrushDock=Node(b,"Airbrush dock",new Vector3(.367f,.295f,-.101f));
                airbrush=Instantiate(brushAsset,b,false).transform;
                airbrush.name="V4 airbrush";
                airbrush.localScale *= 1.15f;
                airbrushDock.localRotation=Quaternion.Euler(0,159f,5f);
                Box(b,"Airbrush dock backing plate",.449f,.251f,-.095f,.019f,.054f,.052f,graphite);
                hoseSocket=Node(b,"Air supply",new Vector3(.427f,.056f,-.161f));
                var fitting = Disc(b,"Air line wall coupling",new Vector3(.443f,.056f,-.161f),.009f,.033f,steel);
                fitting.transform.localRotation = Quaternion.Euler(0,0,90f);
                airHose=Node(b,"Airbrush hose",Vector3.zero).gameObject.AddComponent<LineRenderer>();
                airHose.positionCount=13; airHose.widthMultiplier=.004f;
                airHose.numCornerVertices=3; airHose.numCapVertices=2;
                airHose.sharedMaterial=rubber; airHose.useWorldSpace=Application.isPlaying;
                PoseAirbrush(null,null);
            }
            Disc(b,"Turntable bearing",new Vector3(0,.044f,-.038f),.145f,.040f,graphite);
            Turntable = Disc(b,"Paint Booth Turntable",new Vector3(0,.073f,-.038f),.166f,.022f,graphite);
            var platter = Turntable.gameObject.AddComponent<MeshCollider>();
            platter.sharedMesh = Turntable.GetComponent<MeshFilter>().sharedMesh;
            UniversalCarrier = Disc(b,"Universal carrier plate",new Vector3(0,.079f,-.038f),.214f,.010f,traySteel);
            var carrierCollider = UniversalCarrier.gameObject.AddComponent<MeshCollider>();
            carrierCollider.sharedMesh = UniversalCarrier.GetComponent<MeshFilter>().sharedMesh;
            Disc(b,"Medium adapter plate",new Vector3(0,.087f,-.038f),.168f,.006f,steel);
            Disc(b,"Center anti-slip pad",new Vector3(0,.092f,-.038f),.112f,.004f,rubber);
            foreach (float side in new[]{-1f,1f})
            {
                Box(b,"Carrier size rail X",side*.166f,.094f,-.038f,.008f,.006f,.115f,graphite);
                Box(b,"Carrier size rail Z",-.166f,.094f,side*.077f,.115f,.006f,.008f,graphite);
            }
            Box(b,"Turntable index plate",0,.071f,-.204f,.046f,.014f,.002f,enamel);
            for (int i=-1;i<=1;i+=2)
            {
                var stripCenter = new Vector3(i*.445f,.226f,-.162f);
                var fixture = Node(b,"Vertical task lamp",stripCenter);
                fixture.localRotation = Quaternion.Euler(0,-i*105f,0);
                var mounting = Box(b,"Inner wall lamp base",i*.451f,stripCenter.y,stripCenter.z,.020f,.224f,.040f,graphite);
                mounting.transform.SetParent(fixture,true);
                Box(fixture,"Lamp bezel",0,0,0,.038f,.228f,.014f,steel);
                Box(fixture,"Warm diffuser",0,0,.008f,.025f,.210f,.008f,bulb);
                var origin = stripCenter + fixture.localRotation * (Vector3.forward*.015f);
                var taskLight = Node(b,"Paint booth cross light",origin).gameObject.AddComponent<Light>();
                taskLight.type = LightType.Spot;
                taskLight.color = new Color(1f,.88f,.74f);
                taskLight.intensity = i < 0 ? 1.0f : .78f;
                taskLight.range = .85f;
                taskLight.spotAngle = 112f;
                taskLight.innerSpotAngle = 54f;
                taskLight.transform.localRotation = Quaternion.LookRotation(new Vector3(0,.257f,-.055f)-origin);
                taskLight.transform.SetParent(fixture,true);
            }
            DressPaintBooth(b);
            var turntable = Node(b, "转盘总成", Turntable.transform.localPosition);
            foreach (var part in b.Cast<Transform>().Where(t => t == Turntable.transform || t == UniversalCarrier.transform ||
                t.name == "Turntable bearing" || t.name == "Medium adapter plate" || t.name == "Center anti-slip pad" ||
                t.name.StartsWith("Carrier size rail", StringComparison.Ordinal) || t.name == "Turntable index plate" ||
                t.name == "W40 P01").ToArray())
                part.SetParent(turntable, true);
            if (airbrush != null)
            {
                b.Find("Airbrush dock backing plate").SetParent(airbrushDock,true);
                airbrush.SetParent(airbrushDock,true);
            }
            AddDuct(b);
        }

        void AddFilter(Transform b)
        {
            const float left=-.290f,right=.290f,bottom=.140f,top=.393f;
            var pleats=new Sheet();
            const int folds=42;
            for (int i=0;i<folds*2;i++)
            {
                float x0=Mathf.Lerp(left,right,i/(2f*folds)),x1=Mathf.Lerp(left,right,(i+1)/(2f*folds));
                float z0=i%2==0 ? .197f : .210f, z1=i%2==0 ? .210f : .197f;
                pleats.Quad(new Vector3(x0,bottom,z0),new Vector3(x0,top,z0),new Vector3(x1,top,z1),new Vector3(x1,bottom,z1));
            }
            var paper = new Material(liner) { name="Paint booth filter paper", mainTexture=null, color=new Color(.52f,.45f,.36f) };
            paper.SetFloat("_Metallic",0f);
            owned.Add(paper);
            FilterFace=Mount(b,"Paint Booth Filter Face",pleats,paper);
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
            Mount(b,"Diamond filter guard",guard,graphite);
            foreach (float x in new[]{left,right})
                Box(b,"Filter side channel",x,(bottom+top)/2,.19f,.014f,height+.014f,.018f,steel);
            foreach (float y in new[]{top,bottom})
                Box(b,"Filter retaining lip",0,y,.19f,width,.014f,.018f,steel);
        }

        void AddDuct(Transform b)
        {
            // Spun sheet-metal elbow. Bend from vertical into the wall, with raised swaged seams.
            const float radius=.045f,bend=.070f;
            Vector3 Path(float a) => new Vector3(-.061f+bend*(1-Mathf.Cos(a)),.518f+bend*Mathf.Sin(a),.153f);
            Vector3 Tangent(float a) => new Vector3(Mathf.Sin(a),Mathf.Cos(a),0);
            void Sleeve(string name,Vector3 start,Vector3 end,float r,Material material)
            {
                var t=Disc(b,name,(start+end)*.5f,r,Vector3.Distance(start,end),material).transform;
                t.localRotation=Quaternion.FromToRotation(Vector3.up,(end-start).normalized);
            }
            Sleeve("Exhaust spigot",new Vector3(-.061f,.498f,.153f),Path(0),radius,steel);
            var shell=new Sheet();
            Vector3 Skin(float a,int k)
            {
                float roll=k*2*Mathf.PI/24;
                return Path(a)+radius*(Vector3.forward*Mathf.Cos(roll)+Vector3.Cross(Vector3.forward,Tangent(a))*Mathf.Sin(roll));
            }
            for (int j=0;j<8;j++)
            {
                float a=j*Mathf.PI/16f,c=(j+1)*Mathf.PI/16f;
                for (int k=0;k<24;k++) shell.Quad(Skin(a,k),Skin(c,k),Skin(c,k+1),Skin(a,k+1));
            }
            Mount(b,"Exhaust elbow",shell,steel);
            var end=Path(Mathf.PI*.5f);
            var outlet = new Vector3(.301f,end.y,end.z);
            Sleeve("Exhaust wall sleeve",end,outlet,radius,steel);
            Box(b,"Duct outlet box",.333f,end.y,.208f,.080f,.116f,.145f,steel);
            Box(b,"Duct wall flange",.333f,end.y,.280f,.104f,.143f,.012f,graphite);
            for (int j=0;j<=4;j++)
            {
                float a=j*Mathf.PI/8f;
                Sleeve("Rolled duct seam",Path(a)-Tangent(a)*.004f,Path(a)+Tangent(a)*.004f,radius+.004f,graphite);
            }
        }

        void OnDestroy()
        {
            if (!Application.isPlaying) return;
            if (benchSign != null) benchSign.alpha = originalSignAlpha;
            if (workshop != null) Destroy(workshop.gameObject);
            foreach (var asset in owned) if (asset != null) Destroy(asset);
        }
    }
}

