using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BorderRepair.FirstOrder;
using BorderRepair.RepairProps.Tests;
using BorderRepair.TwoNight;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.UI;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace BorderRepair.RepairProps.Cosmetics.Tests
{
    public sealed class ReceiverBoothTests
    {
        readonly Berth04PlayableTests scene = new Berth04PlayableTests();
        readonly Vector3 benchFeet = new Vector3(-.55f, 0, .51f);
        readonly Vector3 boothFeet = new Vector3(-.60f, 0, 1.54f);
        UnifiedClinicDirector clinic;
        CosmeticController cosmetics;
        RepairPropStationBridge bridge;
        FirstPersonWalker walker;
        Mouse mouse, previousMouse;
        Keyboard keys, previousKeyboard;
        Action releaseMouse;
        B1CoatingReplay recorder;
        bool previousCursorVisible;
        CursorLockMode previousLock;
        string Report => Path.Combine(B1CoatingReplay.Folder, "coat-roundtrip.txt");
        Camera RepairCamera => clinic.Station.Inspector.ViewCamera;
        B1BoothTransfer Transfer => cosmetics.Transfer;
        Camera CurrentCamera() => Transfer.AtBooth ? Transfer.PaintCamera :
            clinic.ConsoleOpen ? RepairCamera : Berth04Playable.Current.Join.Eye;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            previousMouse = Mouse.current;
            previousKeyboard = Keyboard.current;
            previousCursorVisible = Cursor.visible;
            previousLock = Cursor.lockState;
            Directory.CreateDirectory(B1CoatingReplay.Folder);
            File.WriteAllText(Report, "ReceiverBoothRoundTrip — live joined B1, virtual desktop inputs\n");
            yield return scene.SetUp();
            walker = Berth04Playable.Current.Join.Walker;
            walker.LeaveSystemCursor = true;
            Cursor.lockState = CursorLockMode.None;
            mouse = FirstOrderAcceptanceDriver.CreateVirtualMouse(out releaseMouse);
            keys = InputSystem.AddDevice<Keyboard>("B1Coat_Keyboard");
            keys.MakeCurrent();
            clinic = Object.FindFirstObjectByType<UnifiedClinicDirector>();
            cosmetics = Object.FindFirstObjectByType<CosmeticController>();
            Assert.IsNotNull(cosmetics);
            Assert.IsNotNull(Transfer);
            Assert.IsInstanceOf<InputSystemUIInputModule>(EventSystem.current.currentInputModule);
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (recorder != null) recorder.enabled = false;
            if (keys != null && keys.added) InputSystem.RemoveDevice(keys);
            releaseMouse?.Invoke();
            if (previousMouse != null && previousMouse.added) previousMouse.MakeCurrent();
            if (previousKeyboard != null && previousKeyboard.added) previousKeyboard.MakeCurrent();
            yield return scene.TearDown();
            Cursor.lockState = previousLock;
            Cursor.visible = previousCursorVisible;
        }

        [UnityTest, Timeout(360000)]
        public IEnumerator ReceiverBoothRoundTrip()
        {
            // Start on the customer side. All travel from here uses the walker's W input.
            walker.PlaceAt(new Vector3(.10f,.05f,-2.28f), 0);
            var sku = RepairPropSupplyPolicy.SkuFor(RepairPropKind.Receiver);
            Assert.IsTrue(ClinicSupplies.Purchase(clinic.State, new Dictionary<string,int>{{sku,1}},
                Guid.NewGuid().ToString("N"), out string reason), reason);
            Assert.IsTrue(clinic.HasPendingCase);
            Assert.IsTrue(clinic.Interact(ClinicTradeAction.Receive), clinic.LastMessage);
            var receiver = clinic.Station.Inspector.CurrentItem;
            bridge = receiver.GetComponent<RepairPropStationBridge>();
            yield return Until(() => cosmetics.Flow == bridge.Flow && bridge.Flow.Session != null, "first receiver binds");
            Assert.AreEqual(RepairPropKind.Receiver, bridge.Flow.Definition.kind);
            Assert.IsTrue(clinic.Carrying);
            clinic.Counter.DismissDialogue();
            yield return Walk(new Vector3(1.95f,0,-2.30f));
            yield return Walk(new Vector3(2f,0,-.35f));
            yield return Walk(new Vector3(.60f,0,.10f));
            yield return Walk(benchFeet);
            Assert.IsTrue(clinic.Interact(ClinicTradeAction.Console), clinic.LastMessage);
            yield return Until(() => bridge.CanInteract && bridge.ContextPanel.Visible, "bench opens");
            var session = clinic.Station.Session;
            var record = session.CurrentRecord;
            var item = cosmetics.Item;
            Log($"Received {sku}, object {receiver.GetInstanceID()}, case {session.CurrentCase.caseId}.");
            recorder = B1CoatingReplay.Begin(cosmetics.gameObject, CurrentCamera);

            yield return RevealPanel();
            yield return Reject("powered and connected");
            foreach (var diagnostic in bridge.Flow.Definition.tests) Command("test." + diagnostic.id);
            Command("power.off");
            yield return Reject("power off, fixture still connected");
            Command("fixture.disconnect");
            Command("remove.RX_CoverScrew_01");
            yield return Until(() => !bridge.BenchPresentation.IsAnimating, "removed screw parked");
            Assert.IsFalse(bridge.Flow.IsAssembled);
            yield return Reject("one physical cover screw removed");
            Command("install.RX_CoverScrew_01");
            yield return Until(() => !bridge.BenchPresentation.IsAnimating && Transfer.CanTakeFromBench, "safe pickup");
            bridge.SelectToolFromPanel(null);
            var history = bridge.Flow.History.ToArray();
            int invalid = record.InvalidActionCount;
            var compare = new RepairComparison();
            yield return Benchmark(compare, true);
            yield return RevealPanel();
            Shot("coat-01-pickup-ui");
            // The bench has no appearance editor in the B1: its tab sends the receiver to the booth.
            yield return Press(Control<Button>("模式_外观"));
            yield return Until(() => Transfer.Carrying && !clinic.ConsoleOpen, "pickup from repair UI");
            Assert.IsFalse(clinic.Carrying, "intake delivery already finished");
            Assert.IsTrue(clinic.HandlingWorkItem, "receiver reserves the hands during the booth transfer");
            yield return TryBedsideCupWhileCarrying();
            var platter = Object.FindFirstObjectByType<B1CornerWorkshop>().Turntable;
            walker.LookAt(platter.bounds.center);
            yield return null;
            yield return null;
            Shot("coat-02-carry");
            yield return Walk(boothFeet);
            yield return Place(platter, true);
            yield return Until(() => cosmetics.Available && !Transfer.Carrying, "painting available at booth");
            Assert.IsTrue(Control<Button>("拿回维修台").gameObject.activeInHierarchy);
            Assert.AreSame(item, cosmetics.Item);

            yield return Press(Control<Button>("局部换图"));
            yield return Choose("金属面板");
            int count = item.ActionCount;
            yield return Press(Control<Button>("整壳换图"));
            yield return Until(() => item.ActionCount == count+1, "whole-shell replace");
            var metal = CosmeticCatalog.Selected;
            Assert.IsTrue(item.Surfaces.All(s => s.Edited && s.RuntimeMaterial.GetTexture("_BaseMap") == metal));
            Shot("coat-03-metal-base");

            yield return Press(Control<Button>("喷涂"));
            Assert.AreEqual(CosmeticMode.Spray, cosmetics.Mode);
            yield return Press(Control<Button>("色块_4")); // teal field over the metal grain
            yield return Press(Control<Slider>("不透明"), .95f);
            yield return Press(Control<Slider>("半径"), .68f);
            var targets = FindMarks(Transfer.PaintCamera);
            compare.RememberMark(Transfer.PaintCamera, targets.start, item);
            compare.RememberMark(Transfer.PaintCamera, targets.sticker, item);
            float viewDelta=Vector3.Angle(compare.localView,receiver.transform.InverseTransformDirection(-Transfer.PaintCamera.transform.forward));
            Assert.That(viewDelta,Is.LessThan(.5f),"benchmark and booth view directions in receiver space");
            var gun = GameObject.Find("V4 airbrush").transform;
            var hose = GameObject.Find("Airbrush hose").GetComponent<LineRenderer>();
            var dock = GameObject.Find("Airbrush dock").transform;
            Assert.That(gun.GetComponent<MeshRenderer>().sharedMaterial.mainTexture,Is.Not.Null);
            Vector3 VerifyHose()
            {
                var end=hose.GetPosition(hose.positionCount-1);
                Assert.That(Vector3.Distance(hose.GetPosition(0), GameObject.Find("Air supply").transform.position),Is.LessThan(.001f));
                Assert.That(Vector3.Distance(end,gun.TransformPoint(new Vector3(-.00133f,-.04317f,0))),Is.LessThan(.001f));
                Assert.That(Vector3.Distance(gun.position,dock.position),Is.GreaterThan(.015f));
                return end;
            }
            Pointer(targets.start,false); yield return null; yield return null;
            var hoseStart=VerifyHose();
            Pointer(targets.end,false); yield return null; yield return null;
            Assert.That(Vector3.Distance(hoseStart,VerifyHose()),Is.GreaterThan(.002f));
            Log("[Workbench V4] airbrush visible; booth inlet holds, hose outlet follows nozzle across two surface points.");
            yield return Stroke(targets.start, targets.end);
            yield return Press(Control<Button>("色块_3")); // ochre/yellow stripe inside the field
            yield return Press(Control<Slider>("半径"), .20f);
            yield return Stroke(targets.start, targets.end);
            var sprayed = Layers(item);
            Assert.That(sprayed.Values.Sum(p => p.Count(v => v.a > 30)), Is.GreaterThan(80));
            Shot("coat-04-spray");
            yield return Press(Control<Button>("贴花"));
            yield return Choose("几何标记");
            yield return Press(Control<Slider>("半径"), .52f);
            Assert.AreEqual(CosmeticMode.Decal, cosmetics.Mode);
            Assert.That(Vector3.Distance(dock.position,gun.position),Is.LessThan(.001f),"spray tool returned to rest");
            yield return Stroke(targets.sticker, targets.sticker);
            var finished = Layers(item);
            int stickerPixels = finished.Sum(p => Changed(sprayed[p.Key], p.Value));
            Assert.That(stickerPixels, Is.GreaterThan(30), "decal must change actual layer pixels");
            count = item.ActionCount;
            Log($"Metal base {metal.name}, {count} cosmetic actions, {stickerPixels} decal-modified texels.");
            Shot("coat-05-sticker");

            yield return Press(Control<Button>("拿回维修台"));
            yield return Until(() => Transfer.Carrying && !Transfer.AtBooth, "lift from booth UI");
            yield return Walk(benchFeet);
            var mat = RepairBenchV2Runtime.Current.Bench.GetComponentsInChildren<MeshRenderer>().Single(r => r.name == "BV2_Mat");
            yield return Place(mat, false);
            yield return Until(() => !Transfer.Carrying && clinic.ConsoleOpen && bridge.CanInteract, "returned repair controls");
            Assert.AreSame(receiver, clinic.Station.Inspector.CurrentItem);
            Assert.AreSame(session, bridge.Flow.Session);
            Assert.AreSame(record, session.CurrentRecord);
            Assert.AreSame(item, cosmetics.Item);
            Assert.AreEqual(count, item.ActionCount);
            CollectionAssert.AreEqual(history, bridge.Flow.History);
            Assert.AreEqual(invalid, record.InvalidActionCount);
            var returned = Layers(item);
            foreach (var s in item.Surfaces)
            {
                Assert.IsTrue(s.Edited);
                Assert.AreSame(metal, s.Renderer.sharedMaterials[s.Slot].GetTexture("_BaseMap"));
                Assert.AreSame(s.Layer, s.Renderer.sharedMaterials[s.Slot].GetTexture("_CosmeticLayer"));
                Assert.AreEqual(0, Changed(finished[s],returned[s]), s.Renderer.name + " changed during transit");
            }
            yield return Benchmark(compare, false);
            Shot("coat-06-return");
            Command("remove.RX_CoverScrew_01");
            yield return Until(() => !bridge.BenchPresentation.IsAnimating, "returned receiver can be disassembled");
            Assert.IsFalse(bridge.Flow.IsAssembled);
            Assert.That(bridge.Flow.History.Count, Is.GreaterThan(history.Length));
            Log($"PASS — same receiver {receiver.GetInstanceID()}, same record, all base textures and painted layers retained; resumed remove.RX_CoverScrew_01.");
            recorder.enabled = false;
        }

        void Log(string message) => File.AppendAllText(Report, message + "\n");
        static IEnumerator Until(Func<bool> condition, string description)
        {
            float deadline = Time.realtimeSinceStartup + 15;
            while (!condition())
            {
                Assert.That(Time.realtimeSinceStartup, Is.LessThan(deadline), description);
                yield return null;
            }
        }

        void Command(string id)
        {
            var command = bridge.Flow.Definition.FindCommand(id);
            clinic.Station.SelectTool(command.tool);
            Assert.IsTrue(bridge.SelectTarget(command.target), id);
            Assert.IsTrue(bridge.ExecuteSelected(id), id + " " + bridge.Flow.LastFeedback);
            Log("Guarded repair command " + id);
        }

        IEnumerator Reject(string state)
        {
            yield return null;
            var button = Control<Button>("模式_外观");
            Assert.IsFalse(Transfer.CanTakeFromBench, state);
            yield return RevealPanel();
            yield return Press(button);
            yield return null;
            Assert.IsFalse(bridge.ContextPanel.AppearanceOpen, state + ": no editor opens on the bench");
            Assert.IsFalse(Transfer.TakeFromBench(),state); // also exercise the guard behind the disabled UI
            Assert.IsFalse(Transfer.Carrying || Transfer.AtBooth, state);
            Assert.IsTrue(clinic.ConsoleOpen && bridge.CanInteract, state);
            Log("Pickup rejected by UI and transfer entry point: " + state);
        }

        IEnumerator TryBedsideCupWhileCarrying()
        {
            var corner = Object.FindFirstObjectByType<B1NightShiftBreak>();
            var cup = corner.Cup.GetComponentInChildren<Collider>();
            var originalFeet = walker.transform.position;
            float yaw = walker.Yaw, pitch = walker.Pitch;
            var besideCup = (corner.Deck.position + corner.Coaster.position) * .5f + new Vector3(-.41f, 0, -.43f);
            besideCup.y = originalFeet.y;
            walker.PlaceAt(besideCup, 0);
            InputSystem.QueueStateEvent(keys, new KeyboardState(Key.LeftCtrl));
            try
            {
                yield return Until(() => walker.Eye.localPosition.y < 1.2f, "beside the cup at grabbing height");
                walker.LookAt(cup.bounds.center);
                yield return null;
                var ray = Berth04Playable.Current.Join.Eye.ViewportPointToRay(new Vector3(.5f, .5f));
                Assert.IsTrue(Physics.Raycast(ray, out var hit, walker.Reach, Physics.DefaultRaycastLayers,
                    QueryTriggerInteraction.Ignore) && hit.collider.transform.IsChildOf(corner.Cup), "cup is within normal grabbing reach");
                // the hand's left click (B1Hand) on the mug
                var middle = new Vector2(Screen.width * .5f, Screen.height * .5f);
                Pointer(middle, true);
                yield return null;
                yield return null;
                Pointer(middle, false);
                yield return null;
                Assert.IsFalse(corner.CupHeld, "cannot pick up a cup while carrying the receiver");
                Assert.IsTrue(Transfer.Carrying);
            }
            finally
            {
                InputSystem.QueueStateEvent(keys, new KeyboardState());
                walker.PlaceAt(originalFeet, yaw, pitch);
            }
            yield return null;
        }

        IEnumerator Walk(Vector3 target)
        {
            float deadline = Time.realtimeSinceStartup + 35;
            var start = walker.transform.position;
            InputSystem.QueueStateEvent(keys, new KeyboardState(Key.W));
            try
            {
                while (true)
                {
                    var delta = target - walker.transform.position;
                    delta.y = 0;
                    if (delta.magnitude < .065f) break;
                    Assert.That(Time.realtimeSinceStartup, Is.LessThan(deadline), $"W blocked at {walker.transform.position} walking toward {target}");
                    walker.Look(Mathf.Atan2(delta.x, delta.z)*Mathf.Rad2Deg, 12);
                    yield return null;
                }
            }
            finally { InputSystem.QueueStateEvent(keys, new KeyboardState()); }
            yield return null;
            Log($"W via FirstPersonWalker: {start:F3} -> {walker.transform.position:F3}; carrying {Transfer.Carrying}");
        }

        IEnumerator Place(Renderer target, bool atBooth)
        {
            walker.LookAt(target.bounds.center);
            yield return null;
            yield return null;
            var eye = Berth04Playable.Current.Join.Eye;
            var ray = new Ray(eye.transform.position, eye.transform.forward);
            var hits = Physics.RaycastAll(ray, 2f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                .OrderBy(h => h.distance).ToArray();
            Log($"E, aiming {target.name}; {eye.transform.position:F3} -> {ray.direction:F3}; hits " +
                string.Join(", ", hits.Select(h => h.transform.name)));
            Assert.IsTrue(hits.Any(h => h.transform == target.transform ||
                h.transform.IsChildOf(atBooth ? target.GetComponentInParent<B1CornerWorkshop>().PaintBooth : RepairBenchV2Runtime.Current.Bench.transform)),
                "Gameplay camera must physically aim into destination geometry");
            InputSystem.QueueStateEvent(keys, new KeyboardState(Key.E));
            yield return null;
            InputSystem.QueueStateEvent(keys, new KeyboardState());
            yield return Until(() => !Transfer.Carrying && Transfer.AtBooth == atBooth, "aimed E placement " + target.name);
        }

        IEnumerator RevealPanel()
        {
            Pointer(new Vector2(Screen.width-4, Screen.height*.55f), false);
            yield return new WaitForSecondsRealtime(.65f);
            Assert.That(Control<Button>("模式_外观").GetComponentInChildren<Text>().text, Is.EqualTo("去喷涂台"));
        }

        static T Control<T>(string name) where T : Selectable =>
            Object.FindObjectsByType<T>(FindObjectsSortMode.None).Single(c => c.name == name && c.gameObject.activeInHierarchy);

        void Pointer(Vector2 point, bool held) => InputSystem.QueueStateEvent(mouse,
            new MouseState {position=point, buttons=(ushort)(held ? 1 : 0)});

        IEnumerator Press(Selectable control, float across = .5f)
        {
            Canvas.ForceUpdateCanvases();
            var rect = (RectTransform)control.transform;
            var local = new Vector2(Mathf.Lerp(rect.rect.xMin,rect.rect.xMax,across), rect.rect.center.y);
            var point = RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(local));
            Pointer(point, false);
            yield return null;
            var results = new List<RaycastResult>();
            EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current){position=point},results);
            Assert.IsTrue(results.Count>0 && results[0].gameObject.transform.IsChildOf(rect),
                $"UI {control.name} at {point} obscured by {results.FirstOrDefault().gameObject}");
            Pointer(point, true); yield return null;
            Pointer(point, false); yield return null;
            yield return null;
            Log("Mouse UI " + control.name);
        }

        IEnumerator Choose(string name)
        {
            var menu = Control<Dropdown>("图案选择");
            yield return Press(menu);
            var choice = Object.FindObjectsByType<Toggle>(FindObjectsSortMode.None)
                .Single(t => t.GetComponentsInChildren<Text>().Any(text => text.text == name));
            yield return Press(choice);
            yield return Until(() => CosmeticCatalog.Selected != null && CosmeticCatalog.Selected.name == name, "dropdown " + name);
            yield return new WaitForSecondsRealtime(.2f);
        }

        void Shot(string name)
        {
            var cam = CurrentCamera();
            Assert.IsTrue(cam.isActiveAndEnabled);
            B1CoatingReplay.Shot(cam,name,true);
            Log($"Game camera {cam.name}, live controls: {name}.jpg");
        }

        // Inspect the same pickable colliders that the booth camera sees. Sample a grid in the
        // projected receiver bounds, then choose a continuous stripe and a separate clear patch.
        (Vector2 start, Vector2 end, Vector2 sticker) FindMarks(Camera camera)
        {
            var shell = cosmetics.Item.Surfaces;
            Rect area = ScreenBounds(camera, shell.Select(s => s.Renderer));
            const int nx = 32, ny = 24;
            var surface = new CosmeticSurface[nx,ny];
            Vector2 Point(int x,int y) => new Vector2(Mathf.Lerp(area.xMin,area.xMax,(x+.5f)/nx),
                Mathf.Lerp(area.yMin,area.yMax,(y+.5f)/ny));
            Physics.SyncTransforms();
            var ui = new List<RaycastResult>();
            for (int x=0;x<nx;x++)
                for (int y=0;y<ny;y++)
                {
                    var p = Point(x,y);
                    var ray = camera.ScreenPointToRay(p);
                    if (!camera.pixelRect.Contains(p) || !Physics.Raycast(ray,out var hit,4,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)) continue;
                    if (Vector3.Dot(-ray.direction,hit.normal)<.4f) continue;
                    ui.Clear();
                    EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current){position=p},ui);
                    if (ui.Count==0) surface[x,y]=cosmetics.Item.SurfaceFor(hit);
                }
            int run=0, first=0, row=0;
            for (int y=1;y<ny-1;y++)
                for (int x=1;x<nx-1;x++)
                {
                    var s = surface[x,y];
                    if (s==null) continue;
                    int length=0;
                    while (x+length<nx-1 && surface[x+length,y]==s && surface[x+length,y-1]==s && surface[x+length,y+1]==s)
                        length++;
                    if (length>run) { run=length; first=x; row=y; }
                }
            Assert.That(run,Is.GreaterThanOrEqualTo(4),"No contiguous exposed shell for the spray stripe");
            var start=Point(first+1,row);
            var end=Point(first+Mathf.Max(2,run*2/3),row);
            float best=0;
            Vector2 sticker=default;
            for (int x=1;x<nx-1;x++)
                for (int y=1;y<ny-1;y++)
                {
                    var s=surface[x,y];
                    if (s==null) continue;
                    int ring=0;
                    for (int d=1;d<=5 && x>=d && y>=d && x+d<nx && y+d<ny;d++)
                    {
                        bool clear=true;
                        for (int k=-d;k<=d;k++)
                            clear &= surface[x+k,y-d]==s && surface[x+k,y+d]==s && surface[x-d,y+k]==s && surface[x+d,y+k]==s;
                        if (!clear) break;
                        ring=d;
                    }
                    var p=Point(x,y);
                    var line=end-start;
                    var near=start+line*Mathf.Clamp01(Vector2.Dot(p-start,line)/line.sqrMagnitude);
                    float separation=Vector2.Distance(p,near);
                    if (separation<area.width*.13f) continue;
                    // Keep the badge to the right of the live status overlay in the operation shot.
                    float rightSide=Mathf.InverseLerp(area.center.x,area.xMax,p.x);
                    float score=Mathf.Min(3,ring)+rightSide*1.8f+Mathf.Min(1,separation/area.width);
                    if (ring>0 && score>best) { best=score; sticker=p; }
                }
            Assert.That(best,Is.GreaterThan(0),"Separate visible shell patch for the geometric sticker");
            Log($"Ray layout: stripe {start:F1} -> {end:F1}, sticker {sticker:F1}");
            return (start,end,sticker);
        }

        IEnumerator Stroke(Vector2 from, Vector2 to)
        {
            int count=cosmetics.Item.ActionCount;
            Pointer(from,false);
            yield return null;
            int samples=from==to ? 1 : 12;
            for (int i=0;i<samples;i++)
            {
                Pointer(Vector2.Lerp(from,to,i/(float)Mathf.Max(1,samples-1)),true);
                yield return new WaitForSecondsRealtime(.045f);
            }
            Pointer(to,false);
            yield return Until(() => cosmetics.Item.ActionCount==count+1,"normal mouse stroke " + cosmetics.Mode);
            Log($"Mouse {cosmetics.Mode} {from:F1} -> {to:F1}, radius {cosmetics.Radius:F3}, opacity {cosmetics.Opacity:F2}");
        }

        static Rect ScreenBounds(Camera camera,IEnumerable<Renderer> renderers)
        {
            var min=new Vector2(float.PositiveInfinity,float.PositiveInfinity);
            var max=new Vector2(float.NegativeInfinity,float.NegativeInfinity);
            foreach (var r in renderers.Where(r=>r.enabled && r.gameObject.activeInHierarchy))
            {
                var b=r.bounds;
                for (int i=0;i<8;i++)
                {
                    var sign=new Vector3((i&1)==0?-1:1,(i&2)==0?-1:1,(i&4)==0?-1:1);
                    var screen=camera.WorldToScreenPoint(b.center+Vector3.Scale(b.extents,sign));
                    if (screen.z<=camera.nearClipPlane) continue;
                    min=Vector2.Min(min,screen); max=Vector2.Max(max,screen);
                }
            }
            Assert.IsTrue(max.x>min.x && max.y>min.y,"visible receiver bounds");
            return Rect.MinMaxRect(min.x,min.y,max.x,max.y);
        }

        static Color32[] Read(RenderTexture source, RectInt region, string output=null)
        {
            var previous=RenderTexture.active;
            var copy=new Texture2D(region.width,region.height,TextureFormat.RGBA32,false,true);
            try
            {
                RenderTexture.active=source;
                copy.ReadPixels(new Rect(region.x,region.y,region.width,region.height),0,0);
                copy.Apply();
                if (output!=null) File.WriteAllBytes(Path.Combine(B1CoatingReplay.Folder,output),copy.EncodeToPNG());
                return copy.GetPixels32();
            }
            finally { RenderTexture.active=previous; Object.Destroy(copy); }
        }

        static Dictionary<CosmeticSurface,Color32[]> Layers(CosmeticItem item) =>
            item.Surfaces.ToDictionary(s=>s,s=>Read(s.Layer,new RectInt(0,0,s.Layer.width,s.Layer.height)));

        static int Changed(Color32[] before,Color32[] after,int threshold=0)
        {
            Assert.AreEqual(before.Length,after.Length);
            int changed=0;
            for (int i=0;i<before.Length;i++)
            {
                var a=before[i]; var b=after[i];
                if (Math.Abs(a.r-b.r)+Math.Abs(a.g-b.g)+Math.Abs(a.b-b.b)+Math.Abs(a.a-b.a)>threshold) changed++;
            }
            return changed;
        }

        sealed class RepairComparison
        {
            public Pose eye, receiver;
            public float fov;
            public RectInt crop;
            public Color32[] original;
            public Vector3 localView;
            public readonly List<(Transform surface,Vector3 point)> marks=new List<(Transform,Vector3)>();

            public void RememberMark(Camera camera,Vector2 pixel,CosmeticItem item)
            {
                Assert.IsTrue(Physics.Raycast(camera.ScreenPointToRay(pixel),out var hit,4f,
                    Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore));
                Assert.IsNotNull(item.SurfaceFor(hit));
                marks.Add((hit.transform,hit.transform.InverseTransformPoint(hit.point)));
            }
        }

        IEnumerator Benchmark(RepairComparison match,bool before)
        {
            var inspector=clinic.Station.Inspector;
            inspector.ClearFocus(true);
            inspector.ResetView(true);
            // The resting B1 repair view shows the receiver edge-on. Present its painted
            // rear cover to the actual inspector camera using the normal inspection rotation.
            var normal=inspector.CurrentItem.transform.TransformDirection(Vector3.back);
            var towardsEye=-RepairCamera.transform.forward;
            float yaw=Vector3.SignedAngle(Vector3.ProjectOnPlane(normal,Vector3.up),
                Vector3.ProjectOnPlane(towardsEye,Vector3.up),Vector3.up);
            // The booth eye looks down onto the rear from (0,.32,-1). Match both
            // components in item space, even though the repair camera is on the other wall.
            float pitch=(Mathf.Asin(towardsEye.y)-Mathf.Asin(Mathf.Clamp(normal.y,-1f,1f))-Mathf.Atan(.32f))*Mathf.Rad2Deg;
            inspector.Rotate(new Vector2(-yaw,pitch));
            // Use the inspector's normal close-up range so paint details read in the widescreen shot.
            inspector.Zoom(3f);
            inspector.SnapToTarget();
            yield return null;
            yield return null;
            var cam=RepairCamera;
            var eye=new Pose(cam.transform.position,cam.transform.rotation);
            var root=inspector.CurrentItem.transform;
            var receiver=new Pose(root.position,root.rotation);
            if (before)
            {
                match.eye=eye; match.receiver=receiver; match.fov=cam.fieldOfView;
                match.localView=root.InverseTransformDirection(-cam.transform.forward);
            }
            else
            {
                Assert.That(Vector3.Distance(match.eye.position,eye.position),Is.LessThan(.001f),"matched repair camera");
                Assert.That(Quaternion.Angle(match.eye.rotation,eye.rotation),Is.LessThan(.15f));
                Assert.That(cam.fieldOfView,Is.EqualTo(match.fov).Within(.01f));
                Assert.That(Vector3.Distance(match.receiver.position,receiver.position),Is.LessThan(.001f));
                Assert.That(Quaternion.Angle(match.receiver.rotation,receiver.rotation),Is.LessThan(.15f),"matched receiver pose");
            }
            // Match both photos on one 16:9 sensor regardless of the editor's dock or batch viewport.
            var target=RenderTexture.GetTemporary(2560,1440,24,RenderTextureFormat.ARGB32);
            var prior=cam.targetTexture;
            try
            {
                cam.targetTexture=target;
                cam.Render();
                var rear=cosmetics.Item.Surfaces.Single(s=>s.Renderer.name=="RX_RearCover");
                var rearRect=ScreenBounds(cam,new[]{rear.Renderer});
                Log($"Benchmark {(before ? "outbound" : "returned")} game {Screen.width}x{Screen.height}, target {target.width}x{target.height}, aspect {cam.aspect:F5}, vertical FOV {cam.fieldOfView:F2}, eye {eye.position:F4}/{eye.rotation:F4}, receiver {receiver.position:F4}/{receiver.rotation:F4}, rear {rearRect.width:F2}px.");
                Assert.That(rearRect.width,Is.GreaterThanOrEqualTo(400f),"visible rear cover width in benchmark pixels");
                if (before)
                {
                    var r=ScreenBounds(cam,cosmetics.Item.Surfaces.Select(s=>s.Renderer));
                    int pad=Mathf.CeilToInt(Mathf.Max(r.width,r.height)*.06f);
                    int x=Mathf.Clamp(Mathf.FloorToInt(r.xMin)-pad,0,target.width-1);
                    int y=Mathf.Clamp(Mathf.FloorToInt(r.yMin)-pad,0,target.height-1);
                    match.crop=new RectInt(x,y,Mathf.Min(target.width-x,Mathf.CeilToInt(r.xMax)+pad-x),
                        Mathf.Min(target.height-y,Mathf.CeilToInt(r.yMax)+pad-y));
                }
                var pixels=Read(target,match.crop,before?"coat-repair-before.png":"coat-repair-after.png");
                if (before) match.original=pixels;
                else
                {
                    Physics.SyncTransforms();
                    foreach (var mark in match.marks)
                    {
                        var point=mark.surface.TransformPoint(mark.point);
                        var pixel=cam.WorldToScreenPoint(point);
                        Assert.That(pixel.z,Is.GreaterThan(cam.nearClipPlane));
                        Assert.IsTrue(match.crop.Contains(Vector2Int.FloorToInt(pixel)),"paint mark inside repair crop");
                        var ray=cam.ScreenPointToRay(pixel);
                        Assert.IsTrue(Physics.Raycast(ray,out var hit,4f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore));
                        Assert.AreSame(mark.surface,hit.transform,"painted surface visible from repair camera");
                        Assert.That(Vector3.Distance(point,hit.point),Is.LessThan(.003f),"stripe/sticker must face the camera");
                    }
                    int changed=Changed(match.original,pixels,40);
                    Log($"Matched repair crop {match.crop}; colour difference >40 in {changed}/{pixels.Length} pixels.");
                    Assert.That(changed,Is.GreaterThan(Mathf.Max(32,pixels.Length/100)),"visible change on returned receiver");
                }
                Log($"Repair camera {cam.name} at {target.width}x{target.height}, rear cover {rearRect.width:F0}px wide, crop {match.crop}, {eye.position:F4}/{eye.rotation:F4}, FOV {cam.fieldOfView:F2}; receiver {receiver.position:F4}/{receiver.rotation:F4}");
            }
            finally { cam.targetTexture=prior; RenderTexture.ReleaseTemporary(target); }
            if (before) inspector.ResetView(true);
        }
    }
}
