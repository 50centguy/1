#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using BorderRepair.FirstOrder;
using BorderRepair.TwoNight;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace BorderRepair.RepairProps.UI.Tests
{
    public sealed class B1ReceivingCounterTests
    {
        TwoNightState previousRun;
        string previousDirectory;
        bool previousTutorial, previousVisible;
        CursorLockMode previousLock;
        float previousSpeed;
        UnifiedClinicDirector clinic;
        FirstPersonWalker walker;
        B1ReceivingCounter counter;

        [SetUp]
        public void SetUp()
        {
            previousRun = TwoNightRun.Current;
            previousDirectory = TwoNightSave.OverrideDirectory;
            previousTutorial = Berth04Playable.StartTutorial;
            previousLock = Cursor.lockState;
            previousVisible = Cursor.visible;
            previousSpeed = Time.timeScale;
            TwoNightSave.OverrideDirectory = Path.Combine(Path.GetTempPath(), "B1Receiving-" + Guid.NewGuid().ToString("N"));
            TwoNightRun.Clear();
            Time.timeScale = 1;
        }

        IEnumerator Open(bool tutorial)
        {
            Berth04Playable.StartTutorial = tutorial;
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(Berth04Playable.EntryScene, new LoadSceneParameters(LoadSceneMode.Single));
            yield return Until(() => Berth04Playable.Current && Berth04Playable.Current.Ready &&
                (clinic = Object.FindFirstObjectByType<UnifiedClinicDirector>()) && clinic.Initialized, "joined B1");
            var counters = Object.FindObjectsByType<B1ReceivingCounter>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            Assert.That(counters.Length, Is.EqualTo(1), "one counter in the two loaded scenes");
            counter = counters[0];
            walker = Berth04Playable.Current.Join.Walker;
            walker.LeaveSystemCursor = true;
            yield return Until(() => Caption("Intake label").Contains("待收件"), "first order posted");
        }

        string Caption(string name) => counter.transform.Find(name).GetComponent<TextMesh>().text;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            var cleanup = SceneManager.CreateScene("ReceivingCleanup-" + Guid.NewGuid().ToString("N"));
            SceneManager.SetActiveScene(cleanup);
            foreach (var path in new[] { Berth04Playable.DistrictScene, Berth04Playable.PlayableClinicScene, Berth04Playable.EntryScene })
            {
                var scene = SceneManager.GetSceneByPath(path);
                if (scene.isLoaded) yield return SceneManager.UnloadSceneAsync(scene);
            }
            string isolated = TwoNightSave.OverrideDirectory;
            TwoNightSave.OverrideDirectory = previousDirectory;
            TwoNightRun.Set(previousRun);
            Berth04Playable.StartTutorial = previousTutorial;
            Time.timeScale = previousSpeed;
            Cursor.lockState = previousLock;
            Cursor.visible = previousVisible;
            if (Directory.Exists(isolated)) Directory.Delete(isolated, true);
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator EntryAndCloserGameViews()
        {
            yield return Open(true);
            var hanging = counter.transform.Find("Hanging intake props");
            Assert.IsNotNull(hanging, "the runtime counter should use the populated intake prefab");
            foreach (string id in new[] { "07-esd-pouch", "09-parts-shelf" })
            {
                var part = hanging.Find(id);
                Assert.IsNotNull(part, id);
                var mesh = part.GetComponent<MeshFilter>().sharedMesh;
                var renderer = part.GetComponent<MeshRenderer>();
                Assert.IsTrue(renderer.enabled && !renderer.forceRenderingOff && part.gameObject.activeInHierarchy, id);
                Assert.That(mesh.GetIndexCount(0) / 3, Is.InRange(1u, 2000u), id);
                Assert.AreEqual(1, renderer.sharedMaterials.Length, id);
                var texture = renderer.sharedMaterial.mainTexture;
                Assert.IsNotNull(texture, id);
                Assert.That(Mathf.Max(texture.width, texture.height), Is.LessThanOrEqualTo(512), id);
            }
            var output = Path.Combine(Environment.GetEnvironmentVariable("EXTERIOR_OUT") ?? Path.GetFullPath("Temp"), "B1Receiving");
            using var view = new UiTestGameView();
            view.Set(1280, 720);
            yield return Until(() => Screen.width == 1280 && Screen.height == 720, "1280x720 Game View");
            walker.PlaceAt(new Vector3(-.03f, .05f, -3.20f), 0, 7);
            yield return view.Capture(Path.Combine(output, "entry.png"));
            walker.PlaceAt(new Vector3(.43f, .05f, -2.88f), 0);
            walker.LookAt(new Vector3(-.22f, 1.42f, -1.60f));
            yield return view.Capture(Path.Combine(output, "closer.png"));
            TestContext.WriteLine(output);
        }

        [UnityTest, Timeout(360000)]
        public IEnumerator ReloadThenCarryThroughStaffGateAndUpdateProgress()
        {
            yield return Open(false);
            yield return Open(false);
            var anchor = clinic.ReceiveAnchor.position;
            anchor.y = clinic.TradeSupportWorldY(clinic.ReceiveAnchor);
            Assert.That(Vector3.Distance(counter.transform.position, anchor), Is.LessThan(.001f));
            foreach (var name in new[] { "Upper wall scribe", "Wall end lining", "Worktop wall upstand", "Bench rear edge filler" })
                Assert.That(counter.transform.Find(name), Is.Not.Null, name);
            var zones = ClinicZonesV2Runtime.Current;
            var old = zones.Zones.transform.Find("TradeCounterV2");
            foreach (var name in new[] { "ZC_Corner", "ZC_Terminal", "ZC_Terminal_Glass", "ZC_Desk", "ZC_Keyboard", "ZC_CashBox",
                "ZC_Fan", "ZC_Printer", "ZC_StatusPods", "ZC_TagStrings" })
                foreach (var r in old.Find(name).GetComponentsInChildren<Renderer>(true))
                    Assert.That(r.enabled, Is.False, r.name);
            Assert.That(old.Find("ZC_CounterTop").GetComponent<Renderer>().enabled, Is.True);
            Assert.That(zones.TerminalScreen.gameObject.activeInHierarchy, Is.True);
            var rack = GameObject.Find("Left wall - coat and calendar").transform;
            foreach (Transform part in rack)
                if (part.name.StartsWith("Parka ") || part.name.StartsWith("Hook"))
                    Assert.That(part.GetComponent<Renderer>().enabled, Is.False, part.name);
            Assert.That(rack.Find("Calendar - still on October").GetComponent<Renderer>().enabled, Is.True);
            Assert.That(Caption("Intake label"), Does.Contain(clinic.Station.Session.CurrentCase.itemName));
            Assert.That(Caption("Progress preview"), Does.EndWith("  0%"));

            var mouse = FirstOrderAcceptanceDriver.CreateVirtualMouse(out var release);
            try
            {
                walker.PlaceAt(new Vector3(.35f, .02f, -2.42f), 0);
                walker.LookAt(new Vector3(.058f, 1.117f, -1.726f));
                yield return ClickCenter(mouse);
                Assert.That(clinic.Carrying, Is.True, clinic.LastMessage);
                yield return Until(() => Caption("Progress preview").Contains("送往维修台"), "carried status");
                clinic.Counter.DismissDialogue();
                var body = walker.GetComponent<CharacterController>();
                foreach (var xz in new[] { new Vector2(1.95f,-2.43f), new Vector2(2f,-.35f), new Vector2(.60f,.10f), new Vector2(-.47f,.51f) })
                {
                    float deadline = Time.realtimeSinceStartup + 25;
                    while (true)
                    {
                        var p = walker.transform.position;
                        var delta = new Vector3(xz.x - p.x, 0, xz.y - p.z);
                        if (delta.magnitude < .09f) break;
                        Assert.That(Time.realtimeSinceStartup, Is.LessThan(deadline), $"blocked at {p}, heading to {xz}");
                        body.Move(delta.normalized * Mathf.Min(.075f, delta.magnitude) + Vector3.down * .006f);
                        yield return null;
                    }
                    Assert.That(clinic.Carrying, Is.True, "receiver carried to " + xz);
                }
                walker.LookAt(clinic.WorkAnchor.GetComponent<Collider>().bounds.center);
                yield return ClickCenter(mouse);
                Assert.That(clinic.Carrying, Is.False);
                Assert.That(clinic.ConsoleOpen, Is.True);
                Assert.That(clinic.TradeState, Is.EqualTo(ClinicTradeState.InRepair));
                yield return Until(() => Caption("Progress preview") == "初测  0%", "receiver on workbench");
                var flow = clinic.Station.Inspector.CurrentItem.GetComponentInChildren<RepairPropFlow>();
                var test = flow.Definition.FindCommand("test.signal");
                Assert.That(flow.TryExecute(test.id, test.target, test.tool), Is.True, flow.LastFeedback);
                int expected = Mathf.RoundToInt(100f / (2 * flow.Definition.tests.Count + 2));
                yield return Until(() => Caption("Progress preview") == "初测  " + expected + "%", "actual signal test recorded");
                Assert.That(Caption("Progress bar preview"), Does.StartWith("▰"));
                TestContext.WriteLine($"Receiver carried around the east end to the bench. First signal measurement: {expected}%.");
            }
            finally { release(); }
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator FittedUnderCounterHasOpenLowerBay()
        {
            yield return Open(false);
            Physics.SyncTransforms();
            var cabinet = counter.transform.Find("Tripo V17/03-under-counter");
            var mesh = cabinet.GetComponent<MeshFilter>().sharedMesh;
            var collider = cabinet.GetComponent<MeshCollider>();
            Assert.AreSame(mesh, collider.sharedMesh);
            Assert.That(mesh.bounds.size.y, Is.EqualTo(.875f).Within(.0001f));

            var directory = Environment.GetEnvironmentVariable("B1_UNDERCOUNTER_PHOTOS");
            var result = new System.Collections.Generic.List<string>();
            int clear = 0;
            // Across the mouth of the empty, staff-facing lower-right compartment.
            for (int i = 0; i < 3; i++)
            for (int j = 0; j < 3; j++)
            {
                var lip = cabinet.TransformPoint(new Vector3(-1.15f - .085f*i, .19f + .07f*j, 0));
                var ray = new Ray(lip + Vector3.forward*.05f, Vector3.back);
                Assert.IsTrue(collider.Raycast(ray, out var wall, .55f), "back of the compartment");
                float depth = wall.distance - .05f;
                var obstructions = Physics.OverlapBox(lip + Vector3.back * (depth*.5f),
                    new Vector3(.002f, .002f, depth*.5f - .003f), Quaternion.identity, ~0, QueryTriggerInteraction.Ignore);
                bool firstHit = Physics.Raycast(ray, out var nearest, .55f, ~0, QueryTriggerInteraction.Ignore)
                    && nearest.collider == collider && Mathf.Abs(nearest.distance-wall.distance) < .001f;
                result.Add($"x={lip.x:F3} y={lip.y:F3} depth={depth:F4} objects=" +
                    string.Join(", ", Array.ConvertAll(obstructions, o => o.name)));
                if (firstHit && obstructions.Length == 0 && depth > .31f && depth < .34f) clear++;
            }
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
                File.WriteAllLines(Path.Combine(directory,"depth.txt"), result);
                using var view = new UiTestGameView();
                view.Set(1600, 900);
                yield return Until(() => Screen.width == 1600 && Screen.height == 900, "1600x900 Game View");
                IEnumerator Photograph(string name, Vector3 feet, Vector3 target)
                {
                    walker.PlaceAt(feet, 0);
                    walker.LookAt(target);
                    yield return new WaitForSecondsRealtime(.6f);
                    yield return view.Capture(Path.Combine(directory, name+".png"));
                }
                yield return Until(() => clinic.PendingReceiveItem && ClinicNpcRuntime.Current &&
                    ClinicNpcRuntime.Current.Customer && !ClinicNpcRuntime.Current.Customer.Walking &&
                    !ClinicNpcRuntime.Current.Customer.GetComponent<RinReceiverHandoff>(), "receiver delivered");
                yield return Photograph("staff", new Vector3(-.62f,.02f,.68f), new Vector3(-.15f,.62f,-1.27f));
                yield return Photograph("customer", new Vector3(1.24f,.02f,-3.64f), new Vector3(-.22f,.65f,-1.76f));
            }
            Assert.AreEqual(9, clear, string.Join("\n", result));
        }


        static IEnumerator ClickCenter(Mouse mouse)
        {
            var center = new Vector2(Screen.width / 2f, Screen.height / 2f);
            InputSystem.QueueStateEvent(mouse, new MouseState { position = center });
            yield return null;
            InputSystem.QueueStateEvent(mouse, new MouseState { position = center }.WithButton(MouseButton.Left));
            yield return null;
            InputSystem.QueueStateEvent(mouse, new MouseState { position = center });
            yield return null;
        }

        static IEnumerator Until(Func<bool> done, string what)
        {
            float deadline = Time.realtimeSinceStartup + 120;
            while (!done() && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(done(), Is.True, what);
        }
    }
}
#endif
