// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using Microsoft.Extensions.AI;
using PowerSharp.Testing;

namespace PowerSharp.Ai.Tests.Features;

/// <summary>Tests of how a feature fails (T39.06.05, FR-AIS-071): the cause, what was used and what there is of the result.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIS-071")]
public sealed class ErrorTests
{
    private static readonly StructuredResponses s_responses = new(
        "title", JsonElement.Parse("""{"type":"object","properties":{"title":{"type":"string"}},"required":["title"],"additionalProperties":false}"""));

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task AClientThatFails_IsTheCause_AndThePartialResultStays()
    {
        var thrown = new InvalidOperationException("the key sk-1 was refused");
        var client = new Client([static () => """{"title":"one"}""", () => throw thrown]);

        PowerSharpAiException exception = await FailAsync(new Options { Client = client });

        Assert.AreEqual("PSA3903", exception.Code.ToString());
        Assert.AreEqual(AiFailureCause.Client, exception.Cause);
        Assert.AreSame(thrown, exception.InnerException);
        Assert.AreEqual("titles", exception.Feature);
        Assert.AreEqual("one", string.Join(",", (List<string>)exception.PartialResult!));
        Assert.AreEqual(2, exception.Usage.Calls);
        Assert.IsEmpty(exception.Errors);
        Assert.DoesNotContain("sk-1", exception.Message, "What a client says can hold a secret.");
    }

    [TestMethod]
    public async Task AnswersThatNeverFit_AreTheCause_WithTheirErrors()
    {
        var client = new Client([static () => """{"title":"one"}""", static () => "{}", static () => "no JSON"]);

        PowerSharpAiException exception = await FailAsync(new Options { Client = client, MaxRepairs = 1 });

        Assert.AreEqual(AiFailureCause.InvalidAnswer, exception.Cause);
        Assert.IsNotEmpty(exception.Errors);
        Assert.IsNotNull(exception.PartialResult);
        Assert.IsNull(exception.InnerException);
    }

    [TestMethod]
    public async Task ABudgetThatIsUsedUp_IsTheCause()
    {
        var client = new Client([static () => """{"title":"one"}"""]);

        PowerSharpAiException exception = await FailAsync(new Options { Client = client, Budget = new AiBudget { MaxCalls = 1 } });

        Assert.AreEqual(AiFailureCause.Budget, exception.Cause);
        Assert.AreEqual(AiBudgetLimit.Calls, exception.Usage.ExceededLimit);
        Assert.Contains("Calls", exception.Message);
    }

    [TestMethod]
    public async Task AFailureOfTheFeature_HasNoPartialResult_WhenThereIsNone()
    {
        var thrown = new ArgumentException("no such slide");

        PowerSharpAiException exception = await Assert.ThrowsExactlyAsync<PowerSharpAiException>(() => FeatureRun.RunAsync<int>(
            "titles", new Options { Client = new Client([]) }, _ => throw thrown, TestContext.CancellationToken));

        Assert.AreEqual(AiFailureCause.Feature, exception.Cause);
        Assert.AreSame(thrown, exception.InnerException);
        Assert.IsNull(exception.PartialResult);
        Assert.DoesNotContain("partial", exception.Message);
    }

    [TestMethod]
    public async Task ACanceledRun_AndWrongOptions_AreNotFailuresOfTheFeature()
    {
        using var source = new CancellationTokenSource();
        var client = new Client([() =>
        {
            source.Cancel();
            throw new OperationCanceledException(source.Token);
        }]);

        _ = await Assert.ThrowsAsync<OperationCanceledException>(() => RunAsync(new Options { Client = client }, source.Token));
        _ = await Assert.ThrowsAsync<ArgumentException>(() => RunAsync(new Options(), TestContext.CancellationToken));
    }

    private Task<PowerSharpAiException> FailAsync(Options options)
    {
        return Assert.ThrowsExactlyAsync<PowerSharpAiException>(() => RunAsync(options, TestContext.CancellationToken));
    }

    // A feature that asks for two titles and has the first one as its partial result.
    private static Task<List<string>> RunAsync(Options options, CancellationToken cancellationToken)
    {
        return FeatureRun.RunAsync(
            "titles",
            options,
            async run =>
            {
                var titles = new List<string>();
                for (int i = 0; i < 2; i++)
                {
                    StructuredAnswer answer = await RepairLoop.RunAsync(options, run.Meter, [new ChatMessage(ChatRole.User, "Write a title.")], s_responses, cancellationToken);
                    titles.Add(run.Require(answer).GetProperty("title").GetString()!);
                    run.PartialResult = titles;
                }

                return titles;
            },
            cancellationToken);
    }

    private sealed record Options : AiFeatureOptions;

    private sealed class Client(Func<string>[] answers) : IChatClient
    {
        private int _calls;

        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, answers[_calls++]())));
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
