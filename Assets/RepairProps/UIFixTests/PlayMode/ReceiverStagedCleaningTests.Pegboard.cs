#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using BorderRepair.TwoNight;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;
using Object=UnityEngine.Object;

namespace BorderRepair.RepairProps.UI.Tests
{
    public sealed partial class ReceiverStagedCleaningTests
    {
        [UnityTest,Timeout(180000)]
        public IEnumerator Pegboard18MountedPropsAndHandClearance()
        {
            var lang=GameLocalization.Language;
            GameLocalization.Select(GameLanguage.Japanese);
            try { yield return CheckPegboard18(); }
            finally { GameLocalization.Select(lang); }
        }

        // A tilted screwdriver spans a much larger axis-aligned box than its shaft.
        // Test its convex envelope against the actual triangles, including open tray walls.
        static void AssertHeldClear(MeshRenderer held,MeshRenderer obstacle)
        {
            if (!held.bounds.Intersects(obstacle.bounds)) return;
            MeshCollider Probe(MeshRenderer visual,bool convex)
            {
                var go=new GameObject("Clearance probe");
                go.transform.SetParent(visual.transform,false);
                var probe=go.AddComponent<MeshCollider>();
                probe.enabled=false;
                probe.convex=convex;
                probe.sharedMesh=visual.GetComponent<MeshFilter>().sharedMesh;
                return probe;
            }
            var a=Probe(held,true);
            var b=Probe(obstacle,false);
            try
            {
                bool penetrates=Physics.ComputePenetration(a,a.transform.position,a.transform.rotation,
                    b,b.transform.position,b.transform.rotation,out _,out float depth);
                Assert.False(penetrates && depth>.0005f,
                    $"held {held.name} intersects {obstacle.name} by {depth:F4} m ({held.bounds} / {obstacle.bounds})");
            }
            finally { Object.DestroyImmediate(a.gameObject); Object.DestroyImmediate(b.gameObject); }
        }

        IEnumerator CheckPegboard18()
        {
            string folder=Path.Combine(Environment.GetEnvironmentVariable("EXTERIOR_OUT") ?? "Temp","Pegboard18");
            Directory.CreateDirectory(folder);
            Assert.IsTrue(clinic.Interact(ClinicTradeAction.Receive),clinic.LastMessage);
            clinic.Counter.DismissDialogue();
            Assert.IsTrue(clinic.PlaceOnBench());
            var inspector=clinic.Station.Inspector;
            var bridge=inspector.CurrentItem.GetComponent<RepairPropStationBridge>();
            yield return Until(()=>bridge.CanInteract,"receiver ready");
            var bench=RepairBenchV2Runtime.Current;
            var presentation=bridge.BenchPresentation;
            var camera=inspector.ViewCamera;
            var board=bench.Bench.GetComponentsInChildren<Transform>().Single(t=>t.name==B1PegboardLayout.RootName);
            var kit=board.parent;
            var desk=kit.parent;
            foreach (Transform item in board)
            {
                var r=item.GetComponentsInChildren<MeshRenderer>().FirstOrDefault();
                if(r) Debug.Log($"[Peg18] {item.name} foot={item.localPosition:F3} size={r.bounds.size:F3} mat={r.sharedMaterial.name}");
            }
            var readout=board.GetComponentInChildren<UnityEngine.UI.Text>();
            yield return new WaitForSecondsRealtime(.6f);
            Assert.That(readout.text,Does.EndWith(" A"));
            Assert.AreNotEqual("0.000 A",readout.text);
            void Run(string id)
            {
                var cmd=bridge.Flow.Definition.FindCommand(id);
                Assert.IsTrue(bridge.SelectTarget(cmd.target),id);
                Assert.IsTrue(bridge.ExecuteFromPanel(id),id+" "+bridge.Flow.LastFeedback);
            }
            Run("test.signal"); Run("test.identity"); Run("power.off"); Run("fixture.disconnect");
            foreach(int i in Enumerable.Range(1,4)) Run("remove.RX_CoverScrew_0"+i);
            yield return Until(()=>!presentation.IsAnimating,"screws parked");
            Run("cover.remove");
            yield return Until(()=>!presentation.IsAnimating,"cover parked");
            Assert.IsTrue(presentation.TryFlipReceiverCover());
            yield return Until(()=>!presentation.IsFlippingReceiverCover,"cover flipped");
            RepairPropWorkspaceLayout.AutoHide=true;
            RepairPropWorkspaceLayout.Pinned=false;
            // Removing the cover automatically equips the opening tool. Park it with the actual right-click.
            var park=new Vector2(640,420);
            yield return Move(new MouseState{position=park}.WithButton(MouseButton.Right));
            yield return Move(new MouseState{position=park});
            yield return Until(()=>!bench.Props.Any(p=>p.InHand),"hand cleared before measuring the parked tools");
            yield return Move(new MouseState{position=new Vector2(775,240)});
            yield return new WaitForSecondsRealtime(1.4f);
            yield return Until(()=>bridge.ContextPanel.Shown<.05f,"right side of mat visible to repair camera");
            yield return view.Capture(Path.Combine(folder,"player-repair.png"));
            var wide=Berth04Playable.Current.Join.Eye;
            var savedPose=new Pose(wide.transform.position,wide.transform.rotation);
            var savedFov=wide.fieldOfView; var savedTarget=wide.targetTexture; var active=RenderTexture.active;
            var rt=RenderTexture.GetTemporary(1920,1080,24);
            var photo=new Texture2D(1920,1080,TextureFormat.RGB24,false);
            try
            {
                var eye=new Vector3(.94f,1.66f,-.85f);
                wide.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(new Vector3(-1.27f,.83f,1.18f)-eye));
                wide.fieldOfView=61; wide.targetTexture=rt; wide.aspect=16f/9;
                Berth04Playable.Current.Join.Evaluate(wide); wide.Render();
                RenderTexture.active=rt; photo.ReadPixels(new Rect(0,0,1920,1080),0,0); photo.Apply();
                File.WriteAllBytes(Path.Combine(folder,"room-corner.png"),photo.EncodeToPNG());
            }
            finally
            {
                wide.targetTexture=savedTarget; RenderTexture.active=active; wide.ResetAspect(); wide.fieldOfView=savedFov;
                wide.transform.SetPositionAndRotation(savedPose.position,savedPose.rotation);
                Berth04Playable.Current.Join.Evaluate(wide);
                RenderTexture.ReleaseTemporary(rt); Object.Destroy(photo);
            }
            Assert.That(readout.text,Is.EqualTo("STBY"));
            Assert.IsTrue(presentation.AllSlotsFit,"parking for detached parts");
            Assert.False(board.GetComponentsInChildren<Collider>(true).Any(c=>c.enabled),"dressing intercepts picking");
            Assert.AreEqual(12,board.Cast<Transform>().Count(o=>char.IsDigit(o.name[0])),"11 models, second case stacked");
            var old=desk.parent.Find("外部测试仪");
            Assert.IsTrue(old.GetComponentsInChildren<Renderer>(true).All(r=>!r.enabled||r.forceRenderingOff),"visible analog fixture");
            foreach(var tool in bench.Props.Where(p=>p.Kind==RepairBenchPropKind.Tool && p.gameObject.activeInHierarchy))
                foreach(var mesh in tool.GetComponentsInChildren<MeshRenderer>().Where(r=>r.enabled&&!r.forceRenderingOff))
                {
                    foreach(var other in board.GetComponentsInChildren<MeshRenderer>())
                        Assert.IsFalse(mesh.bounds.Intersects(other.bounds),tool.name+" touches "+other.name);
                    foreach(var part in presentation.ParkingRoot.GetComponentsInChildren<MeshRenderer>().Where(r=>r.enabled))
                        Assert.IsFalse(mesh.bounds.Intersects(part.bounds),tool.name+" touches parked "+part.name);
                }
            var driver=bench.FindProp("BV2_Tool_Screwdriver");
            var spudger=bench.FindProp("BV2_Tool_Spudger");
            var activeTools=new[]{driver,spudger,driver};
            var rests=Object.FindFirstObjectByType<B1BenchToolRestPoints>();
            Assert.IsTrue(rests.TryGetPose(driver.name,out var driverPose));
            Assert.IsTrue(rests.TryGetPose(spudger.name,out var spudgerPose));
            var home=new[]{driverPose.position,spudgerPose.position};
            var center=(Vector2)camera.WorldToScreenPoint(inspector.CurrentItem.transform.position);
            for(int i=0;i<activeTools.Length;i++)
            {
                var tool=activeTools[i];
                yield return Pick(tool,camera,bridge);
                yield return Move(new MouseState{position=center});
                yield return Until(()=>tool.InHand,"picked "+tool.name);
                Assert.AreEqual(1,bench.Props.Count(p=>p.InHand),"only one tool in hand");
                // Inspect the visible tool in its settled hand pose above the workpiece.
                // Contact with the receiver is intentional; stored tools and removed parts must stay clear.
                yield return new WaitForSecondsRealtime(.35f);
                var obstacles=board.GetComponentsInChildren<MeshRenderer>()
                    .Concat(presentation.ParkingRoot.GetComponentsInChildren<MeshRenderer>())
                    .Concat(bench.Props.Where(p=>p!=tool && p.Kind==RepairBenchPropKind.Tool && p.gameObject.activeInHierarchy)
                        .SelectMany(p=>p.GetComponentsInChildren<MeshRenderer>()))
                    .Where(r=>r.enabled&&!r.forceRenderingOff).ToArray();
                foreach(var mesh in tool.GetComponentsInChildren<MeshRenderer>().Where(r=>r.enabled&&!r.forceRenderingOff))
                    foreach(var obstacle in obstacles)
                        AssertHeldClear(mesh,obstacle);
                if(i>0) Assert.Less(Vector3.Distance(activeTools[i-1].transform.position,home[(i-1)%2]),.002f,"previous tool clears pointer");
            }
            yield return Move(new MouseState{position=center}.WithButton(MouseButton.Right));
            yield return Move(new MouseState{position=center});
            yield return Until(()=>!driver.InHand&&Vector3.Distance(driver.transform.position,home[0])<.002f,"driver returned");
        }
    }
}
#endif
