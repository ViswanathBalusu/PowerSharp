// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Rendering.Export;

namespace PowerSharp.Export.Web;

/// <summary>Exports a presentation as one HTML page through <see cref="IPageExporter"/>.</summary>
public sealed class HtmlPageExporter : IPageExporter
{
    private readonly HtmlExportOptions _options;

    /// <summary>Creates an exporter.</summary>
    /// <param name="options">The options; <see langword="null"/> for the defaults.</param>
    /// <exception cref="ArgumentException">The options are not valid.</exception>
    public HtmlPageExporter(HtmlExportOptions? options = null)
    {
        _options = options ?? new HtmlExportOptions();
        _options.Validate();
    }

    /// <inheritdoc/>
    public string Format => "html";

    /// <inheritdoc/>
    public void Export(Presentation presentation, Stream output)
    {
        _ = presentation.SaveAsHtml(output, _options);
    }

    /// <inheritdoc/>
    public async ValueTask ExportAsync(Presentation presentation, Stream output, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(output);
        using var document = new MemoryStream();
        _ = presentation.SaveAsHtml(document, _options, cancellationToken);
        document.Position = 0;
        await document.CopyToAsync(output, cancellationToken).ConfigureAwait(false);
    }
}
