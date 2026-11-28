#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace BorderRepair.RepairProps.UI.Tests
{
    public sealed partial class ReceiverStagedCleaningTests
    {
        // The first-person activities with the hand's buttons (B1Hand): a paper cup filled and drunk at the dispenser,
        // tea made with the kettle, the tin and the bedside mug, a cigarette lit, smoked, ashed and stubbed out, and what
        // is held put away when the player stops walking.
        [UnityTest, Timeout(240000)]
        public IEnumerator FirstPerson_HandMakesTeaDrinksWaterAndSmokes()
        {
            var interior = SceneManager.GetSceneByPath(Berth04Playable.InteriorArtScene);
            Assert.That(interior.isLoaded, Is.True);
            yield return Until(() => B1ActivityRoom.Current != null && B1Hand.Instance != null, "activity room and hand");
            var room = B1ActivityRoom.Current;
            var hand = B1Hand.Instance;
            var kettle = room.Kettle;
            Assert.That(kettle, Is.Not.Null, "kettle made on its base spot");
            Assert.That(kettle.OnBase, Is.True);
            Assert.That(room.Tin, Is.Not.Null, "tea tin made on its spot");
            var corner = Object.FindObjectsByType<B1NightShiftBreak>(FindObjectsSortMode.None).Single(c => c.gameObject.scene == interior);
            var mug = corner.Mug;
            var dispenser = Object.FindObjectsByType<B1Fiddle>(FindObjectsSortMode.None).Single(f => f.kind == B1FiddleKind.WaterDispenser);
            var shelf = B1ActivitySpot.All.Where(s => s.place == B1ActivityPlace.Shelf).OrderBy(s => Vector3.Distance(s.transform.position, kettle.transform.position)).First();
            var ashtray = B1HandTarget.All.FirstOrDefault(t => t.kind == B1TargetKind.Ashtray);
            Assert.That(ashtray, Is.Not.Null, "the night counter's ashtray is a target for the hand");
            var camera = Berth04Playable.Current.Join.Eye;
            var directory = Path.GetFullPath(Environment.GetEnvironmentVariable("NIGHTSHIFT_OUT") ?? "Temp");

            var calls = ClinicCallRuntime.Current;
            if (calls != null && calls.Active) yield return Until(() => !calls.Active, "incoming call has ended", 45f);
            bool callsWereEnabled = calls != null && calls.enabled;
            var previousKeyboard = Keyboard.current;
            var keyboard = InputSystem.AddDevice<Keyboard>("HandActivitiesKeyboard");

            Vector2 Middle() => new Vector2(Screen.width * .5f, Screen.height * .5f);
            void Buttons(bool left, bool right)
            {
                var state = new MouseState { position = Middle() };
                if (left) state = state.WithButton(MouseButton.Left);
                if (right) state = state.WithButton(MouseButton.Right);
                InputSystem.QueueStateEvent(mouse, state);
            }
            IEnumerator Click(bool right = false)
            {
                Buttons(!right, right);
                yield return null;
                Buttons(false, false);
                yield return null;
                yield return null;
            }
            IEnumerator TapKey(Key key)
            {
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(key));
                yield return null;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                yield return null;
            }
            IEnumerator StandAt(float x, float z, float yaw)
            {
                walker.PlaceAt(new Vector3(x, 0, z), yaw, 0);
                yield return null;
                yield return null;
                Assert.That(clinic.CanAimAtWorkSurface, Is.True, $"walking and aiming at {x:F2}, {z:F2}");
            }
            IEnumerator Look(Vector3 at)
            {
                walker.LookAt(at);
                yield return null;
                yield return null;
            }
            string Hint() => B1FiddleRuntime.Instance != null ? B1FiddleRuntime.Instance.HintText : null;
            string Now() => $"held={hand.Held?.Label} hint={Hint()} strip={hand.StripText} toast={B1FiddleRuntime.Instance?.ToastText}";
            IEnumerator Shot(string name)
            {
                yield return view.Capture(Path.Combine(directory, name + ".png"));
            }
            Vector3 Centre(Component c) => c.GetComponentsInChildren<Collider>(true).First().bounds.center;

            try
            {
                if (callsWereEnabled) calls.enabled = false;
                keyboard.MakeCurrent();

                // ---- water: a paper cup off the dispenser, filled under the tap, drunk, crumpled
                yield return StandAt(4.0f, -2.6f, 135);
                yield return Look(dispenser.Spout + Vector3.down * .03f);
                yield return Until(() => Hint() != null && Hint().Contains("纸杯"), "dispenser offers a paper cup: " + Now(), 3f);
                Buttons(true, false);
                yield return Until(() => hand.Held is B1Vessel { Kind: B1VesselKind.PaperCup } c && c.Level > .35f && hand.Flowing,
                    "press and hold takes a cup and fills it: " + Now(), 6f);
                yield return Shot("hand-01-fill-cup");
                yield return Until(() => ((B1Vessel)hand.Held).Level > .7f, "cup fills up", 6f);
                Buttons(false, false);
                yield return null;
                var cup = (B1Vessel)hand.Held;
                Assert.That(cup.Temperature, Is.LessThan(20f), "cold from the dispenser");
                yield return StandAt(4.0f, -2.6f, -60);
                Buttons(true, false);
                yield return Until(() => cup.Sips == 1, "holding the left button drinks: " + Now(), 3f);
                yield return Shot("hand-02-drink-cup");
                Buttons(false, false);
                yield return new WaitForSecondsRealtime(.4f);
                yield return Click(right: true);
                Assert.That(hand.Held, Is.Null, "right click crumples the paper cup: " + Now());
                yield return new WaitForSecondsRealtime(.6f);
                Assert.That(cup == null, Is.True, "the crumpled cup is gone");

                // ---- tea: the bedside mug, a tea bag, the kettle filled and boiled, poured, steeped, drunk
                var bedside = (corner.Deck.position + corner.Coaster.position) * .5f + new Vector3(-.41f, 0, -.43f);
                yield return StandAt(bedside.x, bedside.z, 45);
                yield return Look(Centre(mug));
                yield return Until(() => Hint() == "左键：拿起搪瓷杯", "mug offered: " + Now(), 3f);
                yield return Click();
                Assert.That(hand.Held, Is.SameAs(mug), "left click takes the mug");
                mug.StartWith(0, B1Vessel.Room);   // drunk earlier

                yield return StandAt(3.6f, -2.45f, 180);
                yield return Look(Centre(room.Tin));
                yield return Until(() => Hint() != null && Hint().Contains("茶包"), "tin offers a tea bag: " + Now(), 3f);
                yield return Click();
                Assert.That(mug.TeaBag, Is.True, "tea bag in the mug");
                yield return Look(shelf.Surface + Vector3.up * .03f);
                yield return Until(() => Hint() == "右键：放在这里", "a free place on the worktop: " + Now(), 3f);
                yield return Click(right: true);
                yield return Until(() => mug.Resting && mug.RestSpot == shelf, "mug put down on the worktop", 3f);

                yield return Look(kettle.transform.position + Vector3.up * .1f);
                yield return Until(() => Hint() == "左键：拿起电水壶", "kettle offered: " + Now(), 3f);
                yield return Click();
                Assert.That(hand.Held, Is.SameAs(kettle));
                float before = kettle.Level;
                yield return StandAt(4.0f, -2.6f, 135);
                yield return Look(dispenser.Spout + Vector3.down * .03f);
                Buttons(true, false);
                yield return Until(() => kettle.Level > before + .15f, "the kettle fills under the tap: " + Now(), 6f);
                yield return Shot("hand-03-fill-kettle");
                Buttons(false, false);
                yield return null;

                yield return StandAt(3.6f, -2.45f, 180);
                yield return Look(kettle.HomeSpot.Surface + Vector3.up * .03f);
                yield return Click(right: true);
                yield return Until(() => kettle.OnBase, "kettle back on its base: " + Now(), 3f);
                yield return Look(room.KettleSwitch.Area.center);
                yield return Until(() => Hint() == "左键：打开电水壶", "switch offered: " + Now(), 3f);
                yield return Click();
                Assert.That(kettle.On, Is.True, "switched on");
                yield return new WaitForSecondsRealtime(1.5f);
                yield return Shot("hand-04-boiling");
                yield return Until(() => !kettle.On && kettle.Temperature >= 99.9f, "boils and clicks itself off", 60f);
                StringAssert.Contains("水开了", B1FiddleRuntime.Instance.ToastText);

                yield return Look(kettle.transform.position + Vector3.up * .1f);
                yield return Click();
                Assert.That(hand.Held, Is.SameAs(kettle));
                yield return Look(Centre(mug));
                yield return Until(() => Hint() != null && Hint().Contains("往杯里倒开水"), "pour offered over the mug: " + Now(), 3f);
                Buttons(true, false);
                yield return Until(() => mug.Level > .45f, "pouring: " + Now(), 6f);
                yield return Shot("hand-05-pour");
                yield return Until(() => mug.Level > .8f, "mug filled from the kettle", 8f);
                Buttons(false, false);
                yield return null;
                Assert.That(mug.Temperature, Is.GreaterThan(85f), "boiling water in the mug");
                yield return Click(right: true);
                yield return Until(() => kettle.OnBase, "kettle put back: " + Now(), 3f);
                yield return new WaitForSecondsRealtime(3f);
                Assert.That(mug.Tea, Is.GreaterThan(.05f), "the bag steeps in the hot water");
                yield return Shot("hand-06-steeping");

                yield return Look(Centre(mug));
                yield return Click();
                Assert.That(hand.Held, Is.SameAs(mug));
                Buttons(true, false);
                yield return Until(() => mug.Sips >= 1, "a sip of hot tea: " + Now(), 3f);
                StringAssert.Contains("烫", B1FiddleRuntime.Instance.ToastText);
                Buttons(false, false);
                yield return new WaitForSecondsRealtime(.4f);
                yield return Look(shelf.Surface + Vector3.up * .03f);
                yield return Click(right: true);
                yield return Until(() => mug.Resting, "mug down again", 3f);

                // ---- a cigarette by the night counter's ashtray
                var tray = ashtray.Area.center;
                yield return StandAt(tray.x + .6f, tray.z, -90);
                yield return TapKey(Key.Q);
                Assert.That(hand.Held, Is.InstanceOf<B1Cigarette>(), "Q takes out a cigarette: " + Now());
                var cig = (B1Cigarette)hand.Held;
                walker.Look(-90, -5);
                yield return null;
                Buttons(true, false);
                yield return Until(() => cig.State == B1Cigarette.Stage.Lit, "held left lights it: " + Now(), 3f);
                yield return new WaitForSecondsRealtime(1.2f);
                Buttons(false, false);
                yield return Until(() => cig.Draws >= 1, "let go, the smoke comes out", 3f);
                yield return new WaitForSecondsRealtime(.45f);
                yield return Shot("hand-07-exhale");
                Buttons(true, false);
                yield return new WaitForSecondsRealtime(1.6f);
                Buttons(false, false);
                yield return new WaitForSecondsRealtime(.6f);
                Assert.That(cig.AshMm, Is.GreaterThan(1.2f), "ash on it");
                yield return Look(tray);
                yield return Until(() => Hint() != null && Hint().Contains("弹烟灰"), "ashtray offered: " + Now(), 3f);
                yield return Click();
                Assert.That(cig.AshMm, Is.LessThan(.01f), "ash knocked off");
                int smoked = hand.Smoked;
                yield return Click(right: true);
                Assert.That(hand.Held, Is.Null, "stubbed out");
                Assert.That(hand.Smoked, Is.EqualTo(smoked + 1));
                yield return new WaitForSecondsRealtime(.5f);
                Assert.That(cig != null && ashtray.Area.Contains(cig.transform.position), Is.True, "the butt stays in the ashtray");

                // ---- what is held is put away at once when the player stops walking (the bench, the surgery)
                yield return StandAt(3.6f, -2.45f, 180);
                yield return Look(kettle.transform.position + Vector3.up * .1f);
                yield return Click();
                Assert.That(hand.Held, Is.SameAs(kettle));
                walker.enabled = false;
                yield return null;
                yield return null;
                Assert.That(hand.Held, Is.Null, "nothing held once the player stops walking");
                Assert.That(kettle.OnBase, Is.True, "the kettle went straight back to its base");
            }
            finally
            {
                Buttons(false, false);
                if (walker != null) walker.enabled = true;
                if (callsWereEnabled && calls != null) calls.enabled = true;
                InputSystem.RemoveDevice(keyboard);
                if (previousKeyboard != null && previousKeyboard.added) previousKeyboard.MakeCurrent();
            }
        }
    }
}
#endif
