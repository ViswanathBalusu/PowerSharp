// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.AI;
using PowerSharp.Ai;
using PowerSharp.Ai.Export;
using PowerSharp.Conversion;
using PowerSharp.Mcp.Apps;
using PowerSharp.Mcp.Auth;
using PowerSharp.Mcp.Client;
using PowerSharp.Mcp.Hosting;
using PowerSharp.Mcp.Sandbox;

namespace PowerSharp.Mcp.Server;

/// <summary><c>tools/list</c> and <c>tools/call</c> (FR-AIS-111): the tools of <see cref="PowerSharpTools"/> and the session tools.</summary>
internal sealed class ToolHandler
{
    // The tools that write files.
    private static readonly HashSet<string> s_exports = new(StringComparer.Ordinal) { "save_presentation", ExportTool.ToolName };

    // The tools that can take long (FR-AIS-117), imports among them.
    private static readonly HashSet<string> s_long = new(
        ["render_contact_sheet", "build_from_outline", "import_markdown", "describe_import_source", "import_deck_as_code", ExportTool.ToolName, .. Ai.FeatureTools.Names], StringComparer.Ordinal);

    private readonly ModelSource _model;
    private readonly RequestStateProtector _protector;
    private readonly ProposalStore _proposals;
    private readonly Dictionary<string, ToolGroup> _groups;
    private readonly Dictionary<string, string[]> _required;
    private readonly ToolsetOptions _options;
    private readonly SandboxProvider _sandboxes;
    private readonly SessionLimits _limits;
    private readonly AuditLog? _audit;
    private readonly UnattendedApprovalHandler _unattended;

    // The tools of a session live as long as the session.
    private readonly ConditionalWeakTable<PresentationSession, Toolset> _toolsets = [];

    /// <summary>Initializes the handler. Wrong settings of the tools show now, and not at the first call.</summary>
    /// <exception cref="ArgumentException">The settings name a tool that does not exist, or two tools have the same name.</exception>
    internal ToolHandler(
        ToolsetOptions options, SandboxProvider sandboxes, SessionLimits limits, AuditLog? audit, RequestStateProtector protector, ProposalStore proposals, ModelSource model)
    {
        _model = model;
        _protector = protector;
        _proposals = proposals;
        _limits = limits;
        _audit = audit;
        _options = options;
        _sandboxes = sandboxes;
        _unattended = new UnattendedApprovalHandler(s_exports, sandboxes.MayOverwrite);
        using var probe = new PresentationSession();
        Dictionary<string, AIFunction> tools = Create(probe).ByName;
        _required = tools.ToDictionary(static tool => tool.Key, static tool => RequiredOf(tool.Value.JsonSchema), StringComparer.Ordinal);
        _groups = tools.ToDictionary(
            static tool => tool.Key,
            static tool => s_exports.Contains(tool.Key) ? ToolGroup.Export : tool.Value is PowerSharpToolFunction { Annotations.ReadOnly: true } ? ToolGroup.Read : ToolGroup.Write,
            StringComparer.Ordinal);
    }

    /// <summary>Gets the group of a tool. Nobody knows what a tool of the host does, nor one that does not exist, so they count as writing.</summary>
    internal ToolGroup GroupOf(string name)
    {
        return _groups.GetValueOrDefault(name, ToolGroup.Write);
    }

    /// <summary>Finds a file that the session exported.</summary>
    internal ExportedFile? FindExport(PresentationSession session, string uri)
    {
        return ToolsOf(session).Exports.Find(uri);
    }

    /// <summary>Gets whether calls of a tool can become tasks.</summary>
    internal bool IsLong(string name)
    {
        return s_long.Contains(name) && _groups.ContainsKey(name);
    }

    /// <summary>Gets whether a call becomes a task. A call that may have a question for the client does not: questions come before a task.</summary>
    /// <param name="name">The name of the tool.</param>
    /// <param name="caller">The caller.</param>
    /// <param name="arguments">The arguments of the call.</param>
    internal bool RunsAsTask(string name, McpCaller caller, IReadOnlyDictionary<string, JsonElement> arguments)
    {
        if (!IsLong(name))
        {
            return false;
        }

        if (caller.RequestState is not null)
        {
            // A feature asks once, before its long part. With the answer there is nothing left to ask.
            return Ai.FeatureTools.Names.Contains(name, StringComparer.Ordinal) && caller.Answers.ContainsKey(ElicitationApprovalHandler.Approval);
        }

        return !caller.CanElicit || !(IsIncomplete(name, arguments) || MayAskForApproval(name, arguments));
    }

    private bool IsIncomplete(string name, IReadOnlyDictionary<string, JsonElement> arguments)
    {
        return _required[name].Any(required => !arguments.ContainsKey(required));
    }

    private bool MayAskForApproval(string name, IReadOnlyDictionary<string, JsonElement> arguments)
    {
        return GroupOf(name) != ToolGroup.Read
            && (_options.ApprovalScope == ApprovalScope.EveryChange
                || (arguments.TryGetValue("output", out JsonElement output) && output.ValueKind == JsonValueKind.Object && IsTrue(output, "overwrite"))
                || Ai.FeatureTools.Asks(name, flag => arguments.TryGetValue(flag, out JsonElement value) && value.ValueKind == JsonValueKind.True));
    }

    private static bool IsTrue(JsonElement value, string member)
    {
        return value.TryGetProperty(member, out JsonElement flag) && flag.ValueKind == JsonValueKind.True;
    }

    private static string[] RequiredOf(JsonElement schema)
    {
        return schema.ValueKind == JsonValueKind.Object && schema.TryGetProperty("required", out JsonElement required) && required.ValueKind == JsonValueKind.Array
            ? [.. required.EnumerateArray().Where(static name => name.ValueKind == JsonValueKind.String).Select(static name => name.GetString()!)]
            : [];
    }

    internal McpPage<McpTool> List(PresentationSession session, string? cursor, int pageSize = CacheMetadata.PageSize)
    {
        // The tools and their texts are the same for everybody; only the session behind them differs.
        return CacheMetadata.Page(ToolsOf(session).Descriptions, cursor, CacheMetadata.Shared, pageSize);
    }

    internal async ValueTask<McpToolResult> CallAsync(
        SessionLease lease, McpCaller caller, string name, IEnumerable<KeyValuePair<string, JsonElement>> arguments, CancellationToken cancellationToken)
    {
        if (!ToolsOf(lease.Session).ByName.TryGetValue(name, out AIFunction? function))
        {
            if (_model.Unconfigured(name) is { } unconfigured)
            {
                return ErrorMapping.ToResult(ToolOutcome.Failure(unconfigured));
            }

            throw ErrorMapping.UnknownTool(name);
        }

        var given = new Dictionary<string, JsonElement>(arguments, StringComparer.Ordinal);
        IEnumerable<KeyValuePair<string, object?>> values = given.Select(static item => KeyValuePair.Create(item.Key, (object?)item.Value));
        if (function is not PowerSharpToolFunction tool)
        {
            return await RunAsync(
                lease, function, given, () => _limits.RunAsync(token => CallAddedAsync(function, values, token), static result => result.IsError, ErrorMapping.ToResult, cancellationToken), cancellationToken).ConfigureAwait(false);
        }

        ProgressBridge? progress = caller.Progress is { } send ? new ProgressBridge(send) : null;
        ElicitationApprovalHandler? asking = null;
        if (caller.CanElicit || caller.RequestState is not null)
        {
            asking = new ElicitationApprovalHandler(_protector, _proposals, caller, name, given);
            try
            {
                given = asking.Complete(given, tool.JsonSchema);
            }
            catch (ToolFailureException failure)
            {
                return ErrorMapping.ToResult(ToolOutcome.Failure(failure.Error));
            }

            if (asking.FindStale(lease.Session.GetDecks()) is { } stale)
            {
                return ErrorMapping.ToResult(ToolOutcome.Failure(stale));
            }

            values = given.Select(static item => KeyValuePair.Create(item.Key, (object?)item.Value));
        }

        // Without the capability the approval is that of the host, also when a state comes along. Without one, a caller from another machine is refused.
        IApprovalHandler? approval = !caller.CanElicit || asking is null ? (caller.IsRemote && _options.Approval is null ? _unattended : null) : _options.Approval is IApprovalTriage triage ? new TriagedApprovalHandler(triage, asking) : asking;
        bool asksPerson = asking is not null && caller.CanElicit;
        var context = new ToolCallContext
        {
            Approval = approval,
            AsksPerson = asksPerson,
            Principal = caller.Principal,
            Progress = progress,
            Proposal = asksPerson ? asking!.Proposal : null,
            Keep = asksPerson ? proposal => asking!.Proposal = proposal : null,
        };
        progress?.Start();
        return await RunAsync(
            lease,
            tool,
            given,
            async () =>
            {
                ToolOutcome outcome = await _limits.RunAsync(token => tool.CallAsync(values, context, token), cancellationToken, _model.ExtraTimeOf(name)).ConfigureAwait(false);
                return ErrorMapping.ToResult(outcome) with
                {
                    Images = [.. outcome.Images.Select(static image => new McpImage(image.Data, image.MediaType))],
                    Links = caller.KnowsResourceLinks ? LinksOf(name, outcome, ToolsOf(lease.Session).Exports) : [],
                };
            },
            cancellationToken).ConfigureAwait(false);
    }

    // Runs a call and writes it into the log.
    private async ValueTask<McpToolResult> RunAsync(
        SessionLease lease, AIFunction tool, IReadOnlyDictionary<string, JsonElement> arguments, Func<ValueTask<McpToolResult>> call, CancellationToken cancellationToken)
    {
        AuditLog? audit = _audit is not null && AuditLog.Covers(tool, arguments) ? _audit : null;
        McpToolResult result;
        try
        {
            result = await call().ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            audit?.Write(lease.Id, tool.Name, arguments, null);
            throw;
        }

        // What was done is in the log even when nobody waits for the answer any more.
        audit?.Write(lease.Id, tool.Name, arguments, result);
        cancellationToken.ThrowIfCancellationRequested();
        return result;
    }

    private static List<McpResource> LinksOf(string tool, ToolOutcome outcome, ExportLinks exports)
    {
        var links = new List<McpResource>();
        if (outcome.Deck is not { } deck)
        {
            return links;
        }

        if (outcome.Images.Count > 0 && outcome.Slide is { } slide)
        {
            links.Add(ResourceHandler.ImageLink(deck, slide.Scope.Id));
        }

        if (LinkOf(outcome) is { } export && exports.Find(export) is { } file)
        {
            links.Add(ResourceHandler.ExportLink(export, file));
        }

        // The document cannot be cut, so the result is an error when it is too large. The resource has all of it.
        if (outcome.IsError && tool == ExportDeckAsCodeToolFunction.ToolName)
        {
            links.Add(ResourceHandler.CodeLink(deck));
        }

        // What did not fit into the result is in the resource, which has no budget.
        if (outcome.Images.Count == 0 && outcome.IsStructured && JsonElement.Parse(outcome.Json, new JsonDocumentOptions { MaxDepth = 1024 }).TryGetProperty("truncated", out JsonElement cut) && cut.ValueKind == JsonValueKind.True)
        {
            links.Add(ResourceHandler.ViewLink(deck));
        }

        return links;
    }

    // The link in the result of an export, or null.
    private static string? LinkOf(ToolOutcome outcome)
    {
        return outcome.IsStructured
            && JsonElement.Parse(outcome.Json, new JsonDocumentOptions { MaxDepth = 1024 }).TryGetProperty("output", out JsonElement output)
            && output.ValueKind == JsonValueKind.Object && output.TryGetProperty("link", out JsonElement link) && link.ValueKind == JsonValueKind.String
            ? link.GetString()
            : null;
    }

    // A tool of the host: its result is whatever a function returns.
    private async ValueTask<McpToolResult> CallAddedAsync(AIFunction function, IEnumerable<KeyValuePair<string, object?>> arguments, CancellationToken cancellationToken)
    {
        try
        {
            var values = new AIFunctionArguments();
            foreach ((string name, object? value) in arguments)
            {
                values[name] = value;
            }

            object? result = await function.InvokeAsync(values, cancellationToken).ConfigureAwait(false);
            IEnumerable<AIContent> contents = result switch
            {
                AIContent content => [content],
                IEnumerable<AIContent> several => several,
                _ => [],
            };
            var images = new List<McpImage>();
            var text = new StringBuilder();
            foreach (AIContent content in contents)
            {
                if (content is DataContent data && data.HasTopLevelMediaType("image"))
                {
                    images.Add(new McpImage(data.Data, data.MediaType));
                }
                else if (content is TextContent part)
                {
                    _ = text.Append(part.Text);
                }
            }

            string shown = result switch
            {
                AIContent or IEnumerable<AIContent> => text.ToString(),
                string plain => plain,
                JsonElement { ValueKind: JsonValueKind.String } plain => plain.GetString()!,
                JsonElement json => json.GetRawText(),
                _ => Convert.ToString(result, CultureInfo.InvariantCulture) ?? string.Empty,
            };
            return new McpToolResult(shown)
            {
                Images = images,
                Structured = function.ReturnJsonSchema is not null && result is JsonElement { ValueKind: JsonValueKind.Object } structured ? structured : null,
            };
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            return ErrorMapping.ToResult(exception, _options.UnexpectedError);
        }
    }

    private Toolset ToolsOf(PresentationSession session)
    {
        return _toolsets.GetValue(session, Create);
    }

    private Toolset Create(PresentationSession session)
    {
        ToolsetOptions withSession = _options with { Session = session };
        var links = new ExportLinks();
        if (_options.ExportHost is null)
        {
            // Without services of the host, exports go into the allowed directories, and no reference to a secret resolves.
            withSession = withSession with
            {
                ExportHost = new ExportHostServices(new ExportOutputs(_sandboxes, _options.Approval, links), ExportSecretResolvers.None) { MaxOutputBytes = SessionLimits.MaxFileBytes },
            };
        }

        withSession = EnhancementMcpTools.Include(withSession with { Exporter = _options.Exporter ?? ExportOperations.Default });
        IReadOnlyList<AIFunction> tools = PowerSharpTools.Create(withSession with { AdditionalTools = [.. SessionTools.Create(withSession, _sandboxes), .. _model.ToolsFor(withSession), .. _options.AdditionalTools] });
        return new Toolset(tools, links);
    }

    private sealed class Toolset
    {
        internal Toolset(IReadOnlyList<AIFunction> tools, ExportLinks exports)
        {
            Exports = exports;
            ByName = tools.ToDictionary(static tool => tool.Name, StringComparer.Ordinal);
            Descriptions = [.. tools.Select(Describe)];
        }

        internal Dictionary<string, AIFunction> ByName { get; }

        internal IReadOnlyList<McpTool> Descriptions { get; }

        internal ExportLinks Exports { get; }

        private static McpTool Describe(AIFunction tool)
        {
            var own = tool as PowerSharpToolFunction;

            // The protocol takes only objects as structured content, and clients check it: a schema of something else would promise too much.
            JsonElement? output = tool.ReturnJsonSchema is { ValueKind: JsonValueKind.Object } schema
                && schema.TryGetProperty("type", out JsonElement type) && type.ValueKind == JsonValueKind.String && type.ValueEquals("object")
                ? schema
                : null;
            return new McpTool(tool.Name, own?.Title ?? tool.Name, tool.Description, tool.JsonSchema, output, own?.Annotations, own is null ? null : Catalog.IconOfTool(tool.Name))
            {
                View = own is null ? null : ViewerToolMetadata.ViewOf(tool.Name),
            };
        }
    }
}
