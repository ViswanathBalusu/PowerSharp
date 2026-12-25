// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Concurrent;
using System.Globalization;
using System.IO.Pipelines;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Channels;

namespace PowerSharp.Mcp.Conformance;

/// <summary>What a client of the tests can do, which it says with each request, or in the handshake when it is an old one.</summary>
internal sealed record McpTestFeatures
{
    /// <summary>Gets whether the client shows forms.</summary>
    internal bool Elicitation { get; init; }

    /// <summary>Gets whether the client knows the Tasks extension.</summary>
    internal bool Tasks { get; init; }

    /// <summary>Gets whether the client shows the documents of MCP Apps.</summary>
    internal bool Apps { get; init; }

    /// <summary>Gets the revision of a client that begins with <c>initialize</c>, or <see langword="null"/> for one of revision 2026-07-28.</summary>
    internal string? LegacyRevision { get; init; }

    internal JsonObject ToJson()
    {
        var json = new JsonObject();
        if (Elicitation)
        {
            json["elicitation"] = new JsonObject { ["form"] = new JsonObject() };
        }

        var extensions = new JsonObject();
        if (Tasks)
        {
            extensions["io.modelcontextprotocol/tasks"] = new JsonObject();
        }

        if (Apps)
        {
            extensions["io.modelcontextprotocol/ui"] = new JsonObject { ["mimeTypes"] = new JsonArray("text/html;profile=mcp-app") };
        }

        if (extensions.Count > 0)
        {
            json["extensions"] = extensions;
        }

        return json;
    }
}

/// <summary>What the server wants to know in the middle of a call.</summary>
/// <param name="Key">The name under which the answer goes back.</param>
/// <param name="Message">What the person reads.</param>
/// <param name="Schema">The form.</param>
internal sealed record McpTestQuestion(string Key, string Message, JsonElement Schema);

/// <summary>
/// An MCP client that writes the messages of the protocol itself, so that the tests see what is on the wire and not what a library makes of it (TR-AIS-002). The same calls go
/// over streams, as with a process on standard input and output, or over HTTP.
/// </summary>
internal sealed class McpTestClient : IAsyncDisposable
{
    internal const string Revision = "2026-07-28";
    internal const string Accept = """{"action":"accept","content":{"approve":true}}""";

    private const string Prefix = "io.modelcontextprotocol/";

    private static readonly TimeSpan s_patience = TimeSpan.FromSeconds(60);

    private readonly IMcpTestTransport _transport;
    private readonly McpTestFeatures _features;
    private int _lastId;

    private McpTestClient(IMcpTestTransport transport, McpTestFeatures features)
    {
        _transport = transport;
        _features = features;
    }

    /// <summary>Gets what the server said in the handshake, for an old client.</summary>
    internal JsonElement Handshake { get; private set; }

    /// <summary>Gets the notifications that belong to no call. Only streams have them.</summary>
    internal ChannelReader<JsonElement> Unsolicited => _transport.Unsolicited;

    /// <summary>Connects to a server over streams in memory.</summary>
    /// <param name="server">The server, which the caller disposes.</param>
    /// <param name="features">What the client can do.</param>
    /// <param name="principal">Who the client is.</param>
    internal static Task<McpTestClient> OverStreamsAsync(PowerSharpMcpServer server, McpTestFeatures? features = null, string principal = PowerSharpMcpServer.LocalPrincipal)
    {
        return ConnectAsync(new StreamTestTransport(server, principal), features);
    }

    /// <summary>Connects to an endpoint.</summary>
    /// <param name="http">Sends the requests; the caller disposes it.</param>
    /// <param name="path">The address of the endpoint.</param>
    /// <param name="features">What the client can do.</param>
    /// <param name="token">The bearer token, or <see langword="null"/>.</param>
    internal static Task<McpTestClient> OverHttpAsync(HttpClient http, string path, McpTestFeatures? features = null, string? token = null)
    {
        return ConnectAsync(new HttpTestTransport(http, path, features?.LegacyRevision, token), features);
    }

    public ValueTask DisposeAsync()
    {
        return _transport.DisposeAsync();
    }

    /// <summary>Waits for something that must come soon.</summary>
    internal static async Task<T> SoonAsync<T>(ValueTask<T> task)
    {
        return await task.AsTask().WaitAsync(s_patience);
    }

    /// <summary>Sends a request and does not wait for the answer.</summary>
    /// <param name="method">The method.</param>
    /// <param name="parameters">The parameters as JSON, without the metadata.</param>
    /// <param name="reportsProgress">Whether the request asks for reports.</param>
    /// <param name="adjust">Changes the finished message, to make a wrong one.</param>
    internal async Task<McpTestCall> StartAsync(string method, string parameters = "{}", bool reportsProgress = false, Action<JsonObject>? adjust = null)
    {
        int id = Interlocked.Increment(ref _lastId);
        var call = new McpTestCall(id, _transport);
        JsonObject body = JsonNode.Parse(parameters, documentOptions: new JsonDocumentOptions { MaxDepth = 256 })!.AsObject();
        JsonObject meta = [];
        if (_features.LegacyRevision is null)
        {
            meta[Prefix + "protocolVersion"] = Revision;
            meta[Prefix + "clientInfo"] = new JsonObject { ["name"] = "conformance", ["version"] = "1" };
            meta[Prefix + "clientCapabilities"] = _features.ToJson();
        }

        if (reportsProgress)
        {
            meta["progressToken"] = call.ProgressToken;
        }

        if (meta.Count > 0)
        {
            body["_meta"] = meta;
        }

        var message = new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id, ["method"] = method, ["params"] = body };
        adjust?.Invoke(message);
        await _transport.SendAsync(call, message);
        return call;
    }

    /// <summary>Sends a request that must succeed and gives its result.</summary>
    internal async Task<JsonElement> RequestAsync(string method, string parameters = "{}")
    {
        return await (await StartAsync(method, parameters)).ResultAsync();
    }

    /// <summary>Sends a request that must be answered with an error of the protocol.</summary>
    internal async Task<JsonElement> ErrorAsync(string method, string parameters, int code, Action<JsonObject>? adjust = null)
    {
        JsonElement response = await (await StartAsync(method, parameters, adjust: adjust)).ResponseAsync();
        Assert.IsTrue(response.TryGetProperty("error", out JsonElement error), response.ToString());
        Assert.AreEqual(code, error.GetProperty("code").GetInt32(), response.ToString());
        return error;
    }

    /// <summary>Calls a tool once and gives what comes back: the result, a question or a task.</summary>
    internal Task<JsonElement> CallOnceAsync(string tool, string arguments = "{}")
    {
        return RequestAsync("tools/call", Call(tool, arguments).ToJsonString());
    }

    /// <summary>Calls a tool, answers the questions of the server and waits for the task, until the result is there.</summary>
    /// <param name="tool">The tool.</param>
    /// <param name="arguments">The arguments.</param>
    /// <param name="answer">Gives the answer to a question as the JSON of an elicitation result, or <see langword="null"/> when none may come.</param>
    internal async Task<JsonElement> CallAsync(string tool, string arguments = "{}", Func<McpTestQuestion, string>? answer = null)
    {
        JsonElement result = await CallOnceAsync(tool, arguments);
        while (IsQuestion(result))
        {
            Assert.IsNotNull(answer, "Nobody is there to answer: " + result);
            result = await RetryAsync(tool, arguments, result, answer);
        }

        return TypeOf(result) == "task" ? await FinishAsync(result) : result;
    }

    /// <summary>Calls a tool that must succeed and gives its structured content.</summary>
    internal async Task<JsonElement> UseAsync(string tool, string arguments = "{}", Func<McpTestQuestion, string>? answer = null)
    {
        JsonElement result = await CallAsync(tool, arguments, answer);
        Assert.IsFalse(IsError(result), result.ToString());
        return result.GetProperty("structuredContent");
    }

    /// <summary>Calls a tool again with the answers to its questions.</summary>
    /// <param name="tool">The tool.</param>
    /// <param name="arguments">The arguments, which must be those of the first call.</param>
    /// <param name="question">What the first call gave.</param>
    /// <param name="answer">Gives the answers.</param>
    /// <param name="state">The state to send in place of that of the question.</param>
    internal Task<JsonElement> RetryAsync(string tool, string arguments, JsonElement question, Func<McpTestQuestion, string> answer, string? state = null)
    {
        return RequestAsync("tools/call", Retry(tool, arguments, question, answer, state));
    }

    /// <summary>Makes the parameters of a call that brings answers.</summary>
    internal static string Retry(string tool, string arguments, JsonElement question, Func<McpTestQuestion, string> answer, string? state = null)
    {
        JsonObject call = Call(tool, arguments);
        call["requestState"] = state ?? question.GetProperty("requestState").GetString();
        var answers = new JsonObject();
        foreach (McpTestQuestion item in QuestionsOf(question))
        {
            answers[item.Key] = JsonNode.Parse(answer(item));
        }

        call["inputResponses"] = answers;
        return call.ToJsonString();
    }

    /// <summary>Gives the questions of an <c>input_required</c> result, each of which must be a form.</summary>
    internal static IReadOnlyList<McpTestQuestion> QuestionsOf(JsonElement result)
    {
        Assert.IsTrue(IsQuestion(result), result.ToString());
        var questions = new List<McpTestQuestion>();
        foreach (JsonProperty item in result.GetProperty("inputRequests").EnumerateObject())
        {
            Assert.AreEqual("elicitation/create", item.Value.GetProperty("method").GetString());
            JsonElement form = item.Value.GetProperty("params");
            Assert.AreEqual("form", form.GetProperty("mode").GetString());
            questions.Add(new McpTestQuestion(item.Name, form.GetProperty("message").GetString()!, form.GetProperty("requestedSchema")));
        }

        return questions;
    }

    /// <summary>Asks for a task until it has ended, and gives the result of the call.</summary>
    internal async Task<JsonElement> FinishAsync(JsonElement created)
    {
        JsonElement state = await WaitForTaskAsync(created.GetProperty("taskId").GetString()!);
        Assert.AreEqual("completed", state.GetProperty("status").GetString(), state.ToString());
        return state.GetProperty("result");
    }

    /// <summary>Asks for a task until it no longer works, and gives its last state.</summary>
    internal async Task<JsonElement> WaitForTaskAsync(string id)
    {
        long start = Environment.TickCount64;
        while (true)
        {
            JsonElement state = await RequestAsync("tasks/get", TaskParameters(id));
            Assert.AreEqual(id, state.GetProperty("taskId").GetString());
            if (!state.GetProperty("status").ValueEquals("working"))
            {
                return state;
            }

            // The server proposes a second between two requests. The tests are not that patient.
            Assert.IsLessThan(s_patience.TotalMilliseconds, Environment.TickCount64 - start, state.ToString());
            await Task.Delay(20);
        }
    }

    internal static string TaskParameters(string id)
    {
        return new JsonObject { ["taskId"] = id }.ToJsonString();
    }

    /// <summary>Opens a subscription and gives it after the acknowledgement, with the part of the filter that the server honours.</summary>
    internal async Task<(McpTestCall Subscription, JsonElement Accepted)> ListenAsync(string filter)
    {
        McpTestCall call = await StartAsync("subscriptions/listen", "{\"notifications\":" + filter + "}");
        if (!await SoonAsync(call.Notifications.WaitToReadAsync()))
        {
            // The server has refused it, and the answer says why.
            throw new AssertFailedException("There is no subscription: " + await call.ResponseAsync());
        }

        JsonElement first = await call.NextAsync();
        Assert.AreEqual("notifications/subscriptions/acknowledged", first.GetProperty("method").GetString());
        return (call, first.GetProperty("params").GetProperty("notifications"));
    }

    /// <summary>Gives the kind of a result. Old revisions do not have it.</summary>
    internal static string? TypeOf(JsonElement result)
    {
        return result.TryGetProperty("resultType", out JsonElement type) ? type.GetString() : null;
    }

    internal static bool IsQuestion(JsonElement result)
    {
        return TypeOf(result) == "input_required";
    }

    internal static bool IsError(JsonElement result)
    {
        return result.TryGetProperty("isError", out JsonElement failed) && failed.GetBoolean();
    }

    /// <summary>Gives the text form of a result.</summary>
    internal static string TextOf(JsonElement result)
    {
        return result.GetProperty("content").EnumerateArray().Single(static item => item.GetProperty("type").ValueEquals("text")).GetProperty("text").GetString()!;
    }

    /// <summary>Gives the code of the error that a tool answered with.</summary>
    internal static string? CodeOf(JsonElement result)
    {
        Assert.IsTrue(IsError(result), result.ToString());
        Assert.IsTrue(JsonElement.Parse(TextOf(result)).GetProperty("error").TryGetProperty("code", out JsonElement code), result.ToString());
        return code.GetString();
    }

    private static async Task<McpTestClient> ConnectAsync(IMcpTestTransport transport, McpTestFeatures? features)
    {
        var client = new McpTestClient(transport, features ?? new McpTestFeatures());
        if (client._features.LegacyRevision is { } revision)
        {
            try
            {
                client.Handshake = await client.RequestAsync(
                    "initialize",
                    new JsonObject { ["protocolVersion"] = revision, ["capabilities"] = client._features.ToJson(), ["clientInfo"] = new JsonObject { ["name"] = "old", ["version"] = "1" } }.ToJsonString());
                await transport.NotifyAsync(new JsonObject { ["jsonrpc"] = "2.0", ["method"] = "notifications/initialized" });
            }
            catch
            {
                await client.DisposeAsync();
                throw;
            }
        }

        return client;
    }

    private static JsonObject Call(string tool, string arguments)
    {
        return new JsonObject { ["name"] = tool, ["arguments"] = JsonNode.Parse(arguments, documentOptions: new JsonDocumentOptions { MaxDepth = 256 }) };
    }
}

/// <summary>A request and all that comes back for it.</summary>
internal sealed class McpTestCall
{
    private readonly IMcpTestTransport _transport;
    private readonly Channel<JsonElement> _notifications = Channel.CreateUnbounded<JsonElement>();
    private readonly TaskCompletionSource<JsonElement> _response = new(TaskCreationOptions.RunContinuationsAsynchronously);

    internal McpTestCall(int id, IMcpTestTransport transport)
    {
        Id = id;
        _transport = transport;
        ProgressToken = "progress-" + id.ToString(CultureInfo.InvariantCulture);

        // Nobody has to look at a call that was broken off.
        _ = _response.Task.ContinueWith(static task => task.Exception, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
    }

    internal int Id { get; }

    internal string ProgressToken { get; }

    /// <summary>Gets the notifications of the call in their order, up to its answer.</summary>
    internal ChannelReader<JsonElement> Notifications => _notifications.Reader;

    /// <summary>Gets whether an answer has come so far.</summary>
    internal bool IsAnswered => _response.Task.IsCompletedSuccessfully;

    /// <summary>Gets the head of the HTTP answer once something has arrived, or <see langword="null"/> over streams.</summary>
    internal HttpResponseMessage? Http { get; set; }

    /// <summary>Waits for the message with the result or the error.</summary>
    internal Task<JsonElement> ResponseAsync()
    {
        return McpTestClient.SoonAsync(new ValueTask<JsonElement>(_response.Task));
    }

    internal async Task<JsonElement> ResultAsync()
    {
        JsonElement response = await ResponseAsync();
        Assert.IsTrue(response.TryGetProperty("result", out JsonElement result), response.ToString());
        return result;
    }

    /// <summary>Waits for the next notification.</summary>
    internal Task<JsonElement> NextAsync()
    {
        return McpTestClient.SoonAsync(Notifications.ReadAsync());
    }

    /// <summary>Tells the server that nobody wants the answer any more: with a notification over streams, and by closing the answer over HTTP.</summary>
    internal Task CancelAsync()
    {
        return _transport.CancelAsync(this);
    }

    internal void Take(JsonElement message)
    {
        if (message.TryGetProperty("method", out _))
        {
            Assert.IsTrue(_notifications.Writer.TryWrite(message), "A notification came after the answer: " + message);
            return;
        }

        Assert.IsTrue(_response.TrySetResult(message), "A second answer came: " + message);
        _ = _notifications.Writer.TryComplete();
    }

    /// <summary>Ends the call without an answer.</summary>
    internal void End(Exception reason)
    {
        _ = _response.TrySetException(reason);
        _ = _notifications.Writer.TryComplete();
    }
}

/// <summary>An answer of the endpoint that is no message of the protocol, such as the refusal of a token.</summary>
internal sealed class McpTestRefusal(HttpStatusCode status, string challenge, string body) : Exception("The endpoint answered with " + (int)status + ": " + body)
{
    internal HttpStatusCode Status { get; } = status;

    internal string Challenge { get; } = challenge;
}

internal interface IMcpTestTransport : IAsyncDisposable
{
    ChannelReader<JsonElement> Unsolicited { get; }

    Task SendAsync(McpTestCall call, JsonObject message);

    Task NotifyAsync(JsonObject message);

    Task CancelAsync(McpTestCall call);
}

/// <summary>One JSON object on each line, in both directions.</summary>
internal sealed class StreamTestTransport : IMcpTestTransport
{
    private readonly Pipe _input = new();
    private readonly Pipe _output = new();
    private readonly CancellationTokenSource _stop = new();
    private readonly SemaphoreSlim _writing = new(1);
    private readonly ConcurrentDictionary<string, McpTestCall> _calls = new(StringComparer.Ordinal);
    private readonly Channel<JsonElement> _unsolicited = Channel.CreateUnbounded<JsonElement>();
    private readonly Task _serving;
    private readonly Task _reading;

    internal StreamTestTransport(PowerSharpMcpServer server, string principal)
    {
        _serving = ServeAsync(server, principal);
        _reading = ReadAsync();
    }

    public ChannelReader<JsonElement> Unsolicited => _unsolicited.Reader;

    public Task SendAsync(McpTestCall call, JsonObject message)
    {
        _calls[Key(call.Id)] = call;
        _calls[call.ProgressToken] = call;
        return NotifyAsync(message);
    }

    public async Task NotifyAsync(JsonObject message)
    {
        await _writing.WaitAsync();
        try
        {
            _ = await _input.Writer.WriteAsync(Encoding.UTF8.GetBytes(message.ToJsonString() + "\n"));
        }
        finally
        {
            _ = _writing.Release();
        }
    }

    public Task CancelAsync(McpTestCall call)
    {
        return NotifyAsync(new JsonObject { ["jsonrpc"] = "2.0", ["method"] = "notifications/cancelled", ["params"] = new JsonObject { ["requestId"] = call.Id } });
    }

    public async ValueTask DisposeAsync()
    {
        // The end of the input is the end of the server (FR-AIS-120).
        await _input.Writer.CompleteAsync();
        try
        {
            await _serving.WaitAsync(TimeSpan.FromSeconds(60));
            await _reading.WaitAsync(TimeSpan.FromSeconds(60));
        }
        finally
        {
            await _stop.CancelAsync();
            _stop.Dispose();
            _writing.Dispose();
        }
    }

    private async Task ServeAsync(PowerSharpMcpServer server, string principal)
    {
        try
        {
            await server.RunAsync(_input.Reader.AsStream(), _output.Writer.AsStream(), principal, _stop.Token);
        }
        finally
        {
            await _output.Writer.CompleteAsync();
        }
    }

    private async Task ReadAsync()
    {
        Exception reason = new InvalidOperationException("The server ended without an answer.");
        try
        {
            using var reader = new StreamReader(_output.Reader.AsStream(), Encoding.UTF8);
            while (await reader.ReadLineAsync() is { } line)
            {
                Route(McpWire.Parse(line));
            }
        }
        catch (Exception exception)
        {
            reason = exception;
            throw;
        }
        finally
        {
            foreach (McpTestCall call in _calls.Values)
            {
                call.End(reason);
            }

            _ = _unsolicited.Writer.TryComplete();
        }
    }

    private void Route(JsonElement message)
    {
        if (!message.TryGetProperty("method", out _))
        {
            JsonElement id = message.GetProperty("id");
            Assert.IsTrue(_calls.TryGetValue(id.GetRawText(), out McpTestCall? answered), "An answer to no request: " + message);
            answered.Take(message);
            return;
        }

        Assert.IsFalse(message.TryGetProperty("id", out _), "The server sends no requests (FR-AIS-113, FR-AIS-114): " + message);
        if (message.TryGetProperty("params", out JsonElement parameters))
        {
            if (parameters.TryGetProperty("progressToken", out JsonElement token) && _calls.TryGetValue(token.ToString(), out McpTestCall? reporting))
            {
                reporting.Take(message);
                return;
            }

            if (parameters.TryGetProperty("_meta", out JsonElement meta) && meta.TryGetProperty("io.modelcontextprotocol/subscriptionId", out JsonElement subscription)
                && _calls.TryGetValue(subscription.GetRawText(), out McpTestCall? listening))
            {
                listening.Take(message);
                return;
            }
        }

        _ = _unsolicited.Writer.TryWrite(message);
    }

    private static string Key(int id)
    {
        return id.ToString(CultureInfo.InvariantCulture);
    }
}

/// <summary>One POST for each message, with the headers of the revision.</summary>
internal sealed class HttpTestTransport(HttpClient http, string path, string? legacyRevision, string? token) : IMcpTestTransport
{
    private readonly ConcurrentDictionary<McpTestCall, (CancellationTokenSource Close, Task Exchange)> _open = new();
    private readonly Channel<JsonElement> _unsolicited = Channel.CreateUnbounded<JsonElement>();

    public ChannelReader<JsonElement> Unsolicited => _unsolicited.Reader;

    public Task SendAsync(McpTestCall call, JsonObject message)
    {
        var close = new CancellationTokenSource();
        _open[call] = (close, ExchangeAsync(call, MakeRequest(message), close.Token));
        return Task.CompletedTask;
    }

    public async Task NotifyAsync(JsonObject message)
    {
        using HttpRequestMessage request = MakeRequest(message);
        using HttpResponseMessage response = await http.SendAsync(request);
        Assert.AreEqual(HttpStatusCode.Accepted, response.StatusCode);
    }

    public async Task CancelAsync(McpTestCall call)
    {
        (CancellationTokenSource close, Task exchange) = _open[call];
        await close.CancelAsync();
        await exchange;
    }

    public async ValueTask DisposeAsync()
    {
        foreach ((CancellationTokenSource close, Task exchange) in _open.Values)
        {
            await close.CancelAsync();
            await exchange.WaitAsync(TimeSpan.FromSeconds(60));
            close.Dispose();
        }

        _ = _unsolicited.Writer.TryComplete();
    }

    private HttpRequestMessage MakeRequest(JsonObject message)
    {
        string method = message["method"]!.GetValue<string>();
        var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = new StringContent(message.ToJsonString(), Encoding.UTF8, "application/json") };
        request.Headers.Accept.ParseAdd("application/json, text/event-stream");
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        if (legacyRevision is not null)
        {
            // The handshake finds the revision out, so only what comes after it can name one.
            if (method != "initialize")
            {
                request.Headers.Add("MCP-Protocol-Version", legacyRevision);
            }

            return request;
        }

        request.Headers.Add("MCP-Protocol-Version", (message["params"]?["_meta"]?["io.modelcontextprotocol/protocolVersion"] as JsonValue)?.ToString() ?? McpTestClient.Revision);
        request.Headers.Add("Mcp-Method", method);
        string? name = method switch
        {
            "tools/call" or "prompts/get" => "name",
            "resources/read" => "uri",
            "tasks/get" or "tasks/update" or "tasks/cancel" => "taskId",
            _ => null,
        };
        if (name is not null && message["params"]?[name] is JsonValue value)
        {
            request.Headers.Add("Mcp-Name", value.ToString());
        }

        return request;
    }

    private async Task ExchangeAsync(McpTestCall call, HttpRequestMessage request, CancellationToken closed)
    {
        try
        {
            using (request)
            {
                using HttpResponseMessage response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, closed);
                call.Http = response;
                Assert.IsFalse(response.Headers.Contains("Mcp-Session-Id"), "There are no sessions (FR-AIS-121).");
                if (response.Content.Headers.ContentType?.MediaType == "text/event-stream")
                {
                    Assert.AreEqual("no", response.Headers.GetValues("X-Accel-Buffering").Single());
                    using var reader = new StreamReader(await response.Content.ReadAsStreamAsync(closed), Encoding.UTF8);
                    while (await reader.ReadLineAsync(closed) is { } line)
                    {
                        // Each message is one event with one line of data.
                        if (line.StartsWith("data: ", StringComparison.Ordinal))
                        {
                            call.Take(McpWire.Parse(line["data: ".Length..]));
                        }
                        else
                        {
                            Assert.IsFalse(line.StartsWith("id:", StringComparison.Ordinal), "Streams cannot be resumed (FR-AIS-121).");
                        }
                    }
                }
                else
                {
                    string text = await response.Content.ReadAsStringAsync(closed);
                    if (response.Content.Headers.ContentType?.MediaType != "application/json")
                    {
                        throw new McpTestRefusal(response.StatusCode, response.Headers.WwwAuthenticate.ToString(), text);
                    }

                    call.Take(McpWire.Parse(text));
                }
            }

            call.End(new InvalidOperationException("The answer ended without a result."));
        }
        catch (Exception exception)
        {
            // Whoever waits for the call gets it.
            call.End(exception);
        }
    }
}

internal static class McpWire
{
    internal static JsonElement Parse(string text)
    {
        var message = JsonElement.Parse(text, new JsonDocumentOptions { MaxDepth = 1024 });
        Assert.AreEqual("2.0", message.GetProperty("jsonrpc").GetString());
        return message;
    }
}
