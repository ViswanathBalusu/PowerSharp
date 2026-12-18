// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formats.Conversion;

namespace PowerSharp;

public sealed partial class Presentation
{
    private static readonly ConversionReport s_emptyLoadReport = new(DocumentFormat.Unknown, DocumentFormat.Unknown, []);

    private ConversionReport _loadReport = s_emptyLoadReport;

    /// <summary>
    /// Gets the load-side conversion report (spec 22 IR-PPT-004, IR-ODP-004): the records of the source file that the model cannot hold and the
    /// approximations that the reader applied, with feature keys, codes and refs. It is filled by the binary PowerPoint and the OpenDocument
    /// readers when <c>ReportConversion</c> of their load options is set; it is an empty report (no losses) for a presentation that was made
    /// by <c>Create</c>, that came from another format, or that was loaded with <c>ReportConversion</c> off. Never <see langword="null"/>.
    /// </summary>
    public ConversionReport LoadReport => _loadReport;

    /// <summary>Stores the load-side report; the format readers call it once the model is built. The report does not change <see cref="Version"/>.</summary>
    /// <param name="report">The report.</param>
    /// <exception cref="ArgumentNullException"><paramref name="report"/> is <see langword="null"/>.</exception>
    internal void SetLoadReport(ConversionReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        _loadReport = report;
    }
}
