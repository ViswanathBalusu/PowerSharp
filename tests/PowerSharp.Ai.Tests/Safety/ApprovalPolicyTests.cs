// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.Ai.TestKit;
using PowerSharp.Ai.Tests.Features;
using PowerSharp.Disclosure;
using PowerSharp.Testing;

namespace PowerSharp.Ai.Tests.Safety;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIS-202")]
public sealed class ApprovalPolicyTests
{
    public static IEnumerable<object[]> Calls => FeatureCalls.All.Select(static call => new object[] { call });

    [TestMethod]
    public void EveryFeature_IsKnownToTheseTests()
    {
        // The first ones change the presentation of the caller. The others only read it, or make a new one.
        Type[] changing = [typeof(AltTextOptions), typeof(NotesOptions), typeof(TranslateOptions)];
        Type[] reading = [typeof(AskOptions), typeof(GenerateOptions), typeof(ReviewOptions), typeof(SummaryOptions)];

        CollectionAssert.AreEquivalent(
            changing.Concat(reading).ToArray(),
            typeof(AiFeatureOptions).Assembly.GetExportedTypes().Where(static type => type.IsSubclassOf(typeof(AiFeatureOptions))).ToArray(),
            "A feature that changes a presentation needs an entry in FeatureCalls.");
    }

    [TestMethod]
    [DynamicData(nameof(Calls))]
    public async Task ARefusal_ChangesNothing(string call)
    {
        using Presentation deck = FeatureCalls.CreateDeck(call);
        string before = FeatureCalls.Describe(deck);
        long version = deck.Version;
        var hook = new Hook();

        PowerSharpAiException failure = await Assert.ThrowsExactlyAsync<PowerSharpAiException>(
            () => FeatureCalls.RunAsync(call, deck, new Handler(static () => ApprovalDecision.Refuse("Not today.")), hook));

        Assert.AreEqual(AiFailureCause.Refused, failure.Cause);
        Assert.AreEqual("Not today.", failure.Errors.Single());
        Assert.IsNull(failure.PartialResult);
        Assert.AreEqual(1, failure.Usage.Calls);
        Assert.AreEqual(before, FeatureCalls.Describe(deck));
        Assert.AreEqual(version, deck.Version);
        Assert.AreEqual(0, hook.Calls);
    }

    [TestMethod]
    [DynamicData(nameof(Calls))]
    public async Task AnApproval_IsAskedOnce_BeforeTheChange(string call)
    {
        using Presentation deck = FeatureCalls.CreateDeck(call);
        string before = FeatureCalls.Describe(deck);
        string? whileAsked = null;
        var handler = new Handler(() =>
        {
            whileAsked = FeatureCalls.Describe(deck);
            return ApprovalDecision.Approved;
        });

        AiFeatureResult result = await FeatureCalls.RunAsync(call, deck, handler);

        ApprovalRequest request = handler.Requests.Single();
        Assert.AreEqual(before, whileAsked);
        Assert.AreNotEqual(before, FeatureCalls.Describe(deck));
        Assert.AreEqual(result.Changes[0].Feature, request.Tool);
        Assert.IsNull(request.Deck);
        Assert.AreEqual(JsonValueKind.Array, request.Arguments.GetProperty("ops").ValueKind);
        Assert.IsGreaterThan(0, request.Arguments.GetProperty("ops").GetArrayLength());
        Assert.IsTrue(request.DryRun!.Succeeded);
        Assert.DoesNotContain("Hello", request.Summary);
        Assert.IsFalse(result.IsDryRun);
    }

    [TestMethod]
    [DynamicData(nameof(Calls))]
    public async Task ADryRun_ListsTheChanges_AndMakesNone(string call)
    {
        using Presentation deck = FeatureCalls.CreateDeck(call);
        string before = FeatureCalls.Describe(deck);
        long version = deck.Version;
        var hook = new Hook();
        var handler = new Handler(static () => ApprovalDecision.Approved);

        AiFeatureResult result = await FeatureCalls.RunAsync(call, deck, handler, hook, dryRun: true);

        Assert.IsTrue(result.IsDryRun);
        Assert.IsNotEmpty(result.Changes);
        Assert.AreEqual(before, FeatureCalls.Describe(deck));
        Assert.AreEqual(version, deck.Version);
        Assert.AreEqual(0, hook.Calls);
        Assert.IsEmpty(handler.Requests);
        if (result is TranslationResult translation)
        {
            Assert.AreSame(deck, translation.Presentation);
        }
    }

    [TestMethod]
    [DynamicData(nameof(Calls))]
    public async Task ADryRun_ListsWhatTheRealRunChanges(string call)
    {
        using Presentation deck = FeatureCalls.CreateDeck(call);

        AiFeatureResult tried = await FeatureCalls.RunAsync(call, deck, dryRun: true);
        AiFeatureResult made = await FeatureCalls.RunAsync(call, deck);

        CollectionAssert.AreEqual(
            made.Changes.Select(static change => (change.Ref, change.Kind)).ToArray(),
            tried.Changes.Select(static change => (change.Ref, change.Kind)).ToArray());
    }

    [TestMethod]
    [Requirement("FR-AIS-205")]
    public async Task ARunThatEndsEarly_WritesNoPart_WhenSomebodyHasToApprove()
    {
        using Presentation deck = FakeModel.Deck(2);
        _ = deck.Slides[0].AddText("One");
        _ = deck.Slides[1].AddText("Two");
        var handler = new Handler(static () => ApprovalDecision.Approved);
        using ScriptedChatClient client = new ChatScript().Respond("""{"notes":"New"}""").CreateClient();

        PowerSharpAiException failure = await Assert.ThrowsExactlyAsync<PowerSharpAiException>(
            () => PresentationAssistant.GenerateNotesAsync(deck, new NotesOptions { Client = client, Approval = handler, Budget = new AiBudget { MaxCalls = 1 } }));

        Assert.AreEqual(AiFailureCause.Budget, failure.Cause);
        Assert.IsNull(deck.Slides[0].Notes);
        Assert.IsEmpty(handler.Requests);
    }

    [TestMethod]
    [Requirement("FR-AIS-205")]
    public async Task TheTimeOfTheAnswer_IsNotTheTimeOfTheModel()
    {
        using Presentation deck = FeatureCalls.CreateDeck(FeatureCalls.AltText);
        var clock = new MovingClock();
        var handler = new Handler(() =>
        {
            clock.Move(TimeSpan.FromHours(1));
            return ApprovalDecision.Approved;
        });

        AiFeatureResult result = await FeatureCalls.RunAsync(FeatureCalls.AltText, deck, handler, budget: new AiBudget { MaxDuration = TimeSpan.FromMinutes(1) }, clock: clock);

        Assert.IsTrue(result.IsComplete);
        Assert.AreEqual(TimeSpan.Zero, result.Usage.Duration);
    }

    private sealed class Handler(Func<ApprovalDecision> decide) : IApprovalHandler
    {
        public List<ApprovalRequest> Requests { get; } = [];

        public ValueTask<ApprovalDecision> RequestApprovalAsync(ApprovalRequest request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            return ValueTask.FromResult(decide());
        }
    }

    private sealed class Hook : IAiDisclosureHook
    {
        public int Calls { get; private set; }

        public void OnChanged(Presentation presentation, AiChangeSet changeSet)
        {
            Calls++;
        }
    }

    // Its timers never fire, so only the time that is reported moves.
    private sealed class MovingClock : TimeProvider
    {
        private long _ticks;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public void Move(TimeSpan time)
        {
            _ticks += time.Ticks;
        }

        public override long GetTimestamp()
        {
            return _ticks;
        }

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            return new NoTimer();
        }

        private sealed class NoTimer : ITimer
        {
            public bool Change(TimeSpan dueTime, TimeSpan period)
            {
                return true;
            }

            public void Dispose()
            {
            }

            public ValueTask DisposeAsync()
            {
                return ValueTask.CompletedTask;
            }
        }
    }
}
