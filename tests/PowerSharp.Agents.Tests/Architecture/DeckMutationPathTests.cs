// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Agents.TestKit;
using PowerSharp.Agents.Tests.Interactions;
using PowerSharp.Agents.Tests.Runs;
using PowerSharp.Ai;
using PowerSharp.Ai.TestKit;
using PowerSharp.Conversion;
using PowerSharp.Rendering.Raster;
using PowerSharp.Testing;

namespace PowerSharp.Agents.Tests.Architecture;

/// <summary>
/// There is one engine behind every door of the host: whatever a caller does, the version of a deck moves only with a change that <see cref="PresentationSession"/> made through
/// <c>Apply</c>, <c>History</c> or <c>DeckBuilder</c> and reported.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-AGT-019")]
public sealed partial class DeckMutationPathTests
{
    private const string Png = """{"format":"png","slides":"1","output":{"target":"one.png"}}""";

    private static readonly ElementRef s_slide = ElementRef.Parse("slide:256");
    private static readonly Type[] s_doors = [typeof(AgentHost), typeof(IWorkspaceCatalog), typeof(IThreadCatalog), typeof(ICanvasService), typeof(IArtifactCatalog)];

    // The members that change the deck of a workspace. A new member that does belongs here, with a call that makes it change the deck.
    private static readonly Dictionary<string, Func<RunTest, Task>> s_changing = new(StringComparer.Ordinal)
    {
        ["AgentHost.ApplyUserEditAsync"] = EditAsync,
        ["AgentHost.UndoAsync"] = async test =>
        {
            await EditAsync(test);
            AssertChanged(await test.Host.UndoAsync(await HistoryAsync(test)));
        },
        ["AgentHost.RedoAsync"] = async test =>
        {
            await EditAsync(test);
            AssertChanged(await test.Host.UndoAsync(await HistoryAsync(test)));
            AssertChanged(await test.Host.RedoAsync(await HistoryAsync(test)));
        },
        ["AgentHost.UndoToCheckpointAsync"] = async test =>
        {
            Assert.IsNotNull(await test.Host.CreateCheckpointAsync(await HistoryAsync(test), "Before"));
            await EditAsync(test);
            await EditAsync(test);
            AssertChanged(await test.Host.UndoToCheckpointAsync(await HistoryAsync(test), "Before"));
        },
        ["AgentHost.RestoreSnapshotAsync"] = async test =>
        {
            Assert.IsNotNull(await test.Host.CreateCheckpointAsync(await HistoryAsync(test), "Before"));
            await EditAsync(test);
            AssertChanged(await test.Host.RestoreSnapshotAsync(await HistoryAsync(test), 1));
        },
        ["AgentHost.StartRunAsync"] = async test => RunTest.AssertCompleted(await test.RunAsync()),
        ["AgentHost.ResumeRunAsync"] = async test =>
        {
            (List<AgentEvent> asked, _) = await test.AskAsync();
            InteractionSteps.AssertCompleted(await test.AnswerAsync(asked, InteractionSteps.Yes));
        },
        ["AgentHost.GetSessionProvider"] = async test =>
        {
            PresentationSession session = await test.Host.GetSessionProvider(ChangeChannel.Mcp).GetSessionAsync(TestHost.Ann.Id, default);
            DeckHandle deck = session.GetDecks().Single().Deck;
            Assert.IsTrue((await session.ApplyAsync(deck, TestHost.Request(RunTest.SetTitle("slide:256", "By MCP")))).Succeeded);
            Assert.IsNotNull(await session.UndoAsync(deck));
            Assert.IsNotNull(await session.RedoAsync(deck));
        },
    };

    // The members that leave every deck as it is, each with a call that proves it.
    private static readonly Dictionary<string, Func<RunTest, Task>> s_readOnly = new(StringComparer.Ordinal)
    {
        ["AgentHost.AttachAsync"] = async test =>
        {
            List<AgentEvent> events = await test.RunAsync();
            Assert.IsNotEmpty(await RunTest.ReadAsync(test.Host.AttachAsync(TestHost.Ann, events[0].RunId)));
        },
        ["AgentHost.CancelRunAsync"] = async test =>
        {
            (List<AgentEvent> asked, _) = await test.AskAsync();
            await test.Host.CancelRunAsync(TestHost.Ann, asked[0].RunId);
        },
        ["AgentHost.FindRun"] = async test =>
        {
            (List<AgentEvent> asked, _) = await test.AskAsync();
            Assert.IsNotNull(test.Host.FindRun(TestHost.Ann, asked[0].RunId));
        },
        ["AgentHost.GetRuns"] = async test =>
        {
            _ = await test.AskAsync();
            Assert.HasCount(1, test.Host.GetRuns(TestHost.Ann));
        },
        ["AgentHost.WaitForRunAsync"] = async test =>
        {
            (List<AgentEvent> asked, _) = await test.AskAsync();
            await test.Host.WaitForRunAsync(TestHost.Ann, asked[0].RunId);
        },
        ["AgentHost.ExtendRun"] = async test =>
        {
            (List<AgentEvent> asked, _) = await test.AskAsync();
            test.Host.ExtendRun(TestHost.Ann, asked[0].RunId, null);
        },
        ["AgentHost.CreateCheckpointAsync"] = async test => Assert.IsNotNull(await test.Host.CreateCheckpointAsync(await HistoryAsync(test), "Here")),
        ["AgentHost.GetCheckpointsAsync"] = async test => _ = await test.Host.GetCheckpointsAsync(TestHost.Ann, test.Workspace),
        ["AgentHost.GetSnapshotsAsync"] = async test => _ = await test.Host.GetSnapshotsAsync(TestHost.Ann, test.Workspace),
        ["AgentHost.GetChangesAsync"] = async test => _ = await test.Host.GetChangesAsync(TestHost.Ann, test.Workspace),
        ["AgentHost.GetLintAsync"] = async test => _ = await test.Host.GetLintAsync(TestHost.Ann, test.Workspace, new LintQuery()),
        ["AgentHost.GetSlideViewAsync"] = async test => _ = await test.Host.GetSlideViewAsync(TestHost.Ann, test.Workspace, s_slide),
        ["AgentHost.CompareSlideAsync"] = async test => _ = await test.Host.CompareSlideAsync(
            TestHost.Ann, test.Workspace, s_slide, SlideBaseline.OfVersion((await test.StateAsync()).Workspace.Version), new SlideImageOptions(320, 320)),
        ["AgentHost.GetStateAsync"] = async test => _ = await test.StateAsync(),
        ["AgentHost.GetInteractionAsync"] = async test =>
        {
            (_, Interaction question) = await test.AskAsync();
            Assert.AreSame(question, await test.Host.GetInteractionAsync(TestHost.Ann, test.Workspace, question.Id));
        },
        ["AgentHost.GetApprovalHandler"] = test =>
        {
            Assert.IsNotNull(test.Host.GetApprovalHandler(ChangeChannel.Mcp));
            return Task.CompletedTask;
        },
        ["AgentHost.WatchAsync"] = async test =>
        {
            await using IAsyncEnumerator<WorkspaceEvent> events = test.Host.WatchAsync(TestHost.Ann, test.Workspace).GetAsyncEnumerator();
            _ = await events.NextAsync<WorkspaceReset>();
        },
        ["AgentHost.DisposeAsync"] = async test => await test.Host.DisposeAsync(),
        ["IWorkspaceCatalog.CreateAsync"] = async test => _ = await test.Host.Workspaces.CreateAsync(TestHost.Ann, "New"),
        ["IWorkspaceCatalog.CreateFromTemplateAsync"] = async test => _ = await test.Host.Workspaces.CreateFromTemplateAsync(TestHost.Ann, "plain"),
        ["IWorkspaceCatalog.CreateFromStreamAsync"] = async test => _ = await test.Host.CreateAsync(TestHost.Ann, "New"),
        ["IWorkspaceCatalog.ListAsync"] = async test => _ = await test.Host.Workspaces.ListAsync(TestHost.Ann),
        ["IWorkspaceCatalog.GetAsync"] = async test => _ = await test.Host.Workspaces.GetAsync(TestHost.Ann, test.Workspace),
        ["IWorkspaceCatalog.RenameAsync"] = async test => _ = await test.Host.Workspaces.RenameAsync(TestHost.Ann, test.Workspace, "Renamed"),
        ["IWorkspaceCatalog.DeleteAsync"] = async test => await test.Host.Workspaces.DeleteAsync(TestHost.Ann, test.Workspace),
        ["IWorkspaceCatalog.SaveAsync"] = async test => await test.Host.Workspaces.SaveAsync(TestHost.Ann, test.Workspace),
        ["IWorkspaceCatalog.DownloadAsync"] = async test => await (await test.Host.Workspaces.DownloadAsync(TestHost.Ann, test.Workspace)).DisposeAsync(),
        ["IThreadCatalog.CreateAsync"] = async test => _ = await test.Host.Threads.CreateAsync(TestHost.Ann, test.Workspace),
        ["IThreadCatalog.ListAsync"] = async test => _ = await test.Host.Threads.ListAsync(TestHost.Ann, test.Workspace),
        ["IThreadCatalog.GetAsync"] = async test => _ = await test.Host.Threads.GetAsync(TestHost.Ann, test.Workspace, test.Thread),
        ["IThreadCatalog.FindWorkspaceAsync"] = async test => _ = await test.Host.Threads.FindWorkspaceAsync(TestHost.Ann, test.Thread),
        ["IThreadCatalog.DeleteAsync"] = async test => await test.Host.Threads.DeleteAsync(TestHost.Ann, test.Workspace, test.Thread),
        ["IThreadCatalog.RewindAsync"] = async test =>
        {
            _ = await test.RunAsync();
            _ = await test.Host.Threads.RewindAsync(TestHost.Ann, test.Workspace, test.Thread, ThreadPosition.Beginning);
        },
        ["ICanvasService.GetSlideImageAsync"] = async test => _ = await test.Host.Canvas.GetSlideImageAsync(TestHost.Ann, test.Workspace, s_slide, new SlideImageOptions(320, 320)),
        ["ICanvasService.GetThumbnailAsync"] = async test => _ = await test.Host.Canvas.GetThumbnailAsync(TestHost.Ann, test.Workspace, s_slide),
        ["ICanvasService.GetHitMapAsync"] = async test => _ = await test.Host.Canvas.GetHitMapAsync(TestHost.Ann, test.Workspace, s_slide, new SlideImageOptions(320, 320)),
        ["ICanvasService.GetApprovalPreviewAsync"] = async test =>
        {
            (_, Interaction question) = await test.AskAsync();
            _ = await test.Host.Canvas.GetApprovalPreviewAsync(TestHost.Ann, test.Workspace, question.Id, 0);
        },
        ["IArtifactCatalog.UploadAsync"] = async test => _ = await UploadAsync(test),
        ["IArtifactCatalog.ListUploadsAsync"] = async test => _ = await test.Host.Artifacts.ListUploadsAsync(TestHost.Ann, test.Workspace),
        ["IArtifactCatalog.OpenUploadAsync"] = async test => await (await test.Host.Artifacts.OpenUploadAsync(TestHost.Ann, test.Workspace, await UploadAsync(test))).DisposeAsync(),
        ["IArtifactCatalog.DeleteUploadAsync"] = async test => await test.Host.Artifacts.DeleteUploadAsync(TestHost.Ann, test.Workspace, await UploadAsync(test)),
        ["IArtifactCatalog.ExportAsync"] = async test => _ = await ExportAsync(test),
        ["IArtifactCatalog.DescribeExportFormats"] = test =>
        {
            _ = test.Host.Artifacts.DescribeExportFormats();
            return Task.CompletedTask;
        },
        ["IArtifactCatalog.ListArtifactsAsync"] = async test => _ = await test.Host.Artifacts.ListArtifactsAsync(TestHost.Ann, test.Workspace),
        ["IArtifactCatalog.GetArtifactAsync"] = async test => _ = await test.Host.Artifacts.GetArtifactAsync(TestHost.Ann, test.Workspace, await ExportAsync(test)),
        ["IArtifactCatalog.OpenArtifactAsync"] = async test => await (await test.Host.Artifacts.OpenArtifactAsync(TestHost.Ann, test.Workspace, await ExportAsync(test))).DisposeAsync(),
    };

    private static IEnumerable<string> Changing => s_changing.Keys;

    private static IEnumerable<string> ReadOnly => s_readOnly.Keys;

    [TestMethod]
    [Requirement("FR-AGT-007")]
    public void EveryMember_IsKnownToThisTest()
    {
        string[] members =
        [
            .. s_doors.SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly)
                .Where(method => !method.IsSpecialName)
                .Select(method => type.Name + "." + method.Name)).Distinct().Order(StringComparer.Ordinal),
        ];
        CollectionAssert.AreEqual(
            members,
            s_changing.Keys.Concat(s_readOnly.Keys).Order(StringComparer.Ordinal).ToArray(),
            "A new member of the host changes a deck or does not: add it to one of the two lists, with a call.");
    }

    [TestMethod]
    [DynamicData(nameof(Changing))]
    [Requirement("FR-AGT-007")]
    [Requirement("FR-AGT-903")]
    public Task Member_ThatChangesTheDeck_DoesItThroughTheEngine(string member)
    {
        return CheckAsync(member, s_changing[member], changes: true);
    }

    [TestMethod]
    [DynamicData(nameof(ReadOnly))]
    [Requirement("FR-AGT-007")]
    public Task Member_ThatReads_LeavesTheVersion(string member)
    {
        return CheckAsync(member, s_readOnly[member], changes: false);
    }

    [TestMethod]
    [Requirement("FR-AGT-007")]
    public Task Run_ThatBuildsFromAnOutline_DoesItThroughTheEngine()
    {
        return CheckAsync("build", s_changing["AgentHost.ResumeRunAsync"], changes: true);
    }

    [TestMethod]
    [Requirement("FR-AGT-007")]
    public async Task ChangeThatGoesPastTheEngine_IsFound()
    {
        // The check itself has to see it, or it proves nothing.
        _ = await Assert.ThrowsAsync<AssertFailedException>(() => CheckAsync("past", PastTheEngineAsync, changes: true));

        static async Task PastTheEngineAsync(RunTest test)
        {
            using WorkspaceAccess access = await test.Host.Catalog().AcquireAsync(TestHost.Ann, test.Workspace, exclusive: true, CancellationToken.None);
            _ = await access.ReadAsync(deck => deck.Slides[0].Hidden = true, CancellationToken.None);
        }
    }

    [TestMethod]
    [Requirement("IR-AGT-001")]
    public void AsynchronousMembers_TakeACancellationToken()
    {
        foreach (MethodInfo method in s_doors.SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)))
        {
            Type result = method.ReturnType.IsGenericType ? method.ReturnType.GetGenericTypeDefinition() : method.ReturnType;
            if (method.Name != nameof(IAsyncDisposable.DisposeAsync) && (result == typeof(ValueTask) || result == typeof(ValueTask<>) || result == typeof(IAsyncEnumerable<>)))
            {
                Assert.AreEqual(typeof(CancellationToken), method.GetParameters()[^1].ParameterType, method.DeclaringType!.Name + "." + method.Name);
            }
        }
    }

    [TestMethod]
    [Requirement("IR-AGT-001")]
    public void PublicApi_HasEveryMemberOfTheSketch()
    {
        string root = FindRoot();
        string spec = File.ReadAllText(Path.Combine(root, "docs", "spec", "41-agent-host-web-app.md"));
        int start = spec.IndexOf("// PowerSharp.Agents\n", spec.IndexOf("### 3.3 Host API", StringComparison.Ordinal), StringComparison.Ordinal);
        string sketch = Comment().Replace(spec[start..spec.IndexOf("// PowerSharp.Agents.AgUi", start, StringComparison.Ordinal)], string.Empty);
        string[] api = ["Shipped", "Unshipped"];
        api = [.. api.SelectMany(name => File.ReadAllLines(Path.Combine(root, "src", "PowerSharp.Agents", "PublicAPI." + name + ".txt")))];

        string[] members = [.. MembersOf(sketch)];

        Assert.IsGreaterThan(50, members.Length, "The sketch was not read: " + string.Join(", ", members));
        string[] missing = [.. members.Where(member => !api.Any(line => Regex.IsMatch(line, @"^(\w+ )*PowerSharp\.Agents\." + Regex.Escape(member) + @"(\.get | = |\()")))];

        Assert.IsEmpty(missing, "The public API lacks: " + string.Join(", ", missing));
    }

    private static async Task CheckAsync(string member, Func<RunTest, Task> call, bool changes)
    {
        await using RunTest test = await RunTest.CreateAsync(
            new AgentTestHost(ScriptFor(member), options => options with { Templates = [new WorkspaceTemplate("plain", "Plain", OpenTemplateAsync)] }));
        Presentation deck;
        PresentationSession session;
        DeckHandle handle;
        using (WorkspaceAccess access = await test.Host.Catalog().AcquireAsync(TestHost.Ann, test.Workspace, exclusive: false, CancellationToken.None))
        {
            deck = await access.ReadAsync(open => open, CancellationToken.None);
            session = access.Workspace.Owner.Session;
            handle = access.Workspace.Handle;
        }

        long start = deck.Version;
        var commits = new List<SessionCommit>();
        using (session.Subscribe(commits.Add))
        {
            await call(test);
        }

        long version = start;
        foreach (SessionCommit commit in commits.Where(commit => commit.Deck == handle && commit.Kind is SessionCommitKind.Apply or SessionCommitKind.Undo or SessionCommitKind.Redo))
        {
            Assert.AreEqual(version, commit.VersionBefore, "The version moved between two changes of the engine.");
            version = commit.VersionAfter;
        }

        Assert.AreEqual(version, deck.Version, "The version moved without the engine.");
        Assert.AreEqual(changes, version != start);
    }

    private static ChatScript ScriptFor(string member)
    {
        return member switch
        {
            "AgentHost.StartRunAsync" => new ChatScript()
                .Turn(turn => turn.RespondWithFunctionCalls(RunTest.Apply("call_1", RunTest.SetTitle("slide:256", "By the agent"))))
                .Turn(turn => turn.RespondWithFunctionCalls(RunTest.Call("call_2", "undo")))
                .Turn(turn => turn.RespondWithFunctionCalls(RunTest.Apply("call_3", RunTest.SetTitle("slide:257", "By the agent"))))
                .Respond("Done."),
            "AgentHost.ResumeRunAsync" or "AgentHost.CancelRunAsync" or "AgentHost.ExtendRun" or "AgentHost.FindRun" or "AgentHost.GetRuns" or "AgentHost.WaitForRunAsync"
                or "AgentHost.GetInteractionAsync" or "ICanvasService.GetApprovalPreviewAsync" => new ChatScript()
                .Turn(turn => turn.RespondWithFunctionCalls(RunTest.Apply("call_1", InteractionSteps.DeleteFirst)))
                .Respond("Done."),
            "build" => new ChatScript()
                .Turn(turn => turn.RespondWithFunctionCalls(
                    RunTest.Call("call_1", "build_from_outline", """{"outline":{"slides":[{"kind":"title","title":"Plan"}]}}""")))
                .Respond("Done."),
            _ => new ChatScript().Respond("Nothing to do."),
        };
    }

    private static ValueTask<Stream> OpenTemplateAsync(CancellationToken cancellationToken)
    {
        return ValueTask.FromResult<Stream>(new MemoryStream(TestHost.Deck(DocumentFormat.Pptx, "Template")));
    }

    private static async Task EditAsync(RunTest test)
    {
        long version = (await test.StateAsync()).Workspace.Version;
        string number = version.ToString(CultureInfo.InvariantCulture);
        ApplyRequest request = TestHost.Request(RunTest.SetTitle("slide:256", "Edit " + number), "\"ifMatchVersion\":" + number + ",");
        AssertChanged(await test.Host.ApplyUserEditAsync(new UserEdit(TestHost.Ann, test.Workspace, request)));
    }

    private static async Task<UserHistoryEdit> HistoryAsync(RunTest test)
    {
        return new UserHistoryEdit(TestHost.Ann, test.Workspace, (await test.StateAsync()).Workspace.Version);
    }

    private static void AssertChanged(UserEditResult result)
    {
        Assert.IsNull(result.ErrorCode);
        Assert.IsGreaterThan(result.VersionBefore, result.VersionAfter);
    }

    private static async Task<string> UploadAsync(RunTest test)
    {
        using var file = new MemoryStream("Some text."u8.ToArray());
        return (await test.Host.Artifacts.UploadAsync(TestHost.Ann, test.Workspace, file)).Id;
    }

    private static async Task<string> ExportAsync(RunTest test)
    {
        ArtifactExportResult result = await test.Host.Artifacts.ExportAsync(TestHost.Ann, test.Workspace, JsonElement.Parse(Png));
        Assert.IsNotNull(result.Artifact, result.Result.GetRawText());
        return result.Artifact.Id;
    }

    /// <summary>Reads the members of a sketch: <c>Type.Member</c>, for properties, methods, parameters of records and values of enumerations.</summary>
    private static IEnumerable<string> MembersOf(string sketch)
    {
        foreach (Match type in TypeDeclaration().Matches(sketch))
        {
            string name = type.Groups["name"].Value;
            int at = type.Index + type.Length;
            if (sketch[at] == '(')
            {
                int end = Close(sketch, at);
                foreach (string parameter in Split(sketch[(at + 1)..end]))
                {
                    yield return name + "." + Identifier().Matches(parameter.Split('=')[0]).Last().Value;
                }

                continue;
            }

            int open = sketch.IndexOf('{', at);
            string body = sketch[(open + 1)..Close(sketch, open)];
            IEnumerable<string> members = type.Groups["kind"].Value == "enum"
                ? Identifier().Matches(body).Select(match => match.Value)
                : MemberDeclaration().Matches(body).Select(match => match.Groups["name"].Value);
            foreach (string member in members)
            {
                yield return name + "." + member;
            }
        }
    }

    // Gets the place of the bracket that closes the one at a place.
    private static int Close(string text, int open)
    {
        int depth = 0;
        for (int i = open; i < text.Length; i++)
        {
            depth += text[i] is '(' or '{' or '[' ? 1 : text[i] is ')' or '}' or ']' ? -1 : 0;
            if (depth == 0)
            {
                return i;
            }
        }

        throw new AssertFailedException("The sketch does not close a bracket.");
    }

    // Splits a list of parameters at the commas that are not in a type argument list.
    private static IEnumerable<string> Split(string parameters)
    {
        int depth = 0;
        int start = 0;
        for (int i = 0; i < parameters.Length; i++)
        {
            depth += parameters[i] == '<' ? 1 : parameters[i] == '>' ? -1 : 0;
            if (parameters[i] == ',' && depth == 0)
            {
                yield return parameters[start..i];
                start = i + 1;
            }
        }

        yield return parameters[start..];
    }

    private static string FindRoot()
    {
        for (DirectoryInfo? directory = new(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "PowerSharp.slnx")))
            {
                return directory.FullName;
            }
        }

        throw new AssertFailedException("The repository root was not found.");
    }

    [GeneratedRegex(@"//.*")]
    private static partial Regex Comment();

    [GeneratedRegex(@"public (?:sealed |abstract )*(?<kind>class|record|enum) (?<name>\w+)")]
    private static partial Regex TypeDeclaration();

    [GeneratedRegex(@"public [^\n(]*?\b(?<name>\w+)(?: \{ get|\()")]
    private static partial Regex MemberDeclaration();

    [GeneratedRegex(@"\w+")]
    private static partial Regex Identifier();
}
