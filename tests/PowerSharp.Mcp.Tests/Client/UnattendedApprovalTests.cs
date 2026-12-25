// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Net;
using System.Text.Json;
using PowerSharp.Ai;
using PowerSharp.Testing;

namespace PowerSharp.Mcp.Tests.Client;

/// <summary>Destructive calls when nobody can be asked: refused for callers from other machines, and the business of the client on this one (D-140, threat C17.8).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIS-011")]
[Requirement("FR-AIS-114")]
public sealed class UnattendedApprovalTests
{
    private const string Outline = "{\"outline\":" + TestClient.Outline + "}";
    private const string Delete = """{"ops":[{"op":"deleteSlide","slides":["slide#2"]}]}""";

    [TestMethod]
    public async Task DestructiveCall_OfAServerWithAPublicName_IsRefused()
    {
        using var issuer = new TestIssuer();
        await using HttpTestServer server = await HttpTestServer.StartAsync(options: null, new McpHttpOptions { Authorization = issuer.Authorization() });
        string token = issuer.Token();
        _ = await server.UseAsync("build_from_outline", Outline, token);

        JsonElement refused = (await server.SendAsync(server.Call("apply_operations", Delete, token), HttpStatusCode.OK)).GetProperty("result");
        Assert.IsTrue(refused.GetProperty("isError").GetBoolean());
        string text = refused.GetProperty("content")[0].GetProperty("text").GetString()!;
        Assert.Contains("PSA3901", text);
        Assert.Contains("nobody to ask", text);
        Assert.AreEqual(2, await SlidesAsync(server, token));

        // What only previews or adds goes on.
        _ = await server.UseAsync("apply_operations", Delete.Replace("{\"ops\"", "{\"dryRun\":true,\"ops\"", StringComparison.Ordinal), token);
        _ = await server.UseAsync("apply_operations", """{"ops":[{"op":"addSlide","layout":{"hint":"title"}}]}""", token);
        Assert.AreEqual(3, await SlidesAsync(server, token));
    }

    [TestMethod]
    public async Task DestructiveCall_WithAnApproverOfTheHost_IsDecidedByIt()
    {
        using var issuer = new TestIssuer();
        var options = new PowerSharpMcpServerOptions { Tools = new ToolsetOptions { Approval = new Approver() } };
        await using HttpTestServer server = await HttpTestServer.StartAsync(options, new McpHttpOptions { Authorization = issuer.Authorization() });
        string token = issuer.Token();
        _ = await server.UseAsync("build_from_outline", Outline, token);
        _ = await server.UseAsync("apply_operations", Delete, token);
        Assert.AreEqual(1, await SlidesAsync(server, token));
    }

    [TestMethod]
    public async Task DestructiveCall_OnLoopback_IsTheBusinessOfTheClient()
    {
        await using HttpTestServer server = await HttpTestServer.StartAsync();
        _ = await server.UseAsync("build_from_outline", Outline);
        _ = await server.UseAsync("apply_operations", Delete);
        Assert.AreEqual(1, await SlidesAsync(server, null));
    }

    [TestMethod]
    public async Task Save_OverAFile_NeedsTheOwnSettingOnly()
    {
        using var directory = new TestTempDirectory();
        using var issuer = new TestIssuer();
        string token = issuer.Token();
        foreach (bool may in new[] { false, true })
        {
            var options = new PowerSharpMcpServerOptions { AllowedRoots = [directory.Path], AllowOverwriteWithoutApproval = may };
            await using HttpTestServer server = await HttpTestServer.StartAsync(options, new McpHttpOptions { Authorization = issuer.Authorization() });
            await File.WriteAllTextAsync(Path.Combine(directory.Path, "deck.pptx"), "old");
            _ = await server.UseAsync("build_from_outline", Outline, token);
            JsonElement result = (await server.SendAsync(server.Call("save_presentation", """{"path":"deck.pptx","overwrite":true}""", token), HttpStatusCode.OK)).GetProperty("result");
            Assert.AreEqual(!may, result.TryGetProperty("isError", out JsonElement failed) && failed.GetBoolean());
            Assert.AreEqual(!may, await File.ReadAllTextAsync(Path.Combine(directory.Path, "deck.pptx")) == "old");
            JsonElement deletion = (await server.SendAsync(server.Call("apply_operations", Delete, token), HttpStatusCode.OK)).GetProperty("result");
            Assert.IsTrue(deletion.GetProperty("isError").GetBoolean(), "The setting is about files.");
        }
    }

    private static async Task<int> SlidesAsync(HttpTestServer server, string? token)
    {
        JsonElement decks = (await server.UseAsync("list_open_presentations", token: token)).GetProperty("decks");
        return decks.EnumerateArray().Single().GetProperty("slideCount").GetInt32();
    }

    private sealed class Approver : IApprovalHandler
    {
        public ValueTask<ApprovalDecision> RequestApprovalAsync(ApprovalRequest request, CancellationToken cancellationToken)
        {
            return ValueTask.FromResult(ApprovalDecision.Approved);
        }
    }
}
