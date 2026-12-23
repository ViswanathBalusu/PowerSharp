// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Primitives;

namespace PowerSharp.Formats.Ppt.Drawing;

/// <summary>
/// What a shape has when its property tables do not say it (FR-PPT-139, T22.09.05). The binary format fills and outlines a shape unless a table
/// turns it off, while a shape of the model has neither; so the mappers declare these values for every shape that inherits from no placeholder.
/// </summary>
internal static class DrawingDefaults
{
    /// <summary>The width of a line in EMU (SR-PPT-052).</summary>
    internal const int LineWidth = 9525;

    /// <summary>Tells whether a shape type is filled unless the shape says otherwise. PowerPoint does not fill lines, arcs, brackets and pictures.</summary>
    /// <param name="shapeType">The value of <c>MSOSPT</c>.</param>
    /// <returns><see langword="true"/> when it is filled.</returns>
    internal static bool IsFilled(ushort shapeType)
    {
        return shapeType is not (19 or 20 or (>= 32 and <= 40) or 75 or (>= 85 and <= 88) or 185 or 186);
    }

    /// <summary>Tells whether a shape type has a line unless the shape says otherwise.</summary>
    /// <param name="shapeType">The value of <c>MSOSPT</c>.</param>
    /// <returns><see langword="true"/> when it has a line.</returns>
    internal static bool HasLine(ushort shapeType)
    {
        return shapeType != 75;
    }

    /// <summary>Gets the join of the lines of a shape type: PowerPoint rounds the ones with curves and of WordArt, and miters the others.</summary>
    /// <param name="shapeType">The value of <c>MSOSPT</c>.</param>
    /// <returns>The join.</returns>
    internal static LineJoin GetJoin(ushort shapeType)
    {
        return shapeType is 0 or 2 or 3 or 19 or 20 or 22 or 23 or 32 or (>= 37 and <= 40) or 53 or 54 or 64 or 65 or (>= 85 and <= 88) or 96 or 97 or 98
            or 106 or 107 or 108 or 120 or 123 or 124 or 132 or 133 or (>= 136 and <= 175) or 185 or 186
            ? LineJoin.Round
            : LineJoin.Miter(new Ratio(800_000));
    }
}
