// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using Microsoft.Extensions.AI;
using PowerSharp.Ai;
using PowerSharp.Primitives.Limits;
using PowerSharp.Testing;

namespace PowerSharp.Agents.Tests;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("IR-AGT-001")]
[Requirement("FR-AGT-004")]
public sealed class AgentHostOptionsTests
{
    [TestMethod]
    public void Defaults_NewOptions_AreTheDocumentedOnes()
    {
        var options = new AgentHostOptions { ChatClientFactory = _ => null! };

        options.Validate();

        Assert.IsInstanceOfType<InMemoryWorkspaceStore>(options.WorkspaceStore);
        Assert.IsInstanceOfType<InMemoryThreadStore>(options.ThreadStore);
        Assert.IsInstanceOfType<InMemoryArtifactStore>(options.ArtifactStore);
        Assert.AreSame(TimeProvider.System, options.TimeProvider);
        Assert.AreSame(RandomIdSource.Instance, options.IdSource);
        Assert.IsEmpty(options.ExtraTools);
        Assert.IsEmpty(options.Templates);
        Assert.AreEqual(ApprovalMode.Impact, options.Approval.Mode);
        Assert.AreEqual(10, options.Approval.MaxDeletedElements);
        Assert.AreEqual(5, options.Approval.MaxChangedSlides);
        Assert.IsTrue(options.Approval.ReviewOutline);
        Assert.AreEqual(40, options.Budget.MaxModelCalls);
        Assert.AreEqual(120, options.Budget.MaxToolCalls);
        Assert.AreEqual(TimeSpan.FromMinutes(10), options.Budget.MaxDuration);
        Assert.IsNull(options.Budget.MaxInputTokens);
        Assert.IsNull(options.Budget.MaxOutputTokens);
        Assert.AreEqual(2_000, options.Limits.MaxMessagesPerThread);
        Assert.AreEqual(50, options.Limits.MaxThreadsPerWorkspace);
        Assert.AreEqual(512L << 20, options.Limits.MaxDeckUploadBytes);
        Assert.AreEqual(25L << 20, options.Limits.MaxFileUploadBytes);
        Assert.AreEqual(20, options.Limits.MaxUploadsPerWorkspace);
        Assert.AreEqual(int.MaxValue, options.Limits.MaxWorkspacesPerPrincipal);
        Assert.AreEqual(2L << 30, options.Limits.MaxArtifactBytesPerWorkspace);
        Assert.AreEqual(20, options.Limits.MaxSnapshotsPerWorkspace);
        Assert.AreEqual(TimeSpan.FromSeconds(5), options.Limits.SaveDelay);
        Assert.AreEqual(TimeSpan.FromMinutes(30), options.Limits.IdleUnloadTime);
        Assert.AreEqual(ResourceLimits.Untrusted with { MaxInputBytes = 512L << 20 }, options.Session.Limits);
        Assert.AreEqual(32, options.Session.MaxOpenDecks);
        Assert.AreEqual((128_000, 0.6, 2_000, 1_500), (options.Context.MaxContextTokens, options.Context.HistoryShare, options.Context.OutlineTokens, options.Context.CurrentSlideTokens));
        Assert.AreEqual(8L << 20, options.Limits.MaxRetainedRunBytes);
        Assert.AreEqual(4L << 20, options.Limits.MaxModelAnswerBytes);
        Assert.IsNull(options.RunFailure);
        Assert.IsFalse(options.LogContent, "Content of users is in no span unless the host asks for it.");
    }

    [TestMethod]
    [Requirement("FR-AGT-095")]
    public void Validate_ContextOrRunLimitOutOfRange_IsRefused()
    {
        ContextBudget[] budgets =
        [
            new() { MaxContextTokens = 1_023 }, new() { HistoryShare = 0 }, new() { HistoryShare = 1.01 }, new() { HistoryShare = double.NaN }, new() { OutlineTokens = 255 },
            new() { CurrentSlideTokens = 0 }, new() { AttachmentTokens = -1 }, new() { MaxAttachedImages = -1 },
        ];
        foreach (ContextBudget budget in budgets)
        {
            _ = Assert.Throws<ArgumentException>(new AgentHostOptions { ChatClientFactory = _ => null!, Context = budget }.Validate, budget.ToString());
        }

        foreach (AgentHostLimits limits in (AgentHostLimits[])[new() { MaxRetainedRunBytes = 0 }, new() { MaxModelAnswerBytes = 0 }])
        {
            _ = Assert.Throws<ArgumentException>(new AgentHostOptions { ChatClientFactory = _ => null!, Limits = limits }.Validate, limits.ToString());
        }
    }

    [TestMethod]
    [Requirement("IR-AGT-007")]
    public void ModeFor_ChannelWithAStricterMode_OnlyMakesThatChannelStricter()
    {
        var policy = new ApprovalPolicy
        {
            Mode = ApprovalMode.Impact,
            ChannelModes = new Dictionary<ChangeChannel, ApprovalMode> { [ChangeChannel.Mcp] = ApprovalMode.Always },
        };
        policy.Validate();

        Assert.AreEqual(ApprovalMode.Always, policy.ModeFor(ChangeChannel.Mcp));
        foreach (ChangeChannel channel in Enum.GetValues<ChangeChannel>().Where(channel => channel != ChangeChannel.Mcp))
        {
            Assert.AreEqual(ApprovalMode.Impact, policy.ModeFor(channel), channel.ToString());
        }
    }

    [TestMethod]
    public void ChannelModes_LooserThanTheMode_IsRefused()
    {
        var policy = new ApprovalPolicy { ChannelModes = new Dictionary<ChangeChannel, ApprovalMode> { [ChangeChannel.A2A] = ApprovalMode.None } };

        Assert.AreEqual(nameof(ApprovalPolicy.ChannelModes), Assert.ThrowsExactly<ArgumentException>(policy.Validate).ParamName);
    }

    [TestMethod]
    public void Collections_CallerChangesItsOwn_DoNotChange()
    {
        var templates = new List<WorkspaceTemplate> { Template("a") };
        var modes = new Dictionary<ChangeChannel, ApprovalMode> { [ChangeChannel.Web] = ApprovalMode.Always };
        AgentHostOptions options = TestHost.Options() with { Templates = templates, Approval = new ApprovalPolicy { ChannelModes = modes } };

        templates.Add(Template("b"));
        modes.Clear();

        Assert.HasCount(1, options.Templates);
        Assert.AreEqual(ApprovalMode.Always, options.Approval.ModeFor(ChangeChannel.Web));
    }

    [TestMethod]
    public async Task Constructor_InvalidOptions_NamesTheProperty()
    {
        AgentHostOptions valid = TestHost.Options();
        AgentHostLimits limits = AgentHostLimits.Default;
        RunBudget budget = RunBudget.Default;
        AIFunction tool = AIFunctionFactory.Create(() => 1, "own_tool");
        using var session = new PresentationSession();
        (string Name, AgentHostOptions Options)[] cases =
        [
            (nameof(AgentHostOptions.ChatClientFactory), valid with { ChatClientFactory = null! }),
            (nameof(AgentHostOptions.WorkspaceStore), valid with { WorkspaceStore = null! }),
            (nameof(AgentHostOptions.ThreadStore), valid with { ThreadStore = null! }),
            (nameof(AgentHostOptions.ArtifactStore), valid with { ArtifactStore = null! }),
            (nameof(AgentHostOptions.Approval), valid with { Approval = null! }),
            (nameof(AgentHostOptions.Budget), valid with { Budget = null! }),
            (nameof(AgentHostOptions.Limits), valid with { Limits = null! }),
            (nameof(AgentHostOptions.Session), valid with { Session = null! }),
            (nameof(AgentHostOptions.TimeProvider), valid with { TimeProvider = null! }),
            (nameof(AgentHostOptions.IdSource), valid with { IdSource = null! }),
            (nameof(AgentHostOptions.Tools), valid with { Tools = null! }),
            (nameof(AgentHostOptions.Tools), valid with { Tools = new ToolsetOptions { Session = session } }),
            (nameof(AgentHostOptions.Tools), valid with { Tools = new ToolsetOptions { AdditionalTools = [tool] } }),
            (nameof(AgentHostOptions.ExtraTools), valid with { ExtraTools = null! }),
            (nameof(AgentHostOptions.ExtraTools), valid with { ExtraTools = [null!] }),
            (nameof(AgentHostOptions.ExtraTools), valid with { ExtraTools = [tool, tool] }),
            (nameof(AgentHostOptions.ExtraTools), valid with { ExtraTools = [AIFunctionFactory.Create(() => 1, "apply_operations")] }),
            (nameof(AgentHostOptions.Templates), valid with { Templates = null! }),
            (nameof(AgentHostOptions.Templates), valid with { Templates = [null!] }),
            (nameof(AgentHostOptions.Templates), valid with { Templates = [Template("../a")] }),
            (nameof(AgentHostOptions.Templates), valid with { Templates = [Template("a"), Template("a")] }),
            (nameof(AgentHostOptions.Templates), valid with { Templates = [Template("a") with { Name = " " }] }),
            (nameof(AgentHostOptions.Templates), valid with { Templates = [Template("a") with { Open = null! }] }),
            (nameof(ApprovalPolicy.Mode), valid with { Approval = new ApprovalPolicy { Mode = (ApprovalMode)9 } }),
            (nameof(ApprovalPolicy.ChannelModes), valid with { Approval = new ApprovalPolicy { ChannelModes = null! } }),
            (nameof(ApprovalPolicy.MaxDeletedElements), valid with { Approval = new ApprovalPolicy { MaxDeletedElements = -1 } }),
            (nameof(ApprovalPolicy.MaxChangedSlides), valid with { Approval = new ApprovalPolicy { MaxChangedSlides = -1 } }),
            (nameof(RunBudget.MaxModelCalls), valid with { Budget = budget with { MaxModelCalls = 0 } }),
            (nameof(RunBudget.MaxToolCalls), valid with { Budget = budget with { MaxToolCalls = -1 } }),
            (nameof(RunBudget.MaxDuration), valid with { Budget = budget with { MaxDuration = TimeSpan.Zero } }),
            (nameof(RunBudget.MaxInputTokens), valid with { Budget = budget with { MaxInputTokens = 0 } }),
            (nameof(RunBudget.MaxOutputTokens), valid with { Budget = budget with { MaxOutputTokens = 0 } }),
            (nameof(RunBudget.MaxModelRetries), valid with { Budget = budget with { MaxModelRetries = -1 } }),
            (nameof(RunBudget.MaxRepeatedFailures), valid with { Budget = budget with { MaxRepeatedFailures = 0 } }),
            (nameof(AgentHostLimits.MaxMessagesPerThread), valid with { Limits = limits with { MaxMessagesPerThread = 0 } }),
            (nameof(AgentHostLimits.MaxThreadsPerWorkspace), valid with { Limits = limits with { MaxThreadsPerWorkspace = 0 } }),
            (nameof(AgentHostLimits.MaxDeckUploadBytes), valid with { Limits = limits with { MaxDeckUploadBytes = 0 } }),
            (nameof(AgentHostLimits.MaxFileUploadBytes), valid with { Limits = limits with { MaxFileUploadBytes = 0 } }),
            (nameof(AgentHostLimits.MaxWorkspacesPerPrincipal), valid with { Limits = limits with { MaxWorkspacesPerPrincipal = 0 } }),
            (nameof(AgentHostLimits.MaxUploadsPerWorkspace), valid with { Limits = limits with { MaxUploadsPerWorkspace = 0 } }),
            (nameof(AgentHostLimits.MaxArtifactBytesPerWorkspace), valid with { Limits = limits with { MaxArtifactBytesPerWorkspace = 0 } }),
            (nameof(AgentHostLimits.MaxSnapshotsPerWorkspace), valid with { Limits = limits with { MaxSnapshotsPerWorkspace = -1 } }),
            (nameof(AgentHostLimits.MaxRetainedWorkspaceEvents), valid with { Limits = limits with { MaxRetainedWorkspaceEvents = 0 } }),
            (nameof(AgentHostLimits.MaxRetainedRunEvents), valid with { Limits = limits with { MaxRetainedRunEvents = 0 } }),
            (nameof(AgentHostLimits.MaxQueuedEvents), valid with { Limits = limits with { MaxQueuedEvents = 0 } }),
            (nameof(AgentHostLimits.MaxQueuedBytes), valid with { Limits = limits with { MaxQueuedBytes = 0 } }),
            (nameof(AgentHostLimits.MaxLintFindings), valid with { Limits = limits with { MaxLintFindings = -1 } }),
            (nameof(AgentHostLimits.MaxCanvasPixels), valid with { Limits = limits with { MaxCanvasPixels = 0 } }),
            (nameof(AgentHostLimits.MaxRequestBytes), valid with { Limits = limits with { MaxRequestBytes = 0 } }),
            (nameof(AgentHostLimits.MaxRequestMessages), valid with { Limits = limits with { MaxRequestMessages = 0 } }),
            (nameof(AgentHostLimits.MaxJsonDepth), valid with { Limits = limits with { MaxJsonDepth = 0 } }),
            (nameof(AgentHostLimits.SaveDelay), valid with { Limits = limits with { SaveDelay = Timeout.InfiniteTimeSpan } }),
            (nameof(AgentHostLimits.SaveDelay), valid with { Limits = limits with { SaveDelay = TimeSpan.Zero } }),
            (nameof(AgentHostLimits.IdleUnloadTime), valid with { Limits = limits with { IdleUnloadTime = TimeSpan.FromDays(60) } }),
            (nameof(AgentHostLimits.InteractionTimeout), valid with { Limits = limits with { InteractionTimeout = TimeSpan.FromSeconds(-1) } }),
            (nameof(AgentHostLimits.SubscriberTimeout), valid with { Limits = limits with { SubscriberTimeout = TimeSpan.Zero } }),
            (nameof(AgentHostLimits.ArtifactRetention), valid with { Limits = limits with { ArtifactRetention = TimeSpan.Zero } }),
            (nameof(PresentationSessionOptions.MaxOpenDecks), valid with { Session = valid.Session with { MaxOpenDecks = 0 } }),
        ];

        foreach ((string name, AgentHostOptions options) in cases)
        {
            ArgumentException exception = Assert.Throws<ArgumentException>(() => new AgentHost(options), name);
            Assert.AreEqual(name, exception.ParamName, exception.Message);
        }

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => new AgentHost(null!));
        await using var host = new AgentHost(valid with { ExtraTools = [tool], Templates = [Template("a")], Limits = limits with { IdleUnloadTime = Timeout.InfiniteTimeSpan } });
    }

    private static WorkspaceTemplate Template(string id)
    {
        return new WorkspaceTemplate(id, "Template", _ => throw new AssertFailedException("Validation opens no template."));
    }
}
