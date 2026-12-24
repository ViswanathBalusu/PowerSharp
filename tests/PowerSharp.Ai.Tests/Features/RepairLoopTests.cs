// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using Microsoft.Extensions.AI;
using PowerSharp.Testing;

namespace PowerSharp.Ai.Tests.Features;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIS-070")]
public sealed class RepairLoopTests
{
    private static readonly StructuredResponses s_responses = new(
        "title", JsonElement.Parse("""{"type":"object","properties":{"title":{"type":"string","maxLength":20}},"required":["title"],"additionalProperties":false}"""));

    private static readonly ChatMessage[] s_messages = [new(ChatRole.System, "Write a title."), new(ChatRole.User, "Sales")];

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task ValidAnswer_IsTakenAtOnce()
    {
        var client = new Client("""{"title":"Sales grew"}""");
        (StructuredAnswer answer, UsageSummary usage) = await RunAsync(new Options { Client = client });
        Assert.AreEqual("Sales grew", answer.Value!.Value.GetProperty("title").GetString());
        Assert.IsEmpty(answer.Errors);
        Assert.AreEqual(1, usage.Calls);
        Assert.AreEqual(0, usage.Retries);
    }

    [TestMethod]
    public async Task InvalidAnswer_GoesBackWithItsErrors()
    {
        var client = new Client("""{"titel":"x"}""", """{"title":"Sales grew"}""");
        (StructuredAnswer answer, UsageSummary usage) = await RunAsync(new Options { Client = client });
        Assert.IsNotNull(answer.Value);
        Assert.AreEqual(2, usage.Calls);
        Assert.AreEqual(1, usage.Retries);

        IReadOnlyList<ChatMessage> second = client.Asked[1];
        CollectionAssert.AreEqual(s_messages, second.Take(2).ToArray(), "The start stays the same for the prompt cache.");
        Assert.AreEqual(ChatRole.Assistant, second[2].Role);
        Assert.AreEqual("""{"titel":"x"}""", second[2].Text);
        Assert.Contains("titel", second[3].Text);
    }

    [TestMethod]
    [DataRow(0, 1)]
    [DataRow(2, 3)]
    public async Task AnswersThatStayInvalid_EndWithTheErrors(int repairs, int calls)
    {
        var client = new Client("no JSON", "{}", """{"title":7}""", """{"title":"too late"}""");
        (StructuredAnswer answer, UsageSummary usage) = await RunAsync(new Options { Client = client, MaxRepairs = repairs });
        Assert.IsNull(answer.Value);
        Assert.IsNotEmpty(answer.Errors);
        Assert.AreEqual(calls, usage.Calls);
    }

    [TestMethod]
    [Requirement("FR-AIS-205")]
    public async Task Budget_EndsTheRepairs()
    {
        var client = new Client("{}", "{}", "{}");
        (StructuredAnswer answer, UsageSummary usage) = await RunAsync(new Options { Client = client, Budget = new AiBudget { MaxCalls = 2 } });
        Assert.IsNull(answer.Value);
        Assert.AreEqual(2, usage.Calls);
        Assert.AreEqual(AiBudgetLimit.Calls, usage.ExceededLimit);
    }

    [TestMethod]
    [Requirement("FR-AIS-153")]
    public async Task Call_HasTheSchemaAndASeed_UnlessTheHostSaysNo()
    {
        var client = new Client("""{"title":"a"}""", """{"title":"a"}""", """{"title":"a"}""");
        _ = await RunAsync(new Options { Client = client });
        _ = await RunAsync(new Options { Client = client, ChatOptions = new ChatOptions { Seed = 7 } });
        _ = await RunAsync(new Options { Client = client, SendResponseFormat = false, Seed = null });
        Assert.AreEqual("title", ((ChatResponseFormatJson)client.Options[0]!.ResponseFormat!).SchemaName);
        Assert.AreEqual(0, client.Options[0]!.Seed);
        Assert.AreEqual(7, client.Options[1]!.Seed);
        Assert.IsNull(client.Options[2]!.ResponseFormat);
        Assert.IsNull(client.Options[2]!.Seed);
    }

    private async Task<(StructuredAnswer Answer, UsageSummary Usage)> RunAsync(Options options)
    {
        options.Validate();
        using var meter = new UsageMeter(options);
        StructuredAnswer answer = await RepairLoop.RunAsync(options, meter, s_messages, s_responses, TestContext.CancellationToken);
        return (answer, meter.Summary);
    }

    private sealed record Options : AiFeatureOptions;

    private sealed class Client(params string[] answers) : IChatClient
    {
        internal List<IReadOnlyList<ChatMessage>> Asked { get; } = [];

        internal List<ChatOptions?> Options { get; } = [];

        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
        {
            Asked.Add([.. messages]);
            Options.Add(options);
            return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, answers[Asked.Count - 1])));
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
