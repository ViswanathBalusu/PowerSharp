// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp;

/// <summary>The <c>ST_SlideLayoutType</c> tokens of <see cref="SlideLayoutType"/> (SR-DOM-021). Tokens are case-sensitive.</summary>
internal static class SlideLayoutTypeTokens
{
    // Indexed by the enum value of the 36 schema members; Unknown has no token of its own.
    private static readonly string[] s_tokens =
    [
        "title", "tx", "twoColTx", "tbl", "txAndChart", "chartAndTx", "dgm", "chart", "txAndClipArt", "clipArtAndTx",
        "titleOnly", "blank", "txAndObj", "objAndTx", "objOnly", "obj", "txAndMedia", "mediaAndTx", "objOverTx", "txOverObj",
        "txAndTwoObj", "twoObjAndTx", "twoObjOverTx", "fourObj", "vertTx", "clipArtAndVertTx", "vertTitleAndTx",
        "vertTitleAndTxOverChart", "twoObj", "objAndTwoObj", "twoObjAndObj", "cust", "secHead", "twoTxTwoObj", "objTx", "picTx",
    ];

    /// <summary>Gets the token of a schema member.</summary>
    /// <param name="type">A member other than <see cref="SlideLayoutType.Unknown"/>.</param>
    /// <returns>The <c>ST_SlideLayoutType</c> token.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="type"/> is <see cref="SlideLayoutType.Unknown"/> or not a member.</exception>
    internal static string ToToken(SlideLayoutType type)
    {
        if ((uint)type >= (uint)s_tokens.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(type), type, "The layout type has no schema token.");
        }

        return s_tokens[(int)type];
    }

    /// <summary>Maps a token to its member; every other spelling (including a different case) is <see cref="SlideLayoutType.Unknown"/>.</summary>
    /// <param name="token">The attribute value.</param>
    /// <returns>The member, or <see cref="SlideLayoutType.Unknown"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="token"/> is <see langword="null"/>.</exception>
    internal static SlideLayoutType Parse(string token)
    {
        ArgumentNullException.ThrowIfNull(token);
        for (int i = 0; i < s_tokens.Length; i++)
        {
            if (string.Equals(s_tokens[i], token, StringComparison.Ordinal))
            {
                return (SlideLayoutType)i;
            }
        }

        return SlideLayoutType.Unknown;
    }
}
