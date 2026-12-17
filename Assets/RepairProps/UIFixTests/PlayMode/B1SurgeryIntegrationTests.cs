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
        InputSettings.EditorInputBehaviorInPlayMode previousInputRouting;
        InputSettings.BackgroundBehavior previousBackgroundBehavior;
        float priorScale;
        Mouse mouse, priorMouse; bool nativeMouseEnabled;
        int priorCaptureRate;
        bool injectPointer,heldPointer;
        Vector2 desiredPointer;
        void SendPointer()
        {
            if(!injectPointer || (InputState.currentUpdateType & InputUpdateType.Dynamic)==0)return;
            mouse.MakeCurrent();InputSystem.QueueStateEvent(mouse,new MouseState{position=desiredPointer}.WithButton(MouseButton.Left,heldPointer));
        }
        MoritaGameCapture movie;
        void MouseAt(Vector2 point, bool pressed)
        {
            desiredPointer=point;heldPointer=pressed;
            InputSystem.QueueStateEvent(mouse, new MouseState { position = point }.WithButton(MouseButton.Left, pressed));
        }
        SurgeryCloseupRuntime closeup;
        SurgeryProcedureRuntime op;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            // A hidden editor may focus Project Settings while the Game View is capturing.
            // Keep virtual device events in the player loop until this test gives them back.
            previousInputRouting = InputSystem.settings.editorInputBehaviorInPlayMode;
            previousBackgroundBehavior = InputSystem.settings.backgroundBehavior;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            SurgeryLinkRuntime.Enabled = false;   // the close-up opens and closes at once
            priorRun = TwoNightRun.Current;
            priorSave = TwoNightSave.OverrideDirectory;
            priorTutorial = Berth04Playable.StartTutorial;
            priorAutoHide = RepairPropWorkspaceLayout.AutoHide;
            priorCompact = RepairPropWorkspaceLayout.Compact;
            priorScale = Time.timeScale;
            priorCaptureRate=Time.captureFramerate;
            priorMouse=Mouse.current; nativeMouseEnabled=priorMouse!=null && priorMouse.enabled;
            // Disable native mouse only while driving the close-up capture.
            mouse=InputSystem.AddDevice<Mouse>();
            priorCursor = Cursor.visible;
            priorLock = Cursor.lockState;
            priorKeyboard = Keyboard.current;
            keyboard = InputSystem.AddDevice<Keyboard>();
            save = Path.Combine(Path.GetTempPath(), "B1Surgery-" + Guid.NewGuid().ToString("N"));
            TwoNightSave.OverrideDirectory = save;
            TwoNightRun.Clear();
            Time.timeScale = 1;
            // This bedside regression starts inside the clinic, after the street opening.
            Berth04Playable.StartTutorial = false;
            shots = Environment.GetEnvironmentVariable("BORDER_REPAIR_CYBER_SHOTS");
            if (string.IsNullOrWhiteSpace(shots)) shots = "Temp/B1SurgeryProof";
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(Berth04Playable.EntryScene, new LoadSceneParameters(LoadSceneMode.Single));
            yield return Until(() => Berth04Playable.Current?.Ready == true, "B1 clinic ready");
            ClinicTutorialRuntime.Begin();
            yield return Until(() => SurgeryCloseupRuntime.Current?.Panel != null &&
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
            InputSystem.settings.editorInputBehaviorInPlayMode = previousInputRouting;
            InputSystem.settings.backgroundBehavior = previousBackgroundBehavior;
            InputSystem.onBeforeUpdate-=SendPointer;
            movie?.Dispose();
            Time.captureFramerate=priorCaptureRate;
            if(mouse!=null)InputSystem.RemoveDevice(mouse);
            if(nativeMouseEnabled && priorMouse.added)InputSystem.EnableDevice(priorMouse);
            if(priorMouse!=null && priorMouse.added)priorMouse.MakeCurrent();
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

        [UnityTest, Timeout(120000)]
        public IEnumerator PaidInhalerAndFirstScrew()
        {
            var table = SurgeryTableV2Runtime.Current;
            var patient = SurgeryPatientRuntime.Current;
            Assert.That(patient.BeginAtDoor(), Is.True);
            yield return Until(() => patient.PhaseNow == SurgeryPatientRuntime.Phase.AtDoor, "Morita at door");
            Assert.That(patient.Invite(), Is.True);
            yield return Until(() => patient.Patient.GetComponentsInChildren<SurgeryTableControl>(true)
                .Any(c => c.Kind == SurgeryControlKind.Inhaler), "flat chair and inhaler available");
            var straps = table.Controls.Where(c => c.Kind == SurgeryControlKind.Strap).ToArray();
            var state = TwoNightRun.Current;
            int cashBefore = state.Cash;
            var controls = patient.Patient.GetComponentsInChildren<SurgeryTableControl>(true);
            var canister = controls.Single(c => c.Kind == SurgeryControlKind.Inhaler);
            var offer = controls.Single(c => c.Kind == SurgeryControlKind.OfferInhaler);
            Assert.That(canister.Hint, Does.Contain(TwoNightRun.MoritaInhalerPrice.ToString()));
            var walker = Berth04Playable.Current.Join.Walker;
            var station = canister.transform.position + patient.SideDir * .72f - table.HeadDir * .16f;
            walker.PlaceAt(new Vector3(station.x, table.Floor.y + .05f, station.z), 0);
            IEnumerator ClickAt(SurgeryTableControl control)
            {
                walker.LookAt(control.transform.position);
                yield return null; yield return null;
                Assert.That(table.Aimed, Is.SameAs(control), control.name + " reachable from bedside");
                InputSystem.QueueStateEvent(mouse, new MouseState().WithButton(MouseButton.Left,true));
                yield return null; yield return null;
                InputSystem.QueueStateEvent(mouse, new MouseState());
                yield return null;
            }
            yield return ClickAt(canister);
            Assert.That(state.Cash, Is.EqualTo(cashBefore), "picking up previews the fee");
            Assert.That(offer.gameObject.activeInHierarchy, Is.True);
            yield return ClickAt(offer);
            table.Activate(offer);
            table.Activate(straps[0]);
            Assert.That(state.Cash, Is.EqualTo(cashBefore + TwoNightRun.MoritaInhalerPrice));
            Assert.That(state.transactions.Count(t => t.id == TwoNightRun.MoritaInhalerReceipt), Is.EqualTo(1));
            Assert.That(closeup.Open(), Is.False, "finish the inhalation before linking");
            yield return Until(() => patient.PhaseNow == SurgeryPatientRuntime.Phase.Secured, "inhalation completed");
            Assert.That(patient.UsedInhaler && table.StrapsClosed == 0, Is.True);
            Assert.That(closeup.Open(), Is.True);
            if (op.Get("lamp") == 0) closeup.ToggleLamp();
            Assert.That(op.Run("scan"), Is.True);
            yield return Until(() => op.Did("scan"), "diagnosis");
            if (!table.TrayOut) closeup.ToggleTray();
            closeup.SelectTool("Drill");
            yield return Until(() => closeup.ArmReady, "drill in reach");
            if (nativeMouseEnabled) InputSystem.DisableDevice(priorMouse);
            mouse.MakeCurrent();
            injectPointer = true;
            InputSystem.onBeforeUpdate += SendPointer;
            Time.captureFramerate = 15;
            var face = patient.Patient.GetComponentsInChildren<SkinnedMeshRenderer>().Single(r => r.name == "Morita_Head");
            var screw = op.Find("swap.screw1");
            yield return CheckLoadAndRelease(face, screw, true);
            MouseAt(closeup.View.WorldToScreenPoint(op.TargetPoint(screw.target)), true);
            yield return Until(() => op.Did(screw.id), "first screw can be resumed");
            MouseAt(desiredPointer, false);
            yield return null;
        }

        IEnumerator CheckLoadAndRelease(SkinnedMeshRenderer face, SurgeryProcedureRuntime.Command screw, bool paid)
        {
            int brace = face.sharedMesh.GetBlendShapeIndex("Brace");
            int breath = face.sharedMesh.GetBlendShapeIndex("Exhale");
            Assert.That(brace, Is.GreaterThanOrEqualTo(0));
            Assert.That(breath, Is.GreaterThanOrEqualTo(0));
            Vector2 aim = closeup.View.WorldToScreenPoint(op.TargetPoint(screw.target));
            MouseAt(aim, false);
            yield return null;
            var patient = SurgeryPatientRuntime.Current;
            var knee = patient.BoneTransform(SurgeryPatientRuntime.Bone.LeftLowerLeg);
            var hand = patient.BoneTransform(SurgeryPatientRuntime.Bone.LeftHand);
            var upper = patient.BoneTransform(SurgeryPatientRuntime.Bone.RightUpperArm);
            var otherKnee = patient.BoneTransform(SurgeryPatientRuntime.Bone.RightLowerLeg);
            var forearm = patient.BoneTransform(SurgeryPatientRuntime.Bone.RightLowerArm);
            var workingArmBefore = forearm.rotation;
            var elbowBefore = forearm.position;
            var otherKneeBefore = otherKnee.localRotation;
            var upperBefore = upper.rotation;
            var kneeBefore = knee.localRotation;
            var handBefore = hand.rotation;
            var shoulderBefore = upper.position;
            MouseAt(aim, true);
            for (int i=0; i<7; i++) yield return null;
            Assert.That(op.Manual && op.Progress > 0, Is.True);
            float kneeLoad = Quaternion.Angle(kneeBefore,knee.localRotation);
            Assert.That(kneeLoad, Is.GreaterThan(paid ? .3f : 1.5f));
            Assert.That(Quaternion.Angle(handBefore,hand.rotation), Is.GreaterThan(1f));
            Assert.That(Quaternion.Angle(otherKneeBefore,otherKnee.localRotation), Is.GreaterThan(paid ? .18f : 1f));
            Assert.That(Quaternion.Angle(upperBefore,upper.rotation), Is.GreaterThan(paid ? .5f : 3f));
            Assert.That(Vector3.Distance(shoulderBefore,upper.position), Is.LessThan(.001f));
            Assert.That(Vector3.Distance(elbowBefore,forearm.position), Is.LessThan(.001f));
            Assert.That(Quaternion.Angle(workingArmBefore,forearm.rotation), Is.LessThan(.1f));
            float loaded = face.GetBlendShapeWeight(brace);
            Assert.That(loaded, paid ? Is.InRange(8f,22f) : Is.InRange(65f,100f));
            float heldBreath = face.GetBlendShapeWeight(breath);
            string sharedFrame = Environment.GetEnvironmentVariable("MORITA_BEDSIDE_SHARED_FRAME");
            if (paid && !string.IsNullOrWhiteSpace(sharedFrame))
            {
                Assert.That(global::BorderRepair.GameLocalization.Language, Is.EqualTo(global::BorderRepair.GameLanguage.Japanese));
                yield return gameView.Capture(sharedFrame);
            }
            MouseAt(aim,false);
            for (int i=0; i<5; i++) yield return null;
            Assert.That(op.Manual || op.Did(screw.id), Is.False);
            Assert.That(Quaternion.Angle(kneeBefore,knee.localRotation), Is.LessThan(kneeLoad));
            Assert.That(face.GetBlendShapeWeight(brace), Is.LessThan(loaded));
            Assert.That(face.GetBlendShapeWeight(breath), Is.GreaterThan(heldBreath+8));
        }

        [UnityTest, Timeout(600000)]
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
            Assert.That(table.FittedChair, Is.Not.Null, "Production B1 uses the fitted reclining chair");
            Assert.That(table.StrapsClosed, Is.Zero, "Empty chair starts unbuckled");
            Assert.That(table.ChairPose, Is.True);
            walker.PlaceAt(new Vector3(2.8f, .05f, -.28f), 35, 12);
            yield return Shot("01-bay");
            Assert.That(patient.Begin(), Is.True);
            yield return Until(() => patient.PhaseNow == SurgeryPatientRuntime.Phase.TurnAround, "Morita at bedside");
            var hips=patient.BoneTransform(SurgeryPatientRuntime.Bone.Hips);
            var chestAim=patient.BoneTransform(SurgeryPatientRuntime.Bone.Chest).position;
            bool framed=false;
            foreach(float radius in new[]{1.65f,1.4f,1.16f})
            {
                foreach(float yaw in new[]{-30f,30f,-65f,65f,-95f,95f,135f,-135f,180f})
                {
                    var stationPoint=chestAim+Quaternion.AngleAxis(yaw,Vector3.up)*hips.forward*radius;
                    walker.PlaceAt(new Vector3(stationPoint.x,table.Floor.y+.05f,stationPoint.z),0);
                    walker.LookAt(hips.position+Vector3.up*.05f);
                    yield return null;
                    var eyePos=entry.Join.Eye.transform.position;
                    bool Clear(Vector3 at)
                    {
                        var diff=at-eyePos;
                        return !Physics.RaycastAll(eyePos,diff.normalized,diff.magnitude,~0,QueryTriggerInteraction.Ignore)
                            .Any(h=>!h.transform.IsChildOf(patient.Patient.transform) && !h.transform.IsChildOf(walker.transform));
                    }
                    if(!Clear(chestAim)||!Clear(hips.position))continue;
                    // Exclude an eye behind a wall whose collider has a one-sided inner face.
                    var towardEye=eyePos-chestAim;
                    if(Physics.RaycastAll(chestAim,towardEye.normalized,towardEye.magnitude,~0,QueryTriggerInteraction.Ignore)
                        .Any(h=>!h.transform.IsChildOf(patient.Patient.transform) && !h.transform.IsChildOf(walker.transform)))continue;
                    framed=true;break;
                }
                if(framed)break;
            }
            yield return Shot("01a-original-standing");
            yield return ObserveGesture(patient, SurgeryPatientRuntime.Phase.TapLockedWrist, "tap");
            var originalSkin=patient.Patient.GetComponentsInChildren<SkinnedMeshRenderer>().Single(r=>r.name=="Morita_Body");
            var native=Resources.Load<GameObject>("Morita/MoritaPatient").GetComponentsInChildren<SkinnedMeshRenderer>().Single(r=>r.name=="Morita_Body").sharedMesh;
            Assert.That(originalSkin.sharedMesh,Is.SameAs(Resources.Load<Mesh>("MoritaSwap/MoritaBodySocket")));
            Assert.That(originalSkin.sharedMesh.vertexCount,Is.EqualTo(native.vertexCount));
            Assert.That(originalSkin.sharedMesh.bindposes,Is.EqualTo(native.bindposes));
            var straps = table.Controls.Where(c => c.Kind == SurgeryControlKind.Strap).ToList();
            Assert.That(straps.Count, Is.EqualTo(1), "One bedside chest buckle");
            table.Activate(straps[0]);
            Assert.That(table.StrapsClosed, Is.Zero, "Cannot fasten before the patient lies flat");
            yield return Until(() => patient.PhaseNow == SurgeryPatientRuntime.Phase.LieBack, "Morita lowering onto table");
            var joint=patient.BoneTransform(SurgeryPatientRuntime.Bone.RightUpperArm);
            var station=joint.position-table.Right*.64f-table.HeadDir*.25f;
            walker.PlaceAt(new Vector3(station.x,table.Floor.y+.05f,station.z),0);
            yield return new WaitForSeconds(1.7f);
            walker.LookAt(joint.position);
            yield return Shot("01b-lying-transition");
            yield return Until(() => patient.PhaseNow == SurgeryPatientRuntime.Phase.AwaitStraps, "Morita on table");
            Assert.That(table.PoseAmount, Is.LessThan(.001f));
            Assert.That(table.StrapsClosed, Is.Zero);
            var chairCentre = table.FittedChair.HipPosition(0);
            var chairSide = chairCentre - table.Right * 1.40f - table.HeadDir * .36f;
            walker.PlaceAt(new Vector3(chairSide.x, table.Floor.y + .05f, chairSide.z), 0);
            walker.LookAt(chairCentre);
            yield return Shot("01c-flat-before-straps");
            // Check whether each real loose end can be picked from bedside eye height, on either side.
            // Keep a separate receipt so a poorly placed buckle does not mask downstream surgery findings.
            var reachReport = new System.Text.StringBuilder();
            var state = TwoNightRun.Current;
            int cashBefore = state.Cash;
            foreach (var strap in straps)
            {
                bool aimed = false;
                var clasp = strap.GetComponentsInChildren<MeshFilter>()
                    .First(m => m.sharedMesh.name.Contains("Ochre oxide"));
                var vertices = clasp.sharedMesh.vertices;
                foreach (float side in new[] { -1f, 1f })
                {
                    var outward = table.Right * side;
                    var points = vertices.Select(v => clasp.transform.TransformPoint(v))
                        .OrderByDescending(p => Vector3.Dot(p, outward)).Take(vertices.Length / 2).ToArray();
                    var aim = points.Aggregate(Vector3.zero, (sum, p) => sum + p) / points.Length;
                    foreach (float along in new[] { -.30f, .30f, 0 })
                    {
                        var stand = chairCentre + outward * .85f + table.HeadDir *
                            (Vector3.Dot(aim - chairCentre, table.HeadDir) + along);
                        walker.PlaceAt(new Vector3(stand.x, table.Floor.y + .05f, stand.z), 0);
                        walker.LookAt(aim);
                        yield return null; yield return null;
                        if (table.Aimed != strap) continue;
                        aimed = true;
                        break;
                    }
                    if (aimed) break;
                }
                reachReport.AppendLine(strap.Label + " aim=" + aimed);
                table.Activate(strap);
            }
            File.WriteAllText(Path.Combine(shots, "strap-aim.txt"), reachReport.ToString());
            yield return Until(() => patient.PhaseNow == SurgeryPatientRuntime.Phase.Secured, "Morita secured");

            Assert.That(patient.UsedInhaler, Is.False);
            Assert.That(table.StrapsClosed, Is.EqualTo(1));
            Assert.That(state.Cash, Is.EqualTo(cashBefore));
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

            var upper=patient.BoneTransform(SurgeryPatientRuntime.Bone.RightUpperArm);
            Assert.That(upper.Find("RightUpperArm_Mesh").gameObject.activeSelf,Is.False);
            Assert.That(upper.parent.Find("Morita • fixed chest socket/Chest | fixed shoulder socket"),Is.Not.Null);
            var elbow=patient.BoneTransform(SurgeryPatientRuntime.Bone.RightLowerArm);
            var centre=elbow.position + elbow.TransformDirection(Vector3.down)*.035f;
            var photoFeet=centre-table.Right*.72f-table.HeadDir*.22f;
            walker.PlaceAt(new Vector3(photoFeet.x,table.Floor.y+.05f,photoFeet.z),0);
            walker.LookAt(centre);
            yield return Shot("02b-shoulder-to-hand");
            var nearShoulder=upper.position-table.HeadDir*.09f-table.Right*.40f;
            walker.PlaceAt(new Vector3(nearShoulder.x,table.Floor.y+.05f,nearShoulder.z),0);
            walker.LookAt(Vector3.Lerp(upper.position,elbow.position,.24f));
            yield return Shot("02c-tailored-shoulder");
            var chest=patient.BoneTransform(SurgeryPatientRuntime.Bone.Chest).position;
            var bodyFeet=chest-table.Right*1.24f+table.HeadDir*.06f;
            walker.PlaceAt(new Vector3(bodyFeet.x,table.Floor.y+.05f,bodyFeet.z),0);
            walker.LookAt(chest-table.HeadDir*.21f);
            yield return Shot("02d-secured-body");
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
            // Set up the linked station through its normal bedside target. Recording starts
            // after diagnosis; every mechanical action below uses keyboard and mouse input.
            table.Activate(site);
            Assert.That(closeup.Active, Is.True);
            closeup.Snap();
            yield return Until(() => !calls.Card.gameObject.activeInHierarchy && !tutorial.Card.gameObject.activeInHierarchy,
                "surgery has exclusive use of the HUD");
            Assert.That(tutorial.Running && calls.Ringing, Is.True);
            yield return null; yield return null; keyboard.MakeCurrent();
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

            string[] targets = { "ServiceCover", "CoverScrew_01", "CoverScrew_02" };
            string Pick(string id) => closeup.Pick(closeup.View.WorldToScreenPoint(op.TargetPoint(id)));
            foreach (string id in targets) Assert.That(Pick(id), Is.EqualTo(id));
            // Optional benchmark uses the same three camera rays and visible targets on both revisions.
            if (Environment.GetEnvironmentVariable("MORITA_PICK_BENCHMARK") == "1")
            {
                var points = targets.Select(id => (Vector2)closeup.View.WorldToScreenPoint(op.TargetPoint(id))).ToArray();
                var samples = new double[15];
                var timer = new System.Diagnostics.Stopwatch();
                for (int sample = 0; sample < samples.Length; sample++)
                {
                    timer.Restart();
                    foreach (var point in points) closeup.Pick(point);
                    timer.Stop();
                    samples[sample] = timer.Elapsed.TotalMilliseconds / points.Length;
                }
                Array.Sort(samples);
                File.WriteAllText(Path.Combine(shots, "pick-median-ms.txt"),
                    samples[samples.Length / 2].ToString("F4", System.Globalization.CultureInfo.InvariantCulture));
            }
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
            closeup.Unscript();
            if(nativeMouseEnabled)InputSystem.DisableDevice(priorMouse);
            mouse.MakeCurrent();injectPointer=true;InputSystem.onBeforeUpdate+=SendPointer;
            yield return Until(()=>op.Did("scan"),"scan complete");
            Assert.That(op.Next()?.id,Is.EqualTo("tray.out"));
            yield return Shot("07-scan-complete");
            var root=patient.BoneTransform(SurgeryPatientRuntime.Bone.RightLowerArm).Find("Morita v15 • service mechanism");
            Assert.That(root,Is.Not.Null);
            var pin=root.Find("Elbow drive spindle - withdraw outboard");
            var socket=root.Find("Inner spindle locking screw");
            var neutralPin=pin.localPosition;
            var steps=new[]{"screw1","screw2","cover","isolate","disconnect","unlock","withdraw","remove","fit","insert","lock","connect","offer","grip"};
            Assert.That(op.Why(op.Find("swap.withdraw")), Is.Not.Null);
            Time.captureFramerate=15;
            string moviePath=Environment.GetEnvironmentVariable("MORITA_GAME_MOVIE");
            if(!string.IsNullOrEmpty(moviePath))movie=new MoritaGameCapture(moviePath,root);
            IEnumerator Tick()
            {
                yield return null;
                movie?.Frame(op.RunningCommand?.id ?? op.Next()?.id ?? "done",op.Progress);
            }
            for(int i=0;i<steps.Length;i++)
            {
                string id="swap."+steps[i];
                if(op.Next()?.id=="tray.out")
                {
                    InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.T));
                    yield return Tick();yield return Tick();
                    InputSystem.QueueStateEvent(keyboard,new KeyboardState());
                    for(int j=0;j<12;j++)yield return Tick();
                    Assert.That(table.TrayOut,Is.True);
                }
                Assert.That(op.Next()?.id,Is.EqualTo(id));
                var command=op.Find(id);
                var key=(Key)((int)Key.Digit1+Array.IndexOf(SurgeryProcedureRuntime.ToolOrder,command.tool));
                InputSystem.QueueStateEvent(keyboard,new KeyboardState(key));yield return Tick();
                InputSystem.QueueStateEvent(keyboard,new KeyboardState());yield return Tick();
                Assert.That(closeup.Tool,Is.EqualTo(command.tool));
                for(int j=0;j<40 && (j<10 || !closeup.ArmReady);j++)yield return Tick();
                Vector2 Aim()=>closeup.View.WorldToScreenPoint(op.TargetPoint(command.target));
                var p=Aim();
                Assert.That(p.x,Is.InRange(20f,Screen.width-20f),id);
                Assert.That(p.y,Is.InRange(20f,Screen.height-20f),id);
                if (i == 0)
                {
                    yield return CheckLoadAndRelease(paintedHead, command, false);
                    p = Aim();
                }
                if(i==5)
                {
                    MouseAt(p,true);yield return Tick();yield return Tick();
                    MouseAt(p,false);yield return Tick();yield return Tick();
                    Assert.That(op.Did(id),Is.False,"early release cannot unlock");
                    Assert.That(op.Why(op.Find("swap.remove")),Is.Not.Null);
                }
                if (i == 6 || i == 8)
                {
                    // Keep the real input still for longer than the entire command.
                    var start = Aim();
                    MouseAt(start, true);
                    for (int j = 0; j < 50; j++) yield return Tick();
                    Assert.That(op.Manual && !op.Did(id), Is.True, id + " waits for a nudge");
                    float contact = op.Progress;
                    Vector2 direction = i == 6 ? Vector2.up : Vector2.right;
                    float travel = Mathf.Clamp(closeup.View.pixelHeight * .035f, 12f, 42f);
                    MouseAt(start - direction * travel, true);
                    yield return Tick(); yield return Tick();
                    Assert.That(op.Progress, Is.EqualTo(contact), id + " resists wrong direction");
                    MouseAt(start + direction * travel * .5f, true);
                    yield return Tick(); yield return Tick();
                    Assert.That(op.Progress, Is.GreaterThan(contact), id + " follows a partial drag");
                    MouseAt(start + direction * (travel + 1f), true);
                    for (int j = 0; j < 40 && !op.Did(id); j++) yield return Tick();
                    Assert.That(op.Did(id), Is.True, id + " completes on one held drag");
                }
                MouseAt(Aim(),true);
                for(int j=0;j<240 && !op.Did(id);j++)
                {
                    if(j>3 && !op.Manual && j%8==0){MouseAt(Aim(),false);yield return Tick();}
                    MouseAt(Aim(),true); yield return Tick();
                }
                Assert.That(op.Did(id),Is.True,"actual held player input for "+id+" / "+op.LastMessage+" / "+closeup.DebugState+" input "+mouse.position.ReadValue()+" goal "+Aim()+" ready "+closeup.ArmReady+" overPanel "+closeup.Panel.ContainsScreenPoint(Aim()));
                MouseAt(Aim(),false);yield return Tick();yield return Tick();
                if(i==6) Assert.That(Vector3.Distance(pin.localPosition,neutralPin),Is.GreaterThan(.04f),"shaft clear before removal");
                if(i==7) Assert.That(patient.CyberArm,Is.Null,"old module off body");
                if(i==8) Assert.That(patient.CyberArm,Is.SameAs(op.NewArm));
                if(i==9) Assert.That(Vector3.Distance(pin.localPosition,neutralPin),Is.LessThan(.001f),"shaft fully seated");
            }
            Assert.That(op.Complete && !op.Holding,Is.True);
            for(int i=0;i<27;i++)yield return Tick();
            movie?.Dispose();movie=null;
            yield return Shot("09-grip-complete");
            InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.Escape));yield return null;
            InputSystem.QueueStateEvent(keyboard,new KeyboardState());yield return Until(()=>!closeup.Active,"Escape returns to patient");
            Assert.That(patient.CyberArm,Is.SameAs(op.NewArm));
            yield return Until(() => tutorial.Card.gameObject.activeInHierarchy && calls.Card.gameObject.activeInHierarchy, "room HUD restored");
            Assert.That(tutorial.StepId, Is.EqualTo(step));
            Assert.That(calls.Ringing && calls.CallId == "rent-n1", Is.True);
            yield return Shot("10-hud-restored");
            foreach (var strap in straps) table.Activate(strap);
            yield return ObserveGesture(patient, SurgeryPatientRuntime.Phase.TryLightArm, "lift");
            yield return Until(() => patient.PhaseNow == SurgeryPatientRuntime.Phase.Idle, "patient left with the replacement");
        }

        IEnumerator ObserveGesture(SurgeryPatientRuntime patient, SurgeryPatientRuntime.Phase phase, string name)
        {
            yield return Until(() => patient.PhaseNow == phase, name);
            var folder = Environment.GetEnvironmentVariable("MORITA_GESTURE_FRAMES");
            var oldRate = Time.captureFramerate;
            var hips = patient.BoneTransform(SurgeryPatientRuntime.Bone.Hips);
            var wrist = patient.BoneTransform(SurgeryPatientRuntime.Bone.RightHand);
            var leftHand = patient.BoneTransform(SurgeryPatientRuntime.Bone.LeftHand);
            float lowest = wrist.position.y, highest = lowest, closest = 1;
            float firstPeak = float.MinValue, secondPeak = float.MinValue;
            int taps = 0;
            bool touching = false;
            float began = Time.time;
            try
            {
                Time.captureFramerate = 45;
                if (!string.IsNullOrEmpty(folder))
                {
                    var walker = Berth04Playable.Current.Join.Walker;
                    var floor = SurgeryTableV2Runtime.Current.Floor;
                    float radius = phase == SurgeryPatientRuntime.Phase.TapLockedWrist ? .78f : 1.12f;
                    var feet = hips.position + Quaternion.AngleAxis(65, Vector3.up) * hips.forward * radius;
                    walker.PlaceAt(new Vector3(feet.x, floor.y + .05f, feet.z), 0);
                    walker.LookAt(hips.position + hips.up * .42f + hips.forward * .10f);
                }
                int index = 0;
                while (patient.PhaseNow == phase)
                {
                    lowest = Mathf.Min(lowest, wrist.position.y);
                    highest = Mathf.Max(highest, wrist.position.y);
                    closest = Mathf.Min(closest, Vector3.Distance(leftHand.TransformPoint(Vector3.down * .075f), wrist.position));
                    float elapsed = Time.time - began;
                    if (phase == SurgeryPatientRuntime.Phase.TapLockedWrist && elapsed > .9f && elapsed < 2.0f)
                    {
                        var contact = wrist.parent.TransformPoint(new Vector3(-.028f, -.208f, .025f));
                        float gap = Vector3.Distance(leftHand.TransformPoint(Vector3.down * .075f), contact);
                        if (!touching && gap < .032f) { touching = true; taps++; }
                        if (gap > .052f) touching = false;
                    }
                    if (elapsed < 1.25f) firstPeak = Mathf.Max(firstPeak, wrist.position.y);
                    if (elapsed > 2.45f && elapsed < 3.6f) secondPeak = Mathf.Max(secondPeak, wrist.position.y);
                    if (string.IsNullOrEmpty(folder)) yield return null;
                    else yield return gameView.Capture(Path.Combine(folder, name, $"{index++:D3}.png"));
                }
            }
            finally { Time.captureFramerate = oldRate; }
            Assert.That(highest - lowest, Is.GreaterThan(.11f), name + " visible right wrist travel");
            Assert.That(closest, Is.LessThan(.15f), name + " left hand reaches the wrist");
            if (phase == SurgeryPatientRuntime.Phase.TapLockedWrist)
                Assert.That(taps, Is.EqualTo(2), "two distinct contacts with the locked wrist housing");
            else
                Assert.That(firstPeak - secondPeak, Is.GreaterThan(.055f), "the second, measured lift stays below the overshoot");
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
