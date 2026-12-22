// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.Rendering.Export;

namespace PowerSharp.Export.Web;

/// <summary>The result of a web export.</summary>
/// <param name="Summary">The pages, bytes and diagnostics.</param>
/// <param name="Files">The files in the order in which they were created; empty for an export to one stream.</param>
/// <param name="ContentSecurityPolicy">A policy for the <c>Content-Security-Policy</c> header that allows exactly what the pages need.</param>
public sealed record WebExportResult(ExportSummary Summary, IReadOnlyList<string> Files, string ContentSecurityPolicy)
{
    /// <summary>Gets how often hooks wrote markup with <see cref="IHtmlBuilder.TrustedHtml"/>, which is not checked and which the policy does not allow for.</summary>
    public int TrustedHtmlFragments { get; init; }
}
