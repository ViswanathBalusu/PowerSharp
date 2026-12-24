// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using Microsoft.Extensions.AI;
using PowerSharp.Primitives;
using PowerSharp.Testing;

namespace PowerSharp.Ai.Tests.Features;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIS-152")]
public sealed class UsageSummaryTests
{
    private static readonly ChatMessage[] s_messages = [new(ChatRole.User, "Write a title for the slide.")];

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task Calls_WithARetryAndAFailure_AreAllCounted()
    {
        var client = new Client([
            static () => Answer(100, 10),
            static () => throw new HttpRequestException("busy"),
            static () => Answer(120, 12),
        ]);
        using var meter = new UsageMeter(new Options { Client = client });
        _ = await CallAsync(meter, client);
        _ = await Assert.ThrowsExactlyAsync<HttpRequestException>(() => CallAsync(meter, client));
        _ = await CallAsync(meter, client, isRetry: true);

        UsageSummary usage = meter.Summary;
        Assert.AreEqual(3, usage.Calls);
        Assert.AreEqual(1, usage.Retries);
        Assert.AreEqual(1, usage.EstimatedCalls);
        Assert.IsGreaterThan(220, usage.InputTokens, "The failed call was read too.");
        Assert.AreEqual(22, usage.OutputTokens);
        Assert.IsGreaterThan(TimeSpan.Zero, usage.Duration);
        Assert.IsNull(usage.ExceededLimit);
    }

    [TestMethod]
    [DataRow(0L)]
    [DataRow(null)]
    public async Task ClientWithoutUsage_IsEstimated(long? reported)
    {
        var client = new Client([() => Answer(reported, reported)]);
        using var meter = new UsageMeter(new Options { Client = client });
        _ = await CallAsync(meter, client);
        Assert.AreEqual(1, meter.Summary.EstimatedCalls);
        Assert.IsGreaterThan(0, meter.Summary.InputTokens);
        Assert.IsGreaterThan(0, meter.Summary.OutputTokens);
    }

    [TestMethod]
    [Requirement("FR-AIS-205")]
    [DataRow(AiBudgetLimit.Calls)]
    [DataRow(AiBudgetLimit.InputTokens)]
    [DataRow(AiBudgetLimit.OutputTokens)]
    public async Task ReachedLimit_StopsFurtherCalls_AndSaysWhich(AiBudgetLimit limit)
    {
        AiBudget budget = limit switch
        {
            AiBudgetLimit.Calls => new AiBudget { MaxCalls = 1 },
            AiBudgetLimit.InputTokens => new AiBudget { MaxInputTokens = 100 },
            _ => new AiBudget { MaxOutputTokens = 10 },
        };
        var client = new Client([static () => Answer(100, 10), static () => Answer(100, 10)]);
        using var meter = new UsageMeter(new Options { Client = client, Budget = budget });
        Assert.IsNotNull(await CallAsync(meter, client));
        Assert.IsNull(meter.Summary.ExceededLimit);
        Assert.IsNull(await CallAsync(meter, client));
        Assert.IsNull(await CallAsync(meter, client));
        Assert.AreEqual(1, client.Calls);
        Assert.AreEqual(1, meter.Summary.Calls);
        Assert.AreEqual(limit, meter.Summary.ExceededLimit);
    }

    [TestMethod]
    [Requirement("FR-AIS-205")]
    public async Task OutOfTime_EndsTheCallThatRuns()
    {
        using var client = new WaitingClient();
        using var meter = new UsageMeter(new Options { Client = client, Budget = new AiBudget { MaxDuration = TimeSpan.FromMilliseconds(20) } });
        Assert.IsNull(await meter.CallAsync(client, s_messages, new ChatOptions(), isRetry: false, TestContext.CancellationToken));
        Assert.AreEqual(AiBudgetLimit.Duration, meter.Summary.ExceededLimit);
        Assert.AreEqual(1, meter.Summary.Calls);
    }

    [TestMethod]
    public async Task CancellationOfTheCaller_IsNoBudgetMatter()
    {
        using var client = new WaitingClient();
        using var meter = new UsageMeter(new Options { Client = client });
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        Task<ChatResponse?> call = meter.CallAsync(client, s_messages, new ChatOptions(), isRetry: false, stop.Token);
        await stop.CancelAsync();
        _ = await Assert.ThrowsAsync<OperationCanceledException>(() => call);
        Assert.IsNull(meter.Summary.ExceededLimit);
    }

    [TestMethod]
    public async Task CallsAtTheSameTime_StayWithinTheBudget()
    {
        var client = new Client([.. Enumerable.Repeat<Func<ChatResponse>>(static () => Answer(10, 1), 50)]);
        using var meter = new UsageMeter(new Options { Client = client, Budget = new AiBudget { MaxCalls = 20 } });
        ChatResponse?[] answers = await Task.WhenAll(Enumerable.Range(0, 50).Select(_ => Task.Run(() => CallAsync(meter, client), TestContext.CancellationToken)));
        Assert.AreEqual(20, answers.Count(static answer => answer is not null));
        Assert.AreEqual(20, client.Calls);
        Assert.AreEqual(200, meter.Summary.InputTokens);
    }

    [TestMethod]
    [Requirement("FR-AIS-153")]
    public void Settings_OfACall_AreACopyOfTheTemplateWithTheModel()
    {
        var template = new ChatOptions { ModelId = "small", Temperature = 0.2f, Seed = 7 };
        ChatOptions made = new Options { ChatOptions = template, ModelId = "large" }.CreateChatOptions();
        Assert.AreNotSame(template, made);
        Assert.AreEqual("large", made.ModelId);
        Assert.AreEqual(0.2f, made.Temperature);
        Assert.AreEqual(7, made.Seed);
        Assert.AreEqual("small", template.ModelId);
        Assert.AreEqual("small", new Options { ChatOptions = template }.CreateChatOptions().ModelId);
        Assert.IsNull(new Options().CreateChatOptions().ModelId);
        Assert.AreEqual(0, new Options().CreateChatOptions().Seed);
    }

    [TestMethod]
    [Requirement("FR-AIS-153")]
    public void WrongOptions_AreRefused()
    {
        using var client = new WaitingClient();
        new Options { Client = client }.Validate();
        foreach (Options options in new[]
        {
            new Options(),
            new Options { Client = client, ModelId = " " },
            new Options { Client = client, Budget = new AiBudget { MaxCalls = 0 } },
            new Options { Client = client, Budget = new AiBudget { MaxInputTokens = 0 } },
            new Options { Client = client, Budget = new AiBudget { MaxOutputTokens = 0 } },
            new Options { Client = client, Budget = new AiBudget { MaxDuration = TimeSpan.Zero } },
        })
        {
            _ = Assert.Throws<ArgumentException>(options.Validate, options.ToString());
        }
    }

    private Task<ChatResponse?> CallAsync(UsageMeter meter, IChatClient client, bool isRetry = false)
    {
        return meter.CallAsync(client, s_messages, new ChatOptions(), isRetry, TestContext.CancellationToken);
    }

    private static ChatResponse Answer(long? input, long? output)
    {
        return new ChatResponse(new ChatMessage(ChatRole.Assistant, "A better title")) { Usage = new UsageDetails { InputTokenCount = input, OutputTokenCount = output } };
    }

    private sealed record Options : AiFeatureOptions;

    private sealed class Client(Func<ChatResponse>[] turns) : IChatClient
    {
        private int _calls;

        internal int Calls => _calls;

        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(turns[Interlocked.Increment(ref _calls) - 1]());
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

    private sealed class WaitingClient : IChatClient
    {
        public async Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            throw new InvalidOperationException();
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
}
