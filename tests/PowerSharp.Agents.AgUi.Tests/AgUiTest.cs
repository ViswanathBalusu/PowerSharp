// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Net;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Agents.TestKit;
using PowerSharp.Ai.TestKit;
using PowerSharp.Formats;
using PowerSharp.Testing;

namespace PowerSharp.Agents.AgUi.Tests;

/// <summary>A host with one workspace of Ann behind an AG-UI endpoint in memory, and what a client does with it.</summary>
internal sealed class AgUiTest : IAsyncDisposable
{
    internal const string Pattern = "/agent";
    internal const string Thread = "thread-1";
    internal static readonly TimeSpan Patience = TimeSpan.FromSeconds(60);
    internal static readonly Principal Ann = new("ann-subject");
    internal static readonly Principal Bob = new("bob-subject");

    private AgUiTest(AgentTestHost kit, InMemoryHttpServer server, string workspace)
    {
        Kit = kit;
        Server = server;
        Workspace = workspace;
    }

    internal AgentTestHost Kit { get; }

    internal AgentHost Host => Kit.Host;

    internal InMemoryHttpServer Server { get; }

    internal string Workspace { get; }

    internal static async Task<AgUiTest> CreateAsync(
        ChatScript script,
        Func<AgentHostOptions, AgentHostOptions>? configure = null,
        AgUiOptions? options = null,
        Action<WebApplication, AgentHost>? map = null,
        Action<IServiceCollection>? services = null,
        int bufferSize = 1024 * 1024)
    {
        var kit = new AgentTestHost(script, configure);
        using var file = new MemoryStream(Deck("One", "Two"));
        string workspace = (await kit.Host.Workspaces.CreateFromStreamAsync(Ann, file, "Test")).Id;
        InMemoryHttpServer server = await InMemoryHttpServer.StartAsync(
            application =>
            {
                if (map is null)
                {
                    _ = application.MapPowerSharpAgUi(Pattern, kit.Host, options);
                }
                else
                {
                    map(application, kit.Host);
                }
            },
            services,
            bufferSize);
        return new AgUiTest(kit, server, workspace);
    }

    internal static byte[] Deck(params string[] titles)
    {
        using var deck = Presentation.Create(new CreateOptions { TimeProvider = new TestClock() });
        foreach (string title in titles)
        {
            ApplyResult result = deck.Apply(Operations("""{"op":"addSlide","layout":{"type":"titleOnly"},"placeholders":{"title":"TITLE"}}""".Replace("TITLE", title, StringComparison.Ordinal)).Operations);
            Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join("; ", result.Errors));
        }

        using var file = new MemoryStream();
        deck.Save(file, DocumentFormat.Pptx);
        return file.ToArray();
    }

    internal static ApplyRequest Operations(string operations)
    {
        RequestReadResult read = RequestReader.Read(Encoding.UTF8.GetBytes("{\"ops\":[" + operations + "]}"), OperationRegistry.Core);
        Assert.IsTrue(read.Succeeded, string.Join("; ", read.Errors));
        return read.Request!;
    }

    internal static string SetTitle(string slide, string title)
    {
        return $$"""{"op":"setText","target":"{{slide}}/shape:2","text":{{JsonSerializer.Serialize(title)}}}""";
    }

    internal static FunctionCallContent Apply(string id, params string[] operations)
    {
        return Call(id, "apply_operations", "{\"ops\":[" + string.Join(',', operations) + "]}");
    }

    internal static FunctionCallContent Call(string id, string tool, string arguments = "{}")
    {
        return new FunctionCallContent(
            id, tool, JsonElement.Parse(arguments).EnumerateObject().ToDictionary(member => member.Name, member => (object?)member.Value.Clone(), StringComparer.Ordinal));
    }

    /// <summary>Makes a request that brings a history and, after it, a new message.</summary>
    internal JsonObject Input(string? text, string runId = "client-run-1", JsonArray? history = null, string messageId = "message-1")
    {
        JsonArray messages = history ?? [];
        if (text is not null)
        {
            messages.Add(User(messageId, text));
        }

        return new JsonObject
        {
            ["protocolVersion"] = "1.0",
            ["threadId"] = Thread,
            ["runId"] = runId,
            ["messages"] = messages,
            ["tools"] = new JsonArray(),
            ["context"] = new JsonArray(),
            ["forwardedProps"] = new JsonObject { ["powersharp"] = new JsonObject { ["workspaceId"] = Workspace } },
        };
    }

    /// <summary>Makes a request that answers questions.</summary>
    internal async Task<JsonObject> ResumeAsync(string runId, params JsonObject[] entries)
    {
        JsonObject input = Input(null, runId, await HistoryAsync());
        input["resume"] = new JsonArray([.. entries]);
        return input;
    }

    internal static JsonObject Answer(string interruptId, string? payload)
    {
        return payload is null
            ? new JsonObject { ["interruptId"] = interruptId, ["status"] = "cancelled" }
            : new JsonObject { ["interruptId"] = interruptId, ["status"] = "resolved", ["payload"] = JsonNode.Parse(payload) };
    }

    internal static JsonObject User(string id, string text)
    {
        return new JsonObject { ["id"] = id, ["role"] = "user", ["content"] = text };
    }

    /// <summary>Gets the messages that a client has which followed every stream.</summary>
    internal async Task<JsonArray> HistoryAsync()
    {
        return JsonNode.Parse(AgUiJson.Write(EventMapper.Map(await MessagesAsync())))!["messages"]!.DeepClone().AsArray();
    }

    internal async Task<IReadOnlyList<ThreadMessage>> MessagesAsync()
    {
        return (await Host.Threads.GetAsync(Ann, Workspace, Thread)).Messages;
    }

    internal async Task<AgentUiState> StateAsync()
    {
        return await Host.GetStateAsync(Ann, Workspace);
    }

    internal async Task<string?[]> TitlesAsync()
    {
        return [.. (await StateAsync()).Slides.Select(slide => slide.Title)];
    }

    /// <summary>Sends a request and gets the answer when its headers are there.</summary>
    internal Task<HttpResponseMessage> SendAsync(
        string body, Principal? principal = null, string? accept = "text/event-stream", string? contentType = "application/json", CancellationToken cancellationToken = default)
    {
        return SendAsync(body, InMemoryHttpServer.SignedIn((principal ?? Ann).Id), accept, contentType, cancellationToken);
    }

    internal Task<HttpResponseMessage> SendAsync(
        string body, ClaimsPrincipal? user, string? accept = "text/event-stream", string? contentType = "application/json", CancellationToken cancellationToken = default)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, Pattern) { Content = new ByteArrayContent(Encoding.UTF8.GetBytes(body)) };
        if (contentType is not null)
        {
            _ = request.Content.Headers.TryAddWithoutValidation("Content-Type", contentType);
        }

        if (accept is not null)
        {
            _ = request.Headers.TryAddWithoutValidation("Accept", accept);
        }

        if (user is not null)
        {
            request.Options.Set(InMemoryHttpServer.User, user);
        }

        return Server.Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).WaitAsync(Patience, CancellationToken.None);
    }

    /// <summary>Sends a request, reads the whole stream and checks what holds for every stream.</summary>
    internal async Task<AgUiStream> StreamAsync(JsonObject input, Principal? principal = null)
    {
        using HttpResponseMessage response = await SendAsync(input.ToJsonString(), principal);
        string text = await response.Content.ReadAsStringAsync().WaitAsync(Patience);
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode, text);
        return AgUiStream.Read(text, input["threadId"]!.GetValue<string>(), input["runId"]!.GetValue<string>());
    }

    /// <summary>Reads a stream whose run waits before it asks the model again: the clock goes on until it is over.</summary>
    internal async Task<AgUiStream> StreamWithRetriesAsync(JsonObject input)
    {
        Task<AgUiStream> reading = StreamAsync(input);
        while (!reading.IsCompleted)
        {
            Kit.Clock.Advance(TimeSpan.FromSeconds(10));
            await Task.Delay(1);
        }

        return await reading;
    }

    /// <summary>Sends a request that is refused before a stream begins, and gets the problem document.</summary>
    internal async Task<JsonElement> RefuseAsync(string body, HttpStatusCode status, string? code = null, Principal? principal = null)
    {
        using HttpResponseMessage response = await SendAsync(body, principal);
        return await ReadProblemAsync(response, status, code);
    }

    internal static async Task<JsonElement> ReadProblemAsync(HttpResponseMessage response, HttpStatusCode status, string? code = null)
    {
        string text = await response.Content.ReadAsStringAsync().WaitAsync(Patience);
        Assert.AreEqual(status, response.StatusCode, text);
        Assert.AreEqual("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var problem = JsonElement.Parse(text);
        Assert.AreEqual((int)status, problem.GetProperty("status").GetInt32());
        Assert.AreEqual(code, problem.TryGetProperty("code", out JsonElement value) ? value.GetString() : null, text);
        return problem;
    }

    public async ValueTask DisposeAsync()
    {
        await Server.DisposeAsync();
        await Kit.DisposeAsync().AsTask().WaitAsync(Patience);
    }
}

/// <summary>A stream that was read to its end and keeps the rules.</summary>
/// <param name="Text">What came over the wire.</param>
/// <param name="Events">The events.</param>
/// <param name="Comments">How many comments there were.</param>
/// <param name="State">The state that the client has now.</param>
internal sealed record AgUiStream(string Text, IReadOnlyList<JsonElement> Events, int Comments, JsonElement? State)
{
    internal string[] Types => [.. Events.Select(StreamRules.TypeOf)];

    internal JsonElement Last => Events[^1];

    internal string Outcome => Last.GetProperty("outcome").GetProperty("type").GetString()!;

    internal JsonElement[] Interrupts => [.. Last.GetProperty("outcome").GetProperty("interrupts").EnumerateArray()];

    internal static AgUiStream Read(string text, string threadId, string runId)
    {
        (List<JsonElement> events, int comments) = StreamRules.Parse(text);
        return new AgUiStream(text, events, comments, StreamRules.Check(events, threadId, runId));
    }

    internal JsonElement[] Of(string type)
    {
        return [.. Events.Where(item => StreamRules.TypeOf(item) == type)];
    }

    /// <summary>Checks that the stream is one error with a code.</summary>
    internal void AssertError(string code)
    {
        Assert.AreEqual("RUN_ERROR", StreamRules.TypeOf(Last), Text);
        Assert.AreEqual(code, Last.GetProperty("code").GetString(), Text);
    }
}
