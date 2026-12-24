// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Net;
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

namespace PowerSharp.Agents.A2A.Tests;

/// <summary>The two ways to speak A2A to the door.</summary>
public enum Way
{
    /// <summary>HTTP+JSON.</summary>
    Http,

    /// <summary>JSON-RPC.</summary>
    Rpc,
}

/// <summary>A host with one workspace of Ann behind an A2A door in memory, and a client that checks every answer against the published definition.</summary>
internal sealed class A2ATest : IAsyncDisposable
{
    internal const string BasePath = "/a2a";
    internal static readonly TimeSpan Patience = TimeSpan.FromSeconds(60);
    internal static readonly Principal Ann = new("ann-subject");
    internal static readonly Principal Bob = new("bob-subject");

    private int _messages;
    private int _calls;

    private A2ATest(AgentTestHost kit, InMemoryHttpServer server, string workspace)
    {
        Kit = kit;
        Server = server;
        Workspace = workspace;
    }

    internal static A2AOptions Options { get; } = new() { ArtifactUrl = (request, workspace, artifact) => new Uri($"{request.Scheme}://{request.Host}/files/{workspace}/{artifact}") };

    internal AgentTestHost Kit { get; }

    internal AgentHost Host => Kit.Host;

    internal InMemoryHttpServer Server { get; }

    internal string Workspace { get; }

    internal static Task<A2ATest> CreateAsync(
        ChatScript script,
        Func<AgentHostOptions, AgentHostOptions>? configure = null,
        A2AOptions? options = null,
        Action<IServiceCollection>? services = null,
        int bufferSize = 1024 * 1024)
    {
        return CreateAsync(new AgentTestHost(script, configure), options, services, bufferSize);
    }

    internal static async Task<A2ATest> CreateAsync(AgentTestHost kit, A2AOptions? options = null, Action<IServiceCollection>? services = null, int bufferSize = 1024 * 1024)
    {
        using var file = new MemoryStream(Deck("One", "Two"));
        string workspace = (await kit.Host.Workspaces.CreateFromStreamAsync(Ann, file, "Test")).Id;
        InMemoryHttpServer server = await InMemoryHttpServer.StartAsync(application => application.MapPowerSharpA2A(BasePath, kit.Host, options ?? Options), services, bufferSize);
        return new A2ATest(kit, server, workspace);
    }

    internal static byte[] Deck(params string[] titles)
    {
        using var deck = Presentation.Create(new CreateOptions { TimeProvider = new TestClock() });
        foreach (string title in titles)
        {
            RequestReadResult read = PowerSharp.AgentInterface.Operations.RequestReader.Read(
                Encoding.UTF8.GetBytes("""{"ops":[{"op":"addSlide","layout":{"type":"titleOnly"},"placeholders":{"title":"TITLE"}}]}""".Replace("TITLE", title, StringComparison.Ordinal)), OperationRegistry.Core);
            Assert.AreEqual(ApplyStatus.Applied, deck.Apply(read.Request!.Operations).Status);
        }

        using var file = new MemoryStream();
        deck.Save(file, DocumentFormat.Pptx);
        return file.ToArray();
    }

    internal static FunctionCallContent Call(string id, string tool, string arguments)
    {
        return new FunctionCallContent(
            id, tool, JsonElement.Parse(arguments).EnumerateObject().ToDictionary(member => member.Name, member => (object?)member.Value.Clone(), StringComparer.Ordinal));
    }

    /// <summary>A model that deletes the first slide, which a person has to approve.</summary>
    internal static ChatScript Delete()
    {
        return new ChatScript().Turn(turn => turn.RespondWithFunctionCalls(Call("call-1", "apply_operations", """{"ops":[{"op":"deleteSlide","slides":["slide:256"]}]}""")));
    }

    internal static JsonObject Text(string text)
    {
        return new JsonObject { ["text"] = text };
    }

    /// <summary>Makes the part with the answer to a question.</summary>
    internal static JsonObject Answer(string interactionId, string? payload)
    {
        JsonObject data = payload is null
            ? new JsonObject { ["interactionId"] = interactionId, ["status"] = "cancelled" }
            : new JsonObject { ["interactionId"] = interactionId, ["status"] = "resolved", ["payload"] = JsonNode.Parse(payload) };
        return new JsonObject { ["data"] = data, ["mediaType"] = InteractionParts.ResponseType };
    }

    /// <summary>Makes a message. One that names neither a context nor a task is about the workspace of Ann.</summary>
    internal JsonObject Message(JsonObject[] parts, string? contextId = null, string? taskId = null, string? workspaceId = null)
    {
        var message = new JsonObject { ["messageId"] = "client-message-" + ++_messages, ["role"] = "ROLE_USER", ["parts"] = new JsonArray([.. parts]) };
        if (contextId is not null)
        {
            message["contextId"] = contextId;
        }

        if (taskId is not null)
        {
            message["taskId"] = taskId;
        }

        if (contextId is null && taskId is null)
        {
            message["metadata"] = new JsonObject { ["powersharp"] = new JsonObject { ["workspaceId"] = workspaceId ?? Workspace } };
        }

        return new JsonObject { ["message"] = message };
    }

    internal JsonObject Message(string text, string? contextId = null, string? taskId = null)
    {
        return Message([Text(text)], contextId, taskId);
    }

    internal static JsonObject Task(string id)
    {
        return new JsonObject { ["id"] = id };
    }

    /// <summary>Sends a message and gets the task that comes of it.</summary>
    internal async Task<JsonElement> SendAsync(JsonObject request, Way way = Way.Http, Principal? principal = null)
    {
        return (await CallAsync(way, "SendMessage", request, principal)).GetProperty("task");
    }

    internal async Task<JsonElement> GetAsync(string id, Way way = Way.Http, Principal? principal = null)
    {
        return await CallAsync(way, "GetTask", Task(id), principal);
    }

    /// <summary>Calls an operation that succeeds.</summary>
    internal async Task<JsonElement> CallAsync(Way way, string method, JsonObject request, Principal? principal = null)
    {
        using HttpResponseMessage response = await RequestAsync(way, method, request, principal);
        string text = await response.Content.ReadAsStringAsync().WaitAsync(Patience);
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode, text);
        Assert.AreEqual(way == Way.Rpc ? "application/json" : "application/a2a+json", response.Content.Headers.ContentType?.MediaType);
        JsonElement answer = Unwrap(way, JsonElement.Parse(text));
        ProtocolSchema.Instance.AssertValid(answer, method switch { "SendMessage" => "SendMessageResponse", "ListTasks" => "ListTasksResponse", _ => "Task" });
        return answer;
    }

    /// <summary>Calls an operation that ends with an error, and checks its form in the binding.</summary>
    /// <returns>The error: <c>message</c> and the details.</returns>
    internal async Task<(string Message, JsonElement[] Details)> FailAsync(Way way, string method, JsonObject request, A2AError error, Principal? principal = null)
    {
        using HttpResponseMessage response = await RequestAsync(way, method, request, principal);
        return await ReadErrorAsync(way, response, error);
    }

    internal static async Task<(string Message, JsonElement[] Details)> ReadErrorAsync(Way way, HttpResponseMessage response, A2AError error)
    {
        string text = await response.Content.ReadAsStringAsync().WaitAsync(Patience);
        var answer = JsonElement.Parse(text);
        Assert.IsTrue(answer.TryGetProperty("error", out JsonElement found), text);
        JsonElement[] details;
        if (way == Way.Http)
        {
            Assert.AreEqual(error.HttpStatus, (int)response.StatusCode, text);
            Assert.AreEqual("application/a2a+json", response.Content.Headers.ContentType?.MediaType);
            Assert.AreEqual(error.HttpStatus, found.GetProperty("code").GetInt32(), text);
            Assert.AreEqual(error.Status, found.GetProperty("status").GetString(), text);
            details = [.. found.GetProperty("details").EnumerateArray()];
        }
        else
        {
            Assert.AreEqual("2.0", answer.GetProperty("jsonrpc").GetString());
            Assert.IsFalse(answer.TryGetProperty("result", out _), text);
            Assert.AreEqual(error.RpcCode, found.GetProperty("code").GetInt32(), text);
            details = found.TryGetProperty("data", out JsonElement data) ? [.. data.EnumerateArray()] : [];
        }

        JsonElement info = details.FirstOrDefault(detail => detail.GetProperty("@type").GetString() == "type.googleapis.com/google.rpc.ErrorInfo");
        if (error.Reason is not null)
        {
            Assert.AreEqual(error.Reason, info.GetProperty("reason").GetString(), text);
            Assert.AreEqual("a2a-protocol.org", info.GetProperty("domain").GetString(), text);
        }

        return (found.GetProperty("message").GetString()!, details);
    }

    /// <summary>Gets the members of a request that an error names.</summary>
    internal static string? FieldOf(JsonElement[] details)
    {
        JsonElement bad = details.FirstOrDefault(detail => detail.GetProperty("@type").GetString() == "type.googleapis.com/google.rpc.BadRequest");
        return bad.ValueKind == JsonValueKind.Undefined ? null : bad.GetProperty("fieldViolations")[0].GetProperty("field").GetString();
    }

    /// <summary>Opens a stream.</summary>
    internal async Task<A2AStream> OpenAsync(Way way, string method, JsonObject request, Principal? principal = null)
    {
        HttpResponseMessage response = await RequestAsync(way, method, request, principal);
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        Assert.AreEqual("text/event-stream", response.Content.Headers.ContentType?.MediaType, await TextOfAsync(response));
        return new A2AStream(way, response, new StreamReader(await response.Content.ReadAsStreamAsync()));

        static async Task<string> TextOfAsync(HttpResponseMessage response)
        {
            return response.Content.Headers.ContentType?.MediaType == "text/event-stream" ? string.Empty : await response.Content.ReadAsStringAsync();
        }
    }

    /// <summary>Reads a stream to its end.</summary>
    internal async Task<IReadOnlyList<JsonElement>> StreamAsync(Way way, string method, JsonObject request, Principal? principal = null)
    {
        await using A2AStream stream = await OpenAsync(way, method, request, principal);
        return await stream.ReadToEndAsync();
    }

    /// <summary>Sends the request of an operation as a binding has it, and gets the answer when its headers are there.</summary>
    internal Task<HttpResponseMessage> RequestAsync(
        Way way,
        string method,
        JsonObject request,
        Principal? principal = null,
        string? version = "1.0",
        IReadOnlyList<(string Name, string Value)>? headers = null,
        CancellationToken cancellationToken = default)
    {
        HttpRequestMessage message = way == Way.Rpc ? MakeRpc(method, request) : MakeHttp(method, request);
        foreach ((string name, string value) in headers ?? [])
        {
            message.Headers.Add(name, value);
        }

        if (version is not null)
        {
            message.Headers.Add("A2A-Version", version);
        }

        return RequestAsync(message, principal ?? Ann, cancellationToken);
    }

    internal Task<HttpResponseMessage> RequestAsync(HttpRequestMessage message, Principal? principal, CancellationToken cancellationToken = default)
    {
        if (principal is not null)
        {
            message.Options.Set(InMemoryHttpServer.User, InMemoryHttpServer.SignedIn(principal.Id));
        }

        return Server.Client.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, cancellationToken).WaitAsync(Patience, CancellationToken.None);
    }

    internal static HttpContent Json(string text, string mediaType)
    {
        var content = new ByteArrayContent(Encoding.UTF8.GetBytes(text));
        _ = content.Headers.TryAddWithoutValidation("Content-Type", mediaType);
        return content;
    }

    internal static JsonElement Unwrap(Way way, JsonElement answer)
    {
        if (way == Way.Http)
        {
            return answer;
        }

        Assert.AreEqual("2.0", answer.GetProperty("jsonrpc").GetString());
        Assert.StartsWith("call-", answer.GetProperty("id").GetString()!);
        return answer.TryGetProperty("result", out JsonElement result) ? result : throw new AssertFailedException(answer.GetRawText());
    }

    /// <summary>Waits until a task is in a state.</summary>
    internal async Task<JsonElement> WaitForAsync(string id, string state)
    {
        using var time = new CancellationTokenSource(Patience);
        while (true)
        {
            JsonElement task = await GetAsync(id);
            if (StateOf(task) == state)
            {
                return task;
            }

            await System.Threading.Tasks.Task.Delay(5, time.Token);
        }
    }

    internal static string StateOf(JsonElement task)
    {
        return task.GetProperty("status").GetProperty("state").GetString()!;
    }

    internal static string IdOf(JsonElement task)
    {
        return task.GetProperty("id").GetString()!;
    }

    internal static string ContextOf(JsonElement task)
    {
        return task.GetProperty("contextId").GetString()!;
    }

    internal static JsonElement[] PartsOf(JsonElement owner)
    {
        return [.. owner.GetProperty("status").GetProperty("message").GetProperty("parts").EnumerateArray()];
    }

    /// <summary>Gets the text of the status.</summary>
    internal static string TextOf(JsonElement owner)
    {
        return PartsOf(owner)[0].GetProperty("text").GetString()!;
    }

    /// <summary>Gets the questions of a task that waits.</summary>
    internal static JsonElement[] QuestionsOf(JsonElement task)
    {
        Assert.AreEqual(TaskStates.InputRequired, StateOf(task), task.GetRawText());
        return [.. PartsOf(task).Where(part => part.TryGetProperty("mediaType", out JsonElement type) && type.GetString() == InteractionParts.QuestionType).Select(part => part.GetProperty("data"))];
    }

    internal static string QuestionOf(JsonElement task)
    {
        return Assert.ContainsSingle(QuestionsOf(task)).GetProperty("id").GetString()!;
    }

    internal async Task<string?[]> TitlesAsync(string? workspace = null)
    {
        return [.. (await Host.GetStateAsync(Ann, workspace ?? Workspace)).Slides.Select(slide => slide.Title)];
    }

    public async ValueTask DisposeAsync()
    {
        await Server.DisposeAsync();
        await Kit.DisposeAsync().AsTask().WaitAsync(Patience);
    }

    private HttpRequestMessage MakeRpc(string method, JsonObject request)
    {
        var call = new JsonObject { ["jsonrpc"] = "2.0", ["id"] = "call-" + ++_calls, ["method"] = method, ["params"] = request.DeepClone() };
        return new HttpRequestMessage(HttpMethod.Post, BasePath) { Content = Json(call.ToJsonString(), "application/json") };
    }

    private static HttpRequestMessage MakeHttp(string method, JsonObject request)
    {
        string id = request["id"]?.GetValue<string>() ?? request["taskId"]?.GetValue<string>() ?? string.Empty;
        string query = string.Join('&', request.Where(member => member.Key is not ("id" or "taskId")).Select(member => member.Key + "=" + Uri.EscapeDataString(member.Value!.ToString())));
        query = query.Length == 0 ? query : "?" + query;
        return method switch
        {
            "SendMessage" => Post("/message:send"),
            "SendStreamingMessage" => Post("/message:stream"),
            "GetTask" => new HttpRequestMessage(HttpMethod.Get, BasePath + "/tasks/" + id + query),
            "ListTasks" => new HttpRequestMessage(HttpMethod.Get, BasePath + "/tasks" + query),
            "CancelTask" => new HttpRequestMessage(HttpMethod.Post, BasePath + "/tasks/" + id + ":cancel" + query),
            "SubscribeToTask" => new HttpRequestMessage(HttpMethod.Get, BasePath + "/tasks/" + id + ":subscribe" + query),
            "CreateTaskPushNotificationConfig" => Post("/tasks/" + id + "/pushNotificationConfigs"),
            "ListTaskPushNotificationConfigs" => new HttpRequestMessage(HttpMethod.Get, BasePath + "/tasks/" + id + "/pushNotificationConfigs"),
            "GetTaskPushNotificationConfig" => new HttpRequestMessage(HttpMethod.Get, BasePath + "/tasks/" + id + "/pushNotificationConfigs/c"),
            "DeleteTaskPushNotificationConfig" => new HttpRequestMessage(HttpMethod.Delete, BasePath + "/tasks/" + id + "/pushNotificationConfigs/c"),
            "GetExtendedAgentCard" => new HttpRequestMessage(HttpMethod.Get, BasePath + "/extendedAgentCard"),
            _ => throw new ArgumentOutOfRangeException(nameof(method)),
        };

        HttpRequestMessage Post(string path)
        {
            return new HttpRequestMessage(HttpMethod.Post, BasePath + path) { Content = Json(request.ToJsonString(), "application/a2a+json") };
        }
    }
}
