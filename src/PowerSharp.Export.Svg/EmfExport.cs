// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Threading;
using PowerSharp.Export.Svg.Emf;
using PowerSharp.Rendering.Export;
using PowerSharp.Shapes;

namespace PowerSharp.Export.Svg;

/// <summary>Writes slides, shapes and decks as enhanced metafiles (EMF) with EMF+ and GDI records (spec 29 sections 3.4 and 6.9).</summary>
/// <remarks>
/// The file is written from the display list of the page, as every export is. What the records cannot express (soft masks, blend modes, effects, some gradients) is a picture in the
/// file. The stream receives nothing when the export of its page fails.
/// </remarks>
#pragma warning disable RS0026 // spec 29 section 3.4: the overloads for slides, shapes and decks all take optional options and a token
public static class EmfExport
{
    /// <summary>Writes a slide as an EMF file.</summary>
    /// <param name="slide">The slide, part of a presentation.</param>
    /// <param name="output">The stream; it is not closed.</param>
    /// <param name="options">The options; <see langword="null"/> for <see cref="EmfExportOptions.Default"/>.</param>
    /// <param name="ct">Cancels the export.</param>
    /// <returns>The result.</returns>
    /// <exception cref="ArgumentException">The slide is not part of a presentation, or the stream is not writable.</exception>
    /// <exception cref="SvgExportException">The export failed, for example with <c>PS2901</c> when the presentation changed.</exception>
    public static EmfExportResult SaveAsEmf(this Slide slide, Stream output, EmfExportOptions? options = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(slide);
        RequireWritable(output);
        return EmfDocumentWriter.WriteSlide(slide, output, options ?? EmfExportOptions.Default, ct);
    }

    /// <summary>Writes one shape, with the shapes and the text in it, as an EMF file without a background. Its size is that of <see cref="SvgExport.SaveAsSvg(Shape, Stream, SvgExportOptions?, CancellationToken)"/>.</summary>
    /// <param name="shape">The shape, on a slide, layout or master of a presentation. A hidden shape is written too.</param>
    /// <param name="output">The stream; it is not closed.</param>
    /// <param name="options">The options; <see langword="null"/> for <see cref="EmfExportOptions.Default"/>.</param>
    /// <param name="ct">Cancels the export.</param>
    /// <returns>The result.</returns>
    /// <exception cref="ArgumentException">The shape is not part of a presentation, or the stream is not writable.</exception>
    /// <exception cref="SvgExportException">The export failed, for example with <c>PS2901</c> when the presentation changed.</exception>
    public static EmfExportResult SaveAsEmf(this Shape shape, Stream output, EmfExportOptions? options = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(shape);
        RequireWritable(output);
        return EmfDocumentWriter.WriteShape(shape, output, options ?? EmfExportOptions.Default, ct);
    }

    /// <summary>Writes the slides of a presentation as one EMF file each.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="output">Receives the files.</param>
    /// <param name="options">The options; <see langword="null"/> for the defaults.</param>
    /// <param name="ct">Cancels the export between pages and between drawing commands.</param>
    /// <returns>The files in page order.</returns>
    /// <exception cref="SvgExportException">The selection has no page (<c>PS2913</c>) or the presentation changed (<c>PS2901</c>).</exception>
    public static EmfDeckExportResult SaveAsEmf(this Presentation presentation, IExportOutput output, EmfDeckOptions? options = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(output);
        return EmfDocumentWriter.WriteDeck(presentation, output, options ?? new EmfDeckOptions(), ct);
    }

    internal static void RequireWritable(Stream output)
    {
        ArgumentNullException.ThrowIfNull(output);
        if (!output.CanWrite)
        {
            throw new ArgumentException("The stream is not writable.", nameof(output));
        }
    }
}
