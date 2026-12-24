// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Microsoft.Extensions.AI;
using PowerSharp.Ai;

namespace PowerSharp.Agents;

/// <summary>
/// The tools of a run (FR-AGT-094): those of PowerSharp on the deck of the workspace, filtered by the settings of the host, and the extra tools of the host. None of
/// PowerSharp's tools reads or writes files, uses the network, runs code or starts a process (FR-AGT-108).
/// </summary>
internal sealed class RunToolSet : IDisposable
{
    // It makes another deck, which a workspace does not take yet, so every call of it would fail.
    private const string BuildName = "build_from_outline";

    private readonly PresentationSession _session;
    private readonly Dictionary<string, AIFunction> _tools = new(StringComparer.Ordinal);

    internal RunToolSet(AgentHostOptions options, ISharedDecks decks, HostApprovalHandler approval)
    {
        _session = new PresentationSession(options.Session, decks);
        ToolsetOptions tools = options.Tools with { Session = _session, Approval = approval, ApprovalScope = ApprovalScope.EveryChange };
        foreach (AIFunction tool in PowerSharpTools.Create(tools).Where(tool => tool.Name != BuildName).Concat(options.ExtraTools))
        {
            _tools.Add(tool.Name, tool);
        }

        // Ordered by name, so that the beginning of a request is the same in every run.
        Declarations = [.. _tools.Values.OrderBy(tool => tool.Name, StringComparer.Ordinal).Select(tool => new Declaration(tool))];
    }

    /// <summary>Gets what the model is told of the tools. A chat client cannot call them: the declarations do not lead to the functions (FR-AGT-093).</summary>
    internal IReadOnlyList<AITool> Declarations { get; }

    internal PresentationSession Session => _session;

    internal AIFunction? Find(string name)
    {
        return _tools.GetValueOrDefault(name);
    }

    public void Dispose()
    {
        _session.Dispose();
    }

    private sealed class Declaration(AIFunction tool) : AIFunctionDeclaration
    {
        // Copies: the tool itself is not reachable from here.
        public override string Name { get; } = tool.Name;

        public override string Description { get; } = tool.Description;

        public override JsonElement JsonSchema { get; } = tool.JsonSchema;

        public override JsonElement? ReturnJsonSchema { get; } = tool.ReturnJsonSchema;
    }
}
