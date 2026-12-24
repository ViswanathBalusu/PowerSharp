// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Agents;

/// <summary>What an uploaded file is, by its content.</summary>
public enum UploadType
{
    /// <summary>A presentation.</summary>
    Deck = 0,

    /// <summary>A picture: pixels or SVG.</summary>
    Image = 1,

    /// <summary>Plain text, Markdown or CSV, in UTF-8.</summary>
    Text = 2,
}

/// <summary>An uploaded file (FR-AGT-164).</summary>
/// <param name="Id">The ID, made by the host.</param>
/// <param name="Name">A name to show to people. Its extension fits the content.</param>
/// <param name="Type">What the file is.</param>
/// <param name="MediaType">The media type, by the content.</param>
/// <param name="Size">The size in bytes.</param>
/// <param name="Sha256">The SHA-256 of the content in lower-case hexadecimal.</param>
/// <param name="CreatedAt">When it was uploaded.</param>
public sealed record UploadRecord(string Id, string Name, UploadType Type, string MediaType, long Size, string Sha256, DateTimeOffset CreatedAt)
{
    /// <summary>
    /// Gets what the reader said about a deck, also when it found nothing. It is <see langword="null"/> for a file that is no deck, and for one that was uploaded before the host kept it.
    /// </summary>
    public UploadCheck? Check { get; init; }

    internal static UploadRecord Of(StoredFile file)
    {
        return new UploadRecord(file.Id, file.Name, TypeOf(file.MediaType), file.MediaType, file.Size, file.Sha256, file.CreatedAt) { Check = file.Check };
    }

    internal static UploadType TypeOf(string mediaType)
    {
        return mediaType.StartsWith("image/", StringComparison.Ordinal) ? UploadType.Image
            : mediaType.StartsWith("text/", StringComparison.Ordinal) ? UploadType.Text
            : UploadType.Deck;
    }
}
