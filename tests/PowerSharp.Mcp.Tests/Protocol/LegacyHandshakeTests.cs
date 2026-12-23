// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.Ai;
using PowerSharp.Testing;

namespace PowerSharp.Mcp.Tests.Protocol;

/// <summary>Replays the messages that a client of revision 2025-11-25 sends, as its specification has them.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIS-126")]
public sealed class LegacyHandshakeTests
{
    private const string Initialized = """{"jsonrpc":"2.0","method":"notifications/initialized"}""";

    [TestMethod]
    [DataRow("2025-11-25", true)]
    [DataRow("2025-06-18", true)]
    [DataRow("2025-03-26", false)]
    public async Task Initialize_OlderRevision_IsServedWithThatRevision(string version, bool hasLinks)
    {
        await using var client = new TestClient(new PowerSharpMcpServer()) { IsLegacy = true };
        JsonElement hello = await InitializeAsync(client, version);
        Assert.AreEqual(version, hello.GetProperty("protocolVersion").GetString());
        Assert.AreEqual("powersharp", hello.GetProperty("serverInfo").GetProperty("name").GetString());
        Assert.Contains("open_presentation", hello.GetProperty("instructions").GetString()!);

        Assert.AreEqual(JsonValueKind.Object, (await client.RequestAsync("ping")).ValueKind);
        JsonElement tools = await client.RequestAsync("tools/list");
        Assert.IsFalse(tools.TryGetProperty("resultType", out _), "Older revisions have no result type.");
        Assert.IsGreaterThan(15, tools.GetProperty("tools").GetArrayLength());

        _ = await client.BuildAsync();
        JsonElement image = await client.CallAsync("render_slide", """{"slide":"slide#1","maxLongEdge":200}""");
        Assert.AreEqual(hasLinks, image.GetProperty("content").EnumerateArray().Any(static item => item.GetProperty("type").ValueEquals("resource_link")));
    }

    [TestMethod]
    public async Task Resources_LegacyClient_SubscribesAndHearsOfChanges()
    {
        await using var client = new TestClient(new PowerSharpMcpServer()) { IsLegacy = true };
        _ = await InitializeAsync(client, "2025-11-25");
        string deck = await client.BuildAsync();
        _ = await client.NotificationAsync("notifications/resources/list_changed");

        string uri = "powersharp://decks/" + deck + "/view";
        _ = await client.RequestAsync("resources/subscribe", "\"uri\":\"" + uri + "\"");
        _ = await client.UseAsync("apply_operations", """{"ops":[{"op":"deleteSlide","slides":["slide#2"]}]}""");
        JsonElement update = await client.NotificationAsync("notifications/resources/updated");
        Assert.AreEqual(uri, update.GetProperty("params").GetProperty("uri").GetString());
        Assert.IsFalse(update.GetProperty("params").TryGetProperty("_meta", out _), "Older revisions have no subscription IDs.");

        _ = await client.RequestAsync("resources/unsubscribe", "\"uri\":\"" + uri + "\"");
        _ = await client.NotificationsSoFarAsync();
        _ = await client.UseAsync("undo");
        Assert.IsEmpty(await client.NotificationsSoFarAsync());

        // Revisions before 2026-07-28 have a code of their own for a resource that does not exist.
        _ = await client.ErrorAsync("resources/read", "\"uri\":\"powersharp://schemas/none\"", -32002);
        _ = await client.ErrorAsync("resources/subscribe", "\"uri\":\"powersharp://decks/deck-00000000000000000000000000000000/view\"", -32002);
    }

    [TestMethod]
    public async Task Approval_LegacyClient_AsksTheHandlerOfTheHost()
    {
        var approval = new RefusingApproval();
        await using var client = new TestClient(new PowerSharpMcpServer(new PowerSharpMcpServerOptions { Tools = new ToolsetOptions { Approval = approval } })) { IsLegacy = true };
        _ = await InitializeAsync(client, "2025-11-25");
        _ = await client.BuildAsync();
        _ = await client.FailAsync("apply_operations", """{"ops":[{"op":"deleteSlide","slides":["slide#2"]}]}""", "PSA3901");
        Assert.AreEqual(1, approval.Count);
    }

    [TestMethod]
    public async Task Initialize_LegacyClientsSwitchedOff_NamesTheSupportedVersions()
    {
        await using var client = TestClient.Create(new PowerSharpMcpServerOptions { AcceptLegacyClients = false });
        await client.WriteAsync("""{"jsonrpc":"2.0","id":900,"method":"initialize","params":{"protocolVersion":"2025-11-25","capabilities":{},"clientInfo":{"name":"old","version":"1"}}}""");
        JsonElement error = (await client.ResponseAsync(900)).GetProperty("error");
        Assert.AreEqual(-32022, error.GetProperty("code").GetInt32());
        CollectionAssert.AreEqual((string?[])["2026-07-28"], error.GetProperty("data").GetProperty("supported").EnumerateArray().Select(static item => item.GetString()).ToArray());

        // The failed handshake opens nothing.
        await client.WriteAsync(Initialized);
        await client.WriteAsync("""{"jsonrpc":"2.0","id":901,"method":"tools/list"}""");
        Assert.AreEqual(-32602, (await client.ResponseAsync(901)).GetProperty("error").GetProperty("code").GetInt32());
        _ = await client.RequestAsync("tools/list");
    }

    private static async Task<JsonElement> InitializeAsync(TestClient client, string version)
    {
        JsonElement hello = await client.RequestAsync("initialize", "\"protocolVersion\":\"" + version + "\",\"capabilities\":{},\"clientInfo\":{\"name\":\"old\",\"version\":\"1\"}");
        await client.WriteAsync(Initialized);
        return hello;
    }

    private sealed class RefusingApproval : IApprovalHandler
    {
        internal int Count { get; private set; }

        public ValueTask<ApprovalDecision> RequestApprovalAsync(ApprovalRequest request, CancellationToken cancellationToken)
        {
            Count++;
            return ValueTask.FromResult(ApprovalDecision.Refuse("no"));
        }
    }
}
