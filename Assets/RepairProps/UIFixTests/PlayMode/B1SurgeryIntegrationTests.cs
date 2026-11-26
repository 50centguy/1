#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using BorderRepair.TwoNight;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace BorderRepair.RepairProps.UI.Tests
{
    public sealed class B1SurgeryIntegrationTests
    {
        UiTestGameView gameView;
        TwoNightState priorRun;
        string priorSave, save, shots;
        bool priorTutorial, priorCompact, priorAutoHide, priorCursor;
        CursorLockMode priorLock;
        Keyboard keyboard, priorKeyboard;
        float priorScale;
        SurgeryCloseupRuntime closeup;
        SurgeryProcedureRuntime op;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            priorRun = TwoNightRun.Current;
            priorSave = TwoNightSave.OverrideDirectory;
            priorTutorial = Berth04Playable.StartTutorial;
            priorAutoHide = RepairPropWorkspaceLayout.AutoHide;
            priorCompact = RepairPropWorkspaceLayout.Compact;
            priorScale = Time.timeScale;
            priorCursor = Cursor.visible;
            priorLock = Cursor.lockState;
            priorKeyboard = Keyboard.current;
            keyboard = InputSystem.AddDevice<Keyboard>();
            save = Path.Combine(Path.GetTempPath(), "B1Surgery-" + Guid.NewGuid().ToString("N"));
            TwoNightSave.OverrideDirectory = save;
            TwoNightRun.Clear();
            Time.timeScale = 1;
            Berth04Playable.StartTutorial = true;
            shots = Environment.GetEnvironmentVariable("BORDER_REPAIR_CYBER_SHOTS");
            if (string.IsNullOrWhiteSpace(shots)) shots = "Temp/B1SurgeryProof";
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(Berth04Playable.EntryScene, new LoadSceneParameters(LoadSceneMode.Single));
            yield return Until(() => Berth04Playable.Current?.Ready == true && SurgeryCloseupRuntime.Current?.Panel != null &&
                ClinicTutorialRuntime.Current?.Card.gameObject.activeInHierarchy == true, "B1 entry, additive clinic and active tutorial");
            closeup = SurgeryCloseupRuntime.Current;
            op = SurgeryProcedureRuntime.Current;
            gameView = new UiTestGameView();
            gameView.Set(1600, 900);
            yield return Until(() => Screen.width == 1600 && Screen.height == 900, "1600 x 900 Game View");
            Berth04Playable.Current.Join.Walker.LeaveSystemCursor = true;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (closeup != null) { closeup.Unscript(); closeup.Close(); }
            gameView?.Dispose();
            if (keyboard != null) InputSystem.RemoveDevice(keyboard);
            if (priorKeyboard != null && priorKeyboard.added) priorKeyboard.MakeCurrent();
            SceneManager.SetActiveScene(SceneManager.CreateScene("B1SurgeryCleanup"));
            for (int i = SceneManager.sceneCount - 1; i >= 0; --i)
            {
                var scene = SceneManager.GetSceneAt(i);
                if (scene.path == Berth04Playable.EntryScene || scene.path == Berth04Playable.PlayableClinicScene ||
                    scene.path == Berth04Playable.DistrictScene) yield return SceneManager.UnloadSceneAsync(scene);
            }
            TwoNightSave.OverrideDirectory = priorSave;
            TwoNightRun.Set(priorRun);
            Berth04Playable.StartTutorial = priorTutorial;
            RepairPropWorkspaceLayout.AutoHide = priorAutoHide;
            RepairPropWorkspaceLayout.Compact = priorCompact;
            Time.timeScale = priorScale;
            Cursor.lockState = priorLock;
            Cursor.visible = priorCursor;
            if (Directory.Exists(save)) Directory.Delete(save, true);
        }

        [UnityTest, Timeout(240000)]
        public IEnumerator BedsideLightingScanHudAndReplacementRetest()
        {
            var entry = Berth04Playable.Current;
            var table = SurgeryTableV2Runtime.Current;
            var patient = SurgeryPatientRuntime.Current;
            var gantry = SurgeryGantryV2Runtime.Current;
            var walker = entry.Join.Walker;
            var tutorial = ClinicTutorialRuntime.Current;
            var calls = ClinicCallRuntime.Current;
            Assert.That(op.B1Calibration, Is.True);
            Assert.That(SceneManager.GetSceneByPath(Berth04Playable.DistrictScene).isLoaded, Is.True);
            if (!table.ChairPose) table.Activate(table.Controls.First(c => c.Kind == SurgeryControlKind.Pendant));
            walker.PlaceAt(new Vector3(2.8f, .05f, -.28f), 35, 12);
            yield return Shot("01-bay");
            Assert.That(patient.Begin(), Is.True);
            yield return Until(() => patient.PhaseNow == SurgeryPatientRuntime.Phase.WaitClear, "Morita at bedside");
            var straps = table.Controls.Where(c => c.Kind == SurgeryControlKind.Strap).ToList();
            Assert.That(straps.Count, Is.EqualTo(3));
            foreach (var strap in straps) table.Activate(strap);
            yield return Until(() => patient.PhaseNow == SurgeryPatientRuntime.Phase.AwaitStraps, "Morita on table");
            foreach (var strap in straps) table.Activate(strap);
            yield return Until(() => patient.PhaseNow == SurgeryPatientRuntime.Phase.Secured, "Morita secured");

            var head = patient.BoneTransform(SurgeryPatientRuntime.Bone.Head);
            var paintedHead = patient.Patient.GetComponentsInChildren<SkinnedMeshRenderer>()
                .SingleOrDefault(r => r.name == "Morita_Head" && r.enabled && !r.forceRenderingOff && r.sharedMesh != null);
            Assert.That(paintedHead, Is.Not.Null, "the painted Morita head is mounted on the seated patient");
            // Use the deformed head, not the import's conservative skinned bounds.
            var bakedHead = new Mesh();
            Vector3 face;
            try
            {
                // With its transform's scale baked in, the vertices come back in that transform's own space.
                // (The FBX node carries the export's unit scale; baked without it, TransformPoint applies it twice.)
                paintedHead.BakeMesh(bakedHead, true);
                bakedHead.RecalculateBounds();
                face = paintedHead.transform.TransformPoint(bakedHead.bounds.center);
            }
            finally { UnityEngine.Object.DestroyImmediate(bakedHead); }
            var feet = face - table.Right * .43f - table.HeadDir * .48f;
            walker.PlaceAt(new Vector3(feet.x, table.Floor.y + .05f, feet.z), 0);
            walker.LookAt(face);
            yield return null;
            var eye = entry.Join.Eye;
            var toEye = eye.transform.position - face;
            Assert.That(toEye.magnitude, Is.LessThan(1.15f), $"bedside close portrait: face {face:F3}, head bone {head.position:F3}, " +
                $"eye {eye.transform.position:F3}, head node scale {paintedHead.transform.lossyScale:F3}");
            Assert.That(Vector3.Dot(head.forward, toEye.normalized), Is.GreaterThan(.4f), "face visible from the front quarter");
            var projectedFace = eye.WorldToViewportPoint(face);
            Assert.That(projectedFace.z, Is.Positive);
            Assert.That(projectedFace.x, Is.InRange(.4f, .6f));
            Assert.That(projectedFace.y, Is.InRange(.4f, .6f));
            yield return Shot("02-morita-bedside");

            var site = patient.Site.GetComponent<SurgeryTableControl>();
            var siteAt = site.transform.position;
            foreach (var offset in new[] { -table.Right * .78f, -table.Right * .65f - table.HeadDir * .22f,
                table.Right * .82f, -table.HeadDir * .65f - table.Right * .45f })
            {
                feet = siteAt + offset;
                walker.PlaceAt(new Vector3(feet.x, table.Floor.y + .05f, feet.z), 0);
                walker.LookAt(siteAt);
                yield return new WaitForSeconds(.18f);
                if (table.Aimed == site) break;
            }
            Assert.That(table.Aimed, Is.SameAs(site), "normal bedside interaction target");
            var step = tutorial.StepId;
            Assert.That(calls.Begin("rent-n1", true), Is.True);
            yield return Shot("03-bedside-prompt-and-call");
            table.Activate(site);
            Assert.That(closeup.Active, Is.True);
            closeup.Snap();
            yield return Until(() => !calls.Card.gameObject.activeInHierarchy && !tutorial.Card.gameObject.activeInHierarchy,
                "surgery has exclusive use of the HUD");
            Assert.That(tutorial.Running && calls.Ringing, Is.True);
            bool trayBefore = table.TrayOut;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.T));
            yield return Until(() => table.TrayOut != trayBefore, "T reaches surgery tray");
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            yield return null;
            Assert.That(calls.Ringing, Is.True, "T did not also pick up the call");
            closeup.ToggleTray();
            if (gantry.LampOn) closeup.Panel.LampButton.onClick.Invoke();
            Assert.That(op.Next().id, Is.EqualTo("lamp.on"));
            var pose = closeup.View.transform;
            var position = pose.position;
            var rotation = pose.rotation;
            yield return Shot("04-lamp-off");
            closeup.Panel.LampButton.onClick.Invoke();
            yield return null;
            var middle = op.TargetPoint(SurgeryProcedureRuntime.Whole);
            var lightRay = new Ray(gantry.Lamp.transform.position, gantry.Lamp.transform.forward);
            Assert.That(Vector3.Cross(middle - lightRay.origin, lightRay.direction).magnitude, Is.LessThan(.02f));
            Assert.That(gantry.Lamp.spotAngle, Is.LessThan(40));
            Assert.That(Vector3.Distance(position, pose.position), Is.LessThan(.001f));
            Assert.That(Quaternion.Angle(rotation, pose.rotation), Is.LessThan(.05f));
            yield return Shot("05-lamp-on");

            string[] targets = { "ServiceCover", "CoverScrew_01", "ClampBolt_02", "ClampTape" };
            string Pick(string id) => closeup.Pick(closeup.View.WorldToScreenPoint(op.TargetPoint(id)));
            foreach (string id in targets) Assert.That(Pick(id), Is.EqualTo(id));
            closeup.Panel.ArmButton("Scanner").onClick.Invoke();
            Point(middle, false);
            yield return Until(() => closeup.ArmReady && closeup.Aligned, "scanner on arm");
            Point(middle, true);
            yield return Until(() => closeup.Working && closeup.ScannedSections > 0, "one or more sections sampled");
            yield return new WaitForSeconds(.4f);
            Assert.That(op.Progress, Is.GreaterThan(0).And.LessThan(.5f));
            var beam = op.GetComponentInChildren<LineRenderer>();
            Assert.That(beam.enabled, Is.True);
            var emitter = closeup.View.WorldToScreenPoint(beam.GetPosition(0));
            var spot = closeup.View.WorldToScreenPoint(beam.GetPosition(1));
            Assert.That(spot.x - emitter.x, Is.GreaterThan(Screen.width * .08f), "scanner projects from outside the forearm");
            var scanner = gantry.ToolTip("Scanner");
            var shoulder = gantry.Gantry.GetComponentsInChildren<Transform>().Single(t => t.name == "BGT_Arm_Scanner_Shoulder");
            Assert.That(scanner.IsChildOf(shoulder), Is.True);
            foreach (string id in targets)
            {
                Assert.That(Pick(id), Is.EqualTo(id));
                AssertSight(shoulder, op.TargetPoint(id), id);
            }
            yield return Shot("06-scanning");
            Assert.That(closeup.ScanSpan(out var from, out var to), Is.True);
            for (int pass = 0; pass < 6 && !op.Did("scan"); pass++)
                for (int i = 0; i <= 40 && !op.Did("scan"); i++)
                {
                    float k = pass % 2 == 0 ? i / 40f : 1 - i / 40f;
                    Point(Vector3.LerpUnclamped(from, to, -.12f + 1.24f * k), true);
                    yield return null;
                    yield return null;
                }
            Point(middle, false);
            Assert.That(op.Next()?.id, Is.EqualTo("remove.CoverScrew_01"));
            yield return Shot("07-scan-complete");
            Assert.That(calls.Ringing, Is.True, "ring timer froze during surgery");

            // Use the existing timed command path for disassembly and fitting. The three
            // calibration passes below go through the linked probe and its pointer input.
            closeup.SelectTool(null);
            for (int i = 0; i < 32 && op.Next()?.id != "test.link"; ++i)
            {
                var next = op.Next();
                Assert.That(next, Is.Not.Null);
                Assert.That(closeup.RunFromPanel(next.id), Is.True, next.id);
                if (op.Running) op.FastForward();
                yield return Until(() => !op.Running, next.id);
            }
            Assert.That(op.Next()?.id, Is.EqualTo("test.link"));
            Assert.That(patient.CyberArm, Is.SameAs(op.NewArm));
            closeup.SelectTool("Probe");
            var plug = op.TargetPoint("NeuralPlug");
            var aim = plug;
            for (int n = 0; n < 6; n++)
            {
                Point(aim, false);
                yield return Until(() => closeup.ArmReady, "probe ready");
                yield return new WaitForSeconds(.65f);
                var miss = Vector3.ProjectOnPlane(plug - closeup.Tip, Vector3.up);
                if (miss.magnitude < SurgeryCloseupRuntime.ProbeTolerance * .6f) break;
                aim += miss;
            }
            Assert.That(closeup.Aligned, Is.True);
            Point(aim, true);
            yield return Until(() => op.SamplingLink, "first probe contact");
            Point(aim, false);
            yield return Until(() => !op.Manual, "early release aborts the reading");
            Assert.That(op.LinkResults.Count, Is.Zero);
            Point(aim, true);
            yield return Until(() => op.LinkResults.Count == 1, "command echo");
            Point(aim, false);
            yield return null;
            Point(aim, true);
            yield return Until(() => op.SamplingLink, "grip contact");
            Point(aim + table.Right * .09f, true);
            yield return Until(() => !op.Manual, "slipping off the plug discards the grip reading");
            Assert.That(op.LinkResults.Count, Is.EqualTo(1));
            Point(aim, false);
            yield return Until(() => closeup.Aligned, "probe back on plug");
            Point(aim, true);
            yield return Until(() => op.GripStable, "steady grip");
            Assert.That(op.LinkResults.Count, Is.EqualTo(1), "stability alone does not record grip");
            yield return Shot("08-steady-grip");
            Assert.That(patient.RightHandCurl, Is.GreaterThan(.8f), "replacement hand visibly holds the grip");
            Point(aim, false);
            yield return Until(() => op.LinkResults.Count == 2 && op.ReturningToZero, "release records grip");
            Assert.That(op.BeginManual("test.link"), Is.False, "cannot sample while opening the hand");
            yield return Until(() => !op.ReturningToZero, "open hand returns to zero");
            Assert.That(patient.RightHandCurl, Is.LessThan(.03f));
            Point(aim, true);
            yield return Until(() => op.Complete && op.LinkResults.Count == 3, "final zero verification");
            Point(aim, false);
            yield return Shot("09-retest-complete");
            closeup.Close();
            yield return Until(() => tutorial.Card.gameObject.activeInHierarchy && calls.Card.gameObject.activeInHierarchy, "room HUD restored");
            Assert.That(tutorial.StepId, Is.EqualTo(step));
            Assert.That(calls.Ringing && calls.CallId == "rent-n1", Is.True);
            yield return Shot("10-hud-restored");
        }

        // The scanner meshes have no pick colliders. Check the actual rendered triangles between
        // the eye and each service point independently of the gameplay pickup ray.
        void AssertSight(Transform scanner, Vector3 target, string id)
        {
            var ray = closeup.View.ScreenPointToRay(closeup.View.WorldToScreenPoint(target));
            float distance = Vector3.Distance(ray.origin, target);
            var intersect = typeof(UnityEditor.HandleUtility).GetMethod("IntersectRayMesh",
                BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public, null,
                new[] { typeof(Ray), typeof(Mesh), typeof(Matrix4x4), typeof(RaycastHit).MakeByRefType() }, null);
            Assert.That(intersect, Is.Not.Null, "Unity Editor mesh picking API");
            foreach (var filter in scanner.GetComponentsInChildren<MeshFilter>())
            {
                var renderer = filter.GetComponent<MeshRenderer>();
                if (renderer == null || !renderer.enabled || renderer.forceRenderingOff || filter.sharedMesh == null) continue;
                object[] args = { ray, filter.sharedMesh, filter.transform.localToWorldMatrix, default(RaycastHit) };
                if ((bool)intersect.Invoke(null, args))
                    Assert.That(((RaycastHit)args[3]).distance, Is.GreaterThanOrEqualTo(distance), filter.name + " obscures " + id);
            }
        }

        IEnumerator Shot(string name) => gameView.Capture(Path.Combine(shots, "b1-surgery-" + name + ".png"));

        void Point(Vector3 world, bool down) => closeup.Script(closeup.View.WorldToScreenPoint(world), down);

        static IEnumerator Until(Func<bool> ready, string what)
        {
            float deadline = Time.realtimeSinceStartup + 25;
            while (!ready() && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(ready(), Is.True, what);
        }
    }
}
#endif
