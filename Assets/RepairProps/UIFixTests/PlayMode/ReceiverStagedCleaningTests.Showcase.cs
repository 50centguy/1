#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using BorderRepair.TwoNight;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace BorderRepair.RepairProps.UI.Tests
{
    public sealed partial class ReceiverStagedCleaningTests
    {
        // Reshine-style step feedback: every commit pops a burst at its part, finishing a phase shows a banner,
        // and the "before" picture is taken on arrival, before the first step. Captures land in EXTERIOR_OUT/Showcase.
        [UnityTest, Timeout(180000)]
        public IEnumerator FirstReceiver_StepsPopAndPhasesBanner()
        {
            Assert.That(clinic.Interact(ClinicTradeAction.Receive), Is.True, clinic.LastMessage);
            clinic.Counter.DismissDialogue();
            Assert.That(clinic.PlaceOnBench(), Is.True);
            var bridge = clinic.Station.Inspector.CurrentItem.GetComponent<RepairPropStationBridge>();
            yield return Until(() => bridge.CanInteract && bridge.Showcase != null && bridge.Showcase.BeforeCaptured, "before shot on the bench");
            var showcase = bridge.Showcase;
            var flow = bridge.Flow;
            var directory = Path.Combine(Environment.GetEnvironmentVariable("EXTERIOR_OUT") ?? "Temp", "Showcase");
            Directory.CreateDirectory(directory);
            IEnumerator Shot(string name) => view.Capture(Path.Combine(directory, name + ".png"));
            RepairPropWorkspaceLayout.AutoHide = true;
            RepairPropWorkspaceLayout.Pinned = false;
            RepairPropFeel.Enabled = false;
            void Run(string id)
            {
                var command = flow.Definition.FindCommand(id);
                Assert.That(command, Is.Not.Null, id);
                Assert.That(bridge.SelectTarget(command.target), Is.True, id);
                Assert.That(bridge.ExecuteFromPanel(id), Is.True, id + " / " + flow.LastFeedback);
            }
            int bursts = showcase.StepBursts, banners = showcase.PhaseBanners;
            Run("test.signal");
            Assert.That(showcase.StepBursts, Is.EqualTo(bursts), "a failing initial test is a finding, not progress");
            Run("test.identity");
            Run("power.off");
            yield return WaitSeconds(.18f);
            yield return Shot("step-01-burst");
            Run("fixture.disconnect");
            yield return WaitSeconds(.25f);
            yield return Shot("step-02-phase-banner");
            Run("remove.RX_CoverScrew_01");
            Run("remove.RX_CoverScrew_02");
            yield return WaitSeconds(.2f);
            yield return Shot("step-03-screw-bursts");
            Debug.Log($"[Showcase] bursts={showcase.StepBursts - bursts} banners={showcase.PhaseBanners - banners}");
            Assert.That(showcase.StepBursts - bursts, Is.GreaterThanOrEqualTo(4), "steps pop");
            Assert.That(showcase.PhaseBanners - banners, Is.GreaterThanOrEqualTo(1), "phase banner");
        }

        // Called at the end of the full first-receiver repair: the item is really cleaned, reassembled and retested.
        IEnumerator ShowcaseAfterRealRepair(RepairPropStationBridge bridge, string proofDirectory)
        {
            var showcase = bridge.Showcase;
            var flow = bridge.Flow;
            Assert.That(showcase.BeforeCaptured, Is.True, "arrival picture");
            var directory = Path.Combine(Path.GetDirectoryName(proofDirectory), "Showcase");
            Directory.CreateDirectory(directory);
            IEnumerator Shot(string name) => view.Capture(Path.Combine(directory, name + ".png"));
            var poses = flow.Definition.nodes.Select(n => flow.GetObject(n.objectName)).Where(t => t != null).Distinct()
                .ToDictionary(t => t, t => (t.localPosition, t.localRotation, t.localScale));
            var root = bridge.transform;
            var rootPose = (root.localPosition, root.localRotation, root.localScale);
            showcase.PlayShowcaseNow();
            Assert.That(showcase.ShowcasePlaying, Is.True, "exploded view starts");
            Assert.That(showcase.PieceCount, Is.GreaterThanOrEqualTo(3));
            Debug.Log("[Showcase] pieces=" + showcase.PieceCount);
            yield return WaitSeconds(.30f);
            yield return Shot("02-exploding");
            yield return WaitSeconds(.60f);
            yield return Shot("03-exploded-hold");
            yield return WaitSeconds(.85f);
            yield return Shot("04-reassembling");
            yield return Until(() => !showcase.ShowcasePlaying, "pieces snap back");
            Assert.That(Vector3.Distance(root.localPosition, rootPose.localPosition), Is.LessThan(1e-5f), "item back on its seat");
            Assert.That(Vector3.Distance(root.localScale, rootPose.localScale), Is.LessThan(1e-5f), "item at full size");
            foreach (var pair in poses)
            {
                Assert.That(Vector3.Distance(pair.Key.localPosition, pair.Value.localPosition), Is.LessThan(1e-5f), pair.Key.name + " back home");
                Assert.That(Quaternion.Angle(pair.Key.localRotation, pair.Value.localRotation), Is.LessThan(.01f), pair.Key.name + " turned home");
            }
            Assert.That(showcase.ComparisonOpen, Is.True, "before/after card opens");
            yield return WaitSeconds(.9f);
            yield return Shot("05-compare-sweep");
            yield return WaitSeconds(2.2f);
            yield return Shot("06-compare-half");
            showcase.Wipe = .7f;
            yield return null;
            yield return Shot("07-compare-dragged");
            SaveTexture(showcase.BeforeShot, Path.Combine(directory, "before.png"));
            SaveTexture(showcase.AfterShot, Path.Combine(directory, "after.png"));
            Assert.That(showcase.BenchPanelsHidden, Is.True, "bench panels step aside for the showcase");
            showcase.CloseComparison();
            Assert.That(showcase.ComparisonOpen, Is.False);
            Assert.That(showcase.BenchPanelsHidden, Is.False, "bench panels come back");
        }

        static IEnumerator WaitSeconds(float seconds)
        {
            float until = Time.unscaledTime + seconds;
            while (Time.unscaledTime < until) yield return null;
        }

        static void SaveTexture(Texture texture, string path)
        {
            if (!(texture is RenderTexture rt)) return;
            var previous = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            tex.Apply();
            RenderTexture.active = previous;
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.Destroy(tex);
        }
    }
}
#endif
