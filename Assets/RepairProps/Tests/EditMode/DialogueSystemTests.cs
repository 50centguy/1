using System.Collections.Generic;
using System.IO;
using System.Linq;
using BorderRepair.RepairProps;
using BorderRepair.RepairProps.Dialogue;
using BorderRepair.TwoNight;
using NUnit.Framework;
using UnityEngine;
using static BorderRepair.RepairProps.RepairPropStoryText;

namespace BorderRepair.RepairProps.Tests
{
    public sealed class DialogueSystemTests
    {
        const string Folder = "Assets/RepairProps/Story/Resources/RepairPropsStory/";

        sealed class FakeWorld : IDialogueWorld
        {
            public readonly HashSet<string> facts = new HashSet<string>();
            public readonly Dictionary<string, float> numbers = new Dictionary<string, float>();
            public FakeWorld(params string[] facts) { foreach (var f in facts) this.facts.Add(f); }
            public bool Has(string kind, string arg) => facts.Contains(kind + ":" + arg);
            public bool TryNumber(string name, out float value) => numbers.TryGetValue(name, out value);
        }

        [SetUp] public void Fresh() => Reload();

        [Category("BerthStory"), TestCase(0), TestCase(1)]
        public void ResumeHarukaReply_DoesNotApplyChoiceTwice(int reply)
        {
            var call = Load<CallFile>("calls").calls.Single(c => c.id == "patrol-receiver");
            var world = new FakeWorld();
            int writes = 0;
            var first = new DialogueRunner(call, world, (_, __) => writes++);
            while (!first.AwaitingChoice) Assert.IsTrue(first.Advance());
            int savedLine = first.Index;
            var selected = first.Choose(reply);
            Assert.NotNull(selected);
            int committedWrites = writes;
            var resumed = new DialogueRunner(call, world, (_, __) => writes++);
            Assert.IsTrue(resumed.Restore(savedLine, true, first.ReplyTarget));
            Assert.IsTrue(resumed.Advance());
            Assert.AreEqual(selected.next, resumed.Line.id);
            Assert.AreEqual(committedWrites, writes);
            var unanswered = new DialogueRunner(call, world, (_, __) => Assert.Fail("Restore reapplied a line effect"));
            Assert.IsTrue(unanswered.Restore(savedLine, false, null));
            Assert.AreEqual(2, unanswered.Choices.Count);
        }

        [Test, Category("BerthStory")]
        public void CareCall_AvailableAfterTheLastDelivery()
        {
            var call = Load<CallFile>("calls").calls.Single(c => c.id == "care-omamori");
            Assert.IsTrue(DialogueCondition.Evaluate(call.trigger, new FakeWorld("flag:three-night-story", "phase:Night1Ledger", "delivered:omamori")));
            Assert.IsFalse(DialogueCondition.Evaluate(call.trigger, new FakeWorld("phase:Night1Ledger")));
        }

        [Category("BerthStory"), TestCase(true), TestCase(false)]
        public void FinalLedger_DrainsMissedCallsInOrder(bool told)
        {
            var state = new TwoNightState { threeNightStory = true, night = 3, phase = TwoNightPhase.Night3Ended };
            foreach (string kind in new[] { "receiver", "power", "omamori" })
                state.customerTrades.Add(new ClinicCustomerTrade { caseId = "repair-prop-" + kind, state = ClinicTradeState.Delivered });
            var order = new List<string> { "rent-n1", "dealer-intro", "patrol-receiver", "care-omamori", "rent-n2" };
            if (!told) order.Add("rin-night2-callback");
            order.Add("rent-n3");
            order.Add("rin-final-12b");
            foreach (string id in order)
            {
                Assert.AreEqual(id, ClinicCallRuntime.NextCall(state, 0)?.id);
                if (id == "patrol-receiver" && told) state.Phone.flags.Add("told-haruka");
                state.Phone.completed.Add(id);
                state = JsonUtility.FromJson<TwoNightState>(JsonUtility.ToJson(state));
            }
            Assert.IsNull(ClinicCallRuntime.NextCall(state, 100));
        }

        [Test, Category("BerthStory")]
        public void OldCheckpoint_ContinuesWithItsSecondNightLandlord()
        {
            var state = JsonUtility.FromJson<TwoNightState>(
                "{\"version\":2,\"night\":2,\"phase\":6,\"customerTrades\":[{\"caseId\":\"repair-prop-omamori\",\"state\":3}]}");
            Assert.IsNull(ClinicCallRuntime.NextCall(state, 8));
            Assert.AreEqual("rent-n2", ClinicCallRuntime.NextCall(state, 9)?.id);
            state.Phone.completed.Add("rent-n2");
            Assert.IsNull(ClinicCallRuntime.NextCall(state, 1000));
        }

        [Category("BerthStory"), TestCase("removed-call"), TestCase("rent-n1")]
        public void BrokenPending_LeavesRemainingCallsAvailable(string pending)
        {
            var state = new TwoNightState { phase = TwoNightPhase.Night2Open, night = 2 };
            state.Phone.completed.Add("rent-n1");
            state.Phone.pending = pending;
            state.Phone.line = 999;
            state.Phone.replied = true;
            state.Phone.replyTarget = "obsolete";
            Assert.AreEqual("rent-n2", ClinicCallRuntime.NextCall(state, 9)?.id);
            Assert.IsNull(state.Phone.pending);
            Assert.AreEqual(0, state.Phone.line);
            Assert.IsFalse(state.Phone.replied);
            Assert.IsNull(state.Phone.replyTarget);
        }

        [Test, Category("BerthStory")]
        public void NightEnd_KeepsThePendingQuestionForContinue()
        {
            var state = new TwoNightState { threeNightStory = true, phase = TwoNightPhase.Night2Ended, night = 2 };
            state.Phone.pending = "patrol-receiver";
            state.Phone.line = 2;
            Assert.IsNull(ClinicCallRuntime.NextCall(state, 100));
            var resumed = JsonUtility.FromJson<TwoNightState>(JsonUtility.ToJson(state));
            Assert.IsTrue(TwoNightRun.BeginNight3(resumed));
            Assert.AreEqual("patrol-receiver", ClinicCallRuntime.NextCall(resumed, 0)?.id);
            Assert.AreEqual(2, resumed.Phone.line);
        }

        [Category("BerthStory"), TestCase("removed-label"), TestCase("end")]
        public void InvalidSavedReply_ReopensTheAuthoredQuestion(string target)
        {
            var call = Calls.Single(c => c.id == "patrol-receiver");
            var world = new FakeWorld("flag:told-haruka");
            var runner = new DialogueRunner(call, world, (flag, on) => {
                if (on) world.facts.Add("flag:" + flag); else world.facts.Remove("flag:" + flag);
            });
            Assert.IsFalse(runner.Restore(call.lines.Length, true, target));
            Assert.IsTrue(runner.Restore(1, true, target));
            Assert.IsFalse(runner.HasReply);
            Assert.IsTrue(runner.AwaitingChoice);
            runner.Choose(1);
            Assert.IsFalse(world.facts.Contains("flag:told-haruka"));
            Assert.IsTrue(runner.Advance());
            Assert.AreEqual("silent", runner.Line.id);
        }

        [Test, Category("BerthStory")]
        public void NumberKeyBelongsToReplyBeforeAndAfterItsUpdate()
        {
            var runner = new DialogueRunner(Branching(), new FakeWorld(), null);
            while (!runner.AwaitingChoice) Assert.IsTrue(runner.Advance());
            Assert.IsTrue(runner.ClaimsNumberKeys(45));
            Assert.NotNull(runner.Choose(0, 45));
            Assert.IsFalse(runner.AwaitingChoice);
            Assert.IsTrue(runner.ClaimsNumberKeys(45));
            Assert.IsFalse(runner.ClaimsNumberKeys(46));
        }

        [Test, Category("BerthStory")]
        public void FinalReplyAndCompletion_RoundTripWithoutSettlingAgain()
        {
            string original = TwoNightSave.OverrideDirectory;
            string directory = Path.Combine(Path.GetTempPath(), "BerthPhone-" + System.Guid.NewGuid().ToString("N"));
            TwoNightSave.OverrideDirectory = directory;
            try
            {
                var state = new TwoNightState { threeNightStory = true, unifiedClinic = true, clinicOrigin = ClinicOrigin.Berth04,
                    night = 1, phase = TwoNightPhase.Night1Counter, startingCash = 2000, rent = 1200, rentDueNight = 3,
                    customerQueueCount = 1, supplyRulesVersion = 1, supplies = new ClinicSupplyState() };
                const string receiver = "repair-prop-receiver";
                Assert.IsTrue(TwoNightRun.ReceiveCustomer(state, receiver, 0, 75, 0));
                state.ActiveTrade.noPartUsed = true;
                Assert.IsTrue(TwoNightRun.CompleteCustomerRepair(state, true, receiver));
                Assert.IsTrue(TwoNightRun.DeliverCustomer(state, receiver));
                Assert.IsTrue(TwoNightRun.ConfirmLedger(state));
                Assert.IsTrue(TwoNightRun.FinishIncident(state));
                Assert.IsTrue(TwoNightRun.RegisterUnit07(state, new Unit07SafeState { seated = true, clamped = true,
                    powerOff = true, rotorsStopped = true, trayStowed = true, robotUpright = true }, out var why), why);
                Assert.IsTrue(TwoNightRun.BeginNight2(state));
                Assert.IsTrue(TwoNightRun.FinishNight2(state, true));
                Assert.IsTrue(TwoNightRun.BeginNight3(state));
                const string cartridge = TwoNightRun.CartridgeCaseId;
                Assert.IsTrue(TwoNightRun.ReceiveCustomer(state, cartridge, 0, 0, 0));
                state.ActiveTrade.noPartUsed = true;
                Assert.IsTrue(TwoNightRun.CompleteCustomerRepair(state, true, cartridge));
                Assert.IsTrue(TwoNightRun.PrepareCartridgeDelivery(state, false));
                Assert.IsTrue(TwoNightRun.DeliverCustomer(state, cartridge));
                Assert.IsTrue(TwoNightRun.SettleThirdNight(state));
                var receipts = state.transactions.Select(t => (t.id, t.amount)).ToArray();

                state.Phone.pending = "patrol-receiver";
                state.Phone.line = 2;
                state.Phone.replied = true;
                state.Phone.replyTarget = "told";
                state.Phone.flags.Add("told-haruka");
                Assert.IsTrue(ClinicCallRuntime.SaveAtFinalLedger(state, out why), why);
                var read = TwoNightSave.Read();
                Assert.AreEqual(SaveStatus.Ok, read.status, read.message);
                state = read.state;
                var resumedCall = ClinicCallRuntime.NextCall(state, 0);
                Assert.AreEqual("patrol-receiver", resumedCall.id);
                var runner = new DialogueRunner(resumedCall, new FakeWorld(), (_, __) => Assert.Fail("Repeated a reply"));
                Assert.IsTrue(runner.Restore(state.Phone.line - 1, state.Phone.replied, state.Phone.replyTarget));
                Assert.IsTrue(runner.Advance());
                Assert.AreEqual("told", runner.Line.id);
                state.Phone.completed.Add(resumedCall.id);
                state.Phone.pending = null;
                Assert.IsTrue(ClinicCallRuntime.SaveAtFinalLedger(state, out why), why);
                var final = TwoNightSave.Read().state;
                Assert.Contains("told-haruka", final.Phone.flags);
                Assert.Contains("patrol-receiver", final.Phone.completed);
                CollectionAssert.AreEqual(receipts, final.transactions.Select(t => (t.id, t.amount)).ToArray());
            }
            finally
            {
                TwoNightSave.OverrideDirectory = original;
                if (Directory.Exists(directory)) Directory.Delete(directory, true);
            }
        }

        // ---- conditions ----

        [Test]
        public void Conditions_ParseAndEvaluate()
        {
            var w = new FakeWorld("flag:a", "played:rent-n1");
            w.numbers["time"] = 30; w.numbers["cash"] = 1200;
            Assert.IsTrue(DialogueCondition.Evaluate("", w), "empty is true");
            Assert.IsTrue(DialogueCondition.Evaluate("flag:a", w));
            Assert.IsFalse(DialogueCondition.Evaluate("flag:b", w));
            Assert.IsTrue(DialogueCondition.Evaluate("!flag:b", w));
            Assert.IsTrue(DialogueCondition.Evaluate("flag:b | flag:a & played:rent-n1", w), "& binds tighter than |");
            Assert.IsFalse(DialogueCondition.Evaluate("(flag:b | flag:a) & played:x", w));
            Assert.IsTrue(DialogueCondition.Evaluate("time>25 & cash >= 1200", w));
            Assert.IsFalse(DialogueCondition.Evaluate("time > 30", w));
            Assert.IsTrue(DialogueCondition.Evaluate("time >= 30 & cash != 0", w));
            Assert.IsFalse(DialogueCondition.Evaluate("delivered >= 1", w), "an unknown number is false");
        }

        [Test]
        public void Conditions_ReportMistakes_AndEvaluateFalse()
        {
            foreach (var bad in new[] { "flag:", "wat:x", "kept", "time >", "money > 3", "(flag:a", "flag:a &", "flag:a flag:b" })
            {
                var c = DialogueCondition.Parse(bad);
                Assert.IsFalse(c.Valid, bad);
                Assert.IsFalse(c.Evaluate(new FakeWorld("flag:a", "flag:b")), bad);
            }
            CollectionAssert.AreEqual(new[] { ("flag", "a"), ("delivered", "receiver") }, DialogueCondition.Parse("flag:a & !delivered:receiver | time>1").Facts.ToArray());
        }

        [Test]
        public void SetText_RaisesAndClears()
        {
            CollectionAssert.AreEqual(new[] { ("a", true), ("b", true), ("c", false) }, DialogueCondition.ParseSet("a, flag:b !c").ToArray());
        }

        // ---- runner ----

        static Call Branching() => new Call
        {
            id = "t", name = "霞",
            lines = new[]
            {
                new CallLine { text = "开场" },
                new CallLine { text = "只在有标记时说", when = "flag:met" },
                new CallLine { text = "问你", choices = new[]
                {
                    new Choice { text = "好", next = "yes", set = "agreed" },
                    new Choice { text = "不", next = "no" },
                    new Choice { text = "藏起来", when = "flag:never" },
                } },
                new CallLine { id = "yes", text = "那就好", next = "end" },
                new CallLine { id = "no", text = "随你", set = "!agreed" },
                new CallLine { text = "（只在拒绝时）", when = "!flag:agreed" },
            },
        };

        static List<string> Walk(Call call, FakeWorld world, int pick)
        {
            var said = new List<string>();
            var r = new DialogueRunner(call, world, (f, on) => { if (on) world.facts.Add("flag:" + f); else world.facts.Remove("flag:" + f); });
            int guard = 0;
            while (r.Advance() && guard++ < 50)
            {
                said.Add(r.Line.text);
                if (r.AwaitingChoice) said.Add("> " + r.Choose(pick).text);
            }
            Assert.IsTrue(r.Ended);
            return said;
        }

        [Test]
        public void Runner_FollowsChoicesJumpsConditionsAndFlags()
        {
            var w = new FakeWorld();
            CollectionAssert.AreEqual(new[] { "开场", "问你", "> 好", "那就好" }, Walk(Branching(), w, 0));
            Assert.IsTrue(w.facts.Contains("flag:agreed"), "the choice set its flag");

            w = new FakeWorld("flag:met", "flag:agreed");
            CollectionAssert.AreEqual(new[] { "开场", "只在有标记时说", "问你", "> 不", "随你", "（只在拒绝时）" }, Walk(Branching(), w, 1));
            Assert.IsFalse(w.facts.Contains("flag:agreed"), "the line cleared the flag before the next condition read it");
        }

        [Test]
        public void Runner_HidesChoicesWhoseConditionFails_AndWaitsForAPick()
        {
            var r = new DialogueRunner(Branching(), new FakeWorld(), null);
            r.Advance(); r.Advance();
            Assert.IsTrue(r.AwaitingChoice);
            CollectionAssert.AreEqual(new[] { "好", "不" }, r.Choices.Select(c => c.text).ToArray());
            Assert.IsTrue(r.Advance(), "Advance does nothing while a choice is pending");
            Assert.AreEqual("问你", r.Line.text);
            Assert.IsNull(r.Choose(5));
        }

        [Test]
        public void Runner_PlaysAPlainCallStraightThrough()
        {
            var call = new Call { id = "p", lines = new[] { new CallLine { text = "一" }, new CallLine { text = "二", player = true }, new CallLine { text = "三" } } };
            CollectionAssert.AreEqual(new[] { "一", "二", "三" }, Walk(call, new FakeWorld(), 0));
        }

        // ---- shipped files ----

        [Test, Category("BerthStory")]
        public void ShippedFiles_HaveNoErrors()
        {
            var errors = DialogueValidator.Check(new CallFile { calls = Calls.ToArray() }, Load<AssistantFile>("assistant"), Load<PropFile>("props"), ClinicNpcRuntime.Names)
                .Where(i => i.Error).Select(i => i.ToString()).ToArray();
            Assert.That(errors, Is.Empty);
        }

        static T Load<T>(string name) => JsonUtility.FromJson<T>(File.ReadAllText(Folder + name + ".json"));

        [TestCase("calls", typeof(CallFile))]
        [TestCase("assistant", typeof(AssistantFile))]
        [TestCase("props", typeof(PropFile))]
        public void ShippedFiles_AreInTheEditorsFormat(string name, System.Type type)
        {
            // The editor writes with DialogueJson; files already in that format save without a spurious diff.
            string text = File.ReadAllText(Folder + name + ".json").Replace("\r\n", "\n");
            Assert.AreEqual(text, DialogueJson.Write(JsonUtility.FromJson(text, type)));
        }

        [Test]
        public void Validator_CatchesBrokenJumpsAndConditions()
        {
            var calls = new CallFile { calls = new[] { new Call { id = "x", name = "x", caller = "Nobody", trigger = "phase:Night9",
                lines = new[] { new CallLine { text = "a", next = "missing", when = "flag:" }, new CallLine { text = "" } } } } };
            var all = DialogueValidator.Check(calls, new AssistantFile(), new PropFile(), ClinicNpcRuntime.Names).Select(i => i.ToString()).ToArray();
            Assert.That(all, Has.Some.Contains("missing"));
            Assert.That(all, Has.Some.Contains("Night9"));
            Assert.That(all, Has.Some.Contains("条件写错了"));
            Assert.That(all, Has.Some.Contains("台词是空的"));
            Assert.That(all, Has.Some.Contains("Nobody"));
        }

        // ---- triggers: the same moments the old hard-coded Trigger() used ----

        static bool Rings(string id, FakeWorld w) => DialogueCondition.Evaluate(Calls.First(c => c.id == id).trigger, w);

        static FakeWorld Night(string phase, float time, int delivered, params string[] facts)
        {
            var w = new FakeWorld(facts);
            w.facts.Add("phase:" + phase);
            w.numbers["time"] = time; w.numbers["delivered"] = delivered;
            return w;
        }

        [Test, Category("BerthStory")]
        public void Triggers_RespectLegacyWindowsAndStoryPriority()
        {
            Assert.IsFalse(Rings("rent-n1", Night("Night1Counter", 25, 0)), "rent-n1 needs more than 25 s");
            Assert.IsTrue(Rings("rent-n1", Night("Night1Counter", 25.1f, 0)));
            Assert.IsFalse(Rings("rent-n1", Night("Night2Open", 99, 0)));

            Assert.IsFalse(Rings("dealer-intro", Night("Night1Counter", 200, 3)), "dealer-intro waits for rent-n1");
            Assert.IsFalse(Rings("dealer-intro", Night("Night1Counter", 150, 0, "played:rent-n1")));
            Assert.IsTrue(Rings("dealer-intro", Night("Night1Counter", 150.1f, 0, "played:rent-n1")));
            Assert.IsTrue(Rings("dealer-intro", Night("Night1Counter", 30, 1, "played:rent-n1")));

            Assert.IsTrue(Rings("patrol-receiver", Night("Night1Counter", 0, 1, "delivered:receiver")));
            Assert.IsFalse(Rings("patrol-receiver", Night("Night1Counter", 0, 1, "delivered:power")));
            Assert.IsTrue(Rings("care-omamori", Night("Night1Counter", 0, 1, "delivered:omamori")));
            Assert.IsFalse(Rings("dealer-cartridge", Night("Night1Counter", 0, 1, "delivered:cartridge")), "the dealer calls back only after his intro");
            Assert.IsTrue(Rings("dealer-cartridge", Night("Night1Counter", 0, 1, "delivered:cartridge", "played:dealer-intro")));

            Assert.IsFalse(Rings("rent-n2", Night("Night2Open", 8, 0)));
            Assert.IsTrue(Rings("rent-n2", Night("Night2Open", 8.1f, 0)));
            Assert.IsFalse(Rings("rent-n2", Night("Night1Counter", 99, 0)));
            CollectionAssert.AreEqual(new[] { "rent-n1", "dealer-intro", "patrol-receiver", "care-omamori", "dealer-cartridge", "rent-n2",
                "rin-night2-callback", "rent-n3", "rin-final-12b" },
                Calls.Select(c => c.id).ToArray(), "file order is ring priority, as the old if-chain was");
        }
    }
}
