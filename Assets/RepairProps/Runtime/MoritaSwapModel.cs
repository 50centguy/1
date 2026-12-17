using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;

namespace BorderRepair.RepairProps
{
    // Each rigid track is sampled from the approved service assembly. Only the two flexible
    // leads have vertex samples. Geometry and UVs are shared across every service step.
    internal sealed class MoritaSwapModel : MonoBehaviour
    {
        sealed class Track
        {
            public Transform node;
            public string partName;
            public Bounds localBounds;
            public bool hasGeometry;
            public Vector3 centre;
            public Vector3[] position;
            public Quaternion[] rotation;
            public bool[] visible;
        }
        sealed class Lead { public Mesh mesh; public Vector3[][] positions; public Vector3[] working; }
        readonly Dictionary<string, Track> names = new Dictionary<string, Track>();
        readonly List<Mesh> meshes = new List<Mesh>();
        readonly List<Material> materials = new List<Material>();
        readonly List<Lead> leads = new List<Lead>();
        Track[] tracks;
        int frames;
        static Vector3 V(BinaryReader r) => new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
        static string Name(BinaryReader r) => Encoding.UTF8.GetString(r.ReadBytes(r.ReadInt32()));

        const string BearingCarrier = "Lower bearing carrier datum";
        Quaternion bearingMount;

        public void Load(Quaternion fittedElbow)
        {
            bearingMount = Quaternion.FromToRotation(Vector3.right, fittedElbow * Vector3.right);
            var asset = Resources.Load<TextAsset>("MoritaSwap/MoritaV15");
            using var r = new BinaryReader(new MemoryStream(asset.bytes, false));
            if (r.ReadInt32() != 15) throw new InvalidDataException("Morita service asset version");
            int nMat = r.ReadInt32(), nTracks = r.ReadInt32(), nMeshes = r.ReadInt32();
            frames = r.ReadInt32();
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            for (int i = 0; i < nMat; i++)
            {
                var material = new Material(shader) { name = Name(r) };
                string texture = Name(r);
                Vector3 c = V(r);
                material.SetColor("_BaseColor", new Color(c.x, c.y, c.z).gamma);
                material.SetFloat("_Metallic", r.ReadSingle());
                material.SetFloat("_Smoothness", 1 - r.ReadSingle());
                if (texture.Length > 0) material.SetTexture("_BaseMap", Resources.Load<Texture2D>("MoritaSwap/Textures/" + texture));
                materials.Add(material);
            }
            tracks = new Track[nTracks];
            for (int i = 0; i < nTracks; i++)
            {
                string n = Name(r);
                var node = new GameObject(n).transform;
                node.SetParent(transform, false);
                tracks[i] = names[n] = new Track { node = node, partName = n, centre = V(r), position = new Vector3[frames],
                    rotation = new Quaternion[frames], visible = new bool[frames] };
            }
            for (int i = 0; i < nMeshes; i++)
            {
                var track = tracks[r.ReadInt32()]; var mat = materials[r.ReadInt32()];
                int count = r.ReadInt32(), indices = r.ReadInt32();
                var pos = new Vector3[count]; var normal = new Vector3[count]; var uv = new Vector2[count];
                for (int j = 0; j < count; j++) { pos[j] = V(r); normal[j] = V(r); uv[j] = new Vector2(r.ReadSingle(), r.ReadSingle()); }
                var tris = new int[indices]; Buffer.BlockCopy(r.ReadBytes(indices * 4), 0, tris, 0, indices * 4);
                if (track.node.name == "Chest | fixed shoulder socket" && mat.name == "Morita | indigo twill and ochre topstitch")
                    FitSocketFacing(pos, normal, uv);
                if (track.partName == BearingCarrier)
                    FitBearingMount(pos, normal);
                var mesh = new Mesh { name = track.node.name + " " + mat.name, indexFormat = count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16,
                    vertices = pos, normals = normal, uv = uv, triangles = tris };
                mesh.RecalculateBounds();
                meshes.Add(mesh); // Keep export indices stable for the animated leads.

                var part = new GameObject(mat.name);
                part.transform.SetParent(track.node, false);
                part.AddComponent<MeshFilter>().sharedMesh = mesh;
                part.AddComponent<MeshRenderer>().sharedMaterial = mat;
                if (track.hasGeometry) track.localBounds.Encapsulate(mesh.bounds);
                else { track.localBounds = mesh.bounds; track.hasGeometry = true; }
                surfaces.Add(new SurfaceMesh { track = track, bounds = mesh.bounds, vertices = pos, triangles = tris });
            }
            for (int f = 0; f < frames; f++) foreach (var track in tracks)
            {
                track.position[f] = V(r);
                track.rotation[f] = new Quaternion(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                track.visible[f] = r.ReadSingle() > 0;
            }
            int leadCount = r.ReadInt32();
            for (int i = 0; i < leadCount; i++)
            {
                var mesh = meshes[r.ReadInt32()]; mesh.MarkDynamic();
                var lead = new Lead { mesh = mesh, positions = new Vector3[frames][], working = new Vector3[mesh.vertexCount] };
                for (int f = 0; f < frames; f++)
                {
                    var a = lead.positions[f] = new Vector3[mesh.vertexCount];
                    for (int j = 0; j < a.Length; j++) a[j] = V(r);
                }
                leads.Add(lead);
            }
            if (r.BaseStream.Position != r.BaseStream.Length) throw new InvalidDataException("Unexpected service mesh data");
            Resources.UnloadAsset(asset);
        }

        // The full exported shoulder drape overlaps the fitted jacket. Reuse its
        // curved hem as the small facing tucked between the bearing and armhole.
        static void FitSocketFacing(Vector3[] vertices, Vector3[] normals, Vector2[] uv)
        {
            var originalCentre = new Vector3(-.012f, .175f, 0);
            var seat = new Vector3(-.016f, .117f, .024f);
            var scale = new Vector3(.48f, .65f, .48f);
            var inverseScale = new Vector3(1 / scale.x, 1 / scale.y, 1 / scale.z);
            for (int i = 0; i < vertices.Length; i++)
            {
                vertices[i] = seat + Vector3.Scale(vertices[i] - originalCentre, scale);
                normals[i] = Vector3.Scale(normals[i], inverseScale).normalized;
                // Sample the plain weave between the badge and the stitched border.
                uv[i] = new Vector2(.08f + .38f * uv[i].x, .36f + .42f * uv[i].y);
            }
        }

        sealed class SurfaceMesh
        {
            public Track track;
            public Bounds bounds;
            public Vector3[] vertices;
            public int[] triangles;
        }
        readonly List<SurfaceMesh> surfaces = new List<SurfaceMesh>();
        public Bounds OldBounds
        {
            get
            {
                var nodes=names[MoritaSwapProcedure.Old].node.GetComponentsInChildren<Renderer>();
                var result=nodes[0].bounds; foreach(var node in nodes) result.Encapsulate(node.bounds); return result;
            }
        }
        static bool Face(Ray r,Vector3 a,Vector3 b,Vector3 c,out float distance)
        {
            distance=0;var u=b-a;var v=c-a;var h=Vector3.Cross(r.direction,v);
            float det=Vector3.Dot(u,h);if(Mathf.Abs(det)<1e-12f)return false;
            var w=r.origin-a;float s=Vector3.Dot(w,h)/det;if(s<0||s>1)return false;
            var q=Vector3.Cross(w,u);float t=Vector3.Dot(r.direction,q)/det;if(t<0||s+t>1)return false;
            distance=Vector3.Dot(v,q)/det;return distance>=0;
        }
        public bool Intersect(Ray ray,string target,out Vector3 hit,out string name)
        {
            float nearest=float.PositiveInfinity;hit=Vector3.zero;name=null;
            foreach(var surface in surfaces)
            {
                var node = surface.track.node;
                if ((target != null && surface.track.partName != target) || !node.gameObject.activeInHierarchy) continue;
                var local=new Ray(node.InverseTransformPoint(ray.origin),node.InverseTransformDirection(ray.direction));
                if(!surface.bounds.IntersectRay(local,out var box) || box*node.lossyScale.x>nearest)continue;
                var verts=surface.vertices;var idx=surface.triangles;
                for(int j=0;j<idx.Length;j+=3)
                {
                    if(!Face(local,verts[idx[j]],verts[idx[j+1]],verts[idx[j+2]],out float d))continue;
                    var world=node.TransformPoint(local.GetPoint(d));float wd=Vector3.Dot(world-ray.origin,ray.direction);
                    if(wd>=nearest)continue;
                    nearest=wd;hit=world;name=surface.track.partName;
                }
            }
            return name!=null;
        }
        public Vector3 Outside(string part, Vector3 desired, Vector3 direction)
        {
            direction.Normalize();
            var ray=new Ray(desired+direction*.25f,-direction);
            return Intersect(ray,part,out var hit,out _)?hit:desired;
        }

        public Vector3 Center(string part)
        {
            var track = names[part];
            return track.node.TransformPoint(track.localBounds.center);
        }
        Transform upperFrame,chestFrame;
        // The casting is rigid in the upper-arm frame. Cant the journal to the supported
        // forearm and keep the two upper mounting feet at their original bolt locations.
        void FitBearingMount(Vector3[] vertices, Vector3[] normals)
        {
            const float journalTop = .0165f, footBase = .023f;
            for (int i = 0; i < vertices.Length; i++)
            {
                Vector3 p = vertices[i];
                if (p.y >= footBase) continue;
                if (p.y <= journalTop)
                {
                    vertices[i] = bearingMount * p;
                    normals[i] = bearingMount * normals[i];
                    continue;
                }
                // Bridge the tilted bearing and the flat foot with straight webs.
                float t = Mathf.InverseLerp(journalTop, footBase, p.y);
                var lower = bearingMount * new Vector3(p.x, journalTop, p.z);
                var upper = new Vector3(p.x, footBase, p.z);
                vertices[i] = Vector3.Lerp(lower, upper, t);
                Vector3 dx = Vector3.Lerp(bearingMount * Vector3.right, Vector3.right, t);
                Vector3 dy = (upper - lower) / (footBase - journalTop);
                Vector3 dz = Vector3.Lerp(bearingMount * Vector3.forward, Vector3.forward, t);
                var n = normals[i];
                normals[i] = (n.x * Vector3.Cross(dy, dz) + n.y * Vector3.Cross(dz, dx) + n.z * Vector3.Cross(dx, dy)).normalized;
            }
        }

        // Character poses may include wrist roll and lateral elbow motion. A pinned
        // joint has one degree of freedom, about the mounted transverse journal.
        public void AlignHinge()
        {
            var posed = transform.parent.localRotation;
            var relative = Quaternion.Inverse(bearingMount) * posed;
            var bend = new Quaternion(relative.x, 0f, 0f, relative.w).normalized;
            transform.localRotation = Quaternion.Inverse(posed) * bearingMount * bend;
        }

        public void BindUpper(Transform upper,Transform elbow)
        {
            upperFrame=new GameObject("Morita • shoulder to fixed elbow bearing").transform;
            upperFrame.SetParent(upper,false);
            upperFrame.localPosition=elbow.localPosition;upperFrame.localScale=transform.localScale;
            chestFrame=new GameObject("Morita • fixed chest socket").transform;
            chestFrame.SetParent(upper.parent,false);
            chestFrame.localPosition=upper.localPosition+elbow.localPosition;
            chestFrame.localScale=transform.localScale;
            names["Chest | fixed shoulder socket"].node.SetParent(chestFrame,false);
            names["Arm"].node.SetParent(upperFrame,false);
            names[BearingCarrier].node.SetParent(upperFrame,false);
        }
        public Transform Part(string part) => names.TryGetValue(part,out var track)?track.node:null;
        Transform rack;
        Material trayFinish;
        Quaternion RackRotation => Quaternion.LookRotation(Vector3.up,-SurgeryTableV2Runtime.Current.HeadDir);
        Vector3 ShelfOrigin
        {
            get
            {
                var table=SurgeryTableV2Runtime.Current;
                return table.Floor+table.Right*.455f-table.HeadDir*.62f+Vector3.up*1.008f;
            }
        }
        void Board(string label,Vector3 local,Vector3 size)
        {
            var obj=GameObject.CreatePrimitive(PrimitiveType.Cube);obj.name=label;
            Destroy(obj.GetComponent<Collider>());obj.transform.SetParent(rack,false);
            obj.transform.localPosition=local;obj.transform.localScale=size;
            obj.GetComponent<Renderer>().sharedMaterial=trayFinish;
        }
        void BuildRack()
        {
            rack=new GameObject("B1 • surgical module rack").transform;
            rack.SetParent(SurgeryTableV2Runtime.Current.Table.transform,true);
            rack.SetPositionAndRotation(ShelfOrigin,RackRotation);
            var scale=rack.lossyScale;rack.localScale=Vector3.Scale(rack.localScale,new Vector3(1/scale.x,1/scale.y,1/scale.z));
            trayFinish=new Material(Shader.Find("Universal Render Pipeline/Lit"));
            trayFinish.SetColor("_BaseColor",new Color(.14f,.20f,.20f));trayFinish.SetFloat("_Smoothness",.32f);
            Board("Module shelf",new Vector3(.04f,0,-.007f),new Vector3(.48f,.55f,.014f));
            Board("Outer support",new Vector3(.16f,.18f,-.248f),new Vector3(.025f,.035f,.48f));
            Board("Foot bracket",new Vector3(.045f,.18f,-.48f),new Vector3(.25f,.04f,.026f));
        }
        Vector3 Pocket(SurgeryProcedureRuntime op,int slot)
        {
            if(rack==null)BuildRack();
            return rack.TransformPoint(new Vector3(.148f,slot==0?.14f:slot==1?.115f:slot==2?-.08f:.042f,slot==2?.003f:.007f));
        }

        public Vector3 Point(string part, Vector3 offset)
        {
            var t = names[part]; return t.node.TransformPoint(t.centre + offset);
        }
        public void Sample(float frame, int stage, float progress, SurgeryProcedureRuntime op)
        {
            if(rack==null && SurgeryTableV2Runtime.Current?.Table!=null)BuildRack();
            int f = Mathf.Clamp(Mathf.FloorToInt(frame) - 1, 0, frames-1), next = Mathf.Min(frames-1, f+1);
            // Pivot about the seated pin, even after the loose shaft moves onto the tray.
            Vector3 bearing = transform.position; // Exported at the actual elbow flexion axis.
            foreach (var t in tracks)
            {
                float time = frame; string name = t.partName;
                if (name == "CoverScrew_01") time = stage == 0 ? time : 23;
                if (name == "CoverScrew_02") time = stage == 0 ? 1 : stage == 1 ? time : 23;
                if (name == "ServiceCover" && stage < 2) time = 1;
                int a = Mathf.Clamp(Mathf.FloorToInt(time)-1, 0, frames-1), b = Mathf.Min(frames-1,a+1);
                float mix = Mathf.Clamp01(time-a-1);
                t.node.SetLocalPositionAndRotation(Vector3.Lerp(t.position[a],t.position[b],mix), Quaternion.Slerp(t.rotation[a],t.rotation[b],mix));
                if (t.node.gameObject.activeSelf != t.visible[a])
                    t.node.gameObject.SetActive(t.visible[a]);
                // Dock each parked assembly to the actual instrument tray. Preserve the authored
                // straight extraction and final insertion next to the bearing before transporting it.
                bool spare = name.StartsWith("Used /", StringComparison.Ordinal);
                bool tool = name == MoritaSwapProcedure.Tool;
                bool old = name == MoritaSwapProcedure.Old || name == "BatteryPlug" || name == "BatteryLead_Seated" || name == "Locked red lens" || name == "Isolated lens";
                if (old && stage == 6)
                {
                    // Let the wrist sag against the spindle, then lift it back to neutral.
                    float sag = Mathf.SmoothStep(0, 1, progress / MoritaSwapProcedure.PinBinds) *
                        (1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(MoritaSwapProcedure.PinBinds, MoritaSwapProcedure.PinFree, progress)));
                    float down = Vector3.Dot(Vector3.Cross(transform.right, -transform.up), Vector3.down);
                    t.node.RotateAround(bearing, transform.right, 4f * sag * Mathf.Sign(down));
                }
                if (spare && !tool && stage == 8 && time >= 122f)
                {
                    // The inner ear carries the weight until the second hole lines up.
                    float hang = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(122f, 110f + 23f * MoritaSwapProcedure.EarHangs, time)) *
                        (1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(MoritaSwapProcedure.EarHangs, MoritaSwapProcedure.HolesAligned, progress)));
                    t.node.RotateAround(bearing - transform.right * .018f * transform.lossyScale.x, transform.forward, 9f * hang);
                }
                bool screw1=name=="CoverScrew_01",screw2=name=="CoverScrew_02",lid=name=="ServiceCover",shaft=name=="Elbow drive spindle - withdraw outboard";
                var tray=SurgeryTableV2Runtime.Current?.Tray;
                if(tray!=null && (screw1 || screw2 || lid || shaft))
                {
                    int slot=screw1?0:screw2?1:lid?2:3;
                    Vector3 dest=Pocket(op,slot);
                    float dock=shaft?(stage==6?Mathf.InverseLerp(.55f,1,progress):stage==9?1-Mathf.InverseLerp(0,.45f,progress):stage==7||stage==8?1:0):
                        Mathf.InverseLerp(lid?27:14,lid?36:23,time);
                    if((screw1||screw2) && dock<=0)
                    {
                        Transform screw=t.node;
                        var screwRoll=Quaternion.AngleAxis(310*Mathf.InverseLerp(1,14,time),Vector3.forward);
                        screw.SetLocalPositionAndRotation(t.centre-screwRoll*t.centre+Vector3.forward*(.010f*Mathf.InverseLerp(1,14,time)),screwRoll);
                    }
                    // Retract along the threads or bearing before crossing the patient.
                    if(shaft && (stage==6||stage==9))
                    {
                        float pf=stage==6?Mathf.Lerp(77,87,Mathf.Clamp01(progress/.55f)):Mathf.Lerp(133,144,Mathf.InverseLerp(.45f,1,progress));
                        int pi=Mathf.FloorToInt(pf)-1;
                        t.node.SetLocalPositionAndRotation(Vector3.Lerp(t.position[pi],t.position[pi+1],pf-1-pi),Quaternion.Slerp(t.rotation[pi],t.rotation[pi+1],pf-1-pi));
                    }
                    if(dock>0)
                    {
                        int frame0=shaft?86:lid?26:13;
                        t.node.SetLocalPositionAndRotation(t.position[frame0],t.rotation[frame0]);
                        if(screw1||screw2)
                        {
                            var roll=Quaternion.AngleAxis(310,Vector3.forward);
                            t.node.SetLocalPositionAndRotation(t.centre-roll*t.centre+Vector3.forward*.010f,roll);
                        }
                        var start=Center(name);
                        var move=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.18f,.84f,dock));
                        var endRotation=RackRotation*Quaternion.Inverse(transform.rotation)*t.node.rotation;
                        t.node.rotation=Quaternion.Slerp(t.node.rotation,endRotation,move);
                        Vector3 goal=Vector3.Lerp(start,dest,move);
                        float shelfHeight=Mathf.Max(start.y,dest.y)+.10f;
                        goal.y=dock<.50f?Mathf.Lerp(start.y,shelfHeight,Mathf.SmoothStep(0,1,dock/.22f)):Mathf.Lerp(dest.y,shelfHeight,Mathf.SmoothStep(0,1,(1-dock)/.22f));
                        t.node.position+=goal-Center(name);
                    }
                }
                if(tool && time<185 && SurgeryTableV2Runtime.Current?.Tray!=null)
                {
                    t.node.gameObject.SetActive(true);
                    t.node.SetLocalPositionAndRotation(t.position[184],t.rotation[184]);
                    Vector3 seat=rack.TransformPoint(new Vector3(.228f,.012f,.022f));
                    float approach=Mathf.SmoothStep(0,1,Mathf.InverseLerp(175,185,time));
                    var center=Center(name);
                    var angle=Quaternion.FromToRotation(t.node.TransformDirection(Vector3.right),-SurgeryTableV2Runtime.Current.HeadDir);
                    var heldRotation=t.node.rotation;
                    t.node.rotation=Quaternion.Slerp(angle*heldRotation,heldRotation,approach);
                    t.node.position+=center-Center(name);
                    t.node.position+=Vector3.Lerp(seat,center,approach)-center+Vector3.up*(.18f*Mathf.Sin(approach*Mathf.PI));
                }
                if ((!old && !spare) || tool || SurgeryTableV2Runtime.Current?.Tray == null) continue;
                float parked = spare ? 1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(111,122,time)) : Mathf.SmoothStep(0,1,Mathf.InverseLerp(98,110,time));
                if (parked <= 0) continue;
                var root = names[spare ? MoritaSwapProcedure.New : MoritaSwapProcedure.Old];
                int liftFrame=spare?121:97;
                Vector3 actual=transform.TransformPoint(Vector3.Lerp(root.position[a],root.position[b],mix)+Quaternion.Slerp(root.rotation[a],root.rotation[b],mix)*root.centre);
                Vector3 origin=transform.TransformPoint(root.position[liftFrame]+root.rotation[liftFrame]*root.centre);
                Vector3 end=ShelfOrigin+RackRotation*new Vector3(spare?.037f:-.102f,.122f,.075f);
                float transit=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.22f,.78f,parked));
                Quaternion turn=Quaternion.Slerp(Quaternion.identity,RackRotation*Quaternion.Inverse(transform.rotation*root.rotation[liftFrame]),transit);
                Vector3 pivot=Vector3.Lerp(origin,end,transit);
                float cruise=Mathf.Max(origin.y,end.y)+.28f;
                pivot.y=parked<.5f?Mathf.Lerp(origin.y,cruise,Mathf.SmoothStep(0,1,parked/.26f)):Mathf.Lerp(end.y,cruise,Mathf.SmoothStep(0,1,(1-parked)/.26f));
                t.node.SetPositionAndRotation(pivot+turn*(t.node.position-actual),turn*t.node.rotation);
            }
            foreach (var lead in leads)
            {
                var a=lead.positions[f]; var b=lead.positions[next];
                for (int j=0;j<a.Length;j++) lead.working[j]=Vector3.Lerp(a[j],b[j],frame-f-1);
                lead.mesh.vertices=lead.working; lead.mesh.RecalculateBounds();
            }
        }
        void OnDestroy() { if(rack!=null)Destroy(rack.gameObject);if(trayFinish!=null)Destroy(trayFinish);if(chestFrame!=null)Destroy(chestFrame.gameObject); if(upperFrame!=null) Destroy(upperFrame.gameObject); foreach(var mesh in meshes) Destroy(mesh); foreach(var m in materials) Destroy(m); }
    }
}
