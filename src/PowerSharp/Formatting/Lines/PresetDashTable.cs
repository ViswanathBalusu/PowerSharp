// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Formatting;

/// <summary>
/// The dash arrays of the 11 preset dashes (FR-FMT-093, spec 10 section 6.10), derived from the dash descriptions of
/// <c>ST_PresetLineDashVal</c> in ECMA-376 part 1. A description is a string of bits that repeats along the line: <c>1</c> is a
/// segment of one line width that is drawn and <c>0</c> is a segment of one line width that is left blank. The dash array holds
/// the lengths of the alternating drawn and blank runs, in multiples of the line width, starting with a drawn run; the solid
/// preset has a description of <c>1</c> and no array.
/// </summary>
/// <remarks>
/// <see cref="PresetLineDash.Unknown"/> (a token that is not in the schema, PS1002) resolves like <see cref="PresetLineDash.Solid"/>.
/// The table gives multiples of the line width as declared; the cap compensation and the hairline width of the renderer are applied
/// by the stroke code (RR-FMT-020), not here.
/// </remarks>
public static class PresetDashTable
{
    private static readonly int[] s_noDashes = [];

    private static readonly int[][] s_arrays =
    [
        s_noDashes,                 // Solid
        [1, 3],                     // Dot
        [4, 3],                     // Dash
        [8, 3],                     // LargeDash
        [4, 3, 1, 3],               // DashDot
        [8, 3, 1, 3],               // LargeDashDot
        [8, 3, 1, 3, 1, 3],         // LargeDashDotDot
        [3, 1],                     // SystemDash
        [1, 1],                     // SystemDot
        [3, 1, 1, 1],               // SystemDashDot
        [3, 1, 1, 1, 1, 1],         // SystemDashDotDot
    ];

    private static readonly string[] s_descriptions =
    [
        "1",
        "1000",
        "1111000",
        "11111111000",
        "11110001000",
        "111111110001000",
        "1111111100010001000",
        "1110",
        "10",
        "111010",
        "11101010",
    ];

    /// <summary>Gets the number of presets in the table, 11; <see cref="PresetLineDash.Unknown"/> is not one of them.</summary>
    /// <remarks>Part of the mapping of ST_PresetLineDashVal (ECMA-376 Part 1).</remarks>
    public static int Count => s_arrays.Length;

    /// <summary>
    /// Gets the dash array of a preset: the lengths of the alternating drawn and blank runs in multiples of the line width, starting
    /// with a drawn run. The array is empty for <see cref="PresetLineDash.Solid"/> and <see cref="PresetLineDash.Unknown"/>.
    /// </summary>
    /// <param name="preset">The preset.</param>
    /// <returns>A read-only view of the array; it has an even number of elements, or none.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="preset"/> is not a defined member of <see cref="PresetLineDash"/>.</exception>
    /// <remarks>Part of the mapping of ST_PresetLineDashVal (ECMA-376 Part 1).</remarks>
    public static ReadOnlySpan<int> GetDashArray(PresetLineDash preset)
    {
        LineValidation.RequireDefined(preset, nameof(preset));
        return preset == PresetLineDash.Unknown ? s_noDashes : s_arrays[(int)preset];
    }

    /// <summary>
    /// Gets the ECMA-376 dash description of a preset: a string of <c>1</c> (drawn) and <c>0</c> (blank) bits, each one line width
    /// long, that repeats along the line. <see cref="PresetLineDash.Unknown"/> has the description of the solid preset, <c>1</c>.
    /// </summary>
    /// <param name="preset">The preset.</param>
    /// <returns>The description.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="preset"/> is not a defined member of <see cref="PresetLineDash"/>.</exception>
    /// <remarks>Part of the mapping of ST_PresetLineDashVal (ECMA-376 Part 1).</remarks>
    public static string GetDescription(PresetLineDash preset)
    {
        LineValidation.RequireDefined(preset, nameof(preset));
        return preset == PresetLineDash.Unknown ? s_descriptions[0] : s_descriptions[(int)preset];
    }

    /// <summary>Tells whether a preset draws a continuous line, that is whether its dash array is empty.</summary>
    /// <param name="preset">The preset.</param>
    /// <returns><see langword="true"/> for <see cref="PresetLineDash.Solid"/> and <see cref="PresetLineDash.Unknown"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="preset"/> is not a defined member of <see cref="PresetLineDash"/>.</exception>
    /// <remarks>Part of the mapping of ST_PresetLineDashVal (ECMA-376 Part 1).</remarks>
    public static bool IsSolid(PresetLineDash preset)
    {
        return GetDashArray(preset).IsEmpty;
    }
}
