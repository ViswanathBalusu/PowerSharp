// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.ComponentModel;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace PowerSharp.Rendering.Export;

/// <summary>
/// Exports the pages of a presentation to one stream in a fixed-layout or image format such as PDF, XPS, SVG or a
/// raster image (spec 01 section 5, IR-ARC-007).
/// </summary>
/// <remarks>
/// <para>
/// Every single-stream exporter implements this narrow interface so that the conversion layer and tests can drive
/// them uniformly. An exporter instance carries its own format options, which include the page selection (spec 27
/// section 3.3), so the interface does not repeat them. Exporters that write several files through an output
/// abstraction (HTML, SVG decks) have their own entry points; this interface covers the single-stream case.
/// </para>
/// <para>
/// An exporter does not change the presentation: exporting leaves <see cref="Presentation.Version"/> as it was. It
/// does not close the stream it is given.
/// </para>
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public interface IPageExporter
{
    /// <summary>
    /// Gets the name of the format this exporter produces, as a short lower-case invariant token such as
    /// <c>pdf</c>, <c>xps</c> or <c>svg</c>.
    /// </summary>
    string Format { get; }

    /// <summary>Exports <paramref name="presentation"/> to <paramref name="output"/>.</summary>
    /// <param name="presentation">The presentation to export.</param>
    /// <param name="output">The writable stream that receives the exported document. The exporter does not close it.</param>
    void Export(Presentation presentation, Stream output);

    /// <summary>Exports <paramref name="presentation"/> to <paramref name="output"/> asynchronously.</summary>
    /// <param name="presentation">The presentation to export.</param>
    /// <param name="output">The writable stream that receives the exported document. The exporter does not close it.</param>
    /// <param name="cancellationToken">A token that cancels the export.</param>
    /// <returns>A task that completes when the document has been written.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    ValueTask ExportAsync(Presentation presentation, Stream output, CancellationToken cancellationToken);
}
