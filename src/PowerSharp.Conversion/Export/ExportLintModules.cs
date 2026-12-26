// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Threading;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.Export.Svg.Lint;
using PowerSharp.Export.Web.Lint;
using PowerSharp.Export.Xps.Lint;

namespace PowerSharp.Conversion;

/// <summary>
/// The lint rules that the exporters bring along (spec 27 section 12.5). They run only under a profile of <see cref="LintOptions.Profile"/>, such as <c>export:xps</c>; a host adds them to its linter next to the
/// rules of the library and of the renderer.
/// </summary>
public static class ExportLintModules
{
    /// <summary>Gets the modules.</summary>
    public static IReadOnlyList<ILintRuleModule> All => LazyInitializer.EnsureInitialized(ref field, static () => [new XpsLintModule(), new SvgLintModule(), new WebLintModule()]);
}
