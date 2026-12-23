// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Shapes;

namespace PowerSharp.Formatting;

/// <summary>
/// What a group fill stands for (FR-FMT-070, FR-FMT-071): the fill of the nearest group above the shape that declares a fill other than a group fill, or no fill.
/// A group that declares no fill at all is passed over. Nothing else is inherited from a group (FR-FMT-209).
/// </summary>
/// <remarks>Maps to the DrawingML formatting whose resolved values it gives (<c>p:spPr</c>, <c>p:style</c> and the theme format scheme) (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
internal static class GroupFillResolution
{
    internal static EffectiveValue<Fill> Resolve(Shape shape)
    {
        for (GroupShape? group = shape.ParentGroup; group is not null; group = group.ParentGroup)
        {
            if (group.FormatOrNull is { Fill: { } fill and not GroupFill } format)
            {
                return new EffectiveValue<Fill>(fill, SourceLevel.Group, format);
            }
        }

        return new EffectiveValue<Fill>(Fill.None, SourceLevel.Group, null);
    }
}
