// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using Microsoft.Extensions.AI;
using PowerSharp.Ai;
using PowerSharp.Mcp.Hosting;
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
            deck = (await client.UseAsync("build_from_outline", "{\"outline\":" + TestClient.Outline.ReplaceLineEndings(" ") + "}")).GetProperty("deck").GetString()!;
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
        await using (var client = TestClient.Create(Options(folder) with { Tools = new ToolsetOptions { Approval = new Refuser(), UnexpectedError = static (_, _) => { } } }))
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
        _ = Assert.Throws<IOException>(() => new PowerSharpMcpServer(Options(folder) with { Audit = new McpAuditOptions { File = folder.File("none/audit.log") } }));
        _ = Assert.ThrowsExactly<ArgumentException>(static () => new PowerSharpMcpServer(new PowerSharpMcpServerOptions { Audit = new McpAuditOptions { File = "audit.log" } }));
    }

    [TestMethod]
    public void Log_WithoutSomebodyWhoHearsOfGaps_IsRefused()
    {
        using var folder = new TestFolder();
        PowerSharpMcpServerOptions options = Options(folder) with { Tools = ToolsetOptions.Default };
        Assert.AreEqual("Audit", Assert.ThrowsExactly<ArgumentException>(options.Validate).ParamName);
    }

    [TestMethod]
    public async Task Log_ToolsOfTheHost_AreInIt()
    {
        using var folder = new TestFolder();
        AIFunction good = AIFunctionFactory.Create(static (JsonElement text) => "done", "good", "Works.");
        AIFunction bad = AIFunctionFactory.Create(static string () => throw new IOException(Marker), "bad", "Fails.");
        var tools = new ToolsetOptions { AdditionalTools = [good, bad], UnexpectedError = static (_, _) => { } };
        await using (var client = TestClient.Create(Options(folder) with { Tools = tools }))
        {
            _ = await client.CallAsync("good", "{\"text\":\"" + Marker + "\"}");
            _ = await client.CallAsync("bad");
        }

        JsonElement[] lines = Read(folder);
        Assert.AreEqual("good applied, bad failed", string.Join(", ", lines.Select(static line => line.GetProperty("tool").GetString() + " " + line.GetProperty("outcome").GetString())));
        Assert.AreEqual("PSA3809", lines[1].GetProperty("code").GetString());
        Assert.DoesNotContain(Marker, await File.ReadAllTextAsync(folder.File("audit.log")));
    }

    [TestMethod]
    public void Log_ArgumentsWithHalfACharacter_AreInItAllTheSame()
    {
        using var folder = new TestFolder();
        using (var log = new AuditLog(new McpAuditOptions { File = folder.File("audit.log") }, TimeProvider.System, static (exception, _) => Assert.Fail(exception.Message)))
        {
            foreach (string text in new[] { """\ud800""", """\ud801""", "x" })
            {
                var arguments = new Dictionary<string, JsonElement> { ["text"] = JsonElement.Parse("\"" + text + "\"") };
                log.Write("s", "good", arguments, new McpToolResult("no JSON") { IsError = true });
            }
        }

        JsonElement[] lines = Read(folder);
        Assert.HasCount(3, lines);
        Assert.HasCount(3, lines.Select(static line => line.GetProperty("operations")[0].GetString()).Distinct());
    }

    private static PowerSharpMcpServerOptions Options(TestFolder folder)
    {
        return new PowerSharpMcpServerOptions { AllowedRoots = [folder.Path], Audit = new McpAuditOptions { File = folder.File("audit.log") }, Tools = new ToolsetOptions { UnexpectedError = static (_, _) => { } } };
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
