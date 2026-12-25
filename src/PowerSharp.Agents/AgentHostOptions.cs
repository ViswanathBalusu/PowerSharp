// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.AI;
using PowerSharp.Ai;
using PowerSharp.Ai.Export;
using PowerSharp.Conversion;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Caching;

namespace PowerSharp.Agents;

/// <summary>The settings of an <c>AgentHost</c> (spec 41 section 3.3). They are checked when the host is constructed and cannot change afterwards.</summary>
/// <example>
/// <code>
/// var options = new AgentHostOptions { ChatClientFactory = run => chatClient };
/// </code>
/// </example>
public sealed record AgentHostOptions : OptionsBase
{
    /// <summary>The default of <see cref="PresentationSessionOptions.MaxOpenDecks"/> in <see cref="Session"/>.</summary>
    public const int DefaultMaxOpenWorkspaces = 32;

    private const long MaxDeckBytes = 512L * 1024 * 1024;

    /// <summary>
    /// Gets what gives each run its chat client: the only way in which the host reaches a model (FR-AGT-004). The host has no endpoint and no key of its own. The
    /// function is called concurrently, and the caller stays the owner of the client.
    /// </summary>
    public required Func<RunContext, IChatClient> ChatClientFactory { get; init; }

    /// <summary>Gets where workspaces are kept; in memory by default. The caller stays the owner of the store.</summary>
    public IWorkspaceStore WorkspaceStore { get; init; } = new InMemoryWorkspaceStore();

    /// <summary>Gets where threads are kept; in memory by default. The caller stays the owner of the store.</summary>
    public IThreadStore ThreadStore { get; init; } = new InMemoryThreadStore();

    /// <summary>Gets where uploads and artifacts are kept; in memory by default. The caller stays the owner of the store.</summary>
    public IArtifactStore ArtifactStore { get; init; } = new InMemoryArtifactStore();

    /// <summary>Gets when a run has to ask a person.</summary>
    public ApprovalPolicy Approval { get; init; } = ApprovalPolicy.Default;

    /// <summary>Gets what one run may use.</summary>
    public RunBudget Budget { get; init; } = RunBudget.Default;

    /// <summary>Gets how much of the thread and of the deck a model gets with each call.</summary>
    public ContextBudget Context { get; init; } = ContextBudget.Default;

    /// <summary>
    /// Gets what is told of the cause when a run fails because its model did not work or because of a defect, or <see langword="null"/>. It is for the log of the operator:
    /// the exception can hold a key, an address or text of a deck, and nothing of it reaches the client or the model. Exceptions of the function are ignored.
    /// </summary>
    public Action<RunContext, Exception>? RunFailure { get; init; }

    /// <summary>
    /// Gets what is told of every change that a run makes, or <see langword="null"/>, the default (FR-AGT-103). <see cref="ProvenanceDisclosureHook"/> marks the changes in the deck. The hook is called
    /// in the transaction of the change, with <c>agentRun:</c> and the ID of the run as the feature: what it does to the deck is undone with the change, and an exception takes the change
    /// back. It is called concurrently for different workspaces. It does not hear of what a person does, nor of an undo.
    /// </summary>
    public IAiDisclosureHook? Disclosure { get; init; }

    /// <summary>
    /// Gets what finds personal data that no model gets to see, such as <see cref="PatternRedactor"/>, or <see langword="null"/>, the default, to send texts as they are (FR-AGT-513). It is used on
    /// everything that a run sends to its model: the messages of the thread, the data about the deck and of the client, attached texts, and the arguments and results of tools. The model gets
    /// placeholders, and in its answers they become the values again. Pictures are sent as they are, also those of slides. The redactor is called concurrently.
    /// </summary>
    public IRedactor? Redactor { get; init; }

    /// <summary>Gets whether the readers of a run see the reasoning of its model. The default is <see cref="ReasoningPolicy.Hidden"/> (FR-AGT-217).</summary>
    public ReasoningPolicy Reasoning { get; init; }

    /// <summary>Gets whether spans hold the messages for and from the model and the arguments and results of tools. The default is <see langword="false"/>, because they are content of users.</summary>
    public bool LogContent { get; init; }

    /// <summary>
    /// Gets which PowerSharp tools a run is offered. The host sets <see cref="ToolsetOptions.Session"/>, <see cref="ToolsetOptions.Approval"/>,
    /// <see cref="ToolsetOptions.Origin"/>, <see cref="ToolsetOptions.Exporter"/> and <see cref="ToolsetOptions.ExportHost"/> itself, and takes further tools from
    /// <see cref="ExtraTools"/>. A run exports into the artifacts of its workspace; exclude <c>export_presentation</c> when it must not. The tools that need a model work with the one of
    /// the run; <see cref="ToolsetOptions.IncludeFeatureTools"/> switches them off.
    /// </summary>
    public ToolsetOptions Tools { get; init; } = ToolsetOptions.Default;

    /// <summary>
    /// Gets what gives the exports of a principal their passwords, by the names that a request has for them (FR-AGT-168). By default there are none. A request that has a password in
    /// it is refused, whether it comes from a model or from a front end. The function is called concurrently.
    /// </summary>
    public Func<Principal, IExportSecretResolver> ExportSecrets { get; init; } = static _ => ExportSecretResolvers.None;

    /// <summary>Gets further tools of the host, which must not share a name with each other or with a PowerSharp tool. The value is a copy that no caller can change.</summary>
    public IReadOnlyList<AIFunction> ExtraTools
    {
        get;
        init => field = value is null ? null! : Array.AsReadOnly<AIFunction>([.. value]);
    } = [];

    /// <summary>
    /// Gets the names of those <see cref="ExtraTools"/> that a run may call without an approval, although they are not marked as read-only (FR-AGT-110). A tool is marked with the
    /// additional property <c>readOnlyHint</c> set to <see langword="true"/>. The value is a copy that no caller can change.
    /// </summary>
    public IReadOnlyList<string> TrustedTools
    {
        get;
        init => field = value is null ? null! : Array.AsReadOnly<string>([.. value]);
    } = [];

    /// <summary>
    /// Gets whether a client may bring tools that it executes itself (<see cref="RunRequest.ClientTools"/>, FR-AGT-107). The default is <see langword="false"/>. The descriptions of such tools reach the
    /// model as the client wrote them, and their results as data; switch it on only when the clients are to be trusted with what a model reads.
    /// </summary>
    public bool AllowClientTools { get; init; }

    /// <summary>Gets the decks that a workspace can start from. The value is a copy that no caller can change.</summary>
    public IReadOnlyList<WorkspaceTemplate> Templates
    {
        get;
        init => field = value is null ? null! : Array.AsReadOnly<WorkspaceTemplate>([.. value]);
    } = [];

    /// <summary>
    /// Gets how decks are opened: the resource limits, which are <see cref="ResourceLimits.Untrusted"/> with files of up to 512 MiB, the layout services and the
    /// undo history. Every principal has a session of its own; <see cref="PresentationSessionOptions.MaxOpenDecks"/> is the most workspaces that one principal
    /// has in memory at once, and the one that was not used for the longest time is saved and leaves the memory first.
    /// </summary>
    public PresentationSessionOptions Session { get; init; } = new()
    {
        MaxOpenDecks = DefaultMaxOpenWorkspaces,
        LintRules = ExportLintModules.All,
        Limits = ResourceLimits.Untrusted with { MaxInputBytes = MaxDeckBytes },
    };

    /// <summary>
    /// Gets where the images of slides are kept that the canvas has drawn (FR-AGT-162), or <see langword="null"/>, the default: every image is drawn when it is asked for. A
    /// <see cref="MemoryRenderCacheStore"/> or a store of the application serves all workspaces, because the key of an image is a hash of what it shows. The canvas gives the same
    /// bytes with and without it, and a store that fails counts as an empty one. The caller stays the owner of the store. Pictures of a change that waits for an approval are not
    /// kept there.
    /// </summary>
    public IRenderCacheStore? RenderCache { get; init; }

    /// <summary>Gets the bounds on sizes, counts and times.</summary>
    public AgentHostLimits Limits { get; init; } = AgentHostLimits.Default;

    /// <summary>Gets the clock. The host reads the time from nowhere else (FR-AGT-008).</summary>
    public TimeProvider TimeProvider { get; init; } = TimeProvider.System;

    /// <summary>Gets the source of the IDs; <see cref="RandomIdSource"/> by default.</summary>
    public IIdSource IdSource { get; init; } = RandomIdSource.Instance;

    /// <inheritdoc/>
    public override void Validate()
    {
        RequireNotNull(ChatClientFactory, nameof(ChatClientFactory));
        RequireNotNull(WorkspaceStore, nameof(WorkspaceStore));
        RequireNotNull(ThreadStore, nameof(ThreadStore));
        RequireNotNull(ArtifactStore, nameof(ArtifactStore));
        RequireNotNull(Approval, nameof(Approval));
        Approval.Validate();
        RequireNotNull(Budget, nameof(Budget));
        Budget.Validate();
        if (!Enum.IsDefined(Reasoning))
        {
            ThrowInvalid(nameof(Reasoning), "The value is not one of ReasoningPolicy.");
        }

        RequireNotNull(Context, nameof(Context));
        Context.Validate();
        RequireNotNull(Limits, nameof(Limits));
        Limits.Validate();
        RequireNotNull(Session, nameof(Session));
        Session.Validate();
        RequireNotNull(TimeProvider, nameof(TimeProvider));
        RequireNotNull(IdSource, nameof(IdSource));
        ValidateTemplates();
        ValidateTools();
    }

    private void ValidateTemplates()
    {
        RequireNotNull(Templates, nameof(Templates));
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (WorkspaceTemplate template in Templates)
        {
            if (template is null || !HostText.IsName(template.Id))
            {
                ThrowInvalid(nameof(Templates), "The ID of a template has 1 to 128 letters, digits, '-', '_' and '.'.");
            }

            if (!ids.Add(template.Id))
            {
                ThrowInvalid(nameof(Templates), "Two templates have the ID '" + template.Id + "'.");
            }

            if (string.IsNullOrWhiteSpace(template.Name) || template.Open is null)
            {
                ThrowInvalid(nameof(Templates), "The template '" + template.Id + "' needs a name and a function that opens it.");
            }
        }
    }

    private void ValidateTools()
    {
        RequireNotNull(Tools, nameof(Tools));
        RequireNotNull(ExtraTools, nameof(ExtraTools));
        RequireNotNull(ExportSecrets, nameof(ExportSecrets));
        if (Tools.Exporter is not null || Tools.ExportHost is not null)
        {
            ThrowInvalid(nameof(Tools), "The host exports into the artifacts of the workspace: leave Tools.Exporter and Tools.ExportHost empty.");
        }

        Tools.Validate();
        if (Tools.Session is not null)
        {
            ThrowInvalid(nameof(Tools), "The host chooses the session for each principal: leave Tools.Session empty.");
        }

        if (Tools.Approval is not null)
        {
            ThrowInvalid(nameof(Tools), "The host asks for approvals by its own policy: set Approval instead of Tools.Approval.");
        }

        if (Tools.Origin is not null)
        {
            ThrowInvalid(nameof(Tools), "The host sets the origin of a change from the request: leave Tools.Origin empty.");
        }

        // A tool that came in this way would look like one of PowerSharp and pass the rules for extra tools (FR-AGT-110).
        if (Tools.AdditionalTools.Count > 0)
        {
            ThrowInvalid(nameof(Tools), "Give further tools in ExtraTools instead of Tools.AdditionalTools.");
        }

        RequireNotNull(TrustedTools, nameof(TrustedTools));
        foreach (string name in TrustedTools)
        {
            if (!ExtraTools.Any(tool => tool?.Name == name))
            {
                ThrowInvalid(nameof(TrustedTools), "TrustedTools names a tool that is not one of ExtraTools.");
            }
        }

        using var session = new PresentationSession(Session);
        ExportHostServices exports = CheckExports();
        Check(nameof(ExtraTools), FeatureToolSet.AddTo(new ToolsetOptions { Session = session, AdditionalTools = ExtraTools, Exporter = ExportService.Exporter, ExportHost = exports }));
        Check(nameof(Tools), FeatureToolSet.AddTo(Tools with { Session = session, Exporter = ExportService.Exporter, ExportHost = exports }));
    }

    /// <summary>Gets the names of the tools of every run. The settings are valid.</summary>
    internal IReadOnlyList<string> GetToolNames()
    {
        using var session = new PresentationSession(Session);
        ToolsetOptions tools = Tools with { Session = session, Exporter = ExportService.Exporter, ExportHost = CheckExports() };
        return Array.AsReadOnly<string>(
        [
            .. PowerSharpTools.Create(FeatureToolSet.AddTo(tools)).Concat(ExtraTools).Select(static tool => tool.Name).Concat(HostToolRegistry.Names).Order(StringComparer.Ordinal),
        ]);
    }

    /// <summary>Gets the names that no tool of a client may have: those of the tools of PowerSharp and of the application, also when a run is not offered them, and those of the host.</summary>
    internal IReadOnlyList<string> GetTakenToolNames()
    {
        using var session = new PresentationSession(Session);
        var all = new ToolsetOptions { Session = session, AdditionalTools = ExtraTools, IncludeReportTools = true, Exporter = ExportService.Exporter, ExportHost = CheckExports() };
        return [.. PowerSharpTools.Create(all).Select(static tool => tool.Name), .. FeatureToolSet.Names, .. HostToolRegistry.Names];
    }

    private static ExportHostServices CheckExports()
    {
        return new ExportHostServices(NoOutputs.Instance, ExportSecretResolvers.None);
    }

    private static void Check(string name, ToolsetOptions tools)
    {
        try
        {
            _ = PowerSharpTools.Create(tools);
        }
        catch (ArgumentException exception)
        {
            // The message names the tool: a name twice, a tool that is null, or a filter for a tool that does not exist.
            ThrowInvalid(name, exception.Message);
        }
    }

    // The names of the tools are checked with it; it exports nothing.
    private sealed class NoOutputs : IExportOutputResolver
    {
        internal static NoOutputs Instance { get; } = new();

        public ValueTask<ExportOutputTarget?> ResolveAsync(string target, bool overwrite, CancellationToken ct)
        {
            return ValueTask.FromResult<ExportOutputTarget?>(null);
        }
    }
}
