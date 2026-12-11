// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Shapes;

/// <summary>
/// How a shape is converted when a presentation is shown or printed in grayscale or black and white (<c>bwMode</c> on
/// <c>p:spPr</c>, <c>p:grpSpPr</c>, <c>p:graphicFrame</c> and content parts; <c>ST_BlackWhiteMode</c> of ECMA-376 Part 1
/// section 20.1.10.10; spec 09 FR-SHP-027 and SR-SHP-027). The 11 members map one to one to the tokens of the schema; a
/// token that is not in the schema is <see cref="Unknown"/>, and <see cref="Shape.BlackWhiteModeToken"/> keeps its spelling
/// for round trips.
/// </summary>
/// <remarks>
/// <para>
/// This type only names the mode. How each mode renders is defined by scene construction (spec 24, SR-SCN-001, FR-SCN-340).
/// A shape that declares no mode has <see langword="null"/> in <see cref="Shape.BlackWhiteMode"/>; its effective mode is the
/// one of its group, else <see cref="Automatic"/>.
/// </para>
/// <para>The values are stable: they appear in diagnostics, in the JSON of agent views and in test expectations.</para>
/// </remarks>
public enum BlackWhiteMode
{
    /// <summary>Color: the shape keeps its colors (<c>clr</c>).</summary>
    Color = 0,

    /// <summary>Automatic: the application chooses the conversion (<c>auto</c>).</summary>
    Automatic = 1,

    /// <summary>Gray: colors become shades of gray (<c>gray</c>).</summary>
    Gray = 2,

    /// <summary>Light gray: colors become light shades of gray (<c>ltGray</c>).</summary>
    LightGray = 3,

    /// <summary>Inverse gray: shades of gray are inverted (<c>invGray</c>).</summary>
    InverseGray = 4,

    /// <summary>Gray with white: the shape is gray and white (<c>grayWhite</c>).</summary>
    GrayWhite = 5,

    /// <summary>Black with gray: the shape is black and gray (<c>blackGray</c>).</summary>
    BlackGray = 6,

    /// <summary>Black and white: the shape is black and white only (<c>blackWhite</c>).</summary>
    BlackWhite = 7,

    /// <summary>Black: the shape is drawn in black (<c>black</c>).</summary>
    Black = 8,

    /// <summary>White: the shape is drawn in white (<c>white</c>).</summary>
    White = 9,

    /// <summary>Hidden: the shape is not drawn in black and white or grayscale output (<c>hidden</c>).</summary>
    Hidden = 10,

    /// <summary>
    /// A token that is not in the schema. It comes only from a file; <see cref="Shape.BlackWhiteModeToken"/> keeps its
    /// spelling.
    /// </summary>
    Unknown = 11,
}

/// <summary>The <c>ST_BlackWhiteMode</c> tokens of <see cref="BlackWhiteMode"/> (SR-SHP-027). Tokens are case-sensitive.</summary>
internal static class BlackWhiteModeTokens
{
    // Indexed by the enum value of the 11 schema members; Unknown has no token of its own.
    private static readonly string[] s_tokens =
    [
        "clr", "auto", "gray", "ltGray", "invGray", "grayWhite", "blackGray", "blackWhite", "black", "white", "hidden",
    ];

    /// <summary>Gets the token of a schema member.</summary>
    /// <param name="mode">A member other than <see cref="BlackWhiteMode.Unknown"/>.</param>
    /// <returns>The <c>ST_BlackWhiteMode</c> token.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="mode"/> is <see cref="BlackWhiteMode.Unknown"/> or not a member.</exception>
    internal static string ToToken(BlackWhiteMode mode)
    {
        if ((uint)mode >= (uint)s_tokens.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(mode), mode, "The black-and-white mode has no schema token.");
        }

        return s_tokens[(int)mode];
    }

    /// <summary>Maps a token to its member; every other spelling (including a different case) is <see cref="BlackWhiteMode.Unknown"/>.</summary>
    /// <param name="token">The attribute value.</param>
    /// <returns>The member, or <see cref="BlackWhiteMode.Unknown"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="token"/> is <see langword="null"/>.</exception>
    internal static BlackWhiteMode Parse(string token)
    {
        ArgumentNullException.ThrowIfNull(token);
        for (int i = 0; i < s_tokens.Length; i++)
        {
            if (string.Equals(s_tokens[i], token, StringComparison.Ordinal))
            {
                return (BlackWhiteMode)i;
            }
        }

        return BlackWhiteMode.Unknown;
    }
}
