// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Text;

namespace PowerSharp.Formatting;

/// <summary>
/// The 54 preset patterns of <c>ST_PresetPatternVal</c> (FR-FMT-040) plus <see cref="Unknown"/>. The members are in the order
/// of the schema table of spec 10 section 5.3; map members to and from the exact schema tokens with
/// <see cref="PresetPatternTokens"/>, not with the member names.
/// </summary>
/// <remarks>Maps to ST_PresetPatternVal (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
public enum PresetPattern
{
    /// <summary>5 percent, token <c>pct5</c>.</summary>
    /// <remarks>A value of ST_PresetPatternVal (ECMA-376 Part 1).</remarks>
    Percent5,

    /// <summary>10 percent, token <c>pct10</c>.</summary>
    /// <remarks>A value of ST_PresetPatternVal (ECMA-376 Part 1).</remarks>
    Percent10,

    /// <summary>20 percent, token <c>pct20</c>.</summary>
    /// <remarks>A value of ST_PresetPatternVal (ECMA-376 Part 1).</remarks>
    Percent20,

    /// <summary>25 percent, token <c>pct25</c>.</summary>
    /// <remarks>A value of ST_PresetPatternVal (ECMA-376 Part 1).</remarks>
    Percent25,

    /// <summary>30 percent, token <c>pct30</c>.</summary>
    /// <remarks>A value of ST_PresetPatternVal (ECMA-376 Part 1).</remarks>
    Percent30,

    /// <summary>40 percent, token <c>pct40</c>.</summary>
    /// <remarks>A value of ST_PresetPatternVal (ECMA-376 Part 1).</remarks>
    Percent40,

    /// <summary>50 percent, token <c>pct50</c>.</summary>
    /// <remarks>A value of ST_PresetPatternVal (ECMA-376 Part 1).</remarks>
    Percent50,

    /// <summary>60 percent, token <c>pct60</c>.</summary>
    /// <remarks>A value of ST_PresetPatternVal (ECMA-376 Part 1).</remarks>
    Percent60,

    /// <summary>70 percent, token <c>pct70</c>.</summary>
    /// <remarks>A value of ST_PresetPatternVal (ECMA-376 Part 1).</remarks>
    Percent70,

    /// <summary>75 percent, token <c>pct75</c>.</summary>
    /// <remarks>A value of ST_PresetPatternVal (ECMA-376 Part 1).</remarks>
    Percent75,

    /// <summary>80 percent, token <c>pct80</c>.</summary>
    /// <remarks>A value of ST_PresetPatternVal (ECMA-376 Part 1).</remarks>
    Percent80,

    /// <summary>90 percent, token <c>pct90</c>.</summary>
    /// <remarks>A value of ST_PresetPatternVal (ECMA-376 Part 1).</remarks>
    Percent90,

    /// <summary>Horizontal lines, token <c>horz</c>.</summary>
    /// <remarks>A value of ST_PresetPatternVal (ECMA-376 Part 1).</remarks>
    Horizontal,

    /// <summary>Vertical lines, token <c>vert</c>.</summary>
    /// <remarks>A value of ST_PresetPatternVal (ECMA-376 Part 1).</remarks>
    Vertical,

    /// <summary>Light horizontal lines, token <c>ltHorz</c>.</summary>
    /// <remarks>A value of ST_PresetPatternVal (ECMA-376 Part 1).</remarks>
    LightHorizontal,

    /// <summary>Light vertical lines, token <c>ltVert</c>.</summary>
    /// <remarks>A value of ST_PresetPatternVal (ECMA-376 Part 1).</remarks>
    LightVertical,

    /// <summary>Dark horizontal lines, token <c>dkHorz</c>.</summary>
    /// <remarks>A value of ST_PresetPatternVal (ECMA-376 Part 1).</remarks>
    DarkHorizontal,

    /// <summary>Dark vertical lines, token <c>dkVert</c>.</summary>
    /// <remarks>A value of ST_PresetPatternVal (ECMA-376 Part 1).</remarks>
    DarkVertical,

    /// <summary>Narrow horizontal lines, token <c>narHorz</c>.</summary>
    /// <remarks>A value of ST_PresetPatternVal (ECMA-376 Part 1).</remarks>
    NarrowHorizontal,

    /// <summary>Narrow vertical lines, token <c>narVert</c>.</summary>
    /// <remarks>A value of ST_PresetPatternVal (ECMA-376 Part 1).</remarks>
    NarrowVertical,

    /// <summary>Dashed horizontal lines, token <c>dashHorz</c>.</summary>
    /// <remarks>A value of ST_PresetPatternVal (ECMA-376 Part 1).</remarks>
    DashedHorizontal,

    /// <summary>Dashed vertical lines, token <c>dashVert</c>.</summary>
    /// <remarks>A value of ST_PresetPatternVal (ECMA-376 Part 1).</remarks>
    DashedVertical,

    /// <summary>Crossing horizontal and vertical lines, token <c>cross</c>.</summary>
    /// <remarks>A value of ST_PresetPatternVal (ECMA-376 Part 1).</remarks>
    Cross,

    /// <summary>Downward diagonal lines, token <c>dnDiag</c>.</summary>
    /// <remarks>A value of ST_PresetPatternVal (ECMA-376 Part 1).</remarks>
    DownwardDiagonal,

    /// <summary>Upward diagonal lines, token <c>upDiag</c>.</summary>
    /// <remarks>A value of ST_PresetPatternVal (ECMA-376 Part 1).</remarks>
    UpwardDiagonal,

    /// <summary>Light downward diagonal lines, token <c>ltDnDiag</c>.</summary>
    /// <remarks>A value of ST_PresetPatternVal (ECMA-376 Part 1).</remarks>
    LightDownwardDiagonal,

    /// <summary>Light upward diagonal lines, token <c>ltUpDiag</c>.</summary>
    /// <remarks>A value of ST_PresetPatternVal (ECMA-376 Part 1).</remarks>
    LightUpwardDiagonal,

    /// <summary>Dark downward diagonal lines, token <c>dkDnDiag</c>.</summary>
    /// <remarks>A value of ST_PresetPatternVal (ECMA-376 Part 1).</remarks>
    DarkDownwardDiagonal,

    /// <summary>Dark upward diagonal lines, token <c>dkUpDiag</c>.</summary>
    /// <remarks>A value of ST_PresetPatternVal (ECMA-376 Part 1).</remarks>
    DarkUpwardDiagonal,

    /// <summary>Wide downward diagonal lines, token <c>wdDnDiag</c>.</summary>
    /// <remarks>A value of ST_PresetPatternVal (ECMA-376 Part 1).</remarks>
    WideDownwardDiagonal,

    /// <summary>Wide upward diagonal lines, token <c>wdUpDiag</c>.</summary>
    /// <remarks>A value of ST_PresetPatternVal (ECMA-376 Part 1).</remarks>
    WideUpwardDiagonal,

    /// <summary>Dashed downward diagonal lines, token <c>dashDnDiag</c>.</summary>
    /// <remarks>A value of ST_PresetPatternVal (ECMA-376 Part 1).</remarks>
    DashedDownwardDiagonal,

    /// <summary>Dashed upward diagonal lines, token <c>dashUpDiag</c>.</summary>
    /// <remarks>A value of ST_PresetPatternVal (ECMA-376 Part 1).</remarks>
    DashedUpwardDiagonal,

    /// <summary>Crossing diagonal lines, token <c>diagCross</c>.</summary>
    /// <remarks>A value of ST_PresetPatternVal (ECMA-376 Part 1).</remarks>
    DiagonalCross,

    /// <summary>Small checkerboard, token <c>smCheck</c>.</summary>
    /// <remarks>A value of ST_PresetPatternVal (ECMA-376 Part 1).</remarks>
    SmallCheckerBoard,

    /// <summary>Large checkerboard, token <c>lgCheck</c>.</summary>
    /// <remarks>A value of ST_PresetPatternVal (ECMA-376 Part 1).</remarks>
    LargeCheckerBoard,

    /// <summary>Small grid, token <c>smGrid</c>.</summary>
    /// <remarks>A value of ST_PresetPatternVal (ECMA-376 Part 1).</remarks>
    SmallGrid,

    /// <summary>Large grid, token <c>lgGrid</c>.</summary>
    /// <remarks>A value of ST_PresetPatternVal (ECMA-376 Part 1).</remarks>
    LargeGrid,

    /// <summary>Dotted grid, token <c>dotGrid</c>.</summary>
    /// <remarks>A value of ST_PresetPatternVal (ECMA-376 Part 1).</remarks>
    DottedGrid,

    /// <summary>Small confetti, token <c>smConfetti</c>.</summary>
    /// <remarks>A value of ST_PresetPatternVal (ECMA-376 Part 1).</remarks>
    SmallConfetti,

    /// <summary>Large confetti, token <c>lgConfetti</c>.</summary>
    /// <remarks>A value of ST_PresetPatternVal (ECMA-376 Part 1).</remarks>
    LargeConfetti,

    /// <summary>Horizontal bricks, token <c>horzBrick</c>.</summary>
    /// <remarks>A value of ST_PresetPatternVal (ECMA-376 Part 1).</remarks>
    HorizontalBrick,

    /// <summary>Diagonal bricks, token <c>diagBrick</c>.</summary>
    /// <remarks>A value of ST_PresetPatternVal (ECMA-376 Part 1).</remarks>
    DiagonalBrick,

    /// <summary>Solid diamonds, token <c>solidDmnd</c>.</summary>
    /// <remarks>A value of ST_PresetPatternVal (ECMA-376 Part 1).</remarks>
    SolidDiamond,

    /// <summary>Outlined diamonds, token <c>openDmnd</c>.</summary>
    /// <remarks>A value of ST_PresetPatternVal (ECMA-376 Part 1).</remarks>
    OutlinedDiamond,

    /// <summary>Dotted diamonds, token <c>dotDmnd</c>.</summary>
    /// <remarks>A value of ST_PresetPatternVal (ECMA-376 Part 1).</remarks>
    DottedDiamond,

    /// <summary>Plaid, token <c>plaid</c>.</summary>
    /// <remarks>A value of ST_PresetPatternVal (ECMA-376 Part 1).</remarks>
    Plaid,

    /// <summary>Spheres, token <c>sphere</c>.</summary>
    /// <remarks>A value of ST_PresetPatternVal (ECMA-376 Part 1).</remarks>
    Sphere,

    /// <summary>Weave, token <c>weave</c>.</summary>
    /// <remarks>A value of ST_PresetPatternVal (ECMA-376 Part 1).</remarks>
    Weave,

    /// <summary>Divots, token <c>divot</c>.</summary>
    /// <remarks>A value of ST_PresetPatternVal (ECMA-376 Part 1).</remarks>
    Divot,

    /// <summary>Shingles, token <c>shingle</c>.</summary>
    /// <remarks>A value of ST_PresetPatternVal (ECMA-376 Part 1).</remarks>
    Shingle,

    /// <summary>Waves, token <c>wave</c>.</summary>
    /// <remarks>A value of ST_PresetPatternVal (ECMA-376 Part 1).</remarks>
    Wave,

    /// <summary>Trellis, token <c>trellis</c>.</summary>
    /// <remarks>A value of ST_PresetPatternVal (ECMA-376 Part 1).</remarks>
    Trellis,

    /// <summary>Zigzag, token <c>zigZag</c>.</summary>
    /// <remarks>A value of ST_PresetPatternVal (ECMA-376 Part 1).</remarks>
    ZigZag,

    /// <summary>A token that is not an <c>ST_PresetPatternVal</c> value; it has no schema token of its own.</summary>
    /// <remarks>A value of ST_PresetPatternVal (ECMA-376 Part 1).</remarks>
    Unknown,
}

/// <summary>
/// The exact, case-sensitive schema tokens of <see cref="PresetPattern"/> (<c>ST_PresetPatternVal</c>, SR-FMT-020) and the
/// lookups between members and tokens (FR-FMT-040).
/// </summary>
/// <remarks>
/// The table is built once and never changes. A token that is not in the schema, including one that differs only in case
/// (<c>PCT5</c>), maps to <see cref="PresetPattern.Unknown"/>; the caller keeps the raw token in
/// <see cref="PatternFill.RawToken"/>.
/// </remarks>
public static class PresetPatternTokens
{
    // The longest token ("smConfetti", "dashDnDiag") has ten characters; sixteen leaves room for the check in the UTF-8 lookup.
    private const int MaxTokenLength = 16;

    // Tokens in the member order of PresetPattern; the position in the array is the numeric value of the member.
    private static readonly string[] s_tokens =
    [
        "pct5",
        "pct10",
        "pct20",
        "pct25",
        "pct30",
        "pct40",
        "pct50",
        "pct60",
        "pct70",
        "pct75",
        "pct80",
        "pct90",
        "horz",
        "vert",
        "ltHorz",
        "ltVert",
        "dkHorz",
        "dkVert",
        "narHorz",
        "narVert",
        "dashHorz",
        "dashVert",
        "cross",
        "dnDiag",
        "upDiag",
        "ltDnDiag",
        "ltUpDiag",
        "dkDnDiag",
        "dkUpDiag",
        "wdDnDiag",
        "wdUpDiag",
        "dashDnDiag",
        "dashUpDiag",
        "diagCross",
        "smCheck",
        "lgCheck",
        "smGrid",
        "lgGrid",
        "dotGrid",
        "smConfetti",
        "lgConfetti",
        "horzBrick",
        "diagBrick",
        "solidDmnd",
        "openDmnd",
        "dotDmnd",
        "plaid",
        "sphere",
        "weave",
        "divot",
        "shingle",
        "wave",
        "trellis",
        "zigZag",
    ];

    private static readonly Dictionary<string, PresetPattern> s_lookup = BuildLookup();

    /// <summary>Gets the number of <c>ST_PresetPatternVal</c> tokens, which is the number of <see cref="PresetPattern"/> members except <see cref="PresetPattern.Unknown"/> (54).</summary>
    /// <remarks>Part of the mapping of ST_PresetPatternVal (ECMA-376 Part 1).</remarks>
    public static int Count => s_tokens.Length;

    /// <summary>Gets the schema token of a preset pattern, for example <c>pct5</c> or <c>dkDnDiag</c>.</summary>
    /// <param name="pattern">The preset pattern.</param>
    /// <returns>The exact token. The same instance is returned on every call.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="pattern"/> is <see cref="PresetPattern.Unknown"/> or not a defined member.</exception>
    /// <remarks>Part of the mapping of ST_PresetPatternVal (ECMA-376 Part 1).</remarks>
    public static string GetToken(PresetPattern pattern)
    {
        if ((uint)pattern >= (uint)s_tokens.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(pattern), pattern, "The pattern has no schema token.");
        }

        return s_tokens[(int)pattern];
    }

    /// <summary>Finds the preset pattern of a schema token, comparing ordinally and case-sensitively.</summary>
    /// <param name="token">The token as UTF-16 characters, for example the value of <c>a:pattFill@prst</c>.</param>
    /// <returns>The member, or <see cref="PresetPattern.Unknown"/> when <paramref name="token"/> is not an <c>ST_PresetPatternVal</c> token.</returns>
    /// <remarks>Part of the mapping of ST_PresetPatternVal (ECMA-376 Part 1).</remarks>
    public static PresetPattern GetPattern(ReadOnlySpan<char> token)
    {
        return s_lookup.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(token, out PresetPattern pattern)
            ? pattern
            : PresetPattern.Unknown;
    }

    /// <summary>Finds the preset pattern of a schema token, comparing ordinally and case-sensitively.</summary>
    /// <param name="utf8Token">The token as UTF-8 bytes.</param>
    /// <returns>The member, or <see cref="PresetPattern.Unknown"/> when the bytes are not an <c>ST_PresetPatternVal</c> token.</returns>
    /// <remarks>Part of the mapping of ST_PresetPatternVal (ECMA-376 Part 1).</remarks>
    public static PresetPattern GetPattern(ReadOnlySpan<byte> utf8Token)
    {
        if (utf8Token.Length > MaxTokenLength)
        {
            return PresetPattern.Unknown;
        }

        Span<char> chars = stackalloc char[MaxTokenLength];
        if (Ascii.ToUtf16(utf8Token, chars, out int written) != OperationStatus.Done)
        {
            return PresetPattern.Unknown;
        }

        return GetPattern(chars[..written]);
    }

    private static Dictionary<string, PresetPattern> BuildLookup()
    {
        var lookup = new Dictionary<string, PresetPattern>(s_tokens.Length, StringComparer.Ordinal);
        for (int i = 0; i < s_tokens.Length; i++)
        {
            lookup.Add(s_tokens[i], (PresetPattern)i);
        }

        return lookup;
    }
}
