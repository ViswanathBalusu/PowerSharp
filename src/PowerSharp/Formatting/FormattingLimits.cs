// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Pptx;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Formatting;

/// <summary>
/// The limits of the formatting chapter (spec 10 section 8, FR-FMT-300): the values and their defaults are members of <see cref="ResourceLimits"/>, and what
/// exceeds them is preserved. The image effects of a blip are counted by their reader, the radius of an effect is clamped by the raster backend and the pixels
/// of an image effect are those of the pixel budget of chapter 05.
/// </summary>
/// <remarks>Maps to the DrawingML formatting of <c>p:spPr</c> (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
internal static class FormattingLimits
{
    /// <summary>Gets the deepest nesting of effect containers that is read; the model holds no deeper one than <see cref="EffectContainer.MaxDepth"/>.</summary>
    /// <remarks>Part of the mapping of the DrawingML formatting of <c>p:spPr</c> (ECMA-376 Part 1).</remarks>
    internal static int EffectDagDepth(ResourceLimits limits)
    {
        return Math.Min(limits.MaxEffectDagDepth, EffectContainer.MaxDepth);
    }

    /// <summary>Reports PS1007 for a gradient with more stops than are rendered; all of them stay in the model.</summary>
    /// <remarks>Part of the mapping of the DrawingML formatting of <c>p:spPr</c> (ECMA-376 Part 1).</remarks>
    internal static void ReportExcessGradientStops(PptxReadContext context, PptxPartReader reader, int count)
    {
        if (count > context.Scope.Limits.MaxGradientStops)
        {
            context.Scope.Diagnostics.Report(DiagnosticDescriptors.ValueOutOfRangeClamped, reader.CurrentLocation(), default, "gradient-stops");
        }
    }
}
