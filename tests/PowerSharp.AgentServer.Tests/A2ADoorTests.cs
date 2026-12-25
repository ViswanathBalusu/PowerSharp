// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PowerSharp.Agents;
using PowerSharp.AgentServer.Auth;
using PowerSharp.AgentServer.Http;
using PowerSharp.AgentServer.Tests.Auth;
using PowerSharp.Ai.TestKit;
using PowerSharp.Testing;

namespace PowerSharp.AgentServer.Tests;

/// <summary>The A2A door in the server: who may use it, what the card says and what it counts. The tests of PowerSharp.Agents.A2A have the protocol.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-264")]
[Requirement("TR-AGT-006")]
public sealed class A2ADoorTests
{
    private const string Card = "/.well-known/agent-card.json";
    private const string Export = """{"format":"markdown","output":{"target":"deck.md"}}""";

    private static readonly string[] s_scopes = ["slides:read", "slides:write", "slides:export"];

    [TestMethod]
    public async Task Door_IsOffByDefault_AndOnByConfiguration()
    {
        Assert.IsFalse(ServerOptionsReader.Read(new ConfigurationBuilder().Build()).HasA2A);
        Assert.IsTrue(ServerOptionsReader.Read(new ConfigurationBuilder().AddInMemoryCollection([KeyValuePair.Create("Doors:A2A", (string?)"true")]).Build()).HasA2A);
        await using TestServer off = await TestServer.StartAsync();
        foreach ((HttpMethod method, string path) in ((HttpMethod, string)[])[(HttpMethod.Get, Card), (HttpMethod.Post, "/a2a"), (HttpMethod.Post, "/a2a/message:send"), (HttpMethod.Get, "/a2a/tasks")])
        {
            using HttpResponseMessage answer = await off.SendAsync(method, path, method == HttpMethod.Post ? TestServer.Json("{}") : null);
            _ = await TestServer.ProblemAsync(answer, HttpStatusCode.NotFound);
        }

        Assert.IsFalse((await off.CallAsync(HttpMethod.Get, "/api/v1/config")).GetProperty("doors").GetProperty("a2A").GetBoolean());
        await using TestServer on = await StartAsync(new ChatScript());
        Assert.IsTrue((await on.CallAsync(HttpMethod.Get, "/api/v1/config")).GetProperty("doors").GetProperty("a2A").GetBoolean());
        _ = await on.CallAsync(HttpMethod.Get, Card, token: string.Empty);
    }

    [TestMethod]
    public async Task EveryEndpoint_ButTheCard_NeedsAToken()
    {
        await using TestServer server = await StartAsync(new ChatScript());
        KeyValuePair<string, EndpointRules>[] endpoints = [.. EndpointCases.Of(server).Where(item => item.Key.Contains(" /a2a", StringComparison.Ordinal) || item.Key.EndsWith(Card, StringComparison.Ordinal))];
        Assert.HasCount(14, endpoints);
        foreach ((string endpoint, EndpointRules rules) in endpoints)
        {
            string[] parts = endpoint.Split(' ');
            bool isCard = parts[1] == Card;
            Assert.AreEqual(isCard, rules.IsPublic, endpoint);
            using HttpResponseMessage answer = await server.SendAsync(new HttpMethod(parts[0]), parts[1].Replace("{id}", "r_1", StringComparison.Ordinal), token: string.Empty);
            Assert.AreEqual(isCard ? HttpStatusCode.OK : HttpStatusCode.Unauthorized, answer.StatusCode, endpoint);
            Assert.AreEqual(!isCard, answer.Headers.WwwAuthenticate.Count > 0, endpoint);
            Assert.AreEqual(parts[0] == "GET" ? AccessGroups.Read : AccessGroups.Read | AccessGroups.Write | AccessGroups.Export, rules.Access, endpoint);
        }
    }

    [TestMethod]
    public async Task Card_SaysHowToSignInHere()
    {
        await using TestServer loopback = await StartAsync(new ChatScript());
        JsonElement card = await loopback.CallAsync(HttpMethod.Get, Card, token: string.Empty);
        Assert.AreEqual("http://localhost/a2a", card.GetProperty("supportedInterfaces")[0].GetProperty("url").GetString());
        Assert.AreEqual("Bearer", card.GetProperty("securitySchemes").GetProperty("bearer").GetProperty("httpAuthSecurityScheme").GetProperty("scheme").GetString());
        Assert.AreEqual("""[{"schemes":{"bearer":{"list":[]}}}]""", card.GetProperty("securityRequirements").GetRawText());

        using var issuer = new TestIssuer();
        await using TestServer server = await issuer.StartAsync(options => options with { HasA2A = true });
        card = await server.CallAsync(HttpMethod.Get, Card, token: string.Empty);
        Assert.IsTrue(card.GetProperty("supportedInterfaces").EnumerateArray().All(item => item.GetProperty("url").GetString() == "https://slides.example.com/a2a"));
        JsonElement scheme = card.GetProperty("securitySchemes").GetProperty("bearer").GetProperty("httpAuthSecurityScheme");
        Assert.AreEqual("JWT", scheme.GetProperty("bearerFormat").GetString());
        Assert.Contains("https://login.example.com", scheme.GetProperty("description").GetString()!);
        Assert.AreEqual("""[{"schemes":{"bearer":{"list":["slides:read","slides:write","slides:export"]}}}]""", card.GetProperty("securityRequirements").GetRawText());
    }

    [TestMethod]
    [DataRow("GET", "/a2a/tasks", "slides:read")]
    [DataRow("POST", "/a2a/message:send", "slides:write")]
    [DataRow("POST", "/a2a/message:stream", "slides:export")]
    [DataRow("POST", "/a2a/tasks/r_1:cancel", "slides:write")]
    [DataRow("POST", "/a2a", "slides:export")]
    [Requirement("FR-AGT-354")]
    public async Task Endpoint_NeedsItsScope(string method, string path, string scope)
    {
        using var issuer = new TestIssuer();
        await using TestServer server = await issuer.StartAsync(options => options with { HasA2A = true });
        string rest = string.Join(' ', s_scopes.Where(item => item != scope));
        using HttpResponseMessage without = await server.SendAsync(new HttpMethod(method), path, token: issuer.Token(server.Clock.GetUtcNow(), scope: rest));
        Assert.AreEqual(HttpStatusCode.Forbidden, without.StatusCode);
        using HttpResponseMessage with = await server.SendAsync(new HttpMethod(method), path, token: issuer.Token(server.Clock.GetUtcNow()));
        Assert.IsFalse(with.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized, with.StatusCode.ToString());
    }

    [TestMethod]
    [Requirement("FR-AGT-260")]
    public async Task Artifact_IsAtTheAddressThatTheTaskNames_ForItsOwner()
    {
        await using TestServer server = await StartAsync(new ChatScript()
            .Turn(turn => turn.RespondWithFunctionCall(
                "export_presentation", JsonElement.Parse(Export).EnumerateObject().ToDictionary(member => member.Name, member => (object?)member.Value.Clone(), StringComparer.Ordinal), "call-1"))
            .Respond("Here it is."));
        string workspace = await server.CreateWorkspaceAsync();
        _ = await server.AddSlideAsync(workspace, "From the deck");
        JsonElement asked = await SendAsync(server, Message(new JsonObject { ["text"] = "Export it." }, workspace));
        JsonElement question = asked.GetProperty("status").GetProperty("message").GetProperty("parts")[1].GetProperty("data");
        JsonObject reply = Message(
            new JsonObject
            {
                ["mediaType"] = "application/vnd.powersharp.interaction-response+json",
                ["data"] = new JsonObject { ["interactionId"] = question.GetProperty("id").GetString(), ["status"] = "resolved", ["payload"] = new JsonObject { ["approved"] = true } },
            });
        reply["message"]!["taskId"] = asked.GetProperty("id").GetString();
        JsonElement done = await SendAsync(server, reply);
        Assert.AreEqual("TASK_STATE_COMPLETED", done.GetProperty("status").GetProperty("state").GetString(), done.GetRawText());
        byte[] inline = done.GetProperty("artifacts")[0].GetProperty("parts")[0].GetProperty("raw").GetBytesFromBase64();

        JsonElement task = await server.CallAsync(HttpMethod.Get, "/a2a/tasks/" + done.GetProperty("id").GetString() + "?A2A-Version=1.0");
        var url = new Uri(task.GetProperty("artifacts")[0].GetProperty("parts")[0].GetProperty("url").GetString()!);
        Assert.AreEqual("http://localhost", url.GetLeftPart(UriPartial.Authority));
        using HttpResponseMessage file = await server.SendAsync(HttpMethod.Get, url.PathAndQuery);
        Assert.AreEqual(HttpStatusCode.OK, file.StatusCode);
        CollectionAssert.AreEqual(inline, await file.Content.ReadAsByteArrayAsync());
        using HttpResponseMessage nobody = await server.SendAsync(HttpMethod.Get, url.PathAndQuery, token: string.Empty);
        Assert.AreEqual(HttpStatusCode.Unauthorized, nobody.StatusCode);
        using HttpResponseMessage bob = await server.SendAsync(HttpMethod.Get, url.PathAndQuery, token: TestServer.Bob);
        Assert.AreEqual(HttpStatusCode.NotFound, bob.StatusCode);
    }

    [TestMethod]
    [Requirement("FR-AGT-358")]
    public async Task Runs_CountUntilTheyEnd_AlsoWhenNobodyWaits()
    {
        ScriptedChatClient model = new ChatScript().Turn(turn => turn.WaitForCancellation()).Turn(turn => turn.WaitForCancellation()).Respond("Done.").CreateClient();
        await using TestServer server = await TestServer.StartAsync(model, static options => options with { HasA2A = true });
        RunLimiter limiter = server.Http.Services.GetRequiredService<RunLimiter>();
        JsonElement first = await SendAsync(server, Message(new JsonObject { ["text"] = "One" }, isAwaited: false));
        _ = await SendAsync(server, Message(new JsonObject { ["text"] = "Two" }, isAwaited: false));
        Assert.AreEqual(2, limiter.Runs);
        await TestWait.UntilAsync(() => model.Requests.Count == 2);
        using (HttpResponseMessage third = await PostAsync(server, Message(new JsonObject { ["text"] = "Three" })))
        {
            Assert.AreEqual(HttpStatusCode.TooManyRequests, third.StatusCode);
            Assert.AreEqual(5, third.Headers.RetryAfter?.Delta?.TotalSeconds);
        }

        string id = first.GetProperty("id").GetString()!;
        _ = await server.CallAsync(HttpMethod.Post, "/a2a/tasks/" + id + ":cancel?A2A-Version=1.0");
        await TestWait.UntilAsync(() => limiter.Runs == 1);
        Assert.AreEqual("TASK_STATE_COMPLETED", (await SendAsync(server, Message(new JsonObject { ["text"] = "Four" }))).GetProperty("status").GetProperty("state").GetString());
    }

    [TestMethod]
    [Requirement("FR-AGT-364")]
    public async Task Stop_LetsATaskEndAndTellsWhoWaits_AndTakesNoOther()
    {
        ScriptedChatClient model = new ChatScript().Turn(turn => turn.WaitForCancellation()).CreateClient();
        await using TestServer server = await TestServer.StartAsync(model, static options => options with { HasA2A = true });
        RunLimiter limiter = server.Http.Services.GetRequiredService<RunLimiter>();
        Task<JsonElement> waiting = SendAsync(server, Message(new JsonObject { ["text"] = "One" }));
        await TestWait.UntilAsync(() => model.Requests.Count == 1);
        JsonElement task = (await server.CallAsync(HttpMethod.Get, "/a2a/tasks?A2A-Version=1.0")).GetProperty("tasks")[0];
        Task stop = server.Application.StopAsync();
        await TestWait.UntilAsync(() => limiter.IsStopping);
        using (HttpResponseMessage late = await PostAsync(server, Message(new JsonObject { ["text"] = "Two" })))
        {
            Assert.AreEqual(HttpStatusCode.ServiceUnavailable, late.StatusCode);
        }

        // The server may have stopped before this call is answered. The one that waits for the task has its answer in any case.
        Assert.IsFalse(stop.IsCompleted);
        using HttpResponseMessage cancel = await server.SendAsync(HttpMethod.Post, "/a2a/tasks/" + task.GetProperty("id").GetString() + ":cancel?A2A-Version=1.0");
        Assert.AreEqual("TASK_STATE_CANCELED", (await waiting).GetProperty("status").GetProperty("state").GetString());
        await stop.WaitAsync(TimeSpan.FromSeconds(60));
    }

    [TestMethod]
    [Requirement("FR-AGT-353")]
    [Requirement("FR-AGT-256")]
    public async Task Token_ThatEnds_EndsTheTask_AndTheClientLearnsWhy()
    {
        var tokens = new TestServer.NamedTokens();
        ScriptedChatClient model = new ChatScript().Turn(turn => turn.WaitForCancellation()).Turn(turn => turn.WaitForCancellation()).Turn(turn => turn.WaitForCancellation()).CreateClient();
        await using TestServer server = await StartAsync(model, tokens);
        RunLimiter limiter = server.Http.Services.GetRequiredService<RunLimiter>();

        // One that follows a stream.
        GiveShortToken(server, tokens);
        using (HttpResponseMessage response = await StreamAsync(server, "short"))
        {
            Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
            Task<string> stream = response.Content.ReadAsStringAsync();
            await TestWait.UntilAsync(() => model.Requests.Count == 1);
            server.Clock.Advance(TimeSpan.FromSeconds(59));
            Assert.AreEqual(1, limiter.Runs);
            server.Clock.Advance(TimeSpan.FromSeconds(1));
            string text = await stream;
            Assert.Contains("TASK_STATE_FAILED", text);
            Assert.Contains("PSA4108", text);
            Assert.Contains("sign-in", text);
        }

        // One that waits for the answer.
        GiveShortToken(server, tokens);
        Task<HttpResponseMessage> waiting = PostAsync(server, Message(new JsonObject { ["text"] = "Two" }), "short");
        await TestWait.UntilAsync(() => model.Requests.Count == 2);
        server.Clock.Advance(TimeSpan.FromSeconds(60));
        using (HttpResponseMessage answer = await waiting)
        {
            AssertSignedOut((await TestServer.ReadAsync(answer, HttpStatusCode.OK)).GetProperty("task"));
        }

        // And one that has gone, and asks with a new token.
        GiveShortToken(server, tokens);
        string id;
        using (HttpResponseMessage begun = await PostAsync(server, Message(new JsonObject { ["text"] = "Three" }, isAwaited: false), "short"))
        {
            id = (await TestServer.ReadAsync(begun, HttpStatusCode.OK)).GetProperty("task").GetProperty("id").GetString()!;
        }

        await TestWait.UntilAsync(() => model.Requests.Count == 3);
        server.Clock.Advance(TimeSpan.FromSeconds(60));
        await TestWait.UntilAsync(() => limiter.Runs == 0);
        AssertSignedOut(await server.CallAsync(HttpMethod.Get, "/a2a/tasks/" + id + "?A2A-Version=1.0"));
    }

    [TestMethod]
    [Requirement("FR-AGT-353")]
    [Requirement("FR-AGT-256")]
    public async Task LaterToken_LetsTheTaskGoOn_AndTheStreamOfTheOldOneEnds()
    {
        var tokens = new TestServer.NamedTokens();
        ScriptedChatClient model = new ChatScript().Turn(turn => turn.WaitForCancellation()).Turn(turn => turn.WaitForCancellation()).CreateClient();
        await using TestServer server = await StartAsync(model, tokens);
        GiveShortToken(server, tokens);
        using HttpResponseMessage old = await StreamAsync(server, "short");
        using var reader = new StreamReader(await old.Content.ReadAsStreamAsync());
        string id = JsonElement.Parse((await reader.ReadLineAsync())!["data:".Length..]).GetProperty("task").GetProperty("id").GetString()!;
        Task<string> rest = reader.ReadToEndAsync();
        await TestWait.UntilAsync(() => model.Requests.Count == 1);

        using HttpRequestMessage subscribe = TestServer.Request(HttpMethod.Get, "/a2a/tasks/" + id + ":subscribe");
        subscribe.Headers.Add("A2A-Version", "1.0");
        using HttpResponseMessage follower = await server.Client.SendAsync(subscribe, HttpCompletionOption.ResponseHeadersRead);
        Assert.AreEqual(HttpStatusCode.OK, follower.StatusCode);
        server.Clock.Advance(TimeSpan.FromSeconds(60));
        server.Clock.Advance(TimeSpan.FromSeconds(2));
        Assert.DoesNotContain("TASK_STATE_FAILED", await rest);
        JsonElement task = await server.CallAsync(HttpMethod.Get, "/a2a/tasks/" + id + "?A2A-Version=1.0");
        Assert.AreEqual("TASK_STATE_WORKING", task.GetProperty("status").GetProperty("state").GetString());
        _ = await server.CallAsync(HttpMethod.Post, "/a2a/tasks/" + id + ":cancel?A2A-Version=1.0");
        RunLimiter limiter = server.Http.Services.GetRequiredService<RunLimiter>();
        await TestWait.UntilAsync(() => limiter.Runs == 0);

        // Who waits for the answer to a message with the old token gets none, and is told to come back.
        GiveShortToken(server, tokens);
        Task<HttpResponseMessage> waiting = PostAsync(server, Message(new JsonObject { ["text"] = "Two" }), "short");
        await TestWait.UntilAsync(() => model.Requests.Count == 2);
        string second = (await server.CallAsync(HttpMethod.Get, "/a2a/tasks?A2A-Version=1.0&status=TASK_STATE_WORKING")).GetProperty("tasks")[0].GetProperty("id").GetString()!;
        server.Host.ExtendRun(new Principal("ann"), second, null);
        server.Clock.Advance(TimeSpan.FromSeconds(62));
        using HttpResponseMessage ended = await waiting;
        Assert.AreEqual(HttpStatusCode.Unauthorized, ended.StatusCode);
        Assert.Contains("invalid_token", ended.Headers.WwwAuthenticate.ToString());
        Assert.AreEqual(1, limiter.Runs);
        _ = await server.CallAsync(HttpMethod.Post, "/a2a/tasks/" + second + ":cancel?A2A-Version=1.0");
    }

    [TestMethod]
    [Requirement("FR-AGT-354")]
    public async Task TokenThatOnlyReads_LetsNoTaskGoOn()
    {
        using var issuer = new TestIssuer();
        ScriptedChatClient model = new ChatScript().Turn(turn => turn.WaitForCancellation()).CreateClient();
        await using TestServer server = await issuer.StartAsync(options => options with { HasA2A = true }, model);
        DateTimeOffset start = server.Clock.GetUtcNow();
        string whole = issuer.Token(start, change: claims => claims["exp"] = start.ToUnixTimeSeconds() + 120);
        string id;
        using (HttpResponseMessage begun = await PostAsync(server, Message(new JsonObject { ["text"] = "One" }, isAwaited: false), whole))
        {
            id = (await TestServer.ReadAsync(begun, HttpStatusCode.OK)).GetProperty("task").GetProperty("id").GetString()!;
        }

        await TestWait.UntilAsync(() => model.Requests.Count == 1);
        using HttpRequestMessage subscribe = TestServer.Request(HttpMethod.Get, "/a2a/tasks/" + id + ":subscribe", token: issuer.Token(start.AddHours(1), scope: "slides:read"));
        subscribe.Headers.Add("A2A-Version", "1.0");
        using HttpResponseMessage follower = await server.Client.SendAsync(subscribe, HttpCompletionOption.ResponseHeadersRead);
        Assert.AreEqual(HttpStatusCode.OK, follower.StatusCode);

        // More than the difference between clocks that the check of a token allows, and less than the budget of a run.
        server.Clock.Advance(TimeSpan.FromMinutes(8));
        Assert.Contains("sign-in", await follower.Content.ReadAsStringAsync());
    }

    [TestMethod]
    public async Task Server_WithoutAModel_MakesATaskThatFailed()
    {
        await using TestServer server = await TestServer.StartAsync(configure: static options => options with { HasA2A = true });
        JsonElement task = await SendAsync(server, Message(new JsonObject { ["text"] = "Hello" }));
        Assert.AreEqual("TASK_STATE_FAILED", task.GetProperty("status").GetProperty("state").GetString());
        Assert.Contains("PSA4109", task.GetRawText());
    }

    [TestMethod]
    public async Task Query_TakesTheNamesOfTheProtocolOnly()
    {
        await using TestServer server = await StartAsync(new ChatScript());
        _ = await server.CallAsync(HttpMethod.Get, "/a2a/tasks?A2A-Version=1.0&pageSize=5&status=TASK_STATE_FAILED&includeArtifacts=true");
        using HttpResponseMessage tenant = await server.SendAsync(HttpMethod.Get, "/a2a/tasks?A2A-Version=1.0&tenant=x");
        Assert.AreEqual("application/a2a+json", tenant.Content.Headers.ContentType?.MediaType, "The door says what is wrong with it.");
        using HttpResponseMessage token = await server.SendAsync(HttpMethod.Get, "/a2a/tasks?A2A-Version=1.0&access_token=x");
        _ = await TestServer.ProblemAsync(token, HttpStatusCode.BadRequest);
    }

    private static Task<TestServer> StartAsync(ChatScript script)
    {
        return TestServer.StartAsync(script.CreateClient(), static options => options with { HasA2A = true });
    }

    private static Task<TestServer> StartAsync(ScriptedChatClient model, TestServer.NamedTokens tokens)
    {
        return TestServer.StartAsync(model, static options => options with { HasA2A = true }, services => services.AddSingleton<ITokenAuthentication>(tokens));
    }

    // Another token of Ann, which ends in a minute.
    private static void GiveShortToken(TestServer server, TestServer.NamedTokens tokens)
    {
        tokens.People["short"] = new ServerIdentity(new Principal("ann"), [], server.Clock.GetUtcNow().AddMinutes(1));
    }

    private static async Task<HttpResponseMessage> StreamAsync(TestServer server, string token)
    {
        using HttpRequestMessage request = TestServer.Request(HttpMethod.Post, "/a2a/message:stream", TestServer.Json(Message(new JsonObject { ["text"] = "One" }).ToJsonString()), token);
        request.Headers.Add("A2A-Version", "1.0");
        return await server.Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
    }

    private static void AssertSignedOut(JsonElement task)
    {
        Assert.AreEqual("TASK_STATE_FAILED", task.GetProperty("status").GetProperty("state").GetString(), task.GetRawText());
        Assert.Contains("PSA4108", task.GetRawText());
        Assert.Contains("sign-in", task.GetRawText());
    }

    private static JsonObject Message(JsonObject part, string? workspace = null, bool isAwaited = true)
    {
        var message = new JsonObject { ["messageId"] = Guid.NewGuid().ToString("N"), ["role"] = "ROLE_USER", ["parts"] = new JsonArray(part) };
        if (workspace is not null)
        {
            message["metadata"] = new JsonObject { ["powersharp"] = new JsonObject { ["workspaceId"] = workspace } };
        }

        return new JsonObject { ["message"] = message, ["configuration"] = new JsonObject { ["returnImmediately"] = !isAwaited } };
    }

    private static async Task<HttpResponseMessage> PostAsync(TestServer server, JsonObject request, string token = TestServer.Ann)
    {
        using HttpRequestMessage message = TestServer.Request(HttpMethod.Post, "/a2a/message:send", TestServer.Json(request.ToJsonString()), token);
        message.Headers.Add("A2A-Version", "1.0");
        return await server.Client.SendAsync(message);
    }

    private static async Task<JsonElement> SendAsync(TestServer server, JsonObject request)
    {
        using HttpResponseMessage response = await PostAsync(server, request);
        return (await TestServer.ReadAsync(response, HttpStatusCode.OK)).GetProperty("task");
    }
}
