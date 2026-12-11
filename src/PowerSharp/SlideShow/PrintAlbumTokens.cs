// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp;

/// <summary>
/// The <c>ST_PrintWhat</c>, <c>ST_PrintColorMode</c>, <c>ST_PhotoAlbumLayout</c> and <c>ST_PhotoAlbumFrameShape</c> tokens of
/// <see cref="PrintWhat"/>, <see cref="PrintColorMode"/>, <see cref="PhotoAlbumLayout"/> and <see cref="PhotoAlbumFrameShape"/>
/// (SR-DOM-008, SR-DOM-102). Tokens are case-sensitive, and each table is indexed by the value of its enumeration.
/// </summary>
internal static class PrintAlbumTokens
{
    private static readonly string[] s_printWhat =
        ["slides", "handouts1", "handouts2", "handouts3", "handouts4", "handouts6", "handouts9", "notes", "outline"];

    private static readonly string[] s_colorMode = ["bw", "gray", "clr"];

    private static readonly string[] s_layout = ["fitToSlide", "1pic", "2pic", "4pic", "1picTitle", "2picTitle", "4picTitle"];

    private static readonly string[] s_frame =
        ["frameStyle1", "frameStyle2", "frameStyle3", "frameStyle4", "frameStyle5", "frameStyle6", "frameStyle7"];

    /// <summary>Gets the token of a print target.</summary>
    /// <param name="value">A member.</param>
    /// <returns>The <c>ST_PrintWhat</c> token.</returns>
    /// <exception cref="System.ArgumentOutOfRangeException"><paramref name="value"/> is not a member.</exception>
    internal static string ToToken(PrintWhat value)
    {
        ModelProperty.ThrowIfUndefined(value, nameof(value));
        return s_printWhat[(int)value];
    }

    /// <summary>Maps a token to a print target.</summary>
    /// <param name="token">The attribute value.</param>
    /// <param name="value">The member, or <see cref="PrintWhat.Slides"/> (the schema default) when the token is not in the schema.</param>
    /// <returns><see langword="true"/> when the token is in the schema.</returns>
    /// <exception cref="System.ArgumentNullException"><paramref name="token"/> is <see langword="null"/>.</exception>
    internal static bool TryParse(string token, out PrintWhat value)
    {
        int index = ModelProperty.IndexOfToken(s_printWhat, token);
        value = index < 0 ? PrintWhat.Slides : (PrintWhat)index;
        return index >= 0;
    }

    /// <summary>Gets the token of a print color mode.</summary>
    /// <param name="value">A member.</param>
    /// <returns>The <c>ST_PrintColorMode</c> token.</returns>
    /// <exception cref="System.ArgumentOutOfRangeException"><paramref name="value"/> is not a member.</exception>
    internal static string ToToken(PrintColorMode value)
    {
        ModelProperty.ThrowIfUndefined(value, nameof(value));
        return s_colorMode[(int)value];
    }

    /// <summary>Maps a token to a print color mode.</summary>
    /// <param name="token">The attribute value.</param>
    /// <param name="value">The member, or <see cref="PrintColorMode.Color"/> (the schema default) when the token is not in the schema.</param>
    /// <returns><see langword="true"/> when the token is in the schema.</returns>
    /// <exception cref="System.ArgumentNullException"><paramref name="token"/> is <see langword="null"/>.</exception>
    internal static bool TryParse(string token, out PrintColorMode value)
    {
        int index = ModelProperty.IndexOfToken(s_colorMode, token);
        value = index < 0 ? PrintColorMode.Color : (PrintColorMode)index;
        return index >= 0;
    }

    /// <summary>Gets the token of a photo album layout.</summary>
    /// <param name="value">A member.</param>
    /// <returns>The <c>ST_PhotoAlbumLayout</c> token.</returns>
    /// <exception cref="System.ArgumentOutOfRangeException"><paramref name="value"/> is not a member.</exception>
    internal static string ToToken(PhotoAlbumLayout value)
    {
        ModelProperty.ThrowIfUndefined(value, nameof(value));
        return s_layout[(int)value];
    }

    /// <summary>Maps a token to a photo album layout.</summary>
    /// <param name="token">The attribute value.</param>
    /// <param name="value">The member, or <see cref="PhotoAlbumLayout.FitToSlide"/> (the schema default) when the token is not in the schema.</param>
    /// <returns><see langword="true"/> when the token is in the schema.</returns>
    /// <exception cref="System.ArgumentNullException"><paramref name="token"/> is <see langword="null"/>.</exception>
    internal static bool TryParse(string token, out PhotoAlbumLayout value)
    {
        int index = ModelProperty.IndexOfToken(s_layout, token);
        value = index < 0 ? PhotoAlbumLayout.FitToSlide : (PhotoAlbumLayout)index;
        return index >= 0;
    }

    /// <summary>Gets the token of a photo album frame shape.</summary>
    /// <param name="value">A member.</param>
    /// <returns>The <c>ST_PhotoAlbumFrameShape</c> token.</returns>
    /// <exception cref="System.ArgumentOutOfRangeException"><paramref name="value"/> is not a member.</exception>
    internal static string ToToken(PhotoAlbumFrameShape value)
    {
        ModelProperty.ThrowIfUndefined(value, nameof(value));
        return s_frame[(int)value];
    }

    /// <summary>Maps a token to a photo album frame shape.</summary>
    /// <param name="token">The attribute value.</param>
    /// <param name="value">The member, or <see cref="PhotoAlbumFrameShape.FrameStyle1"/> (the schema default) when the token is not in the schema.</param>
    /// <returns><see langword="true"/> when the token is in the schema.</returns>
    /// <exception cref="System.ArgumentNullException"><paramref name="token"/> is <see langword="null"/>.</exception>
    internal static bool TryParse(string token, out PhotoAlbumFrameShape value)
    {
        int index = ModelProperty.IndexOfToken(s_frame, token);
        value = index < 0 ? PhotoAlbumFrameShape.FrameStyle1 : (PhotoAlbumFrameShape)index;
        return index >= 0;
    }
}
