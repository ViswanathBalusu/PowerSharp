// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.Ai.Export;
using PowerSharp.Primitives.Progress;
using PowerSharp.Testing;

namespace PowerSharp.Ai.Tests.Tools;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIS-106")]
[Requirement("FR-AIS-211")]
public sealed class ExportToolTests
{
    private const string Done = """{"format":"pdf","written":true,"pageCount":3,"bytesWritten":10,"output":{"target":"a.pdf","mediaType":"application/pdf","link":"https://host.test/1"},"adjustments":[],"diagnostics":[],"preflight":[]}""";

    [TestMethod]
    public async Task Tool_IsThereOnlyWithAnExporter()
    {
        using TestSession without = await TestSession.CreateAsync();
        Assert.IsFalse(without.Tools.Any(static tool => tool.Name == "export_presentation"));

        using TestSession with = await TestSession.CreateAsync(Options(new Exporter(Done), new Outputs()));
        PowerSharpToolFunction tool = with.Tool("export_presentation");
        Assert.IsFalse(tool.Annotations.ReadOnly);
        Assert.IsTrue(tool.Annotations.Destructive);

        using TestSession reading = await TestSession.CreateAsync(Options(new Exporter(Done), new Outputs()) with { ReadOnly = true });
        Assert.IsFalse(reading.Tools.Any(static tool => tool.Name == "export_presentation"));

        _ = Assert.Throws<ArgumentException>(new ToolsetOptions { Exporter = new Exporter(Done) }.Validate);
    }

    [TestMethod]
    public async Task Request_GoesToTheExporterWithoutTheDeck()
    {
        var exporter = new Exporter(Done);
        using TestSession test = await TestSession.CreateAsync(Options(exporter, new Outputs()));
        JsonElement result = await test.CallAsync(
            "export_presentation", "{\"deck\":\"" + test.Deck + "\",\"format\":\"pdf\",\"slides\":\"1-2\",\"pdf\":{\"compliance\":\"pdfa-2b\"},\"output\":{\"target\":\"a.pdf\"}}");
        Assert.AreEqual("https://host.test/1", result.GetProperty("output").GetProperty("link").GetString());
        Assert.AreEqual("""{"format":"pdf","slides":"1-2","pdf":{"compliance":"pdfa-2b"},"output":{"target":"a.pdf"}}""", exporter.Requests.Single());
    }

    [TestMethod]
    public async Task ErrorOfTheExporter_IsTheErrorOfTheTool()
    {
        var exporter = new Exporter("""{"error":{"code":"PSA3701","jsonPointer":"/format","message":"Flash is out of scope."}}""");
        using TestSession test = await TestSession.CreateAsync(Options(exporter, new Outputs()));
        JsonElement error = await test.ErrorAsync("export_presentation", """{"format":"swf","output":{"target":"a.swf"}}""", "PSA3701");
        Assert.AreEqual("/format", error.GetProperty("jsonPointer").GetString());
        _ = await test.ErrorAsync("export_presentation", """{"deck":7,"format":"pdf"}""", "PSA3805");
    }

    [TestMethod]
    [Requirement("FR-AIS-202")]
    public async Task ReplacingAFile_IsAskedFirst_AndNothingElseIs()
    {
        var exporter = new Exporter(Done);
        var outputs = new Outputs();
        var approval = new Approval();
        using TestSession test = await TestSession.CreateAsync(Options(exporter, outputs) with { Approval = approval });
        _ = await test.CallAsync("export_presentation", """{"format":"pdf","output":{"target":"new.pdf"}}""");
        _ = await test.CallAsync("export_presentation", """{"format":"pdf","output":{"target":"new.pdf","overwrite":true}}""");
        _ = await test.CallAsync("export_presentation", """{"format":"pdf","dryRun":true,"output":{"target":"old.pdf","overwrite":true}}""");
        Assert.IsEmpty(approval.Requests);

        exporter.Requests.Clear();
        _ = await test.ErrorAsync("export_presentation", """{"format":"pdf","output":{"target":"old.pdf","overwrite":true}}""", "PSA3901");
        Assert.HasCount(1, exporter.Requests, "Only the dry run came before the question.");
        StringAssert.Contains(approval.Requests.Single().Summary, "old.pdf");
        Assert.AreEqual(await test.VersionAsync(), approval.Requests.Single().DeckVersion);

        exporter.Requests.Clear();
        approval.Decision = ApprovalDecision.Approved;
        _ = await test.CallAsync("export_presentation", """{"format":"pdf","output":{"target":"old.pdf","overwrite":true}}""");
        Assert.AreEqual(
            "{\"format\":\"pdf\",\"output\":{\"target\":\"old.pdf\",\"overwrite\":true},\"ifMatchVersion\":" + await test.VersionAsync() + "}", exporter.Requests[^1], "What was approved is what is exported.");
    }

    [TestMethod]
    [Requirement("FR-AIS-202")]
    public async Task RequestThatWouldFail_AsksNobody()
    {
        var approval = new Approval();
        using TestSession test = await TestSession.CreateAsync(
            Options(new Exporter("""{"error":{"code":"PSA2702","jsonPointer":"/slides","message":"No slide."}}"""), new Outputs()) with { Approval = approval, ApprovalScope = ApprovalScope.EveryChange });
        _ = await test.ErrorAsync("export_presentation", """{"format":"pdf","slides":"9","output":{"target":"a.pdf"}}""", "PSA2702");
        Assert.IsEmpty(approval.Requests);
    }

    [TestMethod]
    public async Task DeckIsNotChanged_WhileItIsExported()
    {
        var exporter = new Exporter(Done) { Wait = new TaskCompletionSource() };
        using TestSession test = await TestSession.CreateAsync(Options(exporter, new Outputs()));
        Task<JsonElement> export = test.CallAsync("export_presentation", """{"format":"pdf","output":{"target":"a.pdf"}}""");
        Task<JsonElement> change = test.CallAsync("apply_operations", """{"ops":[{"op":"deleteSlide","slides":["slide#2"]}]}""");
        await Task.Delay(50);
        Assert.IsFalse(change.IsCompleted);
        exporter.Wait.SetResult();
        _ = await export;
        Assert.AreEqual("applied", (await change).GetProperty("status").GetString());
    }

    private static ToolsetOptions Options(Exporter exporter, Outputs outputs)
    {
        return new ToolsetOptions { Exporter = exporter, ExportHost = new ExportHostServices(outputs, ExportSecretResolvers.None) };
    }

    // Resolves the output as the real one does, and writes down what it is asked.
    private sealed class Exporter(string answer) : IPresentationExporter
    {
        internal List<string> Requests { get; } = [];

        internal TaskCompletionSource? Wait { get; init; }

        public async ValueTask<JsonElement> ExecuteAsync(Presentation presentation, JsonElement request, ExportHostServices host, CancellationToken ct = default)
        {
            Requests.Add(request.GetRawText());
            if (request.TryGetProperty("output", out JsonElement output))
            {
                bool overwrite = output.TryGetProperty("overwrite", out JsonElement value) && value.GetBoolean();
                await using ExportOutputTarget? target = await host.Outputs.ResolveAsync(output.GetProperty("target").GetString()!, overwrite, ct);
            }

            host.Progress?.Report(new ProgressInfo(ProgressPhase.Exporting, 1, 1, 1, ProgressUnit.Slides));
            if (Wait is not null)
            {
                await Wait.Task;
            }

            return JsonElement.Parse(answer);
        }

        public JsonElement DescribeFormats()
        {
            return JsonElement.Parse("{}");
        }
    }

    private sealed class Outputs : IExportOutputResolver
    {
        public ValueTask<ExportOutputTarget?> ResolveAsync(string target, bool overwrite, CancellationToken ct)
        {
            return ValueTask.FromResult<ExportOutputTarget?>(new Target(target == "old.pdf"));
        }
    }

    private sealed class Target(bool replaces) : ExportOutputTarget
    {
        public override bool Replaces => replaces;

        public override ValueTask<Stream> OpenAsync(string mediaType, CancellationToken ct)
        {
            throw new NotSupportedException();
        }

        public override ValueTask CommitAsync(CancellationToken ct)
        {
            throw new NotSupportedException();
        }
    }

    private sealed class Approval : IApprovalHandler
    {
        internal ApprovalDecision Decision { get; set; } = ApprovalDecision.Refuse();

        internal List<ApprovalRequest> Requests { get; } = [];

        public ValueTask<ApprovalDecision> RequestApprovalAsync(ApprovalRequest request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            return ValueTask.FromResult(Decision);
        }
    }
}
