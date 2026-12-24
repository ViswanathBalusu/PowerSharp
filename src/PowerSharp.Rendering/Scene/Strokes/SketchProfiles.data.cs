// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;

namespace PowerSharp.Rendering.Scene;

/// <summary>How far and how fast the line of a sketch style leaves the outline (RR-FMT-025).</summary>
/// <param name="WidthFactor">The share of the width of the line in the amplitude.</param>
/// <param name="Base">The part of the amplitude in points that does not depend on the width.</param>
/// <param name="WaveLength">The distance in points between two values of the noise.</param>
/// <param name="Passes">How often the line is drawn, each time with other noise.</param>
internal readonly record struct SketchProfile(float WidthFactor, float Base, float WaveLength, int Passes)
{
    /// <summary>Gets the largest distance in points between the outline and the middle of the line.</summary>
    internal float GetAmplitude(float width)
    {
        return (WidthFactor * width) + Base;
    }
}

/// <summary>The profiles of the sketch styles, authored by the PowerSharp team: the amplitudes are those of spec 24 section 6.5.6, the wave lengths follow the descriptions of [MS-ODRAWXML] 2.38.3.3.</summary>
internal static class SketchProfiles
{
    // One gentle curve for each edge, an imperfect line, and a messy oscillation. No line of PowerPoint was measured.
    private static readonly SketchProfile s_curved = new(0.5f, 0.5f, 96, 1);
    private static readonly SketchProfile s_freehand = new(1.5f, 1, 28, 1);
    private static readonly SketchProfile s_scribble = new(1.5f, 1, 14, 2);

    /// <summary>Gets the profile of a style, or <see langword="null"/> for a line that is not sketched.</summary>
    internal static SketchProfile? Get(LineSketch? sketch)
    {
        return sketch?.Type switch
        {
            LineSketchType.Curved => s_curved,
            LineSketchType.Freehand => s_freehand,
            LineSketchType.Scribble => s_scribble,
            _ => null,
        };
    }
}
