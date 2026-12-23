// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Formats;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Import.Pdf.Filters;

/// <summary>The color spaces that encoded image data can state itself.</summary>
internal enum PdfSampleColor : byte
{
    /// <summary>None: the image dictionary says it, or the number of components does.</summary>
    FromDictionary = 0,

    /// <summary>Gray.</summary>
    Gray,

    /// <summary>sRGB.</summary>
    Srgb,

    /// <summary>CMYK.</summary>
    Cmyk,

    /// <summary>The ICC profile in the data.</summary>
    Icc,
}

/// <summary>The samples that an image filter decodes: rows from top to bottom, each starting at a byte.</summary>
/// <param name="Data">The samples, packed as ISO 32000-2 section 8.9.3 describes.</param>
/// <param name="Width">The number of samples in a row.</param>
/// <param name="Height">The number of rows.</param>
/// <param name="Components">The number of components of a sample: 1, 3 or 4.</param>
/// <param name="BitsPerComponent">1 for CCITT, 8 for DCT.</param>
internal sealed record PdfImageSamples(ReadOnlyMemory<byte> Data, int Width, int Height, int Components, int BitsPerComponent)
{
    /// <summary>Gets the color space that the encoded data states; the <c>/ColorSpace</c> of the image dictionary comes before it.</summary>
    public PdfSampleColor Color { get; init; }

    /// <summary>Gets the ICC profile when <see cref="Color"/> is <see cref="PdfSampleColor.Icc"/>.</summary>
    public ReadOnlyMemory<byte> IccProfile { get; init; }

    /// <summary>Gets the opacity that the encoded data holds, one byte for each sample; empty when it has none or the image does not use it (<c>/SMaskInData</c>).</summary>
    public ReadOnlyMemory<byte> Alpha { get; init; }

    /// <summary>Gets a value that tells whether the samples are multiplied by <see cref="Alpha"/>.</summary>
    public bool AlphaPremultiplied { get; init; }

    /// <summary>Gets the factor by which the image was reduced to stay within the limits, a power of two; 1 for the full size.</summary>
    public int ReducedBy { get; init; } = 1;
}

/// <summary>
/// Turns the diagnostics of a codec of PowerSharp.Imaging into those of the import: a limit of the image is reported as PS3119 with
/// <see cref="PdfImportLimits.MaxImagePixels"/>, everything else marks the output as damaged (PS3106).
/// </summary>
internal sealed class CodecDiagnostics(FilterOutput output, LimitGuard guard, PdfImportLimits limits) : IDiagnosticsSink
{
    // PS1416 "image limit reached" of the codecs, and the codes of the shared limits (block 5).
    private const int ImageBlock = 14;
    private const string ImageLimitCode = "PS1416";

    private bool _limitReported;

    /// <summary>Makes the limits of a codec: at most as many pixels as the import allows, reduced instead of refused.</summary>
    /// <param name="limits">The limits of the import.</param>
    /// <returns>The limits.</returns>
    public static Imaging.ImageLimits LimitsOf(PdfImportLimits limits)
    {
        return Imaging.ImageLimits.Default with { MaxPixels = limits.MaxImagePixels, MaxDimension = int.MaxValue, Action = LimitAction.Clamp };
    }

    /// <inheritdoc />
    public DiagnosticAction Report(Diagnostic diagnostic)
    {
        if (diagnostic.Code.Block != ImageBlock || diagnostic.Code.Value == ImageLimitCode)
        {
            ReportLimit();
        }
        else
        {
            output.MarkDamaged();
        }

        return DiagnosticAction.Continue;
    }

    /// <summary>Reports once that the image has more pixels than the import allows.</summary>
    public void ReportLimit()
    {
        if (!_limitReported)
        {
            _limitReported = true;
            _ = guard.Check(limits[PdfLimitKind.MaxImagePixels], Math.Min(limits.MaxImagePixels, long.MaxValue - 1) + 1);
        }
    }
}
