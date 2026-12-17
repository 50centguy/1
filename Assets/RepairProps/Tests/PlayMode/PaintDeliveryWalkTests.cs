using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using BorderRepair.TwoNight;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object=UnityEngine.Object;

namespace BorderRepair.RepairProps.Tests
{
    public sealed partial class Berth04PlayableTests
    {
        [UnityTest, Timeout(240000)]
        public IEnumerator PaintOperatorReceivesDeliveryWithoutContact()
        {
            var join=Berth04Playable.Current.Join;
            var walker=join.Walker;
            var cc=walker.GetComponent<CharacterController>();
            var clinic=Object.FindFirstObjectByType<UnifiedClinicDirector>();
            var bot=ClinicAssistantRuntime.Current;
            var tray=Object.FindFirstObjectByType<TrayIncident>().Tray;
            var log=new StringBuilder();
            var paint=new Vector3(-.60f,0,1.54f);
            var home=bot.Robot.position;
            walker.PlaceAt(new Vector3(0,.05f,-2.25f),0);
            yield return null;
            foreach(var p in new[]{new Vector3(1.95f,0,-2.30f),new Vector3(2f,0,-.35f),
                       new Vector3(.6f,0,.1f), new Vector3(.14f,0,1.24f),paint})
                yield return WalkTo(cc,walker,p,"approach",log);
            for(int i=0;i<32;i++){
                var delta=paint-walker.transform.position;delta.y=0;if(delta.magnitude<.02f)break;
                cc.Move(Vector3.ClampMagnitude(delta,.018f)+Vector3.down*.004f);
                yield return null;
            }
            var feet=walker.transform.position;
            Assert.That(Vector2.Distance(new Vector2(feet.x,feet.z), new Vector2(paint.x,paint.z)), Is.LessThan(.05f));
            var cart=ClinicSupplies.Products.OrderBy(p=>p.Price).Take(1).ToDictionary(p=>p.Id,p=>1);
            Assert.That(ClinicSupplies.Purchase(clinic.State,cart,Guid.NewGuid().ToString("N"),out var why),Is.True,why);
            yield return Berth04Measure.Until(()=>bot.Busy,15,"purchase triggered delivery");
            var moving=bot.Robot.GetComponentsInChildren<Renderer>(true).Concat(tray.GetComponentsInChildren<Renderer>(true))
                .Where(r=>r is MeshRenderer || r is SkinnedMeshRenderer).Distinct().ToList();
            var crate=GameObject.Find("UNIT07_PartsCrate");
            Assert.IsNotNull(crate);
            moving.AddRange(crate.GetComponentsInChildren<Renderer>(true));
            var hit=GameObject.Find("UNIT07_AssistantHitbox").GetComponent<Collider>();
            var hood=GameObject.Find("B1 Paint Booth");
            Assert.IsNotNull(hood);
            var stock=GameObject.Find("Plank on blocks under the floor stock");
            var visibleStock=stock.GetComponentsInChildren<MeshRenderer>().Where(r=>r.enabled&&!r.forceRenderingOff).ToArray();
            var plank=visibleStock.Single(r=>r.name.StartsWith("Plank",StringComparison.Ordinal)).bounds;
            foreach(var block in visibleStock.Where(r=>r.name=="Block"||r.name=="Block - movable")){
                Assert.That(Mathf.Abs(block.bounds.center.x-plank.center.x),Is.LessThan(.015f),"floor-stock block under plank");
                Assert.That(Mathf.Abs(block.bounds.max.y-plank.min.y),Is.LessThan(.015f),"floor-stock block supports plank");
            }
            var plankSolid=GameObject.Find("Solid - Plank on blocks under the floor stock").GetComponent<Collider>();
            Assert.That(Mathf.Abs(plank.center.x-plankSolid.bounds.center.x),Is.LessThan(.015f),"visible floor stock aligned with player collision");
            var walls=hood.GetComponentsInChildren<Renderer>();
            var left=InFrame(walls.Single(r=>r.name=="Left splash cheek"), hood.transform);
            var right=InFrame(walls.Single(r=>r.name=="Right splash cheek"), hood.transform);
            var pan=InFrame(walls.Single(r=>r.name=="Spill pan"), hood.transform);
            var usable=right.min.x-left.max.x;
            log.AppendLine($"paint booth measured outer width {pan.size.x:F3}, clear opening {usable:F3}, pan depth {pan.size.z:F3}");
            Assert.That(usable,Is.GreaterThan(.8f));
            var hoodBounds=hood==null?Array.Empty<Bounds>():hood.GetComponentsInChildren<Renderer>().Select(r=>r.bounds).ToArray();
            int frames=0; float nearest=20,hitGap=20,hoodGap=20; string nearestName=""; bool sawTray=false;
            float maxHeight=0;
            string tallest="";
            var path=new StringBuilder("time,x,y,z,tray,dropped\n");
            float start=Time.realtimeSinceStartup, nextSample=0;
            while(bot.Busy && Time.realtimeSinceStartup-start<100){
                sawTray|=tray.Taken;
                foreach(var r in moving){
                    if(!r || !r.enabled||!r.gameObject.activeInHierarchy)continue;
                    var b=r.bounds;float g=HorizontalGap(b,cc);
                    if(b.max.y>maxHeight){maxHeight=b.max.y;tallest=r.name;}
                    if(g<nearest){nearest=g;nearestName=r.name;}
                    foreach(var hb in hoodBounds)hoodGap=Mathf.Min(hoodGap,Vector3.Max(Vector3.zero,Vector3.Max(b.min-hb.max,hb.min-b.max)).magnitude);
                }
                hitGap=Mathf.Min(hitGap,HorizontalGap(hit.bounds,cc));
                float t=Time.realtimeSinceStartup-start;
                if(t>=nextSample){
                    nextSample=t+.12f;var p=bot.Robot.position;
                    path.AppendLine($"{t:F3},{p.x:F3},{p.y:F3},{p.z:F3},{tray.Taken},{bot.Hauls}");
                }
                frames++;yield return null;
            }
            var atEnd=walker.transform.position;
            log.AppendLine($"home {home:F3}, paint {feet:F3}, displacement {Vector3.Distance(feet,atEnd):F3}, frames {frames}, sampled radius {cc.radius:F3}");
            var stationMeshes=Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None)
                .Where(r=>r.enabled && (r.name.Contains("Booth") || r.name.Contains("hood") || r.name.Contains("Hood") || r.name.Contains("Worktop") || r.name.Contains("Wing"))).ToArray();
            foreach(var r in stationMeshes.Where(r=>r.bounds.center.y<2.55f && r.bounds.center.y>.4f && r.bounds.center.z>1.46f && r.bounds.center.z<2.7f && r.bounds.center.x>-1.98f && r.bounds.center.x<.1f))
                log.AppendLine("fit geometry "+r.name+" "+r.bounds.min.ToString("F3")+" .. "+r.bounds.max.ToString("F3"));
            log.AppendLine($"hauls {bot.Hauls}, home error {Vector3.Distance(bot.Robot.position,home):F4}, tray carried {sawTray}, tray returned {!tray.Taken}");
            log.AppendLine($"flight envelope top {maxHeight:F3} ({tallest}), layout ceiling {ClinicLayout.Active.ceiling:F3}");
            log.AppendLine($"visual signed gap {nearest:F4} ({nearestName}), body collider signed gap {hitGap:F4}, hood gap {hoodGap:F4} ({hoodBounds.Length} meshes)");
            if(bot.BenchCrate!=null)log.AppendLine($"delivered crate {bot.BenchCrate.transform.position:F3}");
            Directory.CreateDirectory(Berth04Measure.OutDir);
            File.WriteAllText(Path.Combine(Berth04Measure.OutDir,"delivery-check.txt"),log.ToString());
            File.WriteAllText(Path.Combine(Berth04Measure.OutDir,"delivery-trajectory.csv"),path.ToString());
            Assert.That(bot.Hauls,Is.EqualTo(1));Assert.IsNotNull(bot.BenchCrate);
            Assert.That(Quaternion.Angle(bot.BenchCrate.transform.rotation, clinic.WorkbenchRotation), Is.LessThan(.1f),
                "settled crate keeps its authored-table delivery orientation");
            var workSurface=GameObject.Find("BV2_Top").GetComponent<Renderer>().bounds;
            var delivered=bot.BenchCrate.GetComponentsInChildren<Renderer>().Select(r=>r.bounds).ToArray();
            var footprint=delivered[0];
            foreach(var part in delivered)footprint.Encapsulate(part);
            var edgeMargin=Mathf.Min(footprint.min.x-workSurface.min.x,workSurface.max.x-footprint.max.x,
                footprint.min.z-workSurface.min.z,workSurface.max.z-footprint.max.z);
            log.AppendLine($"package on repair top: edge margin {edgeMargin:F3}, base above support {footprint.min.y-workSurface.max.y:F3}");
            Assert.That(edgeMargin,Is.GreaterThan(.005f));
            Assert.That(Mathf.Abs(footprint.min.y-workSurface.max.y),Is.LessThan(.01f));
            Assert.IsTrue(sawTray && !tray.Taken && !bot.Busy);
            Assert.That(Vector3.Distance(home,bot.Robot.position),Is.LessThan(.005f));
            Assert.That(nearest,Is.GreaterThan(.02f));Assert.That(hitGap,Is.GreaterThan(.02f));
            Assert.That(hoodGap,Is.GreaterThan(.02f),"delivery geometry must stay clear of the spray hood");
            Assert.That(Vector3.Distance(feet,atEnd),Is.LessThan(.05f));
            yield return WalkTo(cc,walker,new Vector3(.3f,0,.5f),"leave paint bay",log);
            yield return WalkTo(cc,walker,new Vector3(2f,0,-.35f),"back to staff gate",log);
            File.WriteAllText(Path.Combine(Berth04Measure.OutDir,"delivery-check.txt"),log.ToString());
            File.AppendAllText(Path.Combine(Berth04Measure.OutDir,"delivery-check.txt"),
                $"dock rotation {bot.Robot.eulerAngles:F2}, mesh and hitbox signed clearance in metres\n");
            // A second actual supply purchase while the player crosses the side aisle.
            int firstCount=bot.Hauls;
            yield return WalkTo(cc,walker,new Vector3(1.20f,0,-.28f),"staff lane start",log);
            Assert.That(ClinicSupplies.Purchase(clinic.State,cart,Guid.NewGuid().ToString("N"),out why),Is.True,why);
            yield return Berth04Measure.Until(()=>bot.Busy,15,"second order picked up");
            var nextCrate=Object.FindObjectsByType<Transform>(FindObjectsSortMode.None)
                .Single(t=>t.name=="UNIT07_PartsCrate" && t.gameObject!=bot.BenchCrate);
            var movingAgain=bot.Robot.GetComponentsInChildren<Renderer>(true)
                .Concat(tray.GetComponentsInChildren<Renderer>(true))
                .Concat(nextCrate.GetComponentsInChildren<Renderer>(true))
                .Where(r=>r is MeshRenderer || r is SkinnedMeshRenderer).Distinct().ToArray();
            bool reachedCounter=false,crossing=false,arrived=false;float laneGap=10, loadedGap=10;int movingFrames=0,loadedWalkingFrames=0;var far=new Vector3(1.20f,0,1.28f);
            string closestPair="";
            start=Time.realtimeSinceStartup;
            while(bot.Busy && Time.realtimeSinceStartup-start<100){
                var l=ClinicLayout.Active;
                var pickupDistance=Vector3.Distance(bot.Robot.position,l.counterHover);
                if(pickupDistance<.12f)reachedCounter=true;
                if(reachedCounter && pickupDistance>.18f && bot.Hauls==firstCount)crossing=true;
                if(crossing && !arrived){
                    var delta=far-walker.transform.position;delta.y=0;
                    if(delta.magnitude<.045f)arrived=true;
                    else{
                        cc.Move(delta.normalized*Mathf.Min(delta.magnitude,Mathf.Max(.0005f,Time.deltaTime)*.55f)+Vector3.down*.001f);
                        movingFrames++;
                        if(bot.Hauls==firstCount){
                            loadedWalkingFrames++;
                            if(loadedWalkingFrames==12){
                                var eye=join.Eye;
                                var original=eye.transform.rotation;
                                eye.transform.LookAt(bot.Robot.position+Vector3.up*.20f);
                                try{Berth04Measure.Frame(eye,"05-delivery.jpg",()=>join.Evaluate(eye));}
                                finally{eye.transform.rotation=original;join.Evaluate(eye);}
                            }
                        }
                    }
                }
                float gap=HorizontalGap(hit.bounds,cc);
                foreach(var r in movingAgain)if(r && r.enabled && r.gameObject.activeInHierarchy)
                    gap=Mathf.Min(gap,HorizontalGap(r.bounds,cc));
                if(gap<laneGap){
                    laneGap=gap;
                    closestPair=$"player {walker.transform.position:F3}, robot {bot.Robot.position:F3}, delivered {bot.Hauls}";
                }
                if(crossing && bot.Hauls==firstCount)loadedGap=Mathf.Min(loadedGap,gap);
                yield return null;
            }
            File.AppendAllText(Path.Combine(Berth04Measure.OutDir,"delivery-check.txt"),
                $"staff lane: from (1.20,-0.28) to {walker.transform.position:F3}, reached={arrived}, travelled frames={movingFrames}, walking while loaded={loadedWalkingFrames}, minimum={laneGap:F3}, during loaded leg={loadedGap:F3}, total delivered={bot.Hauls}, back at dock={Vector3.Distance(home,bot.Robot.position):F4}\n");
            File.AppendAllText(Path.Combine(Berth04Measure.OutDir,"delivery-check.txt"),"closest pass "+closestPair+"\n");
            if(!arrived){
                var blockers=Physics.OverlapBox(cc.bounds.center+Vector3.forward*.15f,new Vector3(.22f,.65f,.3f),Quaternion.identity,~0,QueryTriggerInteraction.Ignore);
                foreach(var obstacle in blockers)
                    File.AppendAllText(Path.Combine(Berth04Measure.OutDir,"delivery-check.txt"),$"near player: {obstacle.name} {obstacle.bounds.min:F2} .. {obstacle.bounds.max:F2}\n");
            }
            Assert.That(arrived && loadedWalkingFrames>0 && !bot.Busy && !tray.Taken);
            Assert.That(bot.Hauls,Is.EqualTo(firstCount+1));
            Assert.That(Vector3.Distance(home,bot.Robot.position),Is.LessThan(.005f));
            Assert.That(laneGap,Is.GreaterThan(0));
        }

        // Opening width and depth are measured along the booth axes even after a Scene rotation.
        static Bounds InFrame(Renderer part, Transform frame)
        {
            var local = part.localBounds;
            var toFrame = frame.worldToLocalMatrix * part.localToWorldMatrix;
            var bounds = new Bounds(toFrame.MultiplyPoint3x4(local.center), Vector3.zero);
            for (var corner = 0; corner < 8; corner++)
            {
                var offset = new Vector3((corner & 1) == 0 ? -1f : 1f, (corner & 2) == 0 ? -1f : 1f,
                    (corner & 4) == 0 ? -1f : 1f);
                bounds.Encapsulate(toFrame.MultiplyPoint3x4(local.center + Vector3.Scale(local.extents, offset)));
            }
            return bounds;
        }

        static float HorizontalGap(Bounds b,CharacterController cc)
        {
            if(b.max.y<cc.bounds.min.y || b.min.y>cc.bounds.max.y) return float.PositiveInfinity;
            var point=cc.bounds.center;point.y=b.center.y;
            return Mathf.Sqrt(b.SqrDistance(point))-cc.radius;
        }
    }
}
