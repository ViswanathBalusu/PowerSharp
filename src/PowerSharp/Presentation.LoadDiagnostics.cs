// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp;

public sealed partial class Presentation
{
    private DiagnosticSummary _loadDiagnostics = DiagnosticSummary.Empty;

    /// <summary>
    /// Gets what the load that made this presentation reported: one entry per code with its severity, count and first diagnostic (spec 05 FR-DIA-048). It is
    /// <see cref="DiagnosticSummary.Empty"/> for a presentation that was made by <c>Create</c> without a template. It does not change after the load.
    /// </summary>
    public DiagnosticSummary LoadDiagnostics => _loadDiagnostics;

    /// <summary>Stores the summary of the load; the reader calls it once the model is built. It does not change <see cref="Version"/>.</summary>
    /// <param name="summary">The frozen summary.</param>
    internal void SetLoadDiagnostics(DiagnosticSummary summary)
    {
        ArgumentNullException.ThrowIfNull(summary);
        _loadDiagnostics = summary;
    }
}
