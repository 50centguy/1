using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace BorderRepair.RepairProps.Tests
{
    public sealed partial class Berth04PlayableTests
    {
        [UnityTest]
        public IEnumerator FittedLDeskHasLevelWorktopsAndMovingDrawers()
        {
            var runtime = RepairBenchV2Runtime.Current;
            var surface = runtime.Bench.transform.Find(B1WorkshopAuthoring.SurfaceName);
            var model = surface.Find("右转 L 型维修桌");
            Assert.That(model, Is.Not.Null, "B1 loads the new desk body in the playable clinic");
            Assert.That(Vector3.Angle(model.up,Vector3.up),Is.LessThan(.05f));
            Assert.That(Vector3.Distance(model.lossyScale,Vector3.one),Is.LessThan(.001f));
            var support = model.Find("BV2_Top").GetComponent<Collider>();
            Assert.That(support,Is.Not.Null);
            var deck = model.GetComponents<BoxCollider>();
            var floorProbe = model.TransformPoint(new Vector3(-.25f,.09f,.35f));
            Physics.SyncTransforms();
            Assert.That(Physics.Raycast(floorProbe,Vector3.down,out var floor,.20f,~0,QueryTriggerInteraction.Ignore),
                Is.True, "floor under the seated work area");
            Assert.That(Mathf.Abs(model.position.y-floor.point.y),Is.LessThan(.002f), $"Desk feet / floor {floor.collider.name}");
            var samples = new System.Collections.Generic.List<float>();
            float Contact(float x,float z,bool main)
            {
                var start = model.TransformPoint(new Vector3(x,.96f,z));
                var ray = new Ray(start,Vector3.down);
                foreach(var col in main ? new[]{support} : deck)
                    if(col.enabled && col.Raycast(ray,out var hit,.1f))
                    {
                        Assert.That(hit.normal.y,Is.GreaterThan(.999f),"horizontal support normal");
                        return hit.point.y;
                    }
                Assert.Fail($"No work surface supports {x}, {z}");
                return 0f;
            }
            for(int i=0;i<7;i++)
            {
                float z=Mathf.Lerp(.15f,.85f,i/6f);
                samples.Add(Contact(.78f,z,true));
                samples.Add(Contact(.82f,z,false));
            }
            samples.Add(Contact(-1.45f,.15f,true));
            samples.Add(Contact(1.45f,-.85f,false));
            Assert.That(samples.Max()-samples.Min(), Is.LessThan(.00101f),"seam and far ends agree within 1 mm");
            Assert.That(samples.Average()-floor.point.y, Is.EqualTo(.900f).Within(.002f));
            var savedBodyPose = new Pose(model.position, model.rotation);
            try
            {
                model.SetPositionAndRotation(model.position + new Vector3(.12f,.07f,.08f),
                    Quaternion.AngleAxis(12f, Vector3.up) * model.rotation);
                Physics.SyncTransforms();
                foreach (float z in new[] {.12f,.84f})
                {
                    float expected = model.TransformPoint(new Vector3(0,.90f,z)).y;
                    Assert.That(Contact(-1.46f,z,true), Is.EqualTo(expected).Within(.001f));
                    Assert.That(Contact(1.46f,z,false), Is.EqualTo(expected).Within(.001f));
                }
            }
            finally
            {
                model.SetPositionAndRotation(savedBodyPose.position, savedBodyPose.rotation);
                Physics.SyncTransforms();
            }
            var rayInside = new Ray(model.TransformPoint(new Vector3(0,1,-.45f)),Vector3.down);
            Assert.IsFalse(deck.Concat(new[]{support}).Any(c=>c.Raycast(rayInside,out _,.8f)),"walk-in space at inside corner");
            var bridge = Object.FindFirstObjectByType<RepairPropStationBridge>();
            for(int i=1;i<=4;i++)
            {
                var drawer = runtime.FindProp("BV2_Drawer_"+i);
                Assert.IsNotNull(drawer);
                var closed = drawer.transform.position;
                drawer.Activate(bridge);
                yield return Berth04Measure.Until(()=>Vector3.Dot(drawer.transform.position-closed,-model.forward)>.20f,4f,"drawer opens outwards");
                drawer.Activate(bridge);
                yield return Berth04Measure.Until(()=>Vector3.Distance(drawer.transform.position,closed)<.002f,4f,"drawer returns");
            }
            var door=runtime.FindProp("BV2_CabinetDoor");
            Assert.IsNotNull(door);
            var rotation=door.transform.rotation;
            door.Activate(bridge);
            yield return Berth04Measure.Until(()=>Quaternion.Angle(rotation,door.transform.rotation)>70,4f,"service door opens");
            door.Activate(bridge);
            yield return Berth04Measure.Until(()=>Quaternion.Angle(rotation,door.transform.rotation)<1,4f,"service door closes");
            Berth04Measure.Append("LDesk-surfaces.txt",$"floor {floor.collider.name} {floor.point.y:F6} m; main/return contacts {samples.Min():F6}..{samples.Max():F6} m, height {samples.Average()-floor.point.y:F6} m, max difference {(samples.Max()-samples.Min())*1000:F3} mm; four drawers and door opened/closed.\n");
        }
    }
}

