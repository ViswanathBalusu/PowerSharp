// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Microsoft.Extensions.AI;
using PowerSharp.Ai;

namespace PowerSharp.Agents;

/// <summary>
/// The tools of a run (FR-AGT-094): those of PowerSharp on the deck of the workspace, filtered by the settings of the host, the extra tools of the host, the host tools and those of the client. None of
/// PowerSharp's tools reads or writes files, uses the network, runs code or starts a process (FR-AGT-108).
/// </summary>
internal sealed class RunToolSet : IDisposable
{
    private readonly PresentationSession _session;
    private readonly Dictionary<string, AIFunctionDeclaration> _tools = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ExtraToolAdapter> _extra = new(StringComparer.Ordinal);

    internal RunToolSet(
        AgentHostOptions options, ISharedDecks decks, WorkspaceCatalog workspaces, AgentRun run, InteractionGate gate, RunExporter exporter, IReadOnlyList<ClientTool> clientTools,
        IChatClient chat, RedactionBinding? redaction)
    {
        _session = new PresentationSession(options.Session, decks);
        ToolsetOptions tools = options.Tools with
        {
            Session = _session,
            Approval = ClosedApprovalHandler.Instance,
            ApprovalScope = ApprovalScope.EveryChange,
            Exporter = exporter,
            ExportHost = exporter.CreateServices(),
        };
        foreach (AIFunction tool in PowerSharpTools.Create(FeatureToolSet.AddTo(tools, options, run, chat)).Concat(options.ExtraTools))
        {
            _tools.Add(tool.Name, tool);
        }

        foreach (AIFunction tool in options.ExtraTools)
        {
            _extra.Add(tool.Name, new ExtraToolAdapter(options, run, tool));
        }

        // The settings of the application filter its tools and those of PowerSharp. These belong to every run (FR-AGT-900, FR-AGT-901).
        foreach (HostTool tool in HostToolRegistry.Create(gate, workspaces, run))
        {
            _tools.Add(tool.Name, tool);
        }

        foreach (ClientTool tool in clientTools)
        {
            _tools.Add(tool.Name, tool);
        }

        // Ordered by name, so that the beginning of a request is the same in every run.
        Declarations = [.. _tools.Values.OrderBy(tool => tool.Name, StringComparer.Ordinal).Select(tool => new Declaration(tool, tool is ClientTool ? redaction : null))];
    }

    /// <summary>Gets what the model is told of the tools. A chat client cannot call them: the declarations do not lead to the functions (FR-AGT-093).</summary>
    internal IReadOnlyList<AITool> Declarations { get; }

    internal PresentationSession Session => _session;

    internal AIFunctionDeclaration? Find(string name)
    {
        return _tools.GetValueOrDefault(name);
    }

    /// <summary>Finds a tool of the application.</summary>
    internal ExtraToolAdapter? FindExtra(string name)
    {
        return _extra.GetValueOrDefault(name);
    }

    /// <summary>Tells whether the client executes a call: it names one of its tools, and the arguments are in order.</summary>
    internal bool IsForClient(ModelToolCall call)
    {
        return Find(call.Name) is ClientTool tool && tool.Check(call) is null;
    }

    public void Dispose()
    {
        _session.Dispose();
    }

    private sealed class Declaration(AIFunctionDeclaration tool, RedactionBinding? redaction) : AIFunctionDeclaration
    {
        // Copies: the tool itself is not reachable from here.
        public override string Name { get; } = tool.Name;

        public override string Description { get; } = redaction?.Redact(tool.Description) ?? tool.Description;

        public override JsonElement JsonSchema { get; } = redaction?.Redact(tool.JsonSchema) ?? tool.JsonSchema;

        public override JsonElement? ReturnJsonSchema { get; } = tool.ReturnJsonSchema;
    }
}
