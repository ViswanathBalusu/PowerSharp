// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using PowerSharp.Agents;
using PowerSharp.Agents.TestKit;
using PowerSharp.AgentServer.Auth;
using PowerSharp.AgentServer.Composition;
using PowerSharp.AgentServer.Models;
using PowerSharp.Ai.TestKit;
using PowerSharp.Testing;

namespace PowerSharp.AgentServer.Tests;

/// <summary>The whole server in memory, on a data root of its own, with people whose tokens are their names.</summary>
internal sealed class TestServer : IAsyncDisposable
{
    internal const string Ann = "ann-token";
    internal const string Bob = "bob-token";

    private readonly TestTempDirectory? _ownRoot;

    private TestServer(InMemoryHttpServer server, TestTempDirectory? ownRoot, ServerOptions options, TestClock clock, LineLog log)
    {
        Http = server;
        _ownRoot = ownRoot;
        Options = options;
        Clock = clock;
        Log = log;
    }

    internal InMemoryHttpServer Http { get; }

    internal HttpClient Client => Http.Client;

    internal ServerOptions Options { get; }

    internal TestClock Clock { get; }

    internal LineLog Log { get; }

    internal WebApplication Application => Http.Application;

    internal AgentHost Host => Application.Services.GetRequiredService<HostComposition>().Host;

    /// <summary>Makes options for a data root.</summary>
    internal static ServerOptions OptionsFor(string dataRoot)
    {
        return new ServerOptions
        {
            DataRoot = dataRoot,
            WebRoot = Path.Combine(dataRoot, "no-web-app"),
            Addresses = [new ListenAddress(IPAddress.Loopback, false, 5180, false)],
            AllowedHosts = ["localhost", "127.0.0.1", "[::1]"],
        };
    }

    internal static async Task<TestServer> StartAsync(
        IChatClient? model = null,
        Func<ServerOptions, ServerOptions>? configure = null,
        Action<IServiceCollection>? services = null,
        string? dataRoot = null,
        bool hasFakeTokens = true,
        int bufferSize = 1024 * 1024)
    {
        TestTempDirectory? root = dataRoot is null ? new TestTempDirectory() : null;
        try
        {
            ServerOptions options = OptionsFor(dataRoot ?? root!.GetPath("data"));
            options = configure?.Invoke(options) ?? options;
            var clock = new TestClock();
            var log = new LineLog();
            InMemoryHttpServer server = await InMemoryHttpServer.StartAsync(
                memory => AgentServerApplication.Build(options, collection =>
                {
                    _ = collection.AddSingleton<TimeProvider>(clock).AddSingleton<ILoggerFactory>(log);
                    if (hasFakeTokens)
                    {
                        _ = collection.AddSingleton<ITokenAuthentication>(new NamedTokens());
                    }

                    if (model is not null)
                    {
                        _ = collection.AddSingleton<IServerChatClientFactory>(new FixedModel(model));
                    }

                    services?.Invoke(collection);
                    memory(collection);
                }),
                bufferSize);
            return new TestServer(server, root, options, clock, log);
        }
        catch
        {
            root?.Dispose();
            throw;
        }
    }

    public async ValueTask DisposeAsync()
    {
        await Http.DisposeAsync();
        _ownRoot?.Dispose();
    }

    /// <summary>Makes a request. The token is that of Ann unless another is given; an empty one sends none.</summary>
    internal static HttpRequestMessage Request(HttpMethod method, string path, HttpContent? content = null, string token = Ann)
    {
        var request = new HttpRequestMessage(method, path) { Content = content };
        if (token.Length > 0)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return request;
    }

    internal static StringContent Json(string json)
    {
        return new StringContent(json, Encoding.UTF8, "application/json");
    }

    internal static ByteArrayContent File(byte[] bytes, string name, string mediaType = "application/octet-stream")
    {
        var content = new ByteArrayContent(bytes);
        content.Headers.ContentType = new MediaTypeHeaderValue(mediaType);
        content.Headers.ContentDisposition = new ContentDispositionHeaderValue("attachment") { FileNameStar = name };
        return content;
    }

    internal async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, HttpContent? content = null, string token = Ann)
    {
        using HttpRequestMessage request = Request(method, path, content, token);
        return await Client.SendAsync(request);
    }

    /// <summary>Sends a request whose answer must have the status, and reads its JSON.</summary>
    internal async Task<JsonElement> CallAsync(HttpMethod method, string path, string? json = null, HttpStatusCode expected = HttpStatusCode.OK, string token = Ann)
    {
        using HttpResponseMessage response = await SendAsync(method, path, json is null ? null : Json(json), token);
        return await ReadAsync(response, expected);
    }

    internal static async Task<JsonElement> ReadAsync(HttpResponseMessage response, HttpStatusCode expected)
    {
        string text = await response.Content.ReadAsStringAsync();
        Assert.AreEqual(expected, response.StatusCode, text);
        return text.Length == 0 ? default : JsonElement.Parse(text);
    }

    /// <summary>Checks a problem document and gives it.</summary>
    internal static async Task<JsonElement> ProblemAsync(HttpResponseMessage response, HttpStatusCode expected, string? code = null)
    {
        JsonElement problem = await ReadAsync(response, expected);
        Assert.AreEqual("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.AreEqual((int)expected, problem.GetProperty("status").GetInt32());
        Assert.IsFalse(string.IsNullOrEmpty(problem.GetProperty("type").GetString()));
        Assert.IsFalse(string.IsNullOrEmpty(problem.GetProperty("title").GetString()));
        Assert.AreEqual(code, problem.TryGetProperty("code", out JsonElement value) ? value.GetString() : null);
        return problem;
    }

    internal async Task<string> CreateWorkspaceAsync(string title = "Plan", string token = Ann)
    {
        JsonElement created = await CallAsync(HttpMethod.Post, "/api/v1/workspaces", new JsonObject { ["title"] = title }.ToJsonString(), HttpStatusCode.Created, token);
        return created.GetProperty("id").GetString()!;
    }

    internal async Task<long> VersionAsync(string workspace, string token = Ann)
    {
        return (await StateAsync(workspace, token)).GetProperty("workspace").GetProperty("version").GetInt64();
    }

    internal Task<JsonElement> StateAsync(string workspace, string token = Ann)
    {
        return CallAsync(HttpMethod.Get, "/api/v1/workspaces/" + workspace + "/state", token: token);
    }

    /// <summary>Applies operations to the present version of a deck.</summary>
    internal async Task<JsonElement> ApplyAsync(string workspace, params string[] operations)
    {
        long version = await VersionAsync(workspace);
        return await CallAsync(HttpMethod.Post, "/api/v1/workspaces/" + workspace + "/operations", Envelope(version, operations));
    }

    internal static string Envelope(long version, params string[] operations)
    {
        return "{\"ifMatchVersion\":" + version.ToString(System.Globalization.CultureInfo.InvariantCulture) + ",\"ops\":[" + string.Join(',', operations) + "]}";
    }

    /// <summary>Adds a slide and gives its ID.</summary>
    internal async Task<string> AddSlideAsync(string workspace, string title = "One")
    {
        _ = await ApplyAsync(workspace, "{\"op\":\"addSlide\",\"layout\":{\"type\":\"titleOnly\"},\"placeholders\":{\"title\":\"" + title + "\"}}");
        JsonElement slides = (await StateAsync(workspace)).GetProperty("slides");
        return slides[slides.GetArrayLength() - 1].GetProperty("ref").GetString()!["slide:".Length..];
    }

    internal async Task<string> CreateThreadAsync(string workspace, string token = Ann)
    {
        JsonElement thread = await CallAsync(HttpMethod.Post, "/api/v1/workspaces/" + workspace + "/threads", expected: HttpStatusCode.Created, token: token);
        return thread.GetProperty("id").GetString()!;
    }

    internal static StringContent RunInput(string thread, string text = "Go on.", string run = "run-1", string message = "message-1", string? workspace = null)
    {
        return Json(new JsonObject
        {
            ["threadId"] = thread,
            ["runId"] = run,
            ["state"] = new JsonObject(),
            ["messages"] = new JsonArray(new JsonObject { ["id"] = message, ["role"] = "user", ["content"] = text }),
            ["tools"] = new JsonArray(),
            ["context"] = new JsonArray(),
            ["forwardedProps"] = workspace is null ? new JsonObject() : new JsonObject { ["powersharp"] = new JsonObject { ["workspaceId"] = workspace } },
        }.ToJsonString());
    }

    /// <summary>Starts a run and gives the answer as soon as its headers are there.</summary>
    internal async Task<HttpResponseMessage> StartRunAsync(string thread, string token = Ann, string run = "run-1", CancellationToken cancellationToken = default)
    {
        using HttpRequestMessage request = Request(HttpMethod.Post, "/agui", RunInput(thread, run: run, message: "message-of-" + run), token);
        return await Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
    }

    /// <summary>Takes the names of people as their tokens.</summary>
    internal sealed class NamedTokens : ITokenAuthentication
    {
        internal ConcurrentDictionary<string, ServerIdentity> People { get; } = new(StringComparer.Ordinal)
        {
            [Ann] = new ServerIdentity(new Principal("ann"), [], null),
            [Bob] = new ServerIdentity(new Principal("bob"), [], null),
        };

        public ValueTask<ServerIdentity?> AuthenticateAsync(string token, CancellationToken cancellationToken)
        {
            return ValueTask.FromResult(People.GetValueOrDefault(token));
        }
    }

    internal sealed class FixedModel(IChatClient client) : IServerChatClientFactory
    {
        public string DisplayName => "Test model";

        public IChatClient CreateClient(RunContext run)
        {
            return client;
        }
    }
}

/// <summary>Keeps every line that is logged, with the exceptions, from the level that the server asks for.</summary>
internal sealed class LineLog : ILoggerFactory
{
    internal ConcurrentQueue<string> Lines { get; } = new();

    public void AddProvider(ILoggerProvider provider)
    {
    }

    public ILogger CreateLogger(string categoryName)
    {
        return new Logger(this, categoryName);
    }

    public void Dispose()
    {
    }

    private sealed class Logger(LineLog owner, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull
        {
            return null;
        }

        public bool IsEnabled(LogLevel logLevel)
        {
            return true;
        }

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            // What the filters of the server leave out: the web server's own messages below a warning.
            if (logLevel >= LogLevel.Warning || category.StartsWith("PowerSharp", StringComparison.Ordinal))
            {
                owner.Lines.Enqueue(category + " " + logLevel + ": " + formatter(state, exception) + (exception is null ? string.Empty : "\n" + exception));
            }
        }
    }
}
