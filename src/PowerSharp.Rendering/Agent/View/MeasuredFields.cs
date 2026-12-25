// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Lint;
using PowerSharp.Shapes;

namespace PowerSharp.Rendering.View;

/// <summary>The fields of a <see cref="DeckView"/> that are measured from the scenes of the slides (spec 24 section 12.1, FR-SCN-520), and their values.</summary>
internal static class MeasuredFields
{
    /// <summary>An element above that hides more than this share of an element is in its <see cref="OccludedBy"/>.</summary>
    internal const double OccludedShare = 0.5;

    internal static readonly DeckViewField BackgroundGraphicsHidden = new("backgroundGraphicsHidden", DetailLevel.Outline);
    internal static readonly DeckViewField RenderComplexity = new("renderComplexity", DetailLevel.Full);
    internal static readonly DeckViewField VisualBounds = new("visualBounds", DetailLevel.Layout);
    internal static readonly DeckViewField OffSlideFraction = new("offSlideFraction", DetailLevel.Layout);
    internal static readonly DeckViewField OccludedBy = new("occludedBy", DetailLevel.Layout);
    internal static readonly DeckViewField TextOverflow = new("textOverflow", DetailLevel.Layout);
    internal static readonly DeckViewField MinFontSize = new("minFontSize", DetailLevel.Layout);
    internal static readonly DeckViewField BlackWhite = new("bwMode", DetailLevel.Style);

    /// <summary>Gets <c>{xPt, yPt, cxPt, cyPt, xPct, yPct, cxPct, cyPct}</c>: the box of all that an element draws but its text, in points and in percent of the slide.</summary>
    internal static DeckViewValue Box(RectangleF bounds, SizeF page)
    {
        return Object(
            Number("xPt", bounds.X, 2),
            Number("yPt", bounds.Y, 2),
            Number("cxPt", bounds.Width, 2),
            Number("cyPt", bounds.Height, 2),
            Number("xPct", bounds.X * 100.0 / page.Width, 2),
            Number("yPct", bounds.Y * 100.0 / page.Height, 2),
            Number("cxPct", bounds.Width * 100.0 / page.Width, 2),
            Number("cyPct", bounds.Height * 100.0 / page.Height, 2));
    }

    /// <summary>Gets the refs of a list.</summary>
    internal static DeckViewValue Refs(IEnumerable<ElementRef> refs)
    {
        return DeckViewValue.FromArray(refs.Select(static reference => DeckViewValue.FromToken(reference.ToString())));
    }

    /// <summary>Gets <c>{points, lines}</c>: how much higher the text is than its place, and how many lines reach out of it; zeros when it fits.</summary>
    internal static DeckViewValue Overflow(TextMetrics text)
    {
        return Object(Number("points", Math.Max(0, text.OverflowPoints), 1), new("lines", DeckViewValue.FromInteger(Math.Max(0, text.OverflowLines))));
    }

    /// <summary>Gets <c>{commands, rasterIslands, rasterIslandShare}</c>: the work that the slide is for a PDF export.</summary>
    internal static DeckViewValue Complexity(SceneComplexity complexity)
    {
        return Object(
            new("commands", DeckViewValue.FromInteger(complexity.Commands)),
            new("rasterIslands", DeckViewValue.FromInteger(complexity.Islands)),
            Number("rasterIslandShare", complexity.IslandShare, 4));
    }

    /// <summary>Gets the name of a mode as <c>setBlackWhiteMode</c> takes it.</summary>
    internal static DeckViewValue Mode(BlackWhiteMode mode)
    {
        string name = mode.ToString();
        return DeckViewValue.FromToken(char.ToLowerInvariant(name[0]) + name[1..]);
    }

    internal static double Round(double value, int digits)
    {
        // No minus sign before a zero.
        return Math.Round(value, digits, MidpointRounding.ToEven) + 0.0;
    }

    private static KeyValuePair<string, DeckViewValue> Number(string name, double value, int digits)
    {
        return new(name, DeckViewValue.FromNumber(Round(value, digits)));
    }

    private static DeckViewValue Object(params KeyValuePair<string, DeckViewValue>[] members)
    {
        return DeckViewValue.FromObject(new DeckViewObject(members));
    }
}
