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
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace BorderRepair.RepairProps.UI.Tests
{
    public sealed partial class ReceiverStagedCleaningTests
    {
        [UnityTest, Timeout(180000)]
        public IEnumerator FirstPerson_UsesDeckAndMugOutsideRepair()
        {
            var interior = SceneManager.GetSceneByPath(Berth04Playable.InteriorArtScene);
            Assert.That(interior.isLoaded, Is.True);
            var corner = Object.FindObjectsByType<B1NightShiftBreak>(FindObjectsSortMode.None)
                .Single(c => c.gameObject.scene == interior);
            var top = Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None)
                .Single(r => r.gameObject.scene == interior && r.name == "Bedside top").bounds;
            foreach (var prop in new[] { corner.Deck, corner.Cup, corner.Coaster })
            {
                Assert.That(prop.gameObject.scene, Is.EqualTo(interior), prop.name);
                Assert.That(prop.position.x, Is.InRange(top.min.x, top.max.x), prop.name);
                Assert.That(prop.position.z, Is.InRange(top.min.z, top.max.z), prop.name);
                Assert.That(prop.position.y, Is.EqualTo(top.max.y).Within(.08f), prop.name);
            }

            var camera = Berth04Playable.Current.Join.Eye;
            var station = clinic.Station;
            var session = station.Session;
            var pending = clinic.PendingReceiveItem;
            var trade = clinic.State.ActiveTrade;
            int tradeCount = clinic.State.customerTrades.Count, caseIndex = session.CaseIndex;
            var record = session.CurrentRecord;
            Assert.That(pending, Is.Not.Null, "first customer still has a receiver to hand over");
            void OutsideRepair()
            {
                Assert.That(clinic.RoomWalking && walker.Aiming && camera.isActiveAndEnabled, Is.True);
                Assert.That(clinic.ConsoleOpen || clinic.Carrying || station.BenchInputOccupied || station.ActiveTool.HasValue,
                    Is.False, "free roaming with an unclaimed repair bench");
                Assert.That(clinic.TradeState, Is.EqualTo(ClinicTradeState.AwaitingReceive));
                Assert.That(clinic.PendingReceiveItem, Is.SameAs(pending));
                Assert.That(clinic.State.ActiveTrade, Is.SameAs(trade));
                Assert.That(clinic.State.customerTrades.Count, Is.EqualTo(tradeCount));
                Assert.That(station.Session, Is.SameAs(session));
                Assert.That(session.CurrentRecord, Is.SameAs(record));
                Assert.That(session.CaseIndex, Is.EqualTo(caseIndex));
            }
            OutsideRepair();

            var track = Resources.Load<AudioClip>("NightShift/NightFerry");
            Assert.That(track, Is.Not.Null, "auditioned NightFerry recording");
            var music = corner.Deck.GetComponentsInChildren<AudioSource>().Single(s => s.clip == track);
            Assert.That(music.isActiveAndEnabled && !music.mute && music.volume > 0, Is.True);
            Assert.That(corner.MusicPlaying || corner.CupHeld, Is.False);
            var home = corner.Cup.position;
            var homeRotation = corner.Cup.rotation;
            int sips = corner.SipCount;
            var directory = Path.GetFullPath(Environment.GetEnvironmentVariable("NIGHTSHIFT_OUT") ?? "Temp");
            // A timed incoming call owns the free-roam hotkeys. Keep the three shots in one uninterrupted visit.
            var calls = ClinicCallRuntime.Current;
            if (calls != null && calls.Active)
                yield return Until(() => !calls.Active, "incoming call has ended", 45f);
            bool callsWereEnabled = calls != null && calls.enabled;
            var previousKeyboard = Keyboard.current;
            float previousVolume = AudioListener.volume;
            var keyboard = InputSystem.AddDevice<Keyboard>("NightShiftRegressionKeyboard");

            IEnumerator Tap(Key key)
            {
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(key));
                yield return null;
                OutsideRepair();
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                yield return null;
                OutsideRepair();
            }

            // The hand's buttons (B1Hand): left click, left held, right click, at the crosshair.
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
                OutsideRepair();
                Buttons(false, false);
                yield return null;
                OutsideRepair();
            }

            IEnumerator WalkTo(Vector3 target)
            {
                float deadline = Time.realtimeSinceStartup + 20f;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W));
                try
                {
                    while (true)
                    {
                        var delta = Vector3.ProjectOnPlane(target - walker.transform.position, Vector3.up);
                        if (delta.magnitude < .07f) break;
                        Assert.That(Time.realtimeSinceStartup, Is.LessThan(deadline),
                            $"W blocked at {walker.transform.position:F2} on the way to {target:F2}");
                        walker.Look(Mathf.Atan2(delta.x, delta.z) * Mathf.Rad2Deg, 8f);
                        yield return null;
                    }
                }
                finally { InputSystem.QueueStateEvent(keyboard, new KeyboardState()); }
                yield return null;
            }

            bool CrosshairHits(Transform prop)
            {
                var ray = camera.ViewportPointToRay(new Vector3(.5f, .5f));
                return Physics.Raycast(ray, out var hit, walker.Reach, Physics.DefaultRaycastLayers,
                    QueryTriggerInteraction.Ignore) && hit.transform.IsChildOf(prop);
            }
            IEnumerator AimAt(Transform prop)
            {
                var collider = prop.GetComponentsInChildren<Collider>().First(c => c.enabled);
                walker.LookAt(collider.bounds.center);
                yield return Until(() => CrosshairHits(prop), "player's center ray reaches " + prop.name, 2f);
                yield return null;
            }
            bool HasPrompt(string key) => B1FiddleRuntime.Instance != null && B1FiddleRuntime.Instance.HintText != null &&
                B1FiddleRuntime.Instance.HintText.Contains(key);
            bool StripSays(string key) => B1Hand.Instance != null && B1Hand.Instance.StripText != null && B1Hand.Instance.StripText.Contains(key);

            IEnumerator Shot(string name)
            {
                OutsideRepair();
                Assert.That(Vector3.Distance(camera.transform.position, walker.Eye.position), Is.LessThan(.01f));
                Assert.That(Quaternion.Angle(camera.transform.rotation, walker.Eye.rotation), Is.LessThan(1f));
                foreach (var prop in new[] { corner.Cup, corner.Deck })
                {
                    // The body must read at gameplay resolution even if an edge of the held hand is cropped.
                    var meshes = prop.GetComponentsInChildren<MeshRenderer>().Where(r => r.enabled && !r.forceRenderingOff &&
                        (camera.cullingMask & (1 << r.gameObject.layer)) != 0);
                    Assert.That(meshes.Any(r => camera.WorldToViewportPoint(r.bounds.center).z > camera.nearClipPlane &&
                        camera.pixelRect.Contains(camera.WorldToScreenPoint(r.bounds.center)) &&
                        Project(r.bounds, camera).width >= 16f), Is.True, prop.name + " visible in " + name);
                }
                yield return view.Capture(Path.Combine(directory, name + ".png"));
            }

            try
            {
                if (callsWereEnabled) calls.enabled = false;
                keyboard.MakeCurrent();
                AudioListener.volume = 1f;
                double dspStart = AudioSettings.dspTime;
                var samples = new float[2048];
                AudioListener.GetOutputData(samples, 0);
                music.GetOutputData(samples, 0);

                // Follow the player route round the counter, through the staff gate and the open bedroom door.
                yield return WalkTo(new Vector3(1.95f, 0, -2.30f));
                yield return WalkTo(new Vector3(2.00f, 0, -.35f));
                yield return WalkTo(new Vector3(.80f, 0, .05f));
                yield return WalkTo(new Vector3(1.90f, 0, 1.35f));
                var bedside = (corner.Deck.position + corner.Coaster.position) * .5f;
                walker.LookAt(corner.Deck.position);
                yield return null;
                yield return Click();
                Assert.That(corner.MusicPlaying || corner.CupHeld, Is.False, "bedroom controls require proximity");

                yield return WalkTo(new Vector3(1.90f, 0, 3.90f));
                yield return WalkTo(bedside + new Vector3(-.41f, 0, -.43f));
                yield return Tap(Key.C);
                yield return Until(() => walker.Crouching && walker.Eye.localPosition.y < 1.2f, "crouched beside the bed");
                yield return AimAt(corner.Deck);
                yield return Until(() => HasPrompt("播放"), $"deck in reach, walk={clinic.CanAimAtWorkSurface}, menu={RepairPropLauncher.Current?.MenuOpen}, call={ClinicCallRuntime.Current?.Active}, roomcam={clinic.RoomCamera?.name}, camera={camera.name}");
                yield return Click();
                Assert.That(corner.CupHeld, Is.False, "a click on the deck cannot pick up its neighbouring cup");
                bool hostHasAudio = !Application.isBatchMode || (AudioSettings.outputSampleRate > 0 &&
                    AudioSettings.dspTime > dspStart && !Environment.GetCommandLineArgs()
                        .Any(a => string.Equals(a, "-noaudio", StringComparison.OrdinalIgnoreCase)));
                if (hostHasAudio)
                {
                    Assert.That(corner.MusicPlaying, Is.True, "a left click on the deck starts it");
                    yield return HearNightShiftAudio(music, samples, 3f);
                }
                yield return Until(() => HasPrompt(hostHasAudio ? "停播" : "播放"), "deck prompt under the crosshair");
                yield return Shot("01-playing");

                yield return AimAt(corner.Cup);
                yield return Until(() => HasPrompt("拿起搪瓷杯"), "mug prompt under the crosshair");
                yield return Click();
                if (hostHasAudio) Assert.That(corner.MusicPlaying, Is.True, "the click only operates what is under the crosshair");
                Assert.That(corner.CupHeld, Is.True, "a left click picks up the bedside mug");
                Assert.That(corner.SipCount, Is.EqualTo(sips));
                yield return new WaitForSecondsRealtime(.4f);
                Assert.That(StripSays("右键"), Is.True, "the held strip says how to put it down: " + B1Hand.Instance?.StripText);
                float heldY = camera.WorldToViewportPoint(corner.Cup.position).y;
                Buttons(true, false);
                yield return Until(() => corner.SipCount == sips + 1 && camera.WorldToViewportPoint(corner.Cup.position).y > heldY + .06f,
                    "holding the left button raises the mug for a sip", 3f);
                OutsideRepair();
                Assert.That(corner.CupHeld, Is.True);
                if (hostHasAudio) Assert.That(corner.MusicPlaying, Is.True, "music continues while sipping");
                yield return Shot("02-sip");
                yield return new WaitForSecondsRealtime(.5f);
                Buttons(false, false);
                yield return new WaitForSecondsRealtime(.5f);
                Assert.That(corner.SipCount, Is.EqualTo(sips + 1), "one hold takes exactly one sip");

                walker.LookAt(corner.Coaster.position);
                yield return null;
                yield return null;
                Assert.That(Vector3.Distance(camera.transform.position, corner.Coaster.position), Is.LessThan(walker.Reach));
                yield return Click(right: true);
                yield return Until(() => !corner.CupHeld && Vector3.Distance(corner.Cup.position, home) < .002f &&
                    Quaternion.Angle(corner.Cup.rotation, homeRotation) < 1f, "a right click settles the mug on its coaster");
                yield return AimAt(corner.Deck);
                yield return Click();
                Assert.That(corner.MusicPlaying || music.isPlaying, Is.False, "a second click stops the deck");
                Assert.That(corner.SipCount, Is.EqualTo(sips + 1));
                yield return Shot("03-returned");
                if (!hostHasAudio)
                    Assert.Inconclusive("Free-roam interactions and captures completed. Batch audio output was unavailable.");
            }
            finally
            {
                Buttons(false, false);
                AudioListener.volume = previousVolume;
                if (callsWereEnabled && calls != null) calls.enabled = true;
                InputSystem.RemoveDevice(keyboard);
                if (previousKeyboard != null && previousKeyboard.added) previousKeyboard.MakeCurrent();
            }
        }

        static IEnumerator HearNightShiftAudio(AudioSource source, float[] samples, float timeout)
        {
            const float floor = .00001f;
            float sourcePeak = 0, listenerPeak = 0;
            float deadline = Time.realtimeSinceStartup + timeout;
            do
            {
                if (source.isPlaying)
                {
                    source.GetOutputData(samples, 0);
                    float signal = Peak();
                    AudioListener.GetOutputData(samples, 0);
                    float mixed = Peak();
                    sourcePeak = Mathf.Max(sourcePeak, signal);
                    listenerPeak = Mathf.Max(listenerPeak, mixed);
                    if (signal > floor && mixed > floor)
                    {
                        Debug.Log($"[NightShift] {source.clip.name} on {source.name}: source peak {signal:G4}, listener peak {mixed:G4}");
                        yield break;
                    }
                }
                yield return null;
            } while (Time.realtimeSinceStartup < deadline);
            Assert.Fail($"{source.clip.name} on {source.name}: source peak {sourcePeak:G4}, listener peak {listenerPeak:G4}");

            float Peak()
            {
                float peak = 0;
                foreach (float sample in samples) peak = Mathf.Max(peak, Mathf.Abs(sample));
                return peak;
            }
        }
    }
}
#endif
