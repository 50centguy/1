#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using BorderRepair.RepairProps.UI.Tests;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;

namespace BorderRepair.RepairProps.Tests
{
    public sealed partial class BedroomAccessTests
    {
        [UnityTest, Timeout(240000)]
        public IEnumerator NightFerry_PickUpPlayReturn()
        {
            join = Berth04Playable.Current.Join;
            walker = join.Walker;
            body = walker.GetComponent<CharacterController>();
            var game = UnityEngine.Object.FindFirstObjectByType<NightFerryHandheld>();
            Assert.IsNotNull(game, "Apply the twin shelves and charging station before this test.");
            Assert.AreNotSame(game.Upper, game.Dock);
            var pick = game.GetComponent<BoxCollider>();
            var upperRest = new Pose(game.Upper.position, game.Upper.rotation);
            var dockRest = new Pose(game.Dock.position, game.Dock.rotation);
            var previousMove = walker.ScriptedMove;
            var previousCursor = walker.LeaveSystemCursor;
            var lockMode = Cursor.lockState;
            var cursorVisible = Cursor.visible;
            var language = GameLocalization.Language;
            bool hadPreference = PlayerPrefs.HasKey(GameLocalization.PreferenceKey);
            var calls = ClinicCallRuntime.Current;
            bool callsEnabled = calls && calls.enabled;
            var previousKeyboard = Keyboard.current;
            var previousMouse = Mouse.current;
            var keys = InputSystem.AddDevice<Keyboard>("NightFerryTestKeys");
            var mouse = InputSystem.AddDevice<Mouse>("NightFerryTestMouse");
            var output = Path.GetFullPath(Environment.GetEnvironmentVariable("NIGHT_FERRY_OUT") ?? "Temp/NightFerry");
            var view = new UiTestGameView();
            report.Clear();
            collisionMask = 0;
            for (int layer = 0; layer < 32; layer++)
                if (!Physics.GetIgnoreLayerCollision(body.gameObject.layer, layer)) collisionMask |= 1 << layer;
            void KeyState(params Key[] down) => InputSystem.QueueStateEvent(keys, new KeyboardState(down));
            IEnumerator Tap(Key key)
            {
                KeyState(key);
                yield return null;
                KeyState();
                yield return null;
            }
            IEnumerator Walk(float x, float z)
            {
                var offset = new Vector3(x, 0, z) - walker.transform.position;
                var leg = new Leg("walk to bedside / doorway", z, Mathf.Atan2(offset.x, offset.z) * Mathf.Rad2Deg, x);
                yield return Traverse(leg, true);
                Assert.IsTrue(leg.Reached && leg.Supported, "Walkable floor and unobstructed passage: " + leg.Name);
            }
            void AtRest(Transform part, Pose rest)
            {
                Assert.Less(Vector3.Distance(part.position, rest.position), .001f, part.name);
                Assert.Less(Quaternion.Angle(part.rotation, rest.rotation), .1f, part.name);
            }
            try
            {
                GameLocalization.Select(GameLanguage.Japanese);
                if (calls && calls.Active)
                    yield return Berth04Measure.Until(() => !calls.Active, 50, "incoming call ends");
                if (callsEnabled) calls.enabled = false;
                keys.MakeCurrent();
                mouse.MakeCurrent();
                walker.LeaveSystemCursor = true;
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                view.Set(1280, 720);
                yield return Berth04Measure.Until(() => Screen.width == 1280 && Screen.height == 720, 10, "Game View 1280x720");
                yield return StartAt(ClinicZ, 0);
                float width = MeasureOpening();
                Assert.GreaterOrEqual(width, 1.019f, "Previously surveyed 1.03 m doorway, one cell tolerance");
                yield return Walk(DoorX, BedroomZ);
                yield return Walk(2.71f, 4.0f);
                if (!walker.Crouching) yield return Tap(Key.C);
                yield return Berth04Measure.Until(() => walker.Crouching && walker.Eye.localPosition.y < 1.2f, 4, "crouch at the bedside");
                walker.LookAt(pick.bounds.center);
                var neutral = new MouseState { position = new Vector2(Screen.width / 2f, Screen.height / 2f) };
                InputSystem.QueueStateEvent(mouse, neutral);
                yield return Berth04Measure.Until(() => B1Hand.Instance?.AimLine?.Contains("夜航") == true, 5, "Japanese hand prompt under crosshair");
                var before = walker.transform.position;
                var heading = walker.Yaw;
                int listeners = walker.CursorRequests.Count;
                walker.ScriptedMove = null;
                InputSystem.QueueStateEvent(mouse, neutral.WithButton(MouseButton.Left));
                yield return null;
                InputSystem.QueueStateEvent(mouse, neutral);
                yield return Berth04Measure.Until(() => game.Playing, 3, "left-click picks up the upper");
                Assert.IsFalse(pick.enabled || walker.Aiming);
                Assert.AreEqual(listeners + 1, walker.CursorRequests.Count);
                Assert.Greater(Vector3.Distance(game.Upper.position, upperRest.position), .15f);
                AtRest(game.Dock, dockRest);
                float startX = game.Voyage.X;
                KeyState(Key.D, Key.W);
                yield return Berth04Measure.Until(() => game.Voyage.X > startX + 4 && game.Voyage.Distance > .3f, 4, "player steers a moving ferry");
                KeyState();
                Assert.Less(Vector3.Distance(walker.transform.position, before), .02f);
                Assert.AreEqual(heading, walker.Yaw, .01f);
                yield return view.Capture(Path.Combine(output, "night-ferry-ja.png"));
                yield return Tap(Key.Escape);
                Assert.IsTrue(!game.Playing && walker.Aiming && pick.enabled);
                Assert.AreEqual(listeners, walker.CursorRequests.Count);
                AtRest(game.Dock, dockRest);
                AtRest(game.Upper, upperRest);
                // Exercise the real look input now that the charging station has released it.
                walker.LeaveSystemCursor = false;
                InputSystem.QueueDeltaStateEvent(mouse.delta, new Vector2(12, 0));
                yield return Berth04Measure.Until(() => Mathf.Abs(Mathf.DeltaAngle(heading, walker.Yaw)) > .1f, 3, "mouse look restored");
                walker.LeaveSystemCursor = true;
                if (walker.Crouching) yield return Tap(Key.C);
                yield return Walk(DoorX, BedroomZ);
                yield return Walk(DoorX, ClinicZ);
                report.AppendLine($"Door {width:F3} m. Separate dock stayed on table. Upper played, redocked; aim and movement restored.");
            }
            finally
            {
                view.Dispose();
                walker.ScriptedMove = previousMove;
                walker.LeaveSystemCursor = previousCursor;
                if (calls) calls.enabled = callsEnabled;
                InputSystem.RemoveDevice(keys);
                InputSystem.RemoveDevice(mouse);
                previousKeyboard?.MakeCurrent();
                previousMouse?.MakeCurrent();
                Cursor.lockState = lockMode;
                Cursor.visible = cursorVisible;
                GameLocalization.Select(language);
                if (!hadPreference) { PlayerPrefs.DeleteKey(GameLocalization.PreferenceKey); PlayerPrefs.Save(); }
                Directory.CreateDirectory(output);
                File.WriteAllText(Path.Combine(output, "night-ferry-access.txt"), report.ToString());
            }
        }
    }
}
#endif
