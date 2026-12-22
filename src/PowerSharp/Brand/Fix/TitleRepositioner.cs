// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics.CodeAnalysis;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Lint.Rules;

/// <summary>The title geometry that PSL4005 and <c>applyBrandKit</c> share (spec 40 FR-ENH-103).</summary>
internal static class TitleRepositioner
{
    // The title of a slide and the kit's rule for the slide's layout.
    internal static bool TryFind(Slide slide, BrandKit kit, [NotNullWhen(true)] out Shape? title, [NotNullWhen(true)] out TitleRule? rule)
    {
        title = null;
        rule = null;
        if (slide.Layout?.Name is not { } layout)
        {
            return false;
        }

        foreach (TitleRule candidate in kit.Titles)
        {
            if (string.Equals(candidate.LayoutName, layout, StringComparison.OrdinalIgnoreCase))
            {
                rule = candidate;
                title = TitleRules.FindTitle(slide);
                break;
            }
        }

        return title is not null && rule is not null;
    }

    // The largest difference of an edge of the title from the rule.
    internal static long Offset(Shape title, TitleRule rule)
    {
        Rect2D frame = title.GetSlideBounds(BoundsKind.Frame);
        Rect2D bounds = rule.Bounds;
        long left = Math.Abs(frame.X.Emu - bounds.X.Emu);
        long top = Math.Abs(frame.Y.Emu - bounds.Y.Emu);
        long right = Math.Abs(frame.X.Emu + frame.Width.Emu - bounds.X.Emu - bounds.Width.Emu);
        long bottom = Math.Abs(frame.Y.Emu + frame.Height.Emu - bounds.Y.Emu - bounds.Height.Emu);
        return Math.Max(Math.Max(left, top), Math.Max(right, bottom));
    }
}
