// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp;

/// <summary>The tokens of <see cref="PlaceholderType"/>, <see cref="PlaceholderOrientation"/> and <see cref="PlaceholderSize"/> (SR-DOM-031, SR-DOM-032). Tokens are case-sensitive.</summary>
internal static class PlaceholderTokens
{
    // Indexed by the enum value of the 16 schema members; Unknown has no token of its own.
    private static readonly string[] s_types =
    [
        "obj", "title", "body", "ctrTitle", "subTitle", "dt", "sldNum", "ftr", "hdr", "chart", "tbl", "clipArt", "dgm", "media",
        "sldImg", "pic",
    ];

    // Indexed by the enum value.
    private static readonly string[] s_orientations = ["horz", "vert"];

    // Indexed by the enum value.
    private static readonly string[] s_sizes = ["full", "half", "quarter"];

    /// <summary>Gets the token of a schema member.</summary>
    /// <param name="type">A member other than <see cref="PlaceholderType.Unknown"/>.</param>
    /// <returns>The <c>ST_PlaceholderType</c> token.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="type"/> is <see cref="PlaceholderType.Unknown"/> or not a member.</exception>
    internal static string ToToken(PlaceholderType type)
    {
        if ((uint)type >= (uint)s_types.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(type), type, "The placeholder type has no schema token.");
        }

        return s_types[(int)type];
    }

    /// <summary>Maps a token to its member; every other spelling (including a different case) is <see cref="PlaceholderType.Unknown"/>.</summary>
    /// <param name="token">The attribute value.</param>
    /// <returns>The member, or <see cref="PlaceholderType.Unknown"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="token"/> is <see langword="null"/>.</exception>
    internal static PlaceholderType ParseType(string token)
    {
        int index = ModelProperty.IndexOfToken(s_types, token);
        return index < 0 ? PlaceholderType.Unknown : (PlaceholderType)index;
    }

    /// <summary>Gets the token of an orientation.</summary>
    /// <param name="orientation">An orientation.</param>
    /// <returns>The <c>ST_Direction</c> token.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="orientation"/> is not a member.</exception>
    internal static string ToToken(PlaceholderOrientation orientation)
    {
        ModelProperty.ThrowIfUndefined(orientation, nameof(orientation));
        return s_orientations[(int)orientation];
    }

    /// <summary>Maps a token to its orientation.</summary>
    /// <param name="token">The attribute value.</param>
    /// <param name="orientation">The member, or <see cref="PlaceholderOrientation.Horizontal"/> (the schema default) when the token is not in the schema.</param>
    /// <returns><see langword="true"/> when the token is in the schema.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="token"/> is <see langword="null"/>.</exception>
    internal static bool TryParse(string token, out PlaceholderOrientation orientation)
    {
        int index = ModelProperty.IndexOfToken(s_orientations, token);
        orientation = index < 0 ? PlaceholderOrientation.Horizontal : (PlaceholderOrientation)index;
        return index >= 0;
    }

    /// <summary>Gets the token of a size.</summary>
    /// <param name="size">A size.</param>
    /// <returns>The <c>ST_PlaceholderSize</c> token.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="size"/> is not a member.</exception>
    internal static string ToToken(PlaceholderSize size)
    {
        ModelProperty.ThrowIfUndefined(size, nameof(size));
        return s_sizes[(int)size];
    }

    /// <summary>Maps a token to its size.</summary>
    /// <param name="token">The attribute value.</param>
    /// <param name="size">The member, or <see cref="PlaceholderSize.Full"/> (the schema default) when the token is not in the schema.</param>
    /// <returns><see langword="true"/> when the token is in the schema.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="token"/> is <see langword="null"/>.</exception>
    internal static bool TryParse(string token, out PlaceholderSize size)
    {
        int index = ModelProperty.IndexOfToken(s_sizes, token);
        size = index < 0 ? PlaceholderSize.Full : (PlaceholderSize)index;
        return index >= 0;
    }
}
