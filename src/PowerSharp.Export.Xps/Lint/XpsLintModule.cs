// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.AgentInterface.Lint;

namespace PowerSharp.Export.Xps.Lint;

/// <summary>
/// The rules of the profile <c>export:xps</c> that need the XPS writer (spec 28 section 12.3): PSL2801. Register it next to the other modules with <see cref="LintRuleRegistryBuilder.Add"/>; without it a run with the
/// profile notes that the rule is not there.
/// </summary>
public sealed class XpsLintModule : ILintRuleModule
{
    /// <inheritdoc/>
    public string Name => "PowerSharp.Export.Xps";

    /// <inheritdoc/>
    public IReadOnlyList<ILintRule> Rules { get; } = [new XpsRasterizationRule()];
}
