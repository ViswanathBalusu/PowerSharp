// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Text.Json;
using PowerSharp.Ai;
using PowerSharp.Testing;

namespace PowerSharp.Mcp.Tests.Server;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIS-106")]
[Requirement("FR-AIS-112")]
[Requirement("FR-AIS-211")]
public sealed class ExportToolTests
{
    [TestMethod]
    [DataRow("pdf", "plan.pdf", "application/pdf")]
    [DataRow("png", "plan.zip", "application/zip")]
    [DataRow("svg", "plan.zip", "application/zip")]
    [DataRow("html", "plan.html", "text/html")]
    [DataRow("markdown", "plan.md", "text/markdown")]
    public async Task Export_GoesIntoTheAllowedDirectory_AndAnswersWithALink(string format, string file, string mediaType)
    {
        using var folder = new TestFolder();
        await using var client = TestClient.Create(new PowerSharpMcpServerOptions { AllowedRoots = [folder.Path] });
        _ = await client.BuildAsync();
        JsonElement answer = await client.CallAsync("export_presentation", "{\"format\":\"" + format + "\",\"output\":{\"target\":\"" + file + "\"}}");
        JsonElement result = answer.GetProperty("structuredContent");
        Assert.IsTrue(result.GetProperty("written").GetBoolean(), answer.ToString());
        byte[] written = await File.ReadAllBytesAsync(folder.File(file));
        Assert.AreEqual(written.Length, result.GetProperty("bytesWritten").GetInt64());
        Assert.HasCount(1, Directory.GetFiles(folder.Path), "No temporary file is left.");

        string link = result.GetProperty("output").GetProperty("link").GetString()!;
        Assert.StartsWith("powersharp://exports/", link);
        JsonElement linked = answer.GetProperty("content").EnumerateArray().Single(static item => item.GetProperty("type").ValueEquals("resource_link"));
        Assert.AreEqual(link, linked.GetProperty("uri").GetString());
        StringAssert.StartsWith(linked.GetProperty("mimeType").GetString(), mediaType);

        JsonElement content = (await client.RequestAsync("resources/read", "\"uri\":\"" + link + "\"")).GetProperty("contents")[0];
        CollectionAssert.AreEqual(written, content.GetProperty("blob").GetBytesFromBase64());

        // A file that somebody changed is not the export any more.
        await File.AppendAllTextAsync(folder.File(file), " ");
        _ = await client.ErrorAsync("resources/read", "\"uri\":\"" + link + "\"", -32602);
    }

    [TestMethod]
    [Requirement("FR-PDF-484")]
    [DataRow("../plan.pdf")]
    [DataRow("/etc/plan.pdf")]
    [DataRow("missing/plan.pdf")]
    public async Task TargetOutsideTheDirectories_IsRefused(string target)
    {
        using var folder = new TestFolder();
        await using var client = TestClient.Create(new PowerSharpMcpServerOptions { AllowedRoots = [folder.Path] });
        _ = await client.BuildAsync();
        JsonElement error = await client.FailAsync("export_presentation", "{\"format\":\"pdf\",\"output\":{\"target\":\"" + target + "\"}}", "PSA2704");
        Assert.AreEqual("/output/target", error.GetProperty("jsonPointer").GetString());
        Assert.IsEmpty(Directory.GetFileSystemEntries(folder.Path));
    }

    [TestMethod]
    public async Task ServerWithoutDirectories_ExportsNothing()
    {
        await using var client = TestClient.Create();
        _ = await client.BuildAsync();
        _ = await client.FailAsync("export_presentation", """{"format":"pdf","output":{"target":"plan.pdf"}}""", "PSA2704");
        Assert.IsFalse((await client.UseAsync("export_presentation", """{"format":"pdf","dryRun":true}""")).GetProperty("written").GetBoolean());
    }

    [TestMethod]
    [Requirement("FR-AIS-202")]
    public async Task ExistingFile_NeedsOverwriteAndAnApproval()
    {
        using var folder = new TestFolder();
        await File.WriteAllTextAsync(folder.File("old.pdf"), "old");
        var approval = new Approval();
        await using var client = TestClient.Create(new PowerSharpMcpServerOptions { AllowedRoots = [folder.Path], Tools = new ToolsetOptions { Approval = approval } });
        _ = await client.BuildAsync();
        _ = await client.FailAsync("export_presentation", """{"format":"pdf","output":{"target":"old.pdf"}}""", "PSA3902");
        Assert.AreEqual(0, approval.Asked);
        _ = await client.FailAsync("export_presentation", """{"format":"pdf","output":{"target":"old.pdf","overwrite":true}}""", "PSA3901");
        Assert.AreEqual(1, approval.Asked);
        Assert.AreEqual("old", await File.ReadAllTextAsync(folder.File("old.pdf")));

        approval.Decision = ApprovalDecision.Approved;
        _ = await client.UseAsync("export_presentation", """{"format":"pdf","output":{"target":"old.pdf","overwrite":true}}""");
        Assert.StartsWith("%PDF-", Encoding.Latin1.GetString(await File.ReadAllBytesAsync(folder.File("old.pdf"))));
    }

    [TestMethod]
    [Requirement("FR-AIS-202")]
    public async Task ExistingFile_WithNobodyToAsk_StaysAsItIs()
    {
        using var folder = new TestFolder();
        await File.WriteAllTextAsync(folder.File("old.pdf"), "old");
        await using var client = TestClient.Create(new PowerSharpMcpServerOptions { AllowedRoots = [folder.Path] });
        _ = await client.BuildAsync();
        _ = await client.FailAsync("export_presentation", """{"format":"pdf","output":{"target":"old.pdf","overwrite":true}}""", "PSA3901");
        Assert.AreEqual("old", await File.ReadAllTextAsync(folder.File("old.pdf")));
    }

    [TestMethod]
    [Requirement("FR-PDF-483")]
    [DataRow("""{"format":"swf","output":{"target":"a.swf"}}""", "PSA3701")]
    [DataRow("""{"format":"pdf","pdf":{"encryption":{"userPassword":"tulip-42"}},"output":{"target":"a.pdf"}}""", "PSA2705")]
    [DataRow("""{"format":"pdf","pdf":{"encryption":{"userPasswordRef":"tulip-42"}},"output":{"target":"a.pdf"}}""", "PSA2705")]
    public async Task OutOfScopeAndSecrets_AreErrorsWithoutTheSecret(string arguments, string code)
    {
        using var folder = new TestFolder();
        await using var client = TestClient.Create(new PowerSharpMcpServerOptions { AllowedRoots = [folder.Path] });
        _ = await client.BuildAsync();
        JsonElement error = await client.FailAsync("export_presentation", arguments, code);
        Assert.DoesNotContain("tulip", error.ToString());
        Assert.IsEmpty(Directory.GetFiles(folder.Path));
    }

    [TestMethod]
    [Requirement("FR-AIS-117")]
    public async Task Export_IsATaskForAClientThatKnowsTasks_ButNotWhenItMayHaveAQuestion()
    {
        using var folder = new TestFolder();
        await File.WriteAllTextAsync(folder.File("old.md"), "old");
        await using var client = new TestClient(new PowerSharpMcpServer(new PowerSharpMcpServerOptions { AllowedRoots = [folder.Path], AllowOverwriteWithoutApproval = true }))
        {
            Capabilities = """{"elicitation":{"form":{}},"extensions":{"io.modelcontextprotocol/tasks":{}}}""",
        };
        _ = await client.BuildAsync();
        JsonElement task = await client.CallAsync("export_presentation", """{"format":"markdown","output":{"target":"a.md"}}""");
        Assert.AreEqual("task", task.GetProperty("resultType").GetString());
        JsonElement question = await client.CallAsync("export_presentation", """{"format":"markdown","output":{"target":"old.md","overwrite":true}}""");
        Assert.AreEqual("input_required", question.GetProperty("resultType").GetString(), question.ToString());
        Assert.AreEqual("old", await File.ReadAllTextAsync(folder.File("old.md")));
    }

    [TestMethod]
    public async Task LinkOfAnotherSession_IsUnknown()
    {
        using var folder = new TestFolder();
        using var server = new PowerSharpMcpServer(new PowerSharpMcpServerOptions { AllowedRoots = [folder.Path] });
        await using var ann = new TestClient(server, owns: false, principal: "ann");
        await using var ben = new TestClient(server, owns: false, principal: "ben");
        _ = await ann.BuildAsync();
        _ = await ben.BuildAsync();
        string link = (await ann.UseAsync("export_presentation", """{"format":"markdown","output":{"target":"a.md"}}""")).GetProperty("output").GetProperty("link").GetString()!;
        _ = await ann.RequestAsync("resources/read", "\"uri\":\"" + link + "\"");
        _ = await ben.ErrorAsync("resources/read", "\"uri\":\"" + link + "\"", -32602);
        _ = await ann.ErrorAsync("resources/read", "\"uri\":\"powersharp://exports/0123456789abcdef0123456789abcdef\"", -32602);
    }

    private sealed class Approval : IApprovalHandler
    {
        internal ApprovalDecision Decision { get; set; } = ApprovalDecision.Refuse();

        internal int Asked { get; private set; }

        public ValueTask<ApprovalDecision> RequestApprovalAsync(ApprovalRequest request, CancellationToken cancellationToken)
        {
            Asked++;
            return ValueTask.FromResult(Decision);
        }
    }
}
