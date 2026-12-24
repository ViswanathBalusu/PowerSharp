// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Concurrent;
using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using PowerSharp.Agents.TestKit;
using PowerSharp.Ai.TestKit;
using PowerSharp.Testing;

namespace PowerSharp.Agents.A2A.Tests;

/// <summary>Both bindings: their addresses, media types, headers, limits and errors.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-250")]
[Requirement("FR-AGT-257")]
[Requirement("FR-AGT-258")]
[Requirement("FR-AGT-264")]
[Requirement("IR-AGT-004")]
public sealed class BindingTests
{
    [TestMethod]
    [DataRow(Way.Http)]
    [DataRow(Way.Rpc)]
    public async Task Message_ThroughEachBinding_IsAnsweredByTheAgent(Way way)
    {
        await using A2ATest test = await A2ATest.CreateAsync(new ChatScript().Respond("Grüße, 日本語."));
        JsonElement task = await test.SendAsync(test.Message("Hello"), way);
        Assert.AreEqual(TaskStates.Completed, A2ATest.StateOf(task));
        Assert.AreEqual("Grüße, 日本語.", A2ATest.TextOf(task));
        Assert.AreEqual("ROLE_AGENT", task.GetProperty("status").GetProperty("message").GetProperty("role").GetString());
        Assert.AreEqual("2026-01-01T00:00:00.000Z", task.GetProperty("status").GetProperty("timestamp").GetString());
        JsonElement asked = Assert.ContainsSingle(task.GetProperty("history").EnumerateArray());
        Assert.AreEqual("client-message-1", asked.GetProperty("messageId").GetString());
        Assert.AreEqual("ROLE_USER", asked.GetProperty("role").GetString());
        Assert.AreEqual(test.Workspace, task.GetProperty("metadata").GetProperty("powersharp").GetProperty("workspaceId").GetString());
        Assert.IsTrue(JsonElement.DeepEquals(task, await test.GetAsync(A2ATest.IdOf(task), way)));
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("0.3")]
    [DataRow("1.1")]
    [DataRow("1.0.1")]
    [DataRow("1.0, 0.3")]
    public async Task OtherVersion_IsRefused_AndTheErrorNamesTheRightOne(string? version)
    {
        await using A2ATest test = await A2ATest.CreateAsync(new ChatScript());
        foreach (Way way in Enum.GetValues<Way>())
        {
            using HttpResponseMessage response = await test.RequestAsync(way, "SendMessage", test.Message("Hello"), version: version);
            (string message, JsonElement[] details) = await A2ATest.ReadErrorAsync(way, response, A2AError.VersionNotSupported);
            Assert.Contains("1.0", message);
            Assert.AreEqual("1.0", details[0].GetProperty("metadata").GetProperty("supportedVersions").GetString());
        }

        Assert.IsEmpty(test.Host.GetRuns(A2ATest.Ann));
    }

    [TestMethod]
    public async Task Version_MayBeInTheQuery()
    {
        await using A2ATest test = await A2ATest.CreateAsync(new ChatScript());
        using HttpResponseMessage response = await test.RequestAsync(new HttpRequestMessage(HttpMethod.Get, "/a2a/tasks?A2A-Version=1.0"), A2ATest.Ann);
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
    }

    [TestMethod]
    [DataRow("A2A-Extensions")]
    [DataRow("X-A2A-Extensions")]
    public async Task UnknownExtension_IsIgnored(string header)
    {
        await using A2ATest test = await A2ATest.CreateAsync(new ChatScript());
        var request = new HttpRequestMessage(HttpMethod.Get, "/a2a/tasks") { Headers = { { "A2A-Version", "1.0" }, { header, "https://example.com/ext/v1, https://example.com/other" } } };
        using HttpResponseMessage response = await test.RequestAsync(request, A2ATest.Ann);
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        Assert.IsFalse(response.Headers.Contains("A2A-Extensions"), "Nothing is active.");
    }

    [TestMethod]
    public void Extensions_AreReadFromBothHeaders()
    {
        var headers = new Microsoft.AspNetCore.Http.HeaderDictionary { ["A2A-Extensions"] = (string[])["urn:a, urn:x", "urn:b"], ["X-A2A-Extensions"] = "urn:a,,urn:c " };
        CollectionAssert.AreEqual((string[])["urn:a", "urn:b", "urn:c"], A2AHeaders.ReadExtensions(headers, ["urn:c", "urn:b", "urn:a", "urn:d"]).ToArray());
        Assert.IsEmpty(A2AHeaders.ReadExtensions(headers, []));
    }

    [TestMethod]
    public async Task Nobody_Gets401_WhateverTheRequestIs()
    {
        await using A2ATest test = await A2ATest.CreateAsync(new ChatScript());
        (HttpMethod Method, string Path)[] endpoints =
        [
            (HttpMethod.Post, ""), (HttpMethod.Post, "/message:send"), (HttpMethod.Post, "/message:stream"), (HttpMethod.Get, "/tasks"), (HttpMethod.Get, "/tasks/r_1"),
            (HttpMethod.Post, "/tasks/r_1:cancel"), (HttpMethod.Get, "/tasks/r_1:subscribe"), (HttpMethod.Post, "/tasks/r_1:subscribe"), (HttpMethod.Get, "/tasks/r_1/pushNotificationConfigs"),
            (HttpMethod.Post, "/tasks/r_1/pushNotificationConfigs"), (HttpMethod.Get, "/tasks/r_1/pushNotificationConfigs/c"), (HttpMethod.Delete, "/tasks/r_1/pushNotificationConfigs/c"),
            (HttpMethod.Get, "/extendedAgentCard"),
        ];
        foreach ((HttpMethod method, string path) in endpoints)
        {
            // Neither the version nor the body is looked at before.
            var request = new HttpRequestMessage(method, A2ATest.BasePath + path) { Content = method == HttpMethod.Post ? A2ATest.Json("{", "text/plain") : null };
            using HttpResponseMessage response = await test.RequestAsync(request, null);
            _ = await A2ATest.ReadErrorAsync(Way.Http, response, A2AError.Unauthenticated);
        }

        Assert.HasCount(endpoints.Length + 1, ((IEndpointRouteBuilder)test.Server.Application).DataSources.SelectMany(source => source.Endpoints), "Every address is in the list, and the card is the other one.");
    }

    [TestMethod]
    public async Task Policy_OfTheApplication_IsOnEveryEndpoint_ButNotOnTheCard()
    {
        await using var kit = new AgentTestHost(new ChatScript());
        await using InMemoryHttpServer server = await InMemoryHttpServer.StartAsync(application =>
            application.MapPowerSharpA2A("/x/y/", kit.Host, A2ATest.Options).WithMetadata("policy"));
        foreach (Microsoft.AspNetCore.Http.Endpoint endpoint in ((IEndpointRouteBuilder)server.Application).DataSources.SelectMany(source => source.Endpoints))
        {
            string pattern = ((RouteEndpoint)endpoint).RoutePattern.RawText!;
            bool isCard = pattern == "/.well-known/agent-card.json";
            Assert.AreEqual(!isCard, endpoint.Metadata.GetMetadata<string>() == "policy", pattern);
            Assert.AreEqual(isCard, endpoint.Metadata.GetMetadata<Microsoft.AspNetCore.Authorization.IAllowAnonymous>() is not null, pattern);
            Assert.IsTrue(isCard || pattern.StartsWith("/x/y", StringComparison.Ordinal), pattern);
        }
    }

    [TestMethod]
    [DataRow("a2a")]
    [DataRow("/")]
    [DataRow("")]
    [DataRow("/a2a/{tenant}")]
    public async Task Path_ThatCannotBeInACard_IsRefused(string path)
    {
        await using var kit = new AgentTestHost(new ChatScript());
        await using InMemoryHttpServer server = await InMemoryHttpServer.StartAsync(application =>
            Assert.ThrowsExactly<ArgumentException>(() => application.MapPowerSharpA2A(path, kit.Host, A2ATest.Options)));
    }

    [TestMethod]
    public async Task Body_OfAnotherType_IsRefused()
    {
        await using A2ATest test = await A2ATest.CreateAsync(new ChatScript());
        string body = test.Message("Hello").ToJsonString();
        foreach ((Way way, string path, string type) in ((Way, string, string)[])
            [(Way.Http, "/message:send", "text/plain"), (Way.Http, "/message:send", ""), (Way.Rpc, "", "text/plain"), (Way.Rpc, "", "application/a2a+json")])
        {
            var request = new HttpRequestMessage(HttpMethod.Post, A2ATest.BasePath + path) { Content = A2ATest.Json(body, type), Headers = { { "A2A-Version", "1.0" } } };
            using HttpResponseMessage response = await test.RequestAsync(request, A2ATest.Ann);
            Assert.AreEqual(HttpStatusCode.UnsupportedMediaType, response.StatusCode);
            _ = await A2ATest.ReadErrorAsync(way, response, A2AError.UnsupportedBody);
        }

        Assert.IsEmpty(test.Host.GetRuns(A2ATest.Ann));
    }

    [TestMethod]
    public async Task Body_BeyondTheLimits_IsRefused()
    {
        await using A2ATest test = await A2ATest.CreateAsync(new ChatScript(), options => options with { Limits = AgentHostLimits.Default with { MaxRequestBytes = 2_000, MaxJsonDepth = 12 } });
        string large = test.Message(new string('x', 3_000)).ToJsonString();
        string deep = "{\"message\":" + string.Concat(Enumerable.Repeat("[", 20)) + string.Concat(Enumerable.Repeat("]", 20)) + "}";
        string twice = """{"message":{},"message":{}}""";
        foreach (Way way in Enum.GetValues<Way>())
        {
            await CheckAsync(large, A2AError.TooLarge, HttpStatusCode.RequestEntityTooLarge);
            await CheckAsync(deep, A2AError.TooLarge, HttpStatusCode.RequestEntityTooLarge);
            await CheckAsync(twice, A2AError.ParseError, HttpStatusCode.OK);
            await CheckAsync("{", A2AError.ParseError, HttpStatusCode.OK);

            async Task CheckAsync(string text, A2AError error, HttpStatusCode rpcStatus)
            {
                string body = way == Way.Http ? text : "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"SendMessage\",\"params\":" + text + "}";
                var request = new HttpRequestMessage(HttpMethod.Post, A2ATest.BasePath + (way == Way.Http ? "/message:send" : "")) { Content = A2ATest.Json(body, "application/json") };
                request.Headers.Add("A2A-Version", "1.0");
                using HttpResponseMessage response = await test.RequestAsync(request, A2ATest.Ann);
                if (way == Way.Rpc)
                {
                    Assert.AreEqual(rpcStatus, response.StatusCode);
                }

                _ = await A2ATest.ReadErrorAsync(way, response, error);
            }
        }
    }

    [TestMethod]
    [DataRow("[]", -32600)]
    [DataRow("1", -32600)]
    [DataRow("""{"jsonrpc":"2.0","method":"ListTasks","params":{}}""", -32600)]
    [DataRow("""{"jsonrpc":"2.0","id":{},"method":"ListTasks","params":{}}""", -32600)]
    [DataRow("""{"jsonrpc":"1.0","id":7,"method":"ListTasks","params":{}}""", -32600)]
    [DataRow("""{"id":7,"method":"ListTasks","params":{}}""", -32600)]
    [DataRow("""{"jsonrpc":"2.0","id":7,"params":{}}""", -32600)]
    [DataRow("""{"jsonrpc":"2.0","id":7,"method":"tasks/get","params":{}}""", -32601)]
    [DataRow("""{"jsonrpc":"2.0","id":7,"method":"GetTask","params":[]}""", -32602)]
    [DataRow("""{"jsonrpc":"2.0","id":7,"method":"GetTask"}""", -32602)]
    public async Task Call_ThatIsNone_HasItsStandardCode(string body, int code)
    {
        await using A2ATest test = await A2ATest.CreateAsync(new ChatScript());
        var request = new HttpRequestMessage(HttpMethod.Post, A2ATest.BasePath) { Content = A2ATest.Json(body, "application/json"), Headers = { { "A2A-Version", "1.0" } } };
        using HttpResponseMessage response = await test.RequestAsync(request, A2ATest.Ann);
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        var answer = JsonElement.Parse(await response.Content.ReadAsStringAsync());
        Assert.AreEqual(code, answer.GetProperty("error").GetProperty("code").GetInt32());
        Assert.AreEqual(body.Contains("\"id\":7", StringComparison.Ordinal) ? "7" : "null", answer.GetProperty("id").GetRawText());
    }

    [TestMethod]
    [DataRow("""{}""", "message")]
    [DataRow("""{"message":{"role":"ROLE_USER","parts":[{"text":"a"}]}}""", "message.messageId")]
    [DataRow("""{"message":{"messageId":"m","parts":[{"text":"a"}]}}""", "message.role")]
    [DataRow("""{"message":{"messageId":"m","role":"ROLE_AGENT","parts":[{"text":"a"}]}}""", "message.role")]
    [DataRow("""{"message":{"messageId":"m","role":"ROLE_USER"}}""", "message.parts")]
    [DataRow("""{"message":{"messageId":"m","role":"ROLE_USER","parts":[]}}""", "message.parts")]
    [DataRow("""{"message":{"messageId":"m","role":"ROLE_USER","parts":[{}]}}""", "message.parts[0]")]
    [DataRow("""{"message":{"messageId":"m","role":"ROLE_USER","parts":[{"text":"a"},{"text":"b","url":"c"}]}}""", "message.parts[1]")]
    [DataRow("""{"message":{"messageId":"m","role":"ROLE_USER","parts":[{"text":5}]}}""", "message.parts[0].text")]
    [DataRow("""{"message":{"messageId":"m","role":"ROLE_USER","parts":[{"text":"  "}]}}""", "message.parts")]
    [DataRow("""{"message":{"messageId":"m","role":"ROLE_USER","parts":[{"text":"a"}],"contextId":"unknown"}}""", "message.contextId")]
    [DataRow("""{"message":{"messageId":"m","role":"ROLE_USER","parts":[{"text":"a"}],"metadata":{"powersharp":{"workspaceId":7}}}}""", "message.metadata.powersharp.workspaceId")]
    [DataRow("""{"message":{"messageId":"m","role":"ROLE_USER","parts":[{"text":"a"}]},"configuration":{"historyLength":-1}}""", "configuration.historyLength")]
    [DataRow("""{"message":{"messageId":"m","role":"ROLE_USER","parts":[{"text":"a"}]},"configuration":{"acceptedOutputModes":[1]}}""", "configuration.acceptedOutputModes")]
    public async Task Message_ThatIsWrong_IsRefused_AndTheErrorNamesTheMember(string request, string field)
    {
        await using A2ATest test = await A2ATest.CreateAsync(new ChatScript());
        foreach (Way way in Enum.GetValues<Way>())
        {
            (_, JsonElement[] details) = await test.FailAsync(way, "SendMessage", JsonNode.Parse(request)!.AsObject(), A2AError.InvalidParams);
            Assert.AreEqual(field, A2ATest.FieldOf(details));
        }

        Assert.HasCount(1, await test.Host.Workspaces.ListAsync(A2ATest.Ann), "Nothing is left of a request that was refused.");
    }

    [TestMethod]
    [Requirement("SR-AGT-030")]
    [DataRow(false)]
    [DataRow(true)]
    public async Task Defect_TellsNothingOfItsCause(bool logContent)
    {
        const string Secret = "key-123456 in /srv/decks";
        foreach (Way way in Enum.GetValues<Way>())
        {
            var log = new LineLog();
            var accessor = new BrokenAccessor(Secret);
            await using A2ATest test = await A2ATest.CreateAsync(
                new ChatScript(), options => options with { LogContent = logContent }, A2ATest.Options with { PrincipalAccessor = accessor }, services => services.AddSingleton<ILoggerFactory>(log));
            using HttpResponseMessage response = await test.RequestAsync(way, "ListTasks", []);
            string text = await response.Content.ReadAsStringAsync();
            Assert.DoesNotContain("123456", text);
            Assert.DoesNotContain(nameof(InvalidOperationException), text);
            _ = await A2ATest.ReadErrorAsync(way, response, A2AError.Internal);
            string line = Assert.ContainsSingle(log.Lines);
            Assert.Contains("PSA3809", line);
            Assert.AreEqual(logContent, line.Contains(Secret, StringComparison.Ordinal), line);
        }
    }

    [TestMethod]
    public async Task HostThatHasStopped_Is503()
    {
        await using A2ATest test = await A2ATest.CreateAsync(new ChatScript());
        await test.Host.DisposeAsync();
        foreach (Way way in Enum.GetValues<Way>())
        {
            using HttpResponseMessage response = await test.RequestAsync(way, "SendMessage", test.Message("Hello"));
            Assert.AreEqual(HttpStatusCode.ServiceUnavailable, response.StatusCode);
            _ = await A2ATest.ReadErrorAsync(way, response, A2AError.Unavailable);
        }
    }

    [TestMethod]
    public void Options_ThatCannotWork_AreRefused()
    {
        A2AOptions options = A2ATest.Options;
        options.Validate();
        A2AOptions[] wrong =
        [
            options with { ArtifactUrl = null! },
            options with { PrincipalAccessor = null! },
            options with { PublicUrl = new Uri("/a2a", UriKind.Relative) },
            options with { PublicUrl = new Uri("ftp://example.com/a2a") },
            options with { PublicUrl = new Uri("https://example.com/a2a?key=1") },
            options with { Name = " " },
            options with { Description = "" },
            options with { SecuritySchemes = new Dictionary<string, A2ASecurityScheme>() },
            options with { MaxInlineArtifactBytes = -1 },
            options with { TextUpdatesPerSecond = 0 },
            options with { TextUpdatesPerSecond = 61 },
            options with { HeartbeatInterval = TimeSpan.Zero },
            options with { HeartbeatInterval = TimeSpan.FromSeconds(16) },
        ];
        foreach (A2AOptions item in wrong)
        {
            _ = Assert.ThrowsExactly<ArgumentException>(item.Validate);
        }
    }

    private sealed class BrokenAccessor(string message) : IPrincipalAccessor
    {
        public Principal? GetPrincipal(System.Security.Claims.ClaimsPrincipal? user)
        {
            throw new InvalidOperationException(message);
        }
    }

    private sealed class LineLog : ILoggerFactory, ILogger
    {
        private readonly ConcurrentQueue<string> _lines = new();

        internal IReadOnlyCollection<string> Lines => _lines;

        public ILogger CreateLogger(string categoryName)
        {
            return this;
        }

        public void AddProvider(ILoggerProvider provider)
        {
        }

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull
        {
            return null;
        }

        public bool IsEnabled(LogLevel logLevel)
        {
            return logLevel >= LogLevel.Error;
        }

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            _lines.Enqueue(formatter(state, exception) + exception);
        }

        public void Dispose()
        {
        }
    }
}
