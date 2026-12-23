// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formats;
using PowerSharp.Import.Pdf.Content;
using PowerSharp.Import.Pdf.Diagnostics;

namespace PowerSharp.Import.Pdf.Conversion.Editable;

/// <summary>A mark of a page without groups.</summary>
/// <param name="Mark">The mark, with the opacity of the groups around it.</param>
/// <param name="IsDrawn">Whether it is drawn into a picture, because of an effect that shapes do not have.</param>
internal readonly record struct FlatMark(PageMark Mark, bool IsDrawn);

/// <summary>
/// Takes the transparency groups of a page apart (spec 31 section 6.6.6, FR-IMP-300). A group with a blend mode or a soft mask, and any other mark with a soft mask,
/// is drawn into one picture when there is a rasterizer; otherwise the effect is dropped (PS3112).
/// </summary>
/// <param name="hasRasterizer">Whether there is a rasterizer.</param>
/// <param name="guard">Receives PS3112.</param>
internal sealed class GroupConverter(bool hasRasterizer, LimitGuard guard)
{
    /// <summary>Lists the marks without their groups.</summary>
    /// <param name="marks">The marks in painting order.</param>
    /// <returns>The marks in painting order.</returns>
    public List<FlatMark> Flatten(IReadOnlyList<PageMark> marks)
    {
        ArgumentNullException.ThrowIfNull(marks);
        List<FlatMark> result = [];
        Add(marks, 1, result);
        return result;
    }

    // Marks that overlap in a translucent group show through each other when each of them gets the opacity of the group.
    private static bool Overlap(IReadOnlyList<PageMark> marks)
    {
        return marks.Count > 1 || marks[0] is PathMark { Fill: not null, Stroke: not null };
    }

    private void Add(IReadOnlyList<PageMark> marks, double alpha, List<FlatMark> result)
    {
        foreach (PageMark mark in marks)
        {
            guard.Tick();
            bool hasMask = mark.SoftMask?.Content is not null;
            if (mark.BlendMode != PdfBlendMode.Normal || (hasMask && !hasRasterizer))
            {
                // A picture of the group alone cannot show how it is blended with what is behind it either.
                Report();
            }

            if (hasRasterizer && (hasMask || (mark is GroupMark && mark.BlendMode != PdfBlendMode.Normal)))
            {
                result.Add(new FlatMark(Fade(mark), IsDrawn: true));
            }
            else if (mark is GroupMark group)
            {
                if (group.Alpha < 1 && Overlap(group.Marks))
                {
                    Report();
                }

                Add(group.Marks, alpha * group.Alpha, result);
            }
            else
            {
                result.Add(new FlatMark(Fade(mark), IsDrawn: false));
            }
        }

        PageMark Fade(PageMark mark)
        {
            return alpha < 1 ? mark.WithOpacity(alpha) : mark;
        }
    }

    private void Report()
    {
        guard.Aggregator?.Report(DiagnosticDescriptors.PdfTransparencyApproximated);
    }
}
