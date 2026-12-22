// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Rendering.Export;

namespace PowerSharp.Export.Pdf;

/// <summary>The PDF export as an exporter that code can use without knowing the format (IR-PDF-006). Create it and pass it on; nothing is registered.</summary>
/// <remarks>The type is immutable and can be used by several threads at the same time.</remarks>
public sealed class PdfPageExporter : IPageExporter
{
    private readonly PdfExportOptions _options;

    /// <summary>Initializes a new instance.</summary>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <exception cref="ArgumentException">An option is out of range.</exception>
    public PdfPageExporter(PdfExportOptions? options = null)
    {
        _options = options ?? new PdfExportOptions();
        _options.Validate();
    }

    /// <summary>Gets the name of the format, <c>pdf</c>.</summary>
    public string Format => "pdf";

    /// <inheritdoc/>
    public void Export(Presentation presentation, Stream output)
    {
        _ = presentation.SaveAsPdf(output, _options);
    }

    /// <inheritdoc/>
    public async ValueTask ExportAsync(Presentation presentation, Stream output, CancellationToken cancellationToken)
    {
        _ = await presentation.SaveAsPdfAsync(output, _options, cancellationToken).ConfigureAwait(false);
    }
}
