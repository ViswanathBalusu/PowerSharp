// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Import.Pdf.Color;
using PowerSharp.Import.Pdf.Syntax;

namespace PowerSharp.Import.Pdf.Content;

/// <summary>Reads values of the graphics state that come both from operators and from ExtGState dictionaries.</summary>
internal static class StateValues
{
    /// <summary>Reads a dash pattern (ISO 32000-2 section 8.4.3.6).</summary>
    /// <param name="lengths">The dash array.</param>
    /// <param name="phase">The dash phase.</param>
    /// <param name="resolve">Resolves references.</param>
    /// <param name="recovered">Whether the pattern is not valid and a solid line is used instead (spec 31 FR-IMP-128).</param>
    /// <returns>The pattern.</returns>
    public static PdfDash ReadDash(PdfArray lengths, double phase, Func<PdfObject?, PdfObject> resolve, out bool recovered)
    {
        ArgumentNullException.ThrowIfNull(lengths);
        recovered = false;
        if (lengths.Count == 0)
        {
            return PdfDash.Solid;
        }

        double[]? values = PdfNumbers.Read(lengths, resolve);
        double sum = 0;
        bool valid = values is not null && double.IsFinite(phase);
        foreach (double value in values ?? [])
        {
            valid &= value >= 0;
            sum += value;
        }

        if (!valid || !(sum > 0) || !double.IsFinite(sum))
        {
            recovered = true;
            return PdfDash.Solid;
        }

        // Dashes and gaps swap their places after an odd number of lengths, so the pattern repeats after two rounds at the latest.
        double period = values!.Length % 2 == 0 ? sum : 2 * sum;
        double start = phase % period;
        return new PdfDash(values, start < 0 ? start + period : start);
    }

    /// <summary>Reads a rendering intent.</summary>
    /// <param name="name">The name.</param>
    /// <returns>The intent; the relative colorimetric one for an unknown name, as section 8.6.5.8 says.</returns>
    public static PdfRenderingIntent ReadIntent(PdfName name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return name.Text switch
        {
            "AbsoluteColorimetric" => PdfRenderingIntent.AbsoluteColorimetric,
            "Saturation" => PdfRenderingIntent.Saturation,
            "Perceptual" => PdfRenderingIntent.Perceptual,
            _ => PdfRenderingIntent.RelativeColorimetric,
        };
    }
}
