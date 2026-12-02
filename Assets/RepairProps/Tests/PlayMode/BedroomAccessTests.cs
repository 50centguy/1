using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using BorderRepair.FirstOrder;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
#if UNITY_EDITOR
using Unity.Collections;
using UnityEditor;
#endif

namespace BorderRepair.RepairProps.Tests
{
    public sealed partial class BedroomAccessTests
    {
        const float DoorX = 1.90f, ClinicZ = 1.35f, BedroomZ = 3.90f;
        const float Span = .90f, Cell = .01f;
        const int Cells = 181;
        readonly Berth04PlayableTests fixture = new Berth04PlayableTests();
        readonly StringBuilder report = new StringBuilder();
        Berth04Join join;
        FirstPersonWalker walker;
        CharacterController body;
        string prefix;
        int collisionMask;

        [UnitySetUp] public IEnumerator SetUp() => fixture.SetUp();
        [UnityTearDown] public IEnumerator TearDown() => fixture.TearDown();

        [UnityTest, Timeout(240000)]
        public IEnumerator BedroomDoorRoundTrip()
        {
            bool baseline = Environment.GetEnvironmentVariable("B1_DOOR_BASELINE") == "1";
            prefix = baseline ? "bedroom-before" : "bedroom-after";
            join = Berth04Playable.Current.Join;
            walker = join.Walker;
            body = walker.GetComponent<CharacterController>();
            Assert.IsTrue(body.enabled && walker.enabled);
            collisionMask = 0;
            for (int layer = 0; layer < 32; layer++)
                if (!Physics.GetIgnoreLayerCollision(body.gameObject.layer,layer)) collisionMask |= 1 << layer;

            var oldMove = walker.ScriptedMove;
            bool oldCursor = walker.LeaveSystemCursor;
            report.Clear();
            report.AppendLine($"Mode {prefix}; north +Z; real FirstPersonWalker.ScriptedMove -> CharacterController.Move");
            try
            {
                walker.LeaveSystemCursor = true;
                if (baseline) yield return StartAt(ClinicZ,0);
                else
                {
                    yield return StartAt(.05f,0,.80f);
                    var offset=new Vector3(DoorX,0,ClinicZ)-walker.transform.position;
                    var approach=new Leg("staff aisle to clinic doorway baseline",ClinicZ,
                        Mathf.Atan2(offset.x,offset.z)*Mathf.Rad2Deg);
                    yield return Traverse(approach,preciseStop:true);
                    Assert.IsTrue(approach.Reached && approach.Supported,
                        "Player must reach the clinic baseline from the staff aisle on supported floor.");
                }
                report.AppendLine($"Standing capsule {body.bounds.size:F3}; skin {body.skinWidth:F3}; step {body.stepOffset:F3}");
                var north = new Leg("north",BedroomZ,0);
                var south = new Leg("south",ClinicZ,180);
                float clearance = MeasureOpening();
                yield return Traverse(north);
                if (!north.Reached)
                {
                    // Isolate reverse-direction collision after a failed entry. This reset never counts as a crossing.
                    report.AppendLine("North failed. South leg starts independently inside; continuous round trip = false.");
                    yield return StartAt(BedroomZ,180);
                }
                yield return Traverse(south);
                report.AppendLine($"Continuous round trip = {north.Reached && south.Reached}; floor supported both ways = {north.Supported && south.Supported}");

                // Identical optical viewpoints even if a baseline walker cannot reach the bedroom.
                // Only the camera is posed for a still. Neither still contributes a movement sample.
                Photograph("clinic-door",new Vector3(DoorX,1.57f,ClinicZ),0,6);
                Photograph("inside-door",new Vector3(DoorX,1.57f,BedroomZ),180,9);
                if (!baseline)
                {
                    Assert.IsTrue(north.Reached && south.Reached,"Standing player must walk north and back south continuously. " + prefix + "-access.txt");
                    Assert.IsTrue(north.Supported && south.Supported,"Player must remain on supported B1 floor");
                    Assert.That(clearance,Is.GreaterThanOrEqualTo(Mathf.Max(.70f,body.bounds.size.x + .10f)),
                        "Usable opening through both mesh and solid geometry, in metres");
                    // Walk back to the threshold for the oblique interior view from actual standing eye height.
                    var threshold=new Leg("return to doorway for interior view",2.94f,0);
                    yield return Traverse(threshold,preciseStop:true);
                    Assert.IsTrue(threshold.Reached && threshold.Supported,"Wide view must be shot from an accessible doorway");
                    walker.Look(-12f,13f);
                    yield return null;
                    yield return null;
                    Photograph("bedroom-wide",join.Eye.transform.position,walker.Yaw,walker.Pitch,84f);
                    Photograph("rest-door",join.Eye.transform.position,-3,14,72);
                    var inner=new Vector3(.25f,0,3.95f);
                    var direction=inner-walker.transform.position;
                    var inside=new Leg("walk to inside viewpoint",inner.z,Mathf.Atan2(direction.x,direction.z)*Mathf.Rad2Deg,inner.x);
                    yield return Traverse(inside,preciseStop:true);
                    Assert.IsTrue(inside.Reached && inside.Supported,"Player must reach the interior viewpoint.");
                    Photograph("rest-interior",join.Eye.transform.position,57,18,64);
                }
            }
            finally
            {
                walker.ScriptedMove = oldMove;
                walker.LeaveSystemCursor = oldCursor;
                Directory.CreateDirectory(Berth04Measure.OutDir);
                File.WriteAllText(Path.Combine(Berth04Measure.OutDir,prefix+"-access.txt"),report.ToString());
            }
        }

        IEnumerator StartAt(float z,float yaw,float x=DoorX)
        {
            walker.ScriptedMove = Vector2.zero;
            walker.PlaceAt(new Vector3(x,.05f,z),yaw,6);
            yield return new WaitForSecondsRealtime(.35f);
            Physics.SyncTransforms();
            join.Evaluate(join.Eye);
        }

        sealed class Leg
        {
            public readonly string Name;
            public readonly float X,Z,Yaw;
            public bool Reached, Supported = true;
            public Leg(string name,float z,float yaw,float x=DoorX) { Name=name; X=x; Z=z; Yaw=yaw; }
        }

        IEnumerator Traverse(Leg leg,bool preciseStop=false)
        {
            walker.Look(leg.Yaw,6);
            var start = walker.transform.position;
            Vector3 forward=Quaternion.Euler(0,leg.Yaw,0)*Vector3.forward;
            Vector3 right=Vector3.Cross(Vector3.up,forward);
            var target=new Vector3(leg.X,0,leg.Z);
            float furthest=0, lastSample=-1, startTime=Time.realtimeSinceStartup, progressTime=startTime;
            report.AppendLine($"{leg.Name} starting feet {start:F3}, goal ({leg.X:F2}, 0, {leg.Z:F2})");
            walker.ScriptedMove = Vector2.up;
            try
            {
                while (true)
                {
                    var p=walker.transform.position;
                    float advance=Vector3.Dot(p-start,forward);
                    float remaining=Vector3.Dot(target-p,forward);
                    float lateral=Mathf.Abs(Vector3.Dot(target-p,right));
                    float now=Time.realtimeSinceStartup;
                    if (advance-lastSample>=.20f)
                    {
                        leg.Supported &= Floor(p,leg.Name);
                        lastSample=advance;
                    }
                    if (remaining <= (preciseStop ? .015f : .055f))
                    {
                        leg.Reached = lateral<.12f && Mathf.Abs(p.y)<.15f;
                        break;
                    }
                    if (advance>furthest+.012f) { furthest=advance; progressTime=now; }
                    if (now-progressTime>2.5f || now-startTime>30 || p.y < -.3f || lateral>.12f) break;
                    if (preciseStop) walker.ScriptedMove=Vector2.up*Mathf.Clamp01(remaining/.10f);
                    yield return null;
                }
            }
            finally { walker.ScriptedMove=Vector2.zero; }
            yield return null;
            var end=walker.transform.position;
            leg.Supported &= Floor(end,leg.Name+" end");
            report.AppendLine($"{leg.Name} achieved {end:F3}; displacement {(end-start):F3}; reached {leg.Reached}; grounded {body.isGrounded}");
            if (!leg.Reached) Obstructions(end,forward);
        }

        bool Floor(Vector3 feet,string label)
        {
            var origin=feet+Vector3.up*.16f;
            var hits=Physics.RaycastAll(origin,Vector3.down,1f,collisionMask,QueryTriggerInteraction.Ignore);
            var floor=hits.Where(h=>Solid(h.collider) && h.normal.y>.65f).OrderBy(h=>h.distance).FirstOrDefault();
            if (!floor.collider) { report.AppendLine($"{label} feet {feet:F3}; no supporting floor"); return false; }
            float gap=feet.y-floor.point.y;
            report.AppendLine($"{label} feet {feet:F3}; floor {PathOf(floor.collider.transform)} y={floor.point.y:F3}, gap={gap:F3}");
            return Mathf.Abs(floor.point.y)<.12f && Mathf.Abs(gap)<.12f;
        }

        bool Solid(Collider c) => c!=body && !c.transform.IsChildOf(walker.transform) && !Physics.GetIgnoreCollision(body,c);
        static string PathOf(Transform t) => t.parent ? PathOf(t.parent)+"/"+t.name : t.gameObject.scene.name+"/"+t.name;

        void Obstructions(Vector3 feet,Vector3 forward)
        {
            var b=body.bounds;
            float r=b.extents.x;
            var low=new Vector3(b.center.x,b.min.y+r+.025f,b.center.z);
            var high=new Vector3(b.center.x,b.max.y-r,b.center.z);
            var hits=Physics.CapsuleCastAll(low,high,r,forward,.65f,collisionMask,QueryTriggerInteraction.Ignore);
            foreach (var hit in hits.Where(h=>Solid(h.collider)).OrderBy(h=>h.distance))
                report.AppendLine($"Ahead collider {PathOf(hit.transform)} ({hit.collider.GetType().Name}), distance {hit.distance:F3}");
            var bounds=new Bounds(feet+Vector3.up*(b.extents.y+.025f)+forward*.30f,new Vector3(2*r+.08f,b.size.y,.84f));
            foreach (var c in Physics.OverlapBox(bounds.center,bounds.extents,Quaternion.identity,collisionMask,QueryTriggerInteraction.Ignore).Where(Solid))
                report.AppendLine("Contact volume collider "+PathOf(c.transform));
            foreach (var r0 in UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
                if (Visible(r0) && bounds.Intersects(r0.bounds))
                    report.AppendLine("Nearby renderer bounds "+PathOf(r0.transform));
        }

        static bool Visible(Renderer r) => r.enabled && !r.forceRenderingOff && r.gameObject.activeInHierarchy;

        float MeasureOpening()
        {
            var renderers=UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None);
            var jambs=renderers.Where(r=>r.name=="Door jamb" && Mathf.Abs(r.bounds.center.x-DoorX)<1.2f &&
                Mathf.Abs(r.bounds.center.z-2.72f)<.65f).OrderBy(r=>r.bounds.center.x).ToArray();
            float z0=2.54f,z1=2.92f;
            if (jambs.Length==2)
            {
                var leftJamb=jambs[0].bounds; var rightJamb=jambs[1].bounds;
                z0=Mathf.Min(leftJamb.min.z,rightJamb.min.z)-.08f; z1=Mathf.Max(leftJamb.max.z,rightJamb.max.z)+.10f;
                report.AppendLine($"Jamb inner faces x={leftJamb.max.x:F3}..{rightJamb.min.x:F3}; frame clear width {rightJamb.min.x-leftJamb.max.x:F3} m");
            }
            var zone=new Bounds(new Vector3(DoorX,(body.bounds.size.y+.04f)*.5f,(z0+z1)*.5f),
                new Vector3(Span*2,body.bounds.size.y-.04f,z1-z0));
            report.AppendLine($"Standing clearance surveyed across z={z0:F3}..{z1:F3}, y={zone.min.y:F3}..{zone.max.y:F3}, step {Cell:F2} m");
            var physics=new bool[Cells];
            var visible=new bool[Cells];
            var names=new HashSet<string>();
            for (int i=0;i<Cells;i++)
            {
                float x=DoorX-Span+i*Cell;
                var c=new Vector3(x,zone.center.y,zone.center.z);
                foreach (var hit in Physics.OverlapBox(c,new Vector3(Cell*.5f,zone.extents.y,zone.extents.z),
                    Quaternion.identity,collisionMask,QueryTriggerInteraction.Ignore).Where(Solid))
                {
                    physics[i]=true;
                    names.Add(PathOf(hit.transform)+" ("+hit.GetType().Name+")");
                }
            }
            foreach (var name in names.OrderBy(n=>n)) report.AppendLine("Threshold collider "+name);
#if UNITY_EDITOR
            var edges=new List<(float left,float right,string owner)>();
            foreach (var r in renderers.Where(r=>Visible(r) && r.bounds.Intersects(zone)))
                MarkGeometry(r,zone,visible,edges);
            float left=edges.Where(e=>float.IsFinite(e.left)).Select(e=>e.left).DefaultIfEmpty(DoorX-zone.min.x).Min();
            float right=edges.Where(e=>float.IsFinite(e.right)).Select(e=>e.right).DefaultIfEmpty(zone.max.x-DoorX).Min();
            string Owners(IEnumerable<string> paths) => string.Join(" | ",paths.DefaultIfEmpty("survey edge"));
            report.AppendLine($"Exact visible opening x=[{DoorX-left:F4}, {DoorX+right:F4}], width={left+right:F4} m, centre x={DoorX:F3}");
            report.AppendLine($"  left {left:F4} m limited by "+Owners(edges.Where(e=>Mathf.Abs(e.left-left)<.00001f).Select(e=>e.owner)));
            report.AppendLine($"  right {right:F4} m limited by "+Owners(edges.Where(e=>Mathf.Abs(e.right-right)<.00001f).Select(e=>e.owner)));
#endif
            float physical=ClearWidth(physics), visual=ClearWidth(visible);
            float combined=ClearWidth(physics.Zip(visible,(a,b)=>a||b).ToArray());
            report.AppendLine($"Contiguous opening around x={DoorX:F2}: collider {physical:F2} m; visible mesh {visual:F2} m; combined {combined:F2} m; player diameter {body.bounds.size.x:F2} m");
            return combined;
        }

        static float ClearWidth(bool[] blocked)
        {
            int mid=blocked.Length/2;
            if (blocked[mid]) return 0;
            int lo=mid, hi=mid;
            while (lo>0 && !blocked[lo-1]) lo--;
            while (hi+1<blocked.Length && !blocked[hi+1]) hi++;
            return (hi-lo)*Cell; // conservative centre-to-centre span
        }

#if UNITY_EDITOR
        // Intersect triangles with the doorway's standing-height slab. A combined wall mesh can
        // have bounds across the entire door while its triangles actually frame a clear opening.
        void MarkGeometry(MeshRenderer renderer,Bounds zone,bool[] blocked,List<(float left,float right,string owner)> edges)
        {
            var filter=renderer.GetComponent<MeshFilter>();
            if (!filter || !filter.sharedMesh) return;
            var mesh=filter.sharedMesh;
            using (var data=MeshUtility.AcquireReadOnlyMeshData(mesh))
            using (var vertices=new NativeArray<Vector3>(mesh.vertexCount,Allocator.Temp))
            {
                var src=data[0];
                src.GetVertices(vertices);
                var matrix=renderer.localToWorldMatrix;
                var world=new Vector3[vertices.Length];
                for (int i=0;i<world.Length;i++) world[i]=matrix.MultiplyPoint3x4(vertices[i]);
                var a=new Vector3[8]; var b=new Vector3[8];
                var spans=new List<(float lo,float hi)>();
                float min=zone.min.x, max=zone.max.x;
                var low=zone.min; var high=zone.max;
                int start=renderer.isPartOfStaticBatch ? renderer.subMeshStartIndex : 0;
                int end=renderer.isPartOfStaticBatch ? Mathf.Min(src.subMeshCount,start+renderer.sharedMaterials.Length) : src.subMeshCount;
                Assert.That(start,Is.InRange(0,src.subMeshCount),"Submesh offset of "+PathOf(renderer.transform));
                for (int sub=start;sub<end;sub++)
                {
                    var sm=src.GetSubMesh(sub);
                    if (sm.topology!=MeshTopology.Triangles || sm.indexCount==0) continue;
                    using (var indices=new NativeArray<int>(sm.indexCount,Allocator.Temp))
                    {
                        src.GetIndices(indices,sub,true); // indices include this submesh's base vertex
                        for (int k=0;k<indices.Length;k+=3)
                        {
                            a[0]=world[indices[k]]; a[1]=world[indices[k+1]]; a[2]=world[indices[k+2]];
                            int n=Clip(a,3,b,1,low.y,true);
                            n=Clip(b,n,a,1,high.y,false);
                            n=Clip(a,n,b,2,low.z,true);
                            n=Clip(b,n,a,2,high.z,false);
                            if (n==0) continue;
                            float x0=a[0].x,x1=x0;
                            for (int j=1;j<n;j++) {x0=Mathf.Min(x0,a[j].x); x1=Mathf.Max(x1,a[j].x);}
                            if (x1<min || x0>max) continue;
                            spans.Add((Mathf.Max(min,x0),Mathf.Min(max,x1)));
                        }
                    }
                }
                if (spans.Count==0) return;
                spans.Sort((p,q)=>p.lo.CompareTo(q.lo));
                var occupied=new List<string>();
                float leftGap=float.PositiveInfinity,rightGap=float.PositiveInfinity;
                for (int i=0;i<spans.Count;i++)
                {
                    var (lo,hi)=spans[i];
                    while (i+1<spans.Count && spans[i+1].lo<=hi+.000001f)
                        hi=Mathf.Max(hi,spans[++i].hi);
                    occupied.Add($"[{lo:F4}, {hi:F4}]");
                    if (lo<=DoorX) leftGap=Mathf.Min(leftGap,Mathf.Max(0,DoorX-hi));
                    if (hi>=DoorX) rightGap=Mathf.Min(rightGap,Mathf.Max(0,lo-DoorX));
                    int first=Mathf.Clamp(Mathf.CeilToInt((lo-min)/Cell-.5f),0,Cells-1);
                    int last=Mathf.Clamp(Mathf.FloorToInt((hi-min)/Cell+.5f),0,Cells-1);
                    for (int j=first;j<=last;j++) blocked[j]=true;
                }
                string owner=PathOf(renderer.transform)+" #"+renderer.GetInstanceID();
                edges.Add((leftGap,rightGap,owner));
                string Gap(float value) => float.IsFinite(value) ? $"{value:F4} m" : "clear to survey edge";
                report.AppendLine($"Threshold renderer {owner} [{mesh.name}], staticBatch={renderer.isPartOfStaticBatch}, submeshes=[{start},{end})/{src.subMeshCount}");
                report.AppendLine($"  occupied x={string.Join(" + ",occupied)}; clearance from {DoorX:F3}: left {Gap(leftGap)}, right {Gap(rightGap)}");
            }
        }

        static int Clip(Vector3[] source,int n,Vector3[] dest,int axis,float limit,bool above)
        {
            if (n==0) return 0;
            var last=source[n-1]; int count=0;
            float d0=above ? last[axis]-limit : limit-last[axis];
            for (int i=0;i<n;i++)
            {
                var next=source[i]; float d1=above ? next[axis]-limit : limit-next[axis];
                if ((d0<0)!=(d1<0)) dest[count++]=Vector3.LerpUnclamped(last,next,d0/(d0-d1));
                if (d1>=0) dest[count++]=next;
                last=next; d0=d1;
            }
            return count;
        }
#endif
        void Photograph(string name,Vector3 position,float yaw,float pitch,float? verticalFov=null)
        {
            var cam=join.Eye;
            var t=cam.transform;
            var saved=new Pose(t.position,t.rotation);
            float savedFov=cam.fieldOfView;
            try
            {
                t.SetPositionAndRotation(position,Quaternion.Euler(pitch,yaw,0));
                cam.fieldOfView=verticalFov ?? walker.Fov;
                string file=prefix+"-"+name+".jpg";
                Berth04Measure.Frame(cam,file,()=>join.Evaluate(cam));
                report.AppendLine($"Fixed player camera {file}: eye {position:F3}, yaw {yaw}, pitch {pitch}, FOV {cam.fieldOfView:F2}");
            }
            finally { cam.fieldOfView=savedFov; t.SetPositionAndRotation(saved.position,saved.rotation); join.Evaluate(cam); }
        }
    }
}
