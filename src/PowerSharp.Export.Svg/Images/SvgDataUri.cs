// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Export.Svg.Images;

/// <summary>Makes data URIs (RFC 2397) in one string, without a second copy of the Base64 text of a large image.</summary>
internal static class SvgDataUri
{
    private const string Scheme = "data:";
    private const string Encoding = ";base64,";

    /// <summary>Makes the data URI of a content.</summary>
    /// <param name="mediaType">The media type.</param>
    /// <param name="content">The content.</param>
    /// <returns>The URI; its Base64 text has no line breaks (RFC 4648 section 4).</returns>
    public static string Create(string mediaType, ReadOnlySpan<byte> content)
    {
        ArgumentNullException.ThrowIfNull(mediaType);
        long length = Scheme.Length + mediaType.Length + Encoding.Length + (((long)content.Length + 2) / 3 * 4);
        return string.Create(checked((int)length), new State(mediaType, content), static (target, state) =>
        {
            Scheme.CopyTo(target);
            target = target[Scheme.Length..];
            state.MediaType.CopyTo(target);
            target = target[state.MediaType.Length..];
            Encoding.CopyTo(target);
            _ = Convert.TryToBase64Chars(state.Content, target[Encoding.Length..], out _);
        });
    }

    private readonly ref struct State(string mediaType, ReadOnlySpan<byte> content)
    {
        public string MediaType { get; } = mediaType;

        public ReadOnlySpan<byte> Content { get; } = content;
    }
}
