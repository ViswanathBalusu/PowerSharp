// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.Ai;
using PowerSharp.Testing;

namespace PowerSharp.Mcp.Tests.Server;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("NFR-NFR-180")]
public sealed class AuditLogTests
{
    private const string Marker = "Zebra-4711";

    [TestMethod]
    public async Task Log_WithoutTheOption_IsNotWritten()
    {
        using var folder = new TestFolder();
        Assert.IsNull(PowerSharpMcpServerOptions.Default.Audit);
        await using (var client = TestClient.Create(new PowerSharpMcpServerOptions { AllowedRoots = [folder.Path] }))
        {
            _ = await client.BuildAsync();
        }

        Assert.IsEmpty(Directory.GetFiles(folder.Path));
    }

    [TestMethod]
    public async Task Log_OneLineForEachChange_WithTheNamedMembers()
    {
        using var folder = new TestFolder();
        var clock = new TestClock();
        string deck;
        await using (var client = TestClient.Create(Options(folder) with { TimeProvider = clock }))
        {
            deck = await client.BuildAsync();
            string set = "{\"op\":\"addSlide\",\"layout\":\"blank\"}";
            _ = await client.UseAsync("describe_presentation");
            _ = await client.UseAsync("apply_operations", """{"dryRun":true,"ops":[{"op":"deleteSlide","slides":["slide#2"]}]}""");
            clock.Advance(TimeSpan.FromSeconds(1));
            _ = await client.UseAsync("apply_operations", """{"ops":[{"op":"deleteSlide","slides":["slide#2"]}]}""");
            _ = await client.UseAsync("undo");
            _ = await client.UseAsync("apply_operations", """{ "ops": [ { "slides": [ "slide#2" ], "op": "deleteSlide" } ] }""");
            _ = await client.CallAsync("apply_operations", "{\"ops\":[{\"op\":\"nothing\",\"text\":\"" + Marker + "\"}," + set + "]}");
            _ = await client.UseAsync("save_presentation", """{"path":"Zebra-4711.pptx"}""");
        }

        JsonElement[] lines = Read(folder);
        Assert.AreEqual(
            "build_from_outline apply_operations undo apply_operations apply_operations save_presentation",
            string.Join(' ', lines.Select(static line => line.GetProperty("tool").GetString())));
        Assert.AreEqual("applied applied applied applied failed applied", string.Join(' ', lines.Select(static line => line.GetProperty("outcome").GetString())));
        foreach (JsonElement line in lines)
        {
            string members = string.Join(' ', line.EnumerateObject().Select(static member => member.Name));
            Assert.IsTrue(members is "time session tool operations outcome" or "time session tool operations outcome code", members);
            Assert.AreEqual(lines[0].GetProperty("session").GetString(), line.GetProperty("session").GetString());
            foreach (JsonElement hash in line.GetProperty("operations").EnumerateArray())
            {
                Assert.HasCount(32, Convert.FromHexString(hash.GetString()!));
            }
        }

        Assert.AreEqual("2027-01-02T03:04:05Z", lines[0].GetProperty("time").GetString());
        Assert.AreEqual("2027-01-02T03:04:06Z", lines[1].GetProperty("time").GetString());

        // The same operation has the same hash, whatever the order of its members. The hash is that of the compact JSON with sorted names.
        string expected = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData("""{"op":"deleteSlide","slides":["slide#2"]}"""u8));
        Assert.AreEqual(expected, lines[1].GetProperty("operations")[0].GetString());
        Assert.AreEqual(expected, lines[3].GetProperty("operations")[0].GetString());
        Assert.AreEqual(2, lines[4].GetProperty("operations").GetArrayLength());
        Assert.AreEqual("PSA3807", lines[4].GetProperty("code").GetString());

        string text = await File.ReadAllTextAsync(folder.File("audit.log"));
        foreach (string secret in new[] { Marker, "Grow in the North", "Plan 2027", deck, deck["deck-".Length..], Path.GetFileName(folder.Path) })
        {
            Assert.DoesNotContain(secret, text);
        }
    }

    [TestMethod]
    public async Task Log_RefusedApproval_IsDenied()
    {
        using var folder = new TestFolder();
        await using (var client = TestClient.Create(Options(folder) with { Tools = new ToolsetOptions { Approval = new Refuser() } }))
        {
            _ = await client.BuildAsync();
            _ = await client.FailAsync("apply_operations", """{"ops":[{"op":"deleteSlide","slides":["slide#2"]}]}""", "PSA3901");
        }

        JsonElement line = Read(folder)[^1];
        Assert.AreEqual("denied", line.GetProperty("outcome").GetString());
        Assert.AreEqual("PSA3901", line.GetProperty("code").GetString());
        Assert.DoesNotContain(Marker, line.ToString());
    }

    [TestMethod]
    public async Task Log_OfASecondRun_IsAdded()
    {
        using var folder = new TestFolder();
        for (int i = 0; i < 2; i++)
        {
            await using var client = TestClient.Create(Options(folder));
            _ = await client.UseAsync("create_presentation");
        }

        JsonElement[] lines = Read(folder);
        Assert.HasCount(2, lines);
        Assert.AreNotEqual(lines[0].GetProperty("session").GetString(), lines[1].GetProperty("session").GetString());
    }

    [TestMethod]
    public void Log_ThatCannotBeOpened_FailsAtTheStart()
    {
        using var folder = new TestFolder();
        _ = Assert.Throws<IOException>(() => new PowerSharpMcpServer(new PowerSharpMcpServerOptions { Audit = new McpAuditOptions { File = folder.File("none/audit.log") } }));
        _ = Assert.ThrowsExactly<ArgumentException>(static () => new PowerSharpMcpServer(new PowerSharpMcpServerOptions { Audit = new McpAuditOptions { File = "audit.log" } }));
    }

    private static PowerSharpMcpServerOptions Options(TestFolder folder)
    {
        return new PowerSharpMcpServerOptions { AllowedRoots = [folder.Path], Audit = new McpAuditOptions { File = folder.File("audit.log") } };
    }

    private static JsonElement[] Read(TestFolder folder)
    {
        return [.. File.ReadAllLines(folder.File("audit.log")).Select(static line => JsonElement.Parse(line))];
    }

    private sealed class Refuser : IApprovalHandler
    {
        public ValueTask<ApprovalDecision> RequestApprovalAsync(ApprovalRequest request, CancellationToken cancellationToken)
        {
            return ValueTask.FromResult(ApprovalDecision.Refuse("Because of " + Marker));
        }
    }
}
