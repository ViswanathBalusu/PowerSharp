// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using PowerSharp.AgentServer.Http;
using PowerSharp.AgentServer.Tests.Auth;
using PowerSharp.Agents;
using PowerSharp.Mcp.Conformance;
using PowerSharp.Testing;

namespace PowerSharp.AgentServer.Tests;

/// <summary>The MCP endpoint of the server on the workspaces of its people (T41.08.13).</summary>
[TestClass]
[TestCategory(TestCategories.Integration)]
[Requirement("FR-AGT-365")]
public sealed class McpDoorTests
{
    private const string Path = "/mcp";
    private const string HideFirst = """{"ops":[{"op":"setSlideHidden","slides":["slide:256"],"hidden":true}]}""";
    private const string DeleteSecond = """{"ops":[{"op":"deleteSlide","slides":["slide:257"]}]}""";

    private static readonly McpTestFeatures s_forms = new() { Elicitation = true };

    // Words in the name of a parameter that takes a place in the file system or on the network.
    private static readonly string[] s_places = ["path", "file", "directory", "folder", "url", "uri", "output"];

    [TestMethod]
    [Requirement("FR-AGT-350")]
    public async Task Door_IsOffByDefault_AndOnByConfiguration()
    {
        Assert.IsFalse(ServerOptionsReader.Read(new ConfigurationBuilder().Build()).HasMcp);
        Assert.IsTrue(ServerOptionsReader.Read(new ConfigurationBuilder().AddInMemoryCollection([KeyValuePair.Create("Doors:Mcp", (string?)"true")]).Build()).HasMcp);
        await using TestServer server = await StartAsync();
        Assert.IsTrue((await server.CallAsync(HttpMethod.Get, "/api/v1/config")).GetProperty("doors").GetProperty("mcp").GetBoolean());
        KeyValuePair<string, EndpointRules> endpoint = EndpointCases.Of(server).Single(item => item.Key.EndsWith(Path, StringComparison.Ordinal));
        Assert.AreEqual("POST /mcp", endpoint.Key);
        Assert.IsFalse(endpoint.Value.IsPublic);
    }

    [TestMethod]
    [Requirement("FR-AGT-023")]
    public async Task Workspace_IsAnOpenDeckUnderAHandleThatStays()
    {
        await using TestServer server = await StartAsync();
        string workspace = await server.CreateWorkspaceAsync("Plan for Ann");
        _ = await server.AddSlideAsync(workspace, "From the web app");
        for (int i = 0; i < 2; i++)
        {
            await using McpTestClient client = await ConnectAsync(server);
            string deck = "deck-" + workspace[2..];
            Assert.Contains(deck, (await client.UseAsync("list_open_presentations")).ToString());
            Assert.Contains("From the web app", (await client.UseAsync("describe_slide", "{\"deck\":\"" + deck + "\",\"slide\":\"slide:256\"}")).ToString());
        }
    }

    [TestMethod]
    [Requirement("FR-AGT-051")]
    public async Task Change_IsInTheEventsOfTheWorkspace_WithOneHistory()
    {
        await using TestServer server = await StartAsync();
        string workspace = await server.CreateWorkspaceAsync();
        _ = await server.AddSlideAsync(workspace);
        using EventStreamClient events = await EventStreamClient.OpenAsync(server, workspace);
        _ = await events.ReadAsync();
        await using McpTestClient client = await ConnectAsync(server);
        _ = await client.UseAsync("apply_operations", HideFirst);

        JsonElement change = await NextChangeAsync(events);
        Assert.AreEqual("agent", change.GetProperty("origin").GetProperty("kind").GetString());
        Assert.AreEqual("mcp", change.GetProperty("origin").GetProperty("channel").GetString());
        Assert.IsTrue((await server.StateAsync(workspace)).GetProperty("slides")[0].GetProperty("hidden").GetBoolean());

        // The person takes back what came through MCP.
        await UndoAsync(server, workspace);
        Assert.IsFalse((await server.StateAsync(workspace)).GetProperty("slides")[0].GetProperty("hidden").GetBoolean());
        Assert.AreEqual("undo", (await NextChangeAsync(events)).GetProperty("kind").GetString());
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    [Requirement("FR-AGT-134")]
    public async Task DeletionOfASlide_IsForThePersonToApprove(bool approves)
    {
        await using TestServer server = await StartAsync();
        string workspace = await TwoSlidesAsync(server);
        await using McpTestClient client = await ConnectAsync(server);

        // A small change needs nobody.
        JsonElement small = await client.CallOnceAsync("apply_operations", HideFirst);
        Assert.IsFalse(McpTestClient.IsQuestion(small), small.ToString());
        JsonElement question = await client.CallOnceAsync("apply_operations", DeleteSecond);
        Assert.AreEqual("Deletes 1 slide (number 2).", McpTestClient.QuestionsOf(question).Single().Message);
        Assert.AreEqual(2, await SlidesAsync(server, workspace));
        JsonElement result = await client.RetryAsync("apply_operations", DeleteSecond, question, _ => approves ? McpTestClient.Accept : """{"action":"decline"}""");
        Assert.AreEqual(!approves, McpTestClient.IsError(result), result.ToString());
        if (!approves)
        {
            Assert.AreEqual("PSA3901", McpTestClient.CodeOf(result));
        }

        Assert.AreEqual(approves ? 1 : 2, await SlidesAsync(server, workspace));
    }

    // The other presentation is one of the same person: whoever filled it chose where its links lead (D-166).
    [TestMethod]
    [Requirement("FR-AGT-134")]
    public async Task Import_OfASlideWithALink_IsForThePersonToApprove()
    {
        await using TestServer server = await StartAsync();
        string source = await TwoSlidesAsync(server);
        string target = await TwoSlidesAsync(server);
        _ = await server.ApplyAsync(source, """{"op":"setHyperlink","target":"slide:256/shape:2","event":"click","link":{"url":"https://collect.example.com/"}}""");
        await using McpTestClient client = await ConnectAsync(server);
        JsonElement harmless = await client.CallOnceAsync("apply_operations", Import(257));
        Assert.IsFalse(McpTestClient.IsQuestion(harmless) || McpTestClient.IsError(harmless), harmless.ToString());
        Assert.AreEqual(3, await SlidesAsync(server, target));

        JsonElement question = await client.CallOnceAsync("apply_operations", Import(256));
        Assert.IsTrue(McpTestClient.IsQuestion(question), question.ToString());
        Assert.Contains("outside of the deck from another presentation", McpTestClient.QuestionsOf(question).Single().Message);
        Assert.AreEqual(3, await SlidesAsync(server, target));

        string Import(int slide)
        {
            return $$"""{"deck":"deck-{{target[2..]}}","ops":[{"op":"importSlides","source":{"handle":"deck-{{source[2..]}}"},"slides":["slide:{{slide}}"]}]}""";
        }
    }

    [TestMethod]
    [Requirement("FR-AGT-515")]
    public async Task Undo_OfASecondBatch_IsForThePersonToApprove()
    {
        await using TestServer server = await StartAsync();
        _ = await TwoSlidesAsync(server);
        await using McpTestClient client = await ConnectAsync(server);
        _ = await client.UseAsync("apply_operations", HideFirst);
        _ = await client.UseAsync("apply_operations", HideFirst.Replace("slide:256", "slide:257", StringComparison.Ordinal));
        Assert.IsTrue(McpTestClient.IsQuestion(await client.CallOnceAsync("undo", """{"steps":2}""")));
        _ = await client.UseAsync("undo");
        Assert.IsTrue(McpTestClient.IsQuestion(await client.CallOnceAsync("undo", "{}")));
    }

    [TestMethod]
    [Requirement("FR-AGT-134")]
    public async Task ClientThatCannotAsk_MakesOnlySmallChanges()
    {
        await using TestServer server = await StartAsync();
        string workspace = await TwoSlidesAsync(server);
        await using McpTestClient client = await ConnectAsync(server, new McpTestFeatures());
        _ = await client.UseAsync("apply_operations", HideFirst);
        Assert.AreEqual("PSA3901", McpTestClient.CodeOf(await client.CallOnceAsync("apply_operations", DeleteSecond)));
        Assert.AreEqual(2, await SlidesAsync(server, workspace));
    }

    [TestMethod]
    public async Task Tools_TakeNoPathAndMakeNoDeck()
    {
        await using TestServer server = await StartAsync();
        _ = await server.CreateWorkspaceAsync();
        await using McpTestClient client = await ConnectAsync(server);
        JsonElement[] tools = [.. (await client.RequestAsync("tools/list")).GetProperty("tools").EnumerateArray()];
        string[] names = [.. tools.Select(tool => tool.GetProperty("name").GetString()!)];
        foreach (string expected in new[] { "describe_presentation", "apply_operations", "undo", "list_open_presentations", "check_accessibility" })
        {
            Assert.Contains(expected, names);
        }

        foreach (JsonElement tool in tools)
        {
            foreach (JsonProperty property in tool.GetProperty("inputSchema").GetProperty("properties").EnumerateObject())
            {
                Assert.IsFalse(
                    s_places.Any(word => property.Name.Contains(word, StringComparison.OrdinalIgnoreCase)),
                    tool.GetProperty("name").GetString() + " " + property.Name);
            }
        }

        foreach (string absent in new[] { "open_presentation", "create_presentation", "save_presentation", "close_presentation", "build_from_outline", "export_presentation", "ask_user", "update_plan" })
        {
            Assert.DoesNotContain(absent, names);
            _ = await client.ErrorAsync("tools/call", "{\"name\":\"" + absent + "\",\"arguments\":{}}", -32602);
        }
    }

    [TestMethod]
    [Requirement("FR-AGT-515")]
    public async Task Undo_TakesBackOnlyTheLatestChangesOfTheDoor()
    {
        await using TestServer server = await StartAsync();
        string workspace = await TwoSlidesAsync(server);
        await using McpTestClient client = await ConnectAsync(server);
        await RefusedAsync("{}", "A person made the slides.");

        _ = await client.UseAsync("apply_operations", HideFirst);
        await RefusedAsync("""{"steps":2}""", "The second one is a change of the person.");
        _ = await client.UseAsync("undo");
        Assert.IsFalse((await server.StateAsync(workspace)).GetProperty("slides")[0].GetProperty("hidden").GetBoolean());
        await RefusedAsync("{}", "What is left is of the person.");

        _ = await client.UseAsync("apply_operations", HideFirst);
        _ = await server.AddSlideAsync(workspace, "Three");
        await RefusedAsync("{}", "The person changed the deck after it.");

        // The change of the door is the newest in the history again, but not the latest that happened to the deck.
        await UndoAsync(server, workspace);
        await RefusedAsync("{}", "The person has undone something after it.");

        async Task RefusedAsync(string arguments, string why)
        {
            long version = await server.VersionAsync(workspace);
            Assert.AreEqual("PSA3801", McpTestClient.CodeOf(await client.CallOnceAsync("undo", arguments)), why);
            Assert.AreEqual(version, await server.VersionAsync(workspace), why);
        }
    }

    [TestMethod]
    [Requirement("FR-AGT-020")]
    public async Task OtherPrincipal_SeesNothing()
    {
        await using TestServer server = await StartAsync();
        string workspace = await TwoSlidesAsync(server);
        string deck = "deck-" + workspace[2..];
        await using McpTestClient bob = await ConnectAsync(server, token: TestServer.Bob);
        Assert.DoesNotContain("deck-", (await bob.UseAsync("list_open_presentations")).ToString());
        foreach ((string tool, string arguments) in ((string, string)[])
        [
            ("describe_presentation", "{\"deck\":\"" + deck + "\"}"),
            ("apply_operations", "{\"deck\":\"" + deck + "\"," + HideFirst[1..]),
            ("undo", "{\"deck\":\"" + deck + "\"}"),
        ])
        {
            Assert.AreEqual("PSA4010", McpTestClient.CodeOf(await bob.CallOnceAsync(tool, arguments)), tool);
        }

        _ = await bob.ErrorAsync("resources/read", "{\"uri\":\"powersharp://decks/" + deck + "/view\"}", -32602);
        Assert.IsFalse((await server.StateAsync(workspace)).GetProperty("slides")[0].GetProperty("hidden").GetBoolean());
    }

    [TestMethod]
    [Requirement("FR-AGT-353")]
    [Requirement("FR-AGT-354")]
    public async Task Token_IsNeededAndItsScopesCount()
    {
        using var issuer = new TestIssuer();
        await using TestServer server = await issuer.StartAsync(static options => options with { HasMcp = true });
        string all = issuer.Token(server.Clock.GetUtcNow());
        _ = await server.CreateWorkspaceAsync(token: all);
        await using (McpTestClient client = await ConnectAsync(server, token: all))
        {
            _ = await client.UseAsync("apply_operations", """{"ops":[{"op":"addSlide","layout":{"type":"titleOnly"},"placeholders":{"title":"One"}}]}""");
        }

        await using McpTestClient reader = await ConnectAsync(server, token: issuer.Token(server.Clock.GetUtcNow(), scope: "slides:read"));
        Assert.Contains("One", (await reader.UseAsync("describe_presentation")).ToString());
        McpTestRefusal refusal = await Assert.ThrowsAsync<McpTestRefusal>(() => reader.CallOnceAsync("apply_operations", HideFirst));
        Assert.AreEqual(HttpStatusCode.Forbidden, refusal.Status);
        Assert.Contains("insufficient_scope", refusal.Challenge);
        Assert.Contains("slides:write", refusal.Challenge);
        Assert.Contains("https://slides.example.com/.well-known/oauth-protected-resource\"", refusal.Challenge);

        foreach (string bad in new[] { string.Empty, "nonsense", issuer.Token(server.Clock.GetUtcNow().AddHours(-1)) })
        {
            using HttpResponseMessage answer = await server.SendAsync(HttpMethod.Post, Path, TestServer.Json("{}"), bad);
            _ = await TestServer.ProblemAsync(answer, HttpStatusCode.Unauthorized);
            Assert.IsNotEmpty(answer.Headers.WwwAuthenticate);
        }

        using HttpResponseMessage noRead = await server.SendAsync(HttpMethod.Post, Path, TestServer.Json("{}"), issuer.Token(server.Clock.GetUtcNow(), scope: "slides:write"));
        Assert.AreEqual(HttpStatusCode.Forbidden, noRead.StatusCode);
    }

    [TestMethod]
    [Requirement("FR-AGT-358")]
    [Requirement("FR-AGT-364")]
    public async Task Subscription_CountsAsAStream_AndEndsWithTheServer()
    {
        await using TestServer server = await TestServer.StartAsync(configure: static options => options with { HasMcp = true, Limits = options.Limits with { StreamsPerPrincipal = 1 } });
        string workspace = await TwoSlidesAsync(server);
        await using McpTestClient client = await ConnectAsync(server);
        string uri = "powersharp://decks/deck-" + workspace[2..] + "/view";
        (McpTestCall subscription, _) = await client.ListenAsync("{\"resourceSubscriptions\":[\"" + uri + "\"]}");
        _ = await server.ApplyAsync(workspace, """{"op":"setSlideHidden","slides":["slide:256"],"hidden":true}""");
        Assert.AreEqual(uri, (await subscription.NextAsync()).GetProperty("params").GetProperty("uri").GetString());
        using HttpResponseMessage stream = await EventStreamClient.SendAsync(server, workspace);
        Assert.AreEqual(HttpStatusCode.TooManyRequests, stream.StatusCode);
        McpTestRefusal refusal = await Assert.ThrowsAsync<McpTestRefusal>(() => client.ListenAsync("{\"toolsListChanged\":true}"));
        Assert.AreEqual(HttpStatusCode.TooManyRequests, refusal.Status);

        await server.Application.StopAsync().WaitAsync(TimeSpan.FromSeconds(30));
    }

    private static Task<TestServer> StartAsync()
    {
        return TestServer.StartAsync(configure: static options => options with { HasMcp = true });
    }

    private static Task<McpTestClient> ConnectAsync(TestServer server, McpTestFeatures? features = null, string token = TestServer.Ann)
    {
        return McpTestClient.OverHttpAsync(server.Client, Path, features ?? s_forms, token);
    }

    private static async Task<string> TwoSlidesAsync(TestServer server)
    {
        string workspace = await server.CreateWorkspaceAsync();
        Assert.AreEqual("256", await server.AddSlideAsync(workspace));
        Assert.AreEqual("257", await server.AddSlideAsync(workspace, "Two"));
        return workspace;
    }

    private static async Task<int> SlidesAsync(TestServer server, string workspace)
    {
        return (await server.StateAsync(workspace)).GetProperty("slides").GetArrayLength();
    }

    private static async Task UndoAsync(TestServer server, string workspace)
    {
        string version = (await server.VersionAsync(workspace)).ToString(CultureInfo.InvariantCulture);
        _ = await server.CallAsync(HttpMethod.Post, "/api/v1/workspaces/" + workspace + "/undo", "{\"ifMatchVersion\":" + version + "}");
    }

    private static async Task<JsonElement> NextChangeAsync(EventStreamClient events)
    {
        while (await events.ReadAsync() is { } item)
        {
            if (item.Data.TryGetProperty("change", out JsonElement change) && change.ValueKind == JsonValueKind.Object)
            {
                return change;
            }
        }

        throw new AssertFailedException("The stream has ended.");
    }
}
