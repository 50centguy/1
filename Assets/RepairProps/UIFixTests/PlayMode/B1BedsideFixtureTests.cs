#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace BorderRepair.RepairProps.UI.Tests
{
    public sealed class B1BedsideFixtureTests
    {
        readonly B1SurgeryIntegrationTests visit = new B1SurgeryIntegrationTests();
        [UnitySetUp] public IEnumerator Enter() => visit.SetUp();
        [UnityTearDown] public IEnumerator Leave() => visit.TearDown();

        [UnityTest,Timeout(600000)]
        public IEnumerator BedsideMonitorTracksTheExistingArmSwap()
        {
            var host = UnityEngine.Object.FindFirstObjectByType<B1BedsideFixtures>();
            var screen = host.GetComponentsInChildren<MeshRenderer>().Single(r => r.name == "VitalsPane");
            var states = new HashSet<string>();
            var steps = new HashSet<string>();
            var occluders = new HashSet<string>();
            var geometry = host.GetComponentsInChildren<MeshFilter>();
            var closeup = SurgeryCloseupRuntime.Current;
            var procedure = SurgeryProcedureRuntime.Current;
            IEnumerator Observe()
            {
                while (screen != null)
                {
                    states.Add(screen.sharedMaterial.mainTexture.name);
                    var command = procedure.RunningCommand;
                    if (closeup.Active && command != null && command.id.StartsWith("swap.") && steps.Add(command.id))
                    {
                        var target = procedure.TargetPoint(command.target);
                        var ray = closeup.View.ScreenPointToRay(closeup.View.WorldToScreenPoint(target));
                        float distance = Vector3.Distance(ray.origin,target);
                        foreach (var mesh in geometry)
                        {
                            if (mesh.GetComponent<MeshRenderer>().bounds.IntersectRay(ray,out float nearest) && nearest < distance-.001f)
                                occluders.Add(mesh.name+" / "+command.id);
                        }
                    }
                    yield return null;
                }
            }
            var observer = host.StartCoroutine(Observe());
            yield return visit.BedsideLightingScanHudAndReplacementRetest();
            host.StopCoroutine(observer);
            Assert.That(steps.Count,Is.EqualTo(14));
            Assert.That(occluders,Is.Empty,"bedside fixture bounds across the eye-to-service-point ray");
            CollectionAssert.AreEquivalent(new[]{"MonitorEmpty","MonitorLinked","MonitorOpen","MonitorTested"},states);
            var folder = Environment.GetEnvironmentVariable("BORDER_REPAIR_CYBER_SHOTS");
            if (string.IsNullOrWhiteSpace(folder)) folder = "Temp/B1SurgeryProof";
            var hits = File.ReadAllLines(Path.Combine(folder,"strap-aim.txt"));
            Assert.That(hits.Length,Is.EqualTo(3));
            Assert.That(hits.All(h => h.Contains("aim=True")),Is.True);
        }

        [UnityTest]
        public IEnumerator BedsideFixturesFitTheExistingBay()
        {
            var root = UnityEngine.Object.FindFirstObjectByType<B1BedsideFixtures>();
            Assert.That(root,Is.Not.Null);
            var walker = Berth04Playable.Current.Join.Walker;
            Assert.That(root.GetComponentsInChildren<Light>(true),Is.Empty,"bay dressing uses the original clinic lighting");
            foreach (var name in new[] {"teal-tile","painted-plaster"})
            {
                var panels = root.GetComponentsInChildren<MeshRenderer>().Where(r => r.name == name).ToArray();
                Assert.That(panels.Length,Is.EqualTo(3),name);
                foreach (var panel in panels)
                {
                    var mat = panel.sharedMaterial;
                    Assert.That(mat.IsKeywordEnabled("_NORMALMAP") && mat.GetTexture("_BumpMap") != null,Is.True,name);
                    Assert.That(mat.IsKeywordEnabled("_METALLICSPECGLOSSMAP") && mat.GetTexture("_MetallicGlossMap") != null,Is.True,name);
                    Assert.That(mat.GetTexture("_OcclusionMap"),Is.SameAs(mat.GetTexture("_MetallicGlossMap")),name);
                }
            }
            ClinicTutorialRuntime.Current?.Skip();
            var folder = Environment.GetEnvironmentVariable("BORDER_REPAIR_CYBER_SHOTS");
            using var view = new UiTestGameView();
            string[] ids = {"01-instrument-cart","02-medicine-cabinet","03-bedside-monitor","04-bedhead-rail"};
            foreach (var id in ids)
            {
                var frame = root.transform.Find(id);
                Assert.That(frame,Is.Not.Null,id);
                var housing = frame.GetComponentsInChildren<MeshRenderer>().Single(r => r.name == "Housing");
                var bounds = housing.bounds;
                Assert.That(housing.sharedMaterial.mainTexture,Is.Not.Null,id + " albedo loaded");
                Assert.That(housing.sharedMaterial.mainTexture.width,Is.EqualTo(2048),id +" imported texture resolution");
                Assert.That(frame.GetComponentsInChildren<Collider>(),Is.Empty,id+" does not intercept interaction");
                Assert.That(bounds.size.magnitude,Is.InRange(.40f,1.75f),id+" metre calibration");
                Vector3 standing = bounds.center;
                if (id.StartsWith("01"))
                {
                    Assert.That(bounds.min.y,Is.EqualTo(.004f).Within(.01f));
                    Assert.That(bounds.center.x,Is.EqualTo(3.83f).Within(.02f));
                    Assert.That(bounds.center.z,Is.EqualTo(-.685f).Within(.02f));
                    standing += new Vector3(-.88f,0,.27f);
                }
                else if (id.StartsWith("03"))
                {
                    var face = frame.GetComponentsInChildren<MeshRenderer>().Single(r => r.name == "VitalsPane");
                    Assert.That(face.sharedMaterial.mainTexture.name,Is.EqualTo("MonitorEmpty"));
                    standing += new Vector3(-.20f,0,-.84f);
                }
                else
                {
                    Assert.That(bounds.max.x,Is.EqualTo(5.015f).Within(.025f),id+" fixed to the wall");
                    standing += new Vector3(-1.23f,0,-.34f);
                    if (id.StartsWith("02"))
                    {
                        var pane = frame.GetComponentsInChildren<MeshRenderer>().Single(r=>r.name=="DoorGlass");
                        Assert.That(pane.sharedMaterial.renderQueue,Is.EqualTo(3000));
                    }
                }
                Debug.Log("[B1 bedside] "+id+" centre "+bounds.center.ToString("F3")+" size "+bounds.size.ToString("F3"));
                if (string.IsNullOrWhiteSpace(folder)) continue;
                walker.PlaceAt(new Vector3(standing.x,.05f,standing.z),0);
                yield return null;
                yield return null;
                walker.LookAt(bounds.center);
                yield return view.Capture(Path.Combine(folder,id+"-detail.png"));
            }
            if (!string.IsNullOrWhiteSpace(folder))
            {
                walker.PlaceAt(new Vector3(3.13f,.05f,1.89f),0);
                yield return null;
                yield return null;
                walker.LookAt(new Vector3(3.19f,1.13f,2.60f));
                yield return view.Capture(Path.Combine(folder,"05-wall-finish-detail.png"));
            }
            var curtain = GameObject.Find("Tied theatre curtain");
            Assert.That(curtain,Is.Not.Null);
            var original = curtain.transform.parent.GetComponent<Renderer>();
            UnityEngine.Object.Destroy(root.gameObject);
            yield return null;
            yield return null;
            Assert.That(curtain == null,Is.True,"remove curtain dressing on district exit");
            Assert.That(original.forceRenderingOff,Is.False,"restore original art renderer");
        }
    }
}
#endif
