// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Threading;
using PowerSharp.Export.Svg.Emf;
using PowerSharp.Imaging;
using PowerSharp.Imaging.Svg;
using PowerSharp.Pictures;
using PowerSharp.Text;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Export.Svg;

/// <summary>Writes SVG pictures as enhanced metafiles (spec 14 FR-IMG-572).</summary>
public static class SvgImageEmfExtensions
{
    /// <summary>Writes an SVG picture as an EMF file of its size, with a transparent background.</summary>
    /// <param name="image">The picture.</param>
    /// <param name="output">The stream; it is not closed. It receives nothing when the export fails.</param>
    /// <param name="options">The options; <see langword="null"/> for <see cref="EmfExportOptions.Default"/>. Those of shapes and of scene construction have no effect.</param>
    /// <param name="fonts">The fonts of text, or <see langword="null"/> for those of the system.</param>
    /// <param name="ct">Cancels the export.</param>
    /// <returns>The result.</returns>
    /// <exception cref="ArgumentException">The stream is not writable, or an option is outside its range.</exception>
    /// <exception cref="SvgExportException">The file would be too large (<c>PS2915</c>).</exception>
    public static EmfExportResult WriteAsEmf(this SvgImage image, Stream output, EmfExportOptions? options = null, IFontProvider? fonts = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(image);
        EmfExport.RequireWritable(output);
        options ??= EmfExportOptions.Default;
        options.Validate();
        ct.ThrowIfCancellationRequested();
        VectorImage vector = SvgDocument.Load(image.Data.Span, new SvgLoadOptions(), ct).Interpret(new SvgInterpretOptions { Fonts = fonts ?? PowerSharpTextDefaults.FontProvider, Diagnostics = options.Runtime.Diagnostics }, ct);
        return EmfDocumentWriter.WriteList(vector.Content, output, options, ct);
    }
}
