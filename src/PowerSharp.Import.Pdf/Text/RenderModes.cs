// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Import.Pdf.Text;

/// <summary>What the text rendering modes 0 to 7 mean (ISO 32000-2 table 104, spec 31 FR-IMP-223).</summary>
internal static class RenderModes
{
    /// <summary>The highest mode.</summary>
    public const int Last = 7;

    private const int FirstClipping = 4;

    /// <summary>Tells whether glyphs are filled.</summary>
    /// <param name="mode">The mode.</param>
    /// <returns>Whether they are.</returns>
    public static bool Fills(int mode)
    {
        return (mode % FirstClipping) is 0 or 2;
    }

    /// <summary>Tells whether the outlines of glyphs are stroked.</summary>
    /// <param name="mode">The mode.</param>
    /// <returns>Whether they are.</returns>
    public static bool Strokes(int mode)
    {
        return (mode % FirstClipping) is 1 or 2;
    }

    /// <summary>Tells whether glyphs are not painted: mode 3, which scanned pages use for recognized text, and mode 7.</summary>
    /// <param name="mode">The mode.</param>
    /// <returns>Whether they are invisible.</returns>
    public static bool IsInvisible(int mode)
    {
        return !Fills(mode) && !Strokes(mode);
    }

    /// <summary>Tells whether glyphs are added to the clip, which is left out (PS3111).</summary>
    /// <param name="mode">The mode.</param>
    /// <returns>Whether they are.</returns>
    public static bool Clips(int mode)
    {
        return mode >= FirstClipping;
    }
}
