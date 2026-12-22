// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Rendering.Export;

namespace PowerSharp.Export.Xps;

/// <summary>Exports a presentation as an XPS package through <see cref="IPageExporter"/> (spec 28 IR-XPS-004).</summary>
public sealed class XpsPageExporter : IPageExporter
{
    private readonly XpsExportOptions _options;

    /// <summary>Creates an exporter.</summary>
    /// <param name="options">The options; <see langword="null"/> for the defaults.</param>
    /// <exception cref="ArgumentException">The options are not valid.</exception>
    public XpsPageExporter(XpsExportOptions? options = null)
    {
        _options = options ?? new XpsExportOptions();
        _options.Validate();
    }

    /// <inheritdoc/>
    public string Format => "xps";

    /// <inheritdoc/>
    public void Export(Presentation presentation, Stream output)
    {
        _ = presentation.SaveAsXps(output, _options);
    }

    /// <inheritdoc/>
    public async ValueTask ExportAsync(Presentation presentation, Stream output, CancellationToken cancellationToken)
    {
        _ = await presentation.SaveAsXpsAsync(output, _options, cancellationToken).ConfigureAwait(false);
    }
}
