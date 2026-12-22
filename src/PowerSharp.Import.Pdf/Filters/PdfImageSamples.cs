// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Formats;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Import.Pdf.Filters;

/// <summary>The samples that an image filter decodes: rows from top to bottom, each starting at a byte.</summary>
/// <param name="Data">The samples, packed as ISO 32000-2 section 8.9.3 describes.</param>
/// <param name="Width">The number of samples in a row.</param>
/// <param name="Height">The number of rows.</param>
/// <param name="Components">The number of components of a sample: 1, 3 or 4.</param>
/// <param name="BitsPerComponent">1 for CCITT, 8 for DCT.</param>
internal sealed record PdfImageSamples(ReadOnlyMemory<byte> Data, int Width, int Height, int Components, int BitsPerComponent);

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
