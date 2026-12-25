// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using PowerSharp.Agents;
using PowerSharp.AgentServer.Auth;
using PowerSharp.Ai.TestKit;
using PowerSharp.Testing;

namespace PowerSharp.AgentServer.Tests;

/// <summary>The AG-UI door in the server, when the token of a run ends (decision D-149). The tests of PowerSharp.Agents.AgUi have the protocol.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-353")]
[Requirement("FR-AGT-256")]
public sealed class AgUiDoorTests
{
    [TestMethod]
    public async Task Token_ThatEnds_EndsTheRunAndItsStream_AndTheClientLearnsWhy()
    {
        var tokens = new TestServer.NamedTokens();
        ScriptedChatClient model = new ChatScript().Turn(turn => turn.WaitForCancellation()).Respond("Done.").CreateClient();
        await using TestServer server = await StartAsync(model, tokens);
        string workspace = await server.CreateWorkspaceAsync();
        string thread = await server.CreateThreadAsync(workspace);
        GiveShortToken(server, tokens);
        using (HttpResponseMessage response = await server.StartRunAsync(thread, "short"))
        {
            Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
            Task<string> stream = response.Content.ReadAsStringAsync();
            await TestWait.UntilAsync(() => model.Requests.Count == 1);
            server.Clock.Advance(TimeSpan.FromSeconds(59));
            Assert.AreEqual("running", await RunStateAsync(server, workspace));
            server.Clock.Advance(TimeSpan.FromSeconds(1));
            JsonElement last = LastEventOf(await stream);
            Assert.AreEqual("RUN_ERROR", last.GetProperty("type").GetString());
            Assert.AreEqual("PSA4108", last.GetProperty("code").GetString());
            Assert.Contains("sign-in", last.GetProperty("message").GetString()!);
            Assert.Contains("Sign in again", last.GetRawText());
        }

        Assert.AreEqual("failed", await RunStateAsync(server, workspace));

        // With a new token the conversation goes on.
        GiveShortToken(server, tokens);
        using HttpResponseMessage next = await server.StartRunAsync(thread, "short", "run-2");
        Assert.AreEqual("RUN_FINISHED", LastEventOf(await next.Content.ReadAsStringAsync()).GetProperty("type").GetString());
    }

    [TestMethod]
    public async Task Token_ThatEndsWhileAPersonDecides_ChangesNothing_AndTheAnswerBringsItsOwn()
    {
        var tokens = new TestServer.NamedTokens();
        var delete = new FunctionCallContent(
            "call-1",
            "apply_operations",
            JsonElement.Parse("""{"ops":[{"op":"deleteSlide","slides":["slide:256"]}]}""").EnumerateObject().ToDictionary(member => member.Name, member => (object?)member.Value.Clone(), StringComparer.Ordinal));
        ScriptedChatClient model = new ChatScript().Turn(turn => turn.RespondWithFunctionCalls(delete)).Turn(turn => turn.WaitForCancellation()).CreateClient();
        await using TestServer server = await StartAsync(model, tokens);
        string workspace = await server.CreateWorkspaceAsync();
        _ = await server.AddSlideAsync(workspace);
        string thread = await server.CreateThreadAsync(workspace);
        GiveShortToken(server, tokens);
        using (HttpResponseMessage response = await server.StartRunAsync(thread, "short"))
        {
            Assert.AreEqual("RUN_FINISHED", LastEventOf(await response.Content.ReadAsStringAsync()).GetProperty("type").GetString());
        }

        server.Clock.Advance(TimeSpan.FromMinutes(2));
        Assert.AreEqual("waiting", await RunStateAsync(server, workspace));
        string question = (await server.StateAsync(workspace)).GetProperty("interactions")[0].GetProperty("id").GetString()!;
        GiveShortToken(server, tokens);
        var answer = new JsonObject
        {
            ["threadId"] = thread,
            ["runId"] = "run-2",
            ["state"] = new JsonObject(),
            ["messages"] = new JsonArray(),
            ["tools"] = new JsonArray(),
            ["context"] = new JsonArray(),
            ["forwardedProps"] = new JsonObject(),
            ["resume"] = new JsonArray(new JsonObject { ["interruptId"] = question, ["status"] = "resolved", ["payload"] = new JsonObject { ["approved"] = true } }),
        };
        using HttpRequestMessage request = TestServer.Request(HttpMethod.Post, "/agui", TestServer.Json(answer.ToJsonString()), "short");
        using HttpResponseMessage resumed = await server.Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
        Task<string> stream = resumed.Content.ReadAsStringAsync();
        await TestWait.UntilAsync(() => model.Requests.Count == 2);
        server.Clock.Advance(TimeSpan.FromSeconds(60));
        Assert.AreEqual("PSA4108", LastEventOf(await stream).GetProperty("code").GetString());
        Assert.AreEqual(0, (await server.StateAsync(workspace)).GetProperty("slides").GetArrayLength(), "What was approved stays done.");
    }

    private static Task<TestServer> StartAsync(ScriptedChatClient model, TestServer.NamedTokens tokens)
    {
        return TestServer.StartAsync(model, services: services => services.AddSingleton<ITokenAuthentication>(tokens));
    }

    // Another token of Ann, which ends in a minute.
    private static void GiveShortToken(TestServer server, TestServer.NamedTokens tokens)
    {
        tokens.People["short"] = new ServerIdentity(new Principal("ann"), [], server.Clock.GetUtcNow().AddMinutes(1));
    }

    private static async Task<string?> RunStateAsync(TestServer server, string workspace)
    {
        return (await server.StateAsync(workspace)).GetProperty("run").GetProperty("state").GetString();
    }

    private static JsonElement LastEventOf(string stream)
    {
        return JsonElement.Parse(stream.Split('\n').Last(line => line.StartsWith("data:", StringComparison.Ordinal))["data:".Length..]);
    }
}
