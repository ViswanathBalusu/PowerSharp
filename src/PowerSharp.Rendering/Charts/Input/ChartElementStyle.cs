// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;

namespace PowerSharp.Rendering.Charts;

/// <summary>The effective formatting of a chart element. The records of chapter 10 do not change, so neither does this.</summary>
/// <param name="Fill">The fill, or <see langword="null"/> when nothing is filled.</param>
/// <param name="Line">The line, or <see langword="null"/> when none is drawn.</param>
/// <param name="Effects">The effects, or <see langword="null"/>.</param>
internal sealed record ChartElementStyle(Fill? Fill = null, LineProperties? Line = null, EffectProperties? Effects = null)
{
    internal static ChartElementStyle None { get; } = new();

    /// <summary>Gets the pattern over the fill that makes the element differ from others by more than its color, or <see langword="null"/> (FR-CHR-205). A picture and an element without a fill have none.</summary>
    internal ChartOverlay? Overlay { get; init; }

    /// <summary>Gets a value indicating whether nothing is drawn.</summary>
    internal bool IsEmpty => Fill is null or NoFill && Line?.Fill is null or NoFill;

    /// <summary>Gets the formatting where the members that <paramref name="declared"/> has replace those of this one, for a line each of its members (RR-CHR-010).</summary>
    internal ChartElementStyle With(ChartElementStyle declared)
    {
        return new ChartElementStyle(declared.Fill ?? Fill, Merge(declared.Line, Line), declared.Effects ?? Effects) { Overlay = declared.Overlay ?? Overlay };
    }

    private static LineProperties? Merge(LineProperties? over, LineProperties? under)
    {
        return over is null || under is null
            ? over ?? under
            : new LineProperties(
                over.Width ?? under.Width,
                over.Cap ?? under.Cap,
                over.Compound ?? under.Compound,
                over.Alignment ?? under.Alignment,
                over.Fill ?? under.Fill,
                over.Dash ?? under.Dash,
                over.Join ?? under.Join,
                over.Head ?? under.Head,
                over.Tail ?? under.Tail,
                over.Sketch ?? under.Sketch);
    }
}
