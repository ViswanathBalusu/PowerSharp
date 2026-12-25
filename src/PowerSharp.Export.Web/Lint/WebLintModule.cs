// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.AgentInterface.Lint;

namespace PowerSharp.Export.Web.Lint;

/// <summary>
/// The rules of the profiles <c>export:html</c>, <c>export:html5</c> and <c>export:gif</c> that need the web writers (spec 30 section 12.4): PSL3001, PSL3005 and PSL3006. Register it next to the other modules with
/// <see cref="LintRuleRegistryBuilder.Add"/>; without it a run with a profile notes that the rules are not there.
/// </summary>
public sealed class WebLintModule : ILintRuleModule
{
    /// <inheritdoc/>
    public string Name => "PowerSharp.Export.Web";

    /// <inheritdoc/>
    public IReadOnlyList<ILintRule> Rules { get; } = [new AnimationFallbackRule(), new GifBudgetRule(), new WebFontFallbackRule()];
}
