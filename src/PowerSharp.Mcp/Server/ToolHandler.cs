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
using PowerSharp.Mcp.Auth;
using PowerSharp.Mcp.Hosting;
using PowerSharp.Mcp.Sandbox;

namespace PowerSharp.Mcp.Server;

/// <summary><c>tools/list</c> and <c>tools/call</c> (FR-AIS-111): the tools of <see cref="PowerSharpTools"/> and the session tools.</summary>
internal sealed class ToolHandler
{
    // The tools that write files. An export tool belongs in here as well.
    private static readonly HashSet<string> s_exports = new(StringComparer.Ordinal) { "save_presentation" };

    private readonly Dictionary<string, ToolGroup> _groups;
    private readonly ToolsetOptions _options;
    private readonly PathSandbox _sandbox;
    private readonly SessionLimits _limits;
    private readonly AuditLog? _audit;

    // The tools of a session live as long as the session.
    private readonly ConditionalWeakTable<PresentationSession, Toolset> _toolsets = [];

    /// <summary>Initializes the handler. Wrong settings of the tools show now, and not at the first call.</summary>
    /// <exception cref="ArgumentException">The settings name a tool that does not exist, or two tools have the same name.</exception>
    internal ToolHandler(ToolsetOptions options, PathSandbox sandbox, SessionLimits limits, AuditLog? audit)
    {
        _limits = limits;
        _audit = audit;
        _options = options;
        _sandbox = sandbox;
        using var probe = new PresentationSession();
        _groups = Create(probe).ByName.ToDictionary(
            static tool => tool.Key,
            static tool => s_exports.Contains(tool.Key) ? ToolGroup.Export : tool.Value is PowerSharpToolFunction { Annotations.ReadOnly: true } ? ToolGroup.Read : ToolGroup.Write,
            StringComparer.Ordinal);
    }

    /// <summary>Gets the group of a tool. Nobody knows what a tool of the host does, nor one that does not exist, so they count as writing.</summary>
    internal ToolGroup GroupOf(string name)
    {
        return _groups.GetValueOrDefault(name, ToolGroup.Write);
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
            throw ErrorMapping.UnknownTool(name);
        }

        var given = new Dictionary<string, JsonElement>(arguments, StringComparer.Ordinal);
        IEnumerable<KeyValuePair<string, object?>> values = given.Select(static item => KeyValuePair.Create(item.Key, (object?)item.Value));
        if (function is not PowerSharpToolFunction tool)
        {
            return await _limits.RunAsync(token => CallAddedAsync(function, values, token), static result => result.IsError, ErrorMapping.ToResult, cancellationToken).ConfigureAwait(false);
        }

        AuditLog? audit = _audit is not null && AuditLog.Covers(tool, given) ? _audit : null;
        ToolOutcome outcome;
        try
        {
            outcome = await _limits.RunAsync(token => tool.CallAsync(values, token), cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            audit?.Write(lease.Id, name, given, null);
            throw;
        }

        // What was done is in the log even when nobody waits for the answer any more.
        audit?.Write(lease.Id, name, given, outcome);
        cancellationToken.ThrowIfCancellationRequested();
        return ErrorMapping.ToResult(outcome) with
        {
            Images = [.. outcome.Images.Select(static image => new McpImage(image.Data, image.MediaType))],
            Links = caller.KnowsResourceLinks ? LinksOf(outcome) : [],
        };
    }

    private static List<McpResource> LinksOf(ToolOutcome outcome)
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

        // What did not fit into the result is in the resource, which has no budget.
        if (outcome.Images.Count == 0 && outcome.IsStructured && JsonElement.Parse(outcome.Json, new JsonDocumentOptions { MaxDepth = 1024 }).TryGetProperty("truncated", out JsonElement cut) && cut.ValueKind == JsonValueKind.True)
        {
            links.Add(ResourceHandler.ViewLink(deck));
        }

        return links;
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
        IReadOnlyList<AIFunction> tools = PowerSharpTools.Create(withSession with { AdditionalTools = [.. SessionTools.Create(withSession, _sandbox), .. _options.AdditionalTools] });
        return new Toolset(tools);
    }

    private sealed class Toolset
    {
        internal Toolset(IReadOnlyList<AIFunction> tools)
        {
            ByName = tools.ToDictionary(static tool => tool.Name, StringComparer.Ordinal);
            Descriptions = [.. tools.Select(Describe)];
        }

        internal Dictionary<string, AIFunction> ByName { get; }

        internal IReadOnlyList<McpTool> Descriptions { get; }

        private static McpTool Describe(AIFunction tool)
        {
            var own = tool as PowerSharpToolFunction;

            // The protocol takes only objects as structured content, and clients check it: a schema of something else would promise too much.
            JsonElement? output = tool.ReturnJsonSchema is { ValueKind: JsonValueKind.Object } schema
                && schema.TryGetProperty("type", out JsonElement type) && type.ValueKind == JsonValueKind.String && type.ValueEquals("object")
                ? schema
                : null;
            return new McpTool(tool.Name, own?.Title ?? tool.Name, tool.Description, tool.JsonSchema, output, own?.Annotations, own is null ? null : Catalog.IconOfTool(tool.Name));
        }
    }
}
