// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Rendering.Export;

namespace PowerSharp.Export.Svg;

/// <summary>Exports one slide as an SVG document through <see cref="IPageExporter"/> (spec 29 IR-SVG-006).</summary>
public sealed class SvgPageExporter : IPageExporter
{
    private readonly SvgExportOptions _options;
    private readonly int _position;

    /// <summary>Creates an exporter.</summary>
    /// <param name="options">The options; <see langword="null"/> for <see cref="SvgExportOptions.Default"/>.</param>
    /// <param name="slidePosition">The 1-based position of the slide to export.</param>
    /// <exception cref="ArgumentException">The options are not valid.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="slidePosition"/> is below 1.</exception>
    public SvgPageExporter(SvgExportOptions? options = null, int slidePosition = 1)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(slidePosition, 1);
        _options = options ?? SvgExportOptions.Default;
        _options.Validate();
        _position = slidePosition;
    }

    /// <inheritdoc/>
    public string Format => "svg";

    /// <inheritdoc/>
    public void Export(Presentation presentation, Stream output)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(_position, presentation.Slides.Count, nameof(presentation));
        _ = presentation.Slides[_position - 1].SaveAsSvg(output, _options);
    }

    /// <inheritdoc/>
    public async ValueTask ExportAsync(Presentation presentation, Stream output, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(_position, presentation.Slides.Count, nameof(presentation));
        using var document = new MemoryStream();
        _ = presentation.Slides[_position - 1].SaveAsSvg(document, _options, cancellationToken);
        document.Position = 0;
        await document.CopyToAsync(output, cancellationToken).ConfigureAwait(false);
    }
}
