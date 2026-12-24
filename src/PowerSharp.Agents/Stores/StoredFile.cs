// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Agents;

/// <summary>Whether a file came into a workspace or was made in it.</summary>
public enum StoredFileKind
{
    /// <summary>A file that a person uploaded.</summary>
    Upload = 0,

    /// <summary>A file that a run or a person made from the deck.</summary>
    Artifact = 1,
}

/// <summary>What a store keeps about an upload or an artifact next to its content.</summary>
/// <param name="Id">The ID, which the host made.</param>
/// <param name="Kind">Whether it is an upload or an artifact.</param>
/// <param name="Name">The name for people. A person or a model may have chosen it: it is never part of a path.</param>
/// <param name="MediaType">The media type, which the host found out from the content or the export.</param>
/// <param name="CreatedAt">When the file was stored.</param>
/// <param name="Size">The number of bytes. The store counts them.</param>
/// <param name="Sha256">The SHA-256 of the content in lowercase hexadecimal digits. The store computes it.</param>
/// <param name="DeckVersion">The version of the deck from which an artifact was made, or <see langword="null"/>.</param>
public sealed record StoredFile(
    string Id,
    StoredFileKind Kind,
    string Name,
    string MediaType,
    DateTimeOffset CreatedAt,
    long Size = 0,
    string Sha256 = "",
    long? DeckVersion = null)
{
    /// <summary>Gets what the reader said about an uploaded deck, or <see langword="null"/>. A store keeps it as it is.</summary>
    public UploadCheck? Check { get; init; }
}
