// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Frozen;
using PowerSharp.Formatting;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Effective;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Rendering.Scene;

/// <summary>The presets whose round joins PowerPoint draws as pointed ones (FR-SCN-101).</summary>
/// <remarks>
/// Measured on slides that PowerPoint exported: for these presets a line with <c>a:round</c>, which most themes declare, looks the same as one with
/// <c>a:miter</c>. A bevel is kept, and the same outline as a custom geometry has round joins.
/// </remarks>
internal static class PresetJoins
{
    private static readonly FrozenSet<PresetShape> s_pointed = FrozenSet.ToFrozenSet<PresetShape>(
    [
        PresetShape.Star4,
        PresetShape.Star5,
        PresetShape.Star8,
        PresetShape.Star10,
        PresetShape.Star12,
        PresetShape.Star16,
        PresetShape.Star24,
        PresetShape.Star32,
        PresetShape.Chevron,
        PresetShape.RightArrow,
        PresetShape.UpArrow,
        PresetShape.DownArrow,
        PresetShape.StripedRightArrow,
        PresetShape.NotchedRightArrow,
        PresetShape.BentUpArrow,
        PresetShape.UpDownArrow,
        PresetShape.LeftUpArrow,
        PresetShape.LeftArrowCallout,
        PresetShape.LeftRightArrowCallout,
        PresetShape.UpDownArrowCallout,
        PresetShape.QuadArrowCallout,
        PresetShape.Cube,
        PresetShape.EllipseRibbon,
        PresetShape.EllipseRibbon2,
        PresetShape.Plus,
        PresetShape.MathPlus,
        PresetShape.MathMinus,
        PresetShape.MathMultiply,
        PresetShape.MathEqual,
        PresetShape.MathNotEqual,
    ]);

    /// <summary>Gets the line as it is drawn around a shape.</summary>
    internal static LineProperties Apply(Shape shape, LineProperties line)
    {
        return line.Join is null or RoundJoin
            && EffectiveGeometryResolver.Default.Get(shape).Value is PresetGeometry preset
            && s_pointed.Contains(preset.Preset)
                ? line with { Join = new MiterJoin(null) }
                : line;
    }
}
