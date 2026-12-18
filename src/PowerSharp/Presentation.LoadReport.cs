// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formats.Conversion;
using PowerSharp.Formats.Pptx;

namespace PowerSharp;

public sealed partial class Presentation
{
    private LoadReport _loadReport = LoadReport.Empty;

    /// <summary>
    /// Gets what the load that made this presentation did besides building the model (spec 21 FR-PPTX-242, decision D-154): the repairs that the reader
    /// performed, how much content it preserved, the parts it left to be parsed on demand, how long each stage took, and, in
    /// <see cref="Formats.Pptx.LoadReport.Conversion"/>, the load-side conversion report of the binary PowerPoint and OpenDocument readers (spec 22 IR-PPT-004,
    /// IR-ODP-004). It is <see cref="Formats.Pptx.LoadReport.Empty"/> for a presentation that was made by <c>Create</c> or that was loaded by a reader that does
    /// not report. Never <see langword="null"/>.
    /// </summary>
    public LoadReport LoadReport => _loadReport;

    /// <summary>Stores the report of a PPTX load; the reader calls it once the model is built. The report does not change <see cref="Version"/>.</summary>
    /// <param name="report">The report.</param>
    /// <exception cref="ArgumentNullException"><paramref name="report"/> is <see langword="null"/>.</exception>
    internal void SetLoadReport(LoadReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        _loadReport = report;
    }

    /// <summary>
    /// Stores the load-side conversion report of a binary PowerPoint or OpenDocument load as <see cref="Formats.Pptx.LoadReport.Conversion"/>, keeping the
    /// rest of the load report; the format readers call it once the model is built. The report does not change <see cref="Version"/>.
    /// </summary>
    /// <param name="report">The report.</param>
    /// <exception cref="ArgumentNullException"><paramref name="report"/> is <see langword="null"/>.</exception>
    internal void SetConversionReport(ConversionReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        _loadReport = _loadReport.WithConversion(report);
    }
}
