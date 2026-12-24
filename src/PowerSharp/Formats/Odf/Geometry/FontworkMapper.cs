// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formatting;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Odf.Geometry;

/// <summary>Maps fontwork, text that follows the path of its shape, to a text warp (FR-ODP-146).</summary>
/// <remarks>
/// The letters of fontwork are drawn with the fill, the line and the effects of the shape, which has no outline of its own; the model has these on the runs. How the
/// text is fitted to the path (<c>draw:text-path-mode</c>, <c>draw:text-path-scale</c>, <c>draw:text-path-same-letter-heights</c>) is part of the warp, so the
/// attributes are only preserved; equal letter heights are a property of the runs.
/// </remarks>
internal static class FontworkMapper
{
    /// <summary>Tells whether the text is fitted to the path in another way than a warp does it: each line along the path (<c>path</c>), not fitted at all
    /// (<c>normal</c>), or scaled by the shape and not by the path.</summary>
    /// <param name="source">The element.</param>
    /// <returns><see langword="true"/> when the result looks different.</returns>
    public static bool IsApproximated(EnhancedGeometry source)
    {
        ArgumentNullException.ThrowIfNull(source);
        return source.Get("text-path-mode")?.Trim() is "path" or "normal" || source.Get("text-path-scale")?.Trim() is "shape";
    }

    /// <summary>Applies a warp to the text of a shape and moves the format of the shape to the letters.</summary>
    /// <param name="shape">The shape with its text and format.</param>
    /// <param name="warp">The warp, or <see langword="null"/> for a type that has none.</param>
    /// <param name="source">The element.</param>
    public static void Apply(AutoShape shape, TextWarp? warp, EnhancedGeometry source)
    {
        ArgumentNullException.ThrowIfNull(shape);
        ArgumentNullException.ThrowIfNull(source);
        if (shape.TextBody is not { } body)
        {
            return;
        }

        body.Properties.Warp = warp;
        body.Properties.FromWordArt = true;
        body.Properties.Wrap = TextWrapping.None;
        bool sameHeights = source.GetBoolean("text-path-same-letter-heights");
        ShapeFormat format = shape.Format;
        foreach (Paragraph paragraph in body.Paragraphs)
        {
            foreach (Run run in paragraph.Runs)
            {
                RunProperties properties = run.Properties;
                properties.Fill = format.Fill ?? properties.Fill;
                properties.Outline = format.Line ?? properties.Outline;
                properties.Effects = format.Effects ?? properties.Effects;
                if (sameHeights)
                {
                    properties.NormalizeHeight = true;
                }
            }
        }

        format.Fill = Fill.None;
        format.Line = new LineProperties { Fill = Fill.None };
        format.Effects = null;
    }
}
