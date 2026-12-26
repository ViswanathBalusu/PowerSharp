// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Conversion;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Export;
using PowerSharp.Rendering.Lint;

namespace PowerSharp.Cli.Commands;

/// <summary>The linter and the operations engine as the tools of <c>PowerSharp.Ai</c> have them, so that the results are the same (FR-LOW-157).</summary>
internal sealed class DeckTools : IDisposable
{
    private readonly LayoutMeasurement _measurement;

    public DeckTools(CommandContext context)
    {
        _measurement = new LayoutMeasurement(context.Options.ToExecution().Own(new RenderOptions()));
        LintRuleRegistryBuilder rules = new LintRuleRegistryBuilder().AddCore().Add(new RenderingLintModule(_measurement));
        foreach (ILintRuleModule module in ExportLintModules.All)
        {
            rules = rules.Add(module);
        }

        Linter = new DeckLinter(rules.Build());
        Engine = new OperationEngine(ImportOperations.Registry, null, Linter);
    }

    /// <summary>Gets the linter.</summary>
    public DeckLinter Linter { get; }

    /// <summary>Gets the engine.</summary>
    public OperationEngine Engine { get; }

    /// <summary>Applies a batch.</summary>
    public ApplyResult Apply(CommandContext context, Presentation presentation, ApplyRequest request)
    {
        return Engine.Apply(presentation, new ApplyRequest(request.Operations, request.Options with { Layout = RenderingLayoutServices.Default }), context.Token);
    }

    public void Dispose()
    {
        _measurement.Dispose();
    }
}
