// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography;
using System.Text.Json;
using PowerSharp.Agents.Stores.FileSystem;
using PowerSharp.Agents.TestKit;
using PowerSharp.Agents.Tests.Interactions;
using PowerSharp.Agents.Tests.Runs;
using PowerSharp.Ai.Export;
using PowerSharp.Ai.TestKit;
using PowerSharp.Security;
using PowerSharp.Testing;

namespace PowerSharp.Agents.Tests.Artifacts;

/// <summary>Exports go into the artifacts of a workspace and nowhere else, whoever starts them, and only their owner gets them.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-166")]
[Requirement("FR-AGT-167")]
public sealed class ExportServiceTests
{
    private const string Pdf = """{"format":"pdf","output":{"target":"review.pdf"}}""";
    private const string Png = """{"format":"png","slides":["slide:257"],"output":{"target":"second.png"}}""";

    [TestMethod]
    [DataRow(Pdf, "review.pdf", "application/pdf", "%PDF")]
    [DataRow(Png, "second.png", "image/png", "\u0089PNG")]
    public async Task Export_APersonAsks_KeepsTheFileWithItsRecord(string request, string name, string mediaType, string start)
    {
        var clock = new TestClock();
        await using var host = new AgentHost(TestHost.Options(clock));
        string id = await host.CreateAsync(TestHost.Ann, "One", "Two");
        await host.AddSlideAsync(TestHost.Ann, id, "Three");
        long version = (await host.GetStateAsync(TestHost.Ann, id)).Workspace.Version;

        ArtifactExportResult result = await ExportAsync(host, id, request);

        ArtifactRecord artifact = result.Artifact!;
        Assert.IsNull(result.ErrorCode, result.Result.GetRawText());
        Assert.AreEqual((name, mediaType, clock.GetUtcNow(), version), (artifact.Name, artifact.MediaType, artifact.CreatedAt, artifact.DeckVersion));
        Assert.IsTrue(EntityId.Is(artifact.Id, EntityKind.Artifact));
        byte[] content = await ReadAsync(host, id, artifact.Id);
        Assert.AreEqual(artifact.Size, content.Length);
        Assert.AreEqual(artifact.Sha256, Convert.ToHexStringLower(SHA256.HashData(content)));
        Assert.AreEqual(artifact.Sha256, result.Result.GetProperty("output").GetProperty("sha256").GetString());
        Assert.AreEqual(start, System.Text.Encoding.Latin1.GetString(content, 0, 4));
        Assert.AreEqual(artifact, (await host.Artifacts.ListArtifactsAsync(TestHost.Ann, id)).Single());
        Assert.AreEqual(artifact, await host.Artifacts.GetArtifactAsync(TestHost.Ann, id, artifact.Id));
        AgentUiState state = await host.GetStateAsync(TestHost.Ann, id);
        Assert.AreEqual(new ArtifactSummary(artifact.Id, name, mediaType, artifact.Size) { Version = version }, state.Artifacts.Single());
        Assert.AreEqual(version, state.Workspace.Version, "An export changes no deck.");
        Assert.IsEmpty(await host.Artifacts.ListUploadsAsync(TestHost.Ann, id));
    }

    [TestMethod]
    public async Task Export_TheSameNameTwice_ReplacesNothing()
    {
        await using var host = new AgentHost(TestHost.Options());
        string id = await host.CreateAsync(TestHost.Ann, "One", "Two");
        ArtifactRecord first = (await ExportAsync(host, id, Png)).Artifact!;
        ArtifactRecord second = (await ExportAsync(host, id, """{"format":"png","slides":"1","output":{"target":"second.png","overwrite":true}}""")).Artifact!;
        Assert.AreNotEqual(first.Id, second.Id);
        Assert.HasCount(2, await host.Artifacts.ListArtifactsAsync(TestHost.Ann, id));
        Assert.HasCount((int)first.Size, await ReadAsync(host, id, first.Id));
    }

    [TestMethod]
    [DataRow("report.exe", "report.exe.pdf")]
    [DataRow("Q3 r\u00e9sum\u00e9", "Q3 r\u00e9sum\u00e9.pdf")]
    [DataRow("A.PDF", "A.PDF")]
    [DataRow(".pdf.pdf", null)]
    [DataRow("../review.pdf", null)]
    [DataRow("/tmp/review.pdf", null)]
    [DataRow("a\\review.pdf", null)]
    [DataRow("https://example.com/review.pdf", null)]
    [DataRow("re\u202Eview.pdf", null)]
    [DataRow("re\nview.pdf", null)]
    public async Task Export_Target_IsANameAndNeverAPlace(string target, string? name)
    {
        await using var host = new AgentHost(TestHost.Options());
        string id = await host.CreateAsync(TestHost.Ann, "One");
        ArtifactExportResult result = await ExportAsync(host, id, """{"format":"pdf","output":{"target":TARGET}}""".Replace("TARGET", JsonSerializer.Serialize(target), StringComparison.Ordinal));
        Assert.AreEqual(name, result.Artifact?.Name);
        Assert.AreEqual(name is null ? "PSA2704" : null, result.ErrorCode, result.Result.GetRawText());
        Assert.HasCount(name is null ? 0 : 1, await host.Artifacts.ListArtifactsAsync(TestHost.Ann, id));
    }

    [TestMethod]
    [Requirement("FR-AGT-168")]
    public async Task Export_Passwords_ComeFromTheHostOnly()
    {
        const string Secret = "open sesame";
        Principal? asked = null;
        await using var host = new AgentHost(TestHost.Options() with { ExportSecrets = principal => { asked = principal; return new Vault(Secret); } });
        string id = await host.CreateAsync(TestHost.Ann, "One");

        ArtifactExportResult inline = await ExportAsync(host, id, """{"format":"pdf","output":{"target":"a.pdf"},"pdf":{"encryption":{"userPassword":"open sesame"}}}""");
        ArtifactExportResult unknown = await ExportAsync(host, id, """{"format":"pdf","output":{"target":"a.pdf"},"pdf":{"encryption":{"userPasswordRef":"vault:other"}}}""");
        Assert.AreEqual(("PSA2705", "PSA2705"), (inline.ErrorCode, unknown.ErrorCode));
        Assert.DoesNotContain(Secret, inline.Result.GetRawText());
        Assert.IsEmpty(await host.Artifacts.ListArtifactsAsync(TestHost.Ann, id));

        ArtifactExportResult known = await ExportAsync(host, id, """{"format":"pdf","output":{"target":"a.pdf"},"pdf":{"encryption":{"userPasswordRef":"vault:deck"}}}""");
        Assert.IsNull(known.ErrorCode, known.Result.GetRawText());
        Assert.AreEqual(TestHost.Ann, asked);
        Assert.DoesNotContain(Secret, known.Result.GetRawText());
        Assert.Contains("/Encrypt", System.Text.Encoding.Latin1.GetString(await ReadAsync(host, id, known.Artifact!.Id)));
    }

    [TestMethod]
    [Requirement("FR-AGT-505")]
    public async Task Export_OverTheBound_FailsAndKeepsNothing()
    {
        var clock = new TestClock();
        AgentHostOptions options = TestHost.Options(clock);
        long size;
        await using (var measuring = new AgentHost(options))
        {
            size = (await ExportAsync(measuring, await measuring.CreateAsync(TestHost.Ann, "One", "Two"), Png)).Artifact!.Size;
        }

        await using var host = new AgentHost(options with { Limits = options.Limits with { MaxArtifactBytesPerWorkspace = size + 1 } });
        string id = await host.CreateAsync(TestHost.Ann, "One", "Two");
        Assert.IsNull((await ExportAsync(host, id, Png)).ErrorCode);
        AgentHostException failure = await TestHost.FailsAsync("PSA4110", async () => await ExportAsync(host, id, Png));
        Assert.IsTrue(failure.IsTooLarge);
        Assert.HasCount(1, await host.Artifacts.ListArtifactsAsync(TestHost.Ann, id));

        // What is not kept any more takes no room.
        clock.Advance(options.Limits.ArtifactRetention + TimeSpan.FromSeconds(1));
        Assert.IsNull((await ExportAsync(host, id, Png)).ErrorCode);
        Assert.HasCount(1, await host.Artifacts.ListArtifactsAsync(TestHost.Ann, id));
    }

    [TestMethod]
    public async Task Export_AFileLargerThanTheBound_IsRefusedByTheExporter()
    {
        AgentHostOptions options = TestHost.Options();
        await using var host = new AgentHost(options with { Limits = options.Limits with { MaxArtifactBytesPerWorkspace = 100 } });
        string id = await host.CreateAsync(TestHost.Ann, "One", "Two");
        ArtifactExportResult result = await ExportAsync(host, id, Png);
        Assert.AreEqual("PSA2709", result.ErrorCode);
        Assert.IsNull(result.Artifact);
        Assert.IsEmpty(await host.Artifacts.ListArtifactsAsync(TestHost.Ann, id));
    }

    [TestMethod]
    public async Task Export_TheStoreFails_SaysSoWithoutThePath()
    {
        await using var host = new AgentHost(TestHost.Options() with { ArtifactStore = new FailingArtifactStore() });
        string id = await host.CreateAsync(TestHost.Ann, "One", "Two");
        AgentHostException failure = await TestHost.FailsAsync("PSA4114", async () => await ExportAsync(host, id, Png));
        Assert.DoesNotContain("/srv", failure.Message + failure.Hint);
        Assert.IsEmpty((await host.GetStateAsync(TestHost.Ann, id)).Artifacts);
    }

    [TestMethod]
    [Requirement("FR-AGT-020")]
    public async Task Artifacts_OfSomebodyElse_AreNotThere()
    {
        await using var host = new AgentHost(TestHost.Options());
        string ann = await host.CreateAsync(TestHost.Ann, "One", "Two");
        string bob = await host.CreateAsync(TestHost.Bob, "One", "Two");
        string artifact = (await ExportAsync(host, ann, Png)).Artifact!.Id;
        await using var file = new MemoryStream("text"u8.ToArray());
        string upload = (await host.Artifacts.UploadAsync(TestHost.Ann, ann, file)).Id;

        foreach ((Principal who, string workspace, string id) in new[]
        {
            (TestHost.Bob, ann, artifact), (TestHost.Bob, bob, artifact), (TestHost.Ann, ann, upload), (TestHost.Ann, ann, "../" + artifact), (TestHost.Ann, "../" + ann, artifact),
        })
        {
            _ = await TestHost.FailsAsync("PSA4101", async () => await host.Artifacts.OpenArtifactAsync(who, workspace, id));
            _ = await TestHost.FailsAsync("PSA4101", async () => await host.Artifacts.GetArtifactAsync(who, workspace, id));
        }

        _ = await TestHost.FailsAsync("PSA4101", async () => await host.Artifacts.ListArtifactsAsync(TestHost.Bob, ann));
        _ = await TestHost.FailsAsync("PSA4101", async () => await host.Artifacts.ExportAsync(TestHost.Bob, ann, JsonElement.Parse(Png)));
        _ = await TestHost.FailsAsync("PSA4101", async () => await host.Artifacts.OpenUploadAsync(TestHost.Ann, ann, artifact));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task Artifacts_TimeIsOver_AreDeletedForEverybody(bool onDisk)
    {
        using var directory = new TestTempDirectory();
        using FileSystemStores? stores = onDisk ? FileSystemStores.Open(directory.Path) : null;
        var clock = new TestClock();
        AgentHostOptions options = TestHost.Options(clock);
        options = stores is null ? options : options.With(stores);
        await using var host = new AgentHost(options with { Limits = options.Limits with { IdleUnloadTime = TimeSpan.FromMinutes(1) } });
        string ann = await host.CreateAsync(TestHost.Ann, "One", "Two");
        string bob = await host.CreateAsync(TestHost.Bob, "One", "Two");
        string old = (await ExportAsync(host, ann, Png)).Artifact!.Id;
        _ = (await host.Artifacts.ExportAsync(TestHost.Bob, bob, JsonElement.Parse(Png))).Artifact!;
        await using var file = new MemoryStream("text"u8.ToArray());
        _ = await host.Artifacts.UploadAsync(TestHost.Ann, ann, file);
        clock.Advance(TimeSpan.FromDays(6));
        await host.Catalog().WhenIdleAsync();
        string young = (await ExportAsync(host, ann, Png)).Artifact!.Id;

        // At the moment after the time, before anything has deleted it.
        clock.Advance(TimeSpan.FromDays(1) + TimeSpan.FromTicks(1));
        _ = await TestHost.FailsAsync("PSA4101", async () => await host.Artifacts.OpenArtifactAsync(TestHost.Ann, ann, old));
        clock.Advance(TimeSpan.FromHours(1));
        await host.Catalog().WhenIdleAsync();

        Assert.AreEqual(young, (await options.ArtifactStore.ListAsync(TestHost.Ann, ann, StoredFileKind.Artifact, default)).Single().Id);
        Assert.IsEmpty(await options.ArtifactStore.ListAsync(TestHost.Bob, bob, StoredFileKind.Artifact, default), "Also for somebody who does not come back.");
        Assert.HasCount(1, await host.Artifacts.ListUploadsAsync(TestHost.Ann, ann));
        Assert.AreEqual(young, (await host.GetStateAsync(TestHost.Ann, ann)).Artifacts.Single().Id);
    }

    [TestMethod]
    public async Task Artifacts_TimeIsOverWhileSomebodyWatches_LeaveTheState()
    {
        var clock = new TestClock();
        await using var host = new AgentHost(TestHost.Options(clock));
        string id = await host.CreateAsync(TestHost.Ann, "One", "Two");
        _ = await ExportAsync(host, id, Png);
        await using IAsyncEnumerator<WorkspaceEvent> events = host.WatchAsync(TestHost.Ann, id).GetAsyncEnumerator();
        Assert.HasCount(1, (await events.NextAsync<WorkspaceReset>()).State.Artifacts);
        clock.Advance(TimeSpan.FromDays(7) + TimeSpan.FromHours(1));
        await host.Catalog().WhenIdleAsync();
        Assert.IsNull((await events.NextAsync<WorkspaceUpdate>()).Change);
        Assert.IsEmpty((await host.GetStateAsync(TestHost.Ann, id)).Artifacts);
    }

    [TestMethod]
    public async Task DeleteWorkspace_TakesItsArtifactsWithIt()
    {
        AgentHostOptions options = TestHost.Options();
        await using var host = new AgentHost(options);
        string id = await host.CreateAsync(TestHost.Ann, "One", "Two");
        _ = await ExportAsync(host, id, Png);
        await host.Workspaces.DeleteAsync(TestHost.Ann, id);
        Assert.IsEmpty(await options.ArtifactStore.ListAsync(TestHost.Ann, id, StoredFileKind.Artifact, default));
    }

    [TestMethod]
    [Requirement("FR-AGT-094")]
    [Requirement("FR-AGT-134")]
    public async Task Run_Exports_AfterAnApproval()
    {
        await using RunTest test = await RunTest.CreateAsync(
            new ChatScript().Turn(turn => turn.RespondWithFunctionCalls(RunTest.Call("call_1", "export_presentation", Png))).Respond("Here it is."));
        (List<AgentEvent> asked, Interaction question) = await test.AskAsync();
        var payload = (ApprovalPayload)question.Payload;
        Assert.AreEqual("export_presentation", payload.Tool);
        Assert.AreEqual("png", payload.Arguments!.Value.GetProperty("format").GetString());
        Assert.IsNull(payload.Previews);
        Assert.IsEmpty(await test.Host.Artifacts.ListArtifactsAsync(TestHost.Ann, test.Workspace), "Nothing is made before the answer.");

        List<AgentEvent> events = await test.AnswerAsync(asked, InteractionSteps.Yes);

        Assert.AreEqual(RunOutcome.Completed, ((RunFinished)events[^1]).Outcome);
        ToolCallResult result = events.OfType<ToolCallResult>().Single();
        Assert.IsFalse(result.IsError, result.Result);
        ArtifactSummary created = events.OfType<ArtifactCreated>().Single().Artifact;
        ArtifactRecord artifact = (await test.Host.Artifacts.ListArtifactsAsync(TestHost.Ann, test.Workspace)).Single();
        Assert.AreEqual(new ArtifactSummary(artifact.Id, "second.png", "image/png", artifact.Size) { Version = artifact.DeckVersion }, created);
        int at = events.FindIndex(item => item is ArtifactCreated);
        Assert.IsTrue(at < events.IndexOf(result), "The file is told before the result that names it.");
        Assert.IsTrue(events.Take(at).OfType<StateDelta>().Any(delta => delta.ToJson().Contains(artifact.Id, StringComparison.Ordinal)), "The state has the file first.");
        Assert.AreEqual(payload.DeckVersion, artifact.DeckVersion);
    }

    [TestMethod]
    public async Task Run_ADeclinedExport_MakesNothing()
    {
        await using RunTest test = await RunTest.CreateAsync(
            new ChatScript().Turn(turn => turn.RespondWithFunctionCalls(RunTest.Call("call_1", "export_presentation", Pdf))).Respond("All right."));
        (List<AgentEvent> asked, _) = await test.AskAsync();
        List<AgentEvent> events = await test.AnswerAsync(asked, InteractionSteps.No);
        Assert.IsTrue(events.OfType<ToolCallResult>().Single().IsError);
        Assert.IsEmpty(events.OfType<ArtifactCreated>());
        Assert.IsEmpty(await test.Host.Artifacts.ListArtifactsAsync(TestHost.Ann, test.Workspace));
    }

    [TestMethod]
    [Requirement("FR-AGT-168")]
    public async Task Run_APasswordOrAPlaceInTheArguments_IsRefusedAndNobodyIsAsked()
    {
        const string Password = """{"format":"pdf","output":{"target":"a.pdf"},"pdf":{"encryption":{"userPassword":"open sesame"}}}""";
        const string Place = """{"format":"pdf","output":{"target":"../../a.pdf"}}""";
        await using RunTest test = await RunTest.CreateAsync(
            new ChatScript()
                .Turn(turn => turn.RespondWithFunctionCalls(RunTest.Call("call_1", "export_presentation", Password), RunTest.Call("call_2", "export_presentation", Place)))
                .Respond("It cannot be done."));
        List<AgentEvent> events = await test.RunAsync();
        RunTest.AssertCompleted(events);
        ToolCallResult[] results = [.. events.OfType<ToolCallResult>()];
        Assert.IsTrue(results.All(result => result.IsError));
        Assert.Contains("PSA2705", results[0].Result);
        Assert.DoesNotContain("open sesame", results[0].Result);
        Assert.Contains("PSA2704", results[1].Result);
        Assert.IsEmpty(await test.Host.Artifacts.ListArtifactsAsync(TestHost.Ann, test.Workspace));
    }

    [TestMethod]
    public async Task Options_AnExporterOfTheApplication_IsRefused()
    {
        AgentHostOptions options = TestHost.Options();
        ArgumentException failure = Assert.Throws<ArgumentException>(
            () => new AgentHost(options with { Tools = options.Tools with { ExportHost = new ExportHostServices(new Nowhere(), ExportSecretResolvers.None) } }));
        Assert.Contains("Tools.Exporter", failure.Message);
        await using var host = new AgentHost(options with { Tools = options.Tools with { Exclude = ["export_presentation"] } });
        Assert.IsNotNull(host);
    }

    private static ValueTask<ArtifactExportResult> ExportAsync(AgentHost host, string workspaceId, string request)
    {
        return host.Artifacts.ExportAsync(TestHost.Ann, workspaceId, JsonElement.Parse(request));
    }

    private static async Task<byte[]> ReadAsync(AgentHost host, string workspaceId, string artifactId)
    {
        using var copy = new MemoryStream();
        await using Stream stored = await host.Artifacts.OpenArtifactAsync(TestHost.Ann, workspaceId, artifactId);
        await stored.CopyToAsync(copy);
        return copy.ToArray();
    }

    private sealed class Vault(string secret) : IExportSecretResolver
    {
        public SecretValue? Resolve(string reference)
        {
            return reference == "vault:deck" ? SecretValue.FromChars(secret) : null;
        }
    }

    private sealed class Nowhere : IExportOutputResolver
    {
        public ValueTask<ExportOutputTarget?> ResolveAsync(string target, bool overwrite, CancellationToken ct)
        {
            return ValueTask.FromResult<ExportOutputTarget?>(null);
        }
    }
}
