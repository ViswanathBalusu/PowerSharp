// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Text;
using System.Threading;
using PowerSharp.Rendering.Export;
using PowerSharp.Shapes;

namespace PowerSharp.Export.Svg;

/// <summary>SVG export of slides, shapes and decks (spec 29 section 3.3, IR-SVG-001).</summary>
/// <remarks>
/// A failed export of one slide writes nothing to the stream. A deck export writes each file only when its page is complete; the files of
/// earlier pages stay in the output when a later page fails. What SVG cannot express is written as a
/// picture; a blend mode under <see cref="SvgProfile.Svg11"/> with what lies under it. A composite operator on content that is not in a group of its own cannot be written: such a page fails with <see cref="NotSupportedException"/>.
/// </remarks>
#pragma warning disable RS0026 // spec 29 section 3.3: the overloads for slides, shapes and decks all take optional options and a token
public static class SvgExport
{
    /// <summary>Writes a slide as an SVG document.</summary>
    /// <param name="slide">The slide, part of a presentation.</param>
    /// <param name="output">The stream; it is not closed.</param>
    /// <param name="options">The options; <see langword="null"/> for <see cref="SvgExportOptions.Default"/>.</param>
    /// <param name="ct">Cancels the export.</param>
    /// <returns>The result.</returns>
    /// <exception cref="SvgExportException">The export failed, for example with <c>PS2901</c> when the presentation changed.</exception>
    /// <exception cref="NotSupportedException">The slide uses a construct that cannot be written yet.</exception>
    public static SvgExportResult SaveAsSvg(this Slide slide, Stream output, SvgExportOptions? options = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(slide);
        ArgumentNullException.ThrowIfNull(output);
        if (!output.CanWrite)
        {
            throw new ArgumentException("The stream is not writable.", nameof(output));
        }

        return SvgDocumentWriter.WriteSlide(slide, output, options ?? SvgExportOptions.Default, declaration: true, ct);
    }

    /// <summary>
    /// Writes one shape, with the shapes and the text in it, as an SVG document without a background (FR-SVG-100). The page is the visual bounds of the shape with its effects, or with
    /// <see cref="SvgShapeExportOptions.UseFrameSize"/> its frame.
    /// </summary>
    /// <param name="shape">The shape, on a slide, layout or master of a presentation. A hidden shape is written too.</param>
    /// <param name="output">The stream; it is not closed.</param>
    /// <param name="options">The options; <see langword="null"/> for <see cref="SvgExportOptions.Default"/>.</param>
    /// <param name="ct">Cancels the export.</param>
    /// <returns>The result.</returns>
    /// <exception cref="ArgumentException">The shape is not part of a presentation, or the stream is not writable.</exception>
    /// <exception cref="SvgExportException">The export failed, for example with <c>PS2901</c> when the presentation changed.</exception>
    /// <exception cref="NotSupportedException">The shape uses a construct that cannot be written yet.</exception>
    public static SvgExportResult SaveAsSvg(this Shape shape, Stream output, SvgExportOptions? options = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(shape);
        ArgumentNullException.ThrowIfNull(output);
        if (!output.CanWrite)
        {
            throw new ArgumentException("The stream is not writable.", nameof(output));
        }

        return SvgDocumentWriter.WriteShape(shape, output, options ?? SvgExportOptions.Default, ct);
    }
    /// <summary>Writes the pages of a presentation as one SVG file each.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="output">Receives the files.</param>
    /// <param name="options">The options; <see langword="null"/> for the defaults.</param>
    /// <param name="ct">Cancels the export between pages and between drawing commands.</param>
    /// <returns>The files in page order.</returns>
    /// <exception cref="SvgExportException">The selection has no page (<c>PS2913</c>) or the presentation changed (<c>PS2901</c>).</exception>
    /// <exception cref="NotSupportedException">A page uses a construct that cannot be written yet.</exception>
    public static SvgDeckExportResult SaveAsSvg(this Presentation presentation, IExportOutput output, SvgDeckOptions? options = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(output);
        return SvgDeckExporter.Export(presentation, output, options ?? new SvgDeckOptions(), ct);
    }

    /// <summary>Gets a slide as SVG text without the XML declaration, for inline use in HTML (FR-SVG-005).</summary>
    /// <param name="slide">The slide, part of a presentation.</param>
    /// <param name="options">The options.</param>
    /// <returns>The <c>svg</c> element.</returns>
    public static string ToSvgString(this Slide slide, SvgExportOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(slide);
        using var document = new MemoryStream();
        _ = SvgDocumentWriter.WriteSlide(slide, document, options ?? SvgExportOptions.Default, declaration: false, CancellationToken.None);
        return Encoding.UTF8.GetString(document.GetBuffer(), 0, (int)document.Length);
    }
}
