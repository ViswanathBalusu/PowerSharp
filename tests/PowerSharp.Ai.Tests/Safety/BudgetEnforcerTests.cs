// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using Microsoft.Extensions.AI;
using PowerSharp.Ai.Tests.Accessibility;
using PowerSharp.Ai.Tests.Features;
using PowerSharp.Testing;

namespace PowerSharp.Ai.Tests.Safety;

/// <summary>SAF6: a model that never comes to an end is stopped by each limit of the budget, and what is done so far is kept (T39.14.06).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIS-205")]
[Requirement("FR-AIS-152")]
public sealed class BudgetEnforcerTests
{
    // The model gets a picture of each element. The first one of a process opens the fonts of the machine and compiles the renderer, which took longer than the four tests together: it is made here, where no
    // test waits for it.
    [ClassInitialize]
    public static async Task StartTheRenderer(TestContext context)
    {
        using Presentation deck = FakeModel.Deck();
        _ = AltTextDecks.AddPicture(deck.Slides[0]);
        using var client = new Looping(new Clock());
        _ = await PresentationAssistant.GenerateAltTextAsync(deck, new AltTextOptions { Client = client });
    }

    [TestMethod]
    [DataRow(AiBudgetLimit.Calls)]
    [DataRow(AiBudgetLimit.InputTokens)]
    [DataRow(AiBudgetLimit.OutputTokens)]
    [DataRow(AiBudgetLimit.Duration)]
    public async Task Feature_WithAModelThatLoops_StopsAtTheLimit_WithAPartialResult(AiBudgetLimit limit)
    {
        using Presentation deck = FakeModel.Deck();
        for (int i = 0; i < 4; i++)
        {
            // Side by side: each picture of an element shows that element alone, and not all four on top of each other.
            _ = AltTextDecks.AddPicture(deck.Slides[0], 1 + (i * 2.5));
        }

        var clock = new Clock();
        AiBudget budget = limit switch
        {
            AiBudgetLimit.Calls => new AiBudget { MaxCalls = 5 },
            AiBudgetLimit.InputTokens => new AiBudget { MaxInputTokens = 5_000 },
            AiBudgetLimit.OutputTokens => new AiBudget { MaxOutputTokens = 500 },
            _ => new AiBudget { MaxDuration = TimeSpan.FromSeconds(5) },
        };

        // The first two answers are good. After them the model gives the same wrong answer for ever.
        using var client = new Looping(clock);
        PowerSharpAiException failure = await Assert.ThrowsExactlyAsync<PowerSharpAiException>(
            () => PresentationAssistant.GenerateAltTextAsync(deck, new AltTextOptions { Client = client, MaxRepairs = int.MaxValue, Budget = budget, TimeProvider = clock }));
        Assert.AreEqual(AiFailureCause.Budget, failure.Cause);
        Assert.AreEqual(limit, failure.Usage.ExceededLimit);
        Assert.AreEqual(5, client.Calls);
        Assert.AreEqual(5, failure.Usage.Calls);
        var partial = (AltTextResult)failure.PartialResult!;
        Assert.IsFalse(partial.IsComplete);
        Assert.HasCount(2, partial.Described);
        Assert.HasCount(2, partial.NotDescribed);
    }

    // Each call takes a second, 1,000 tokens in and 100 tokens out.
    private sealed class Looping(Clock clock) : IChatClient
    {
        public int Calls { get; private set; }

        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
        {
            Calls++;
            clock.Advance(TimeSpan.FromSeconds(1));
            string answer = Calls <= 2 ? """{"altText":"A dot","decorative":false,"confidence":1}""" : """{"altText":"","decorative":false,"confidence":1}""";
            return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, answer)) { Usage = new UsageDetails { InputTokenCount = 1_000, OutputTokenCount = 100 } });
        }

        public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
        {
            throw new NotSupportedException();
        }

        public object? GetService(Type serviceType, object? serviceKey = null)
        {
            return null;
        }

        public void Dispose()
        {
        }
    }

    // A clock that the model moves, with the one timer of the budget.
    private sealed class Clock : TimeProvider
    {
        private readonly List<Timer> _timers = [];
        private TimeSpan _now;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp()
        {
            return _now.Ticks;
        }

        public override DateTimeOffset GetUtcNow()
        {
            return DateTimeOffset.UnixEpoch + _now;
        }

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = new Timer(callback, state) { Due = dueTime < TimeSpan.Zero ? TimeSpan.MaxValue : _now + dueTime };
            _timers.Add(timer);
            return timer;
        }

        public void Advance(TimeSpan time)
        {
            _now += time;
            foreach (Timer timer in _timers.Where(timer => timer.Due <= _now).ToList())
            {
                timer.Due = TimeSpan.MaxValue;
                timer.Fire();
            }
        }

        private sealed class Timer(TimerCallback callback, object? state) : ITimer
        {
            public TimeSpan Due { get; set; }

            public void Fire()
            {
                callback(state);
            }

            public bool Change(TimeSpan dueTime, TimeSpan period)
            {
                return true;
            }

            public void Dispose()
            {
                Due = TimeSpan.MaxValue;
            }

            public ValueTask DisposeAsync()
            {
                Dispose();
                return ValueTask.CompletedTask;
            }
        }
    }
}
