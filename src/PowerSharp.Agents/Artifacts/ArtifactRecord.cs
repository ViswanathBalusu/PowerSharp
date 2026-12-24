// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text.Json;

namespace PowerSharp.Agents;

/// <summary>A file that a run or a person made from the deck of a workspace, kept for download (FR-AGT-166).</summary>
/// <param name="Id">The ID.</param>
/// <param name="Name">The name for people. Its extension fits the media type, and it is never a path.</param>
/// <param name="MediaType">The media type.</param>
/// <param name="Size">The size in bytes.</param>
/// <param name="Sha256">The SHA-256 digest of the content, as lowercase hexadecimal digits.</param>
/// <param name="CreatedAt">When it was made, in UTC.</param>
/// <param name="DeckVersion">The version of the deck that it was made from, or <see langword="null"/> when it was made from a deck that a person attached.</param>
public sealed record ArtifactRecord(string Id, string Name, string MediaType, long Size, string Sha256, DateTimeOffset CreatedAt, long? DeckVersion)
{
    internal static ArtifactRecord Of(StoredFile file)
    {
        return new ArtifactRecord(file.Id, file.Name, file.MediaType, file.Size, file.Sha256, file.CreatedAt, file.DeckVersion);
    }

    internal static ArtifactSummary Summarize(StoredFile file)
    {
        return new ArtifactSummary(file.Id, file.Name, file.MediaType, file.Size) { Version = file.DeckVersion };
    }
}

/// <summary>What came of an export that a person asked for.</summary>
/// <param name="Result">
/// The <c>ExportResult</c> of spec 27 section 12.6; or an object whose only member <c>error</c> has the code, the place in the request, the message and the hint, when the request is
/// refused or fails.
/// </param>
/// <param name="Artifact">The file, or <see langword="null"/> for a dry run and for a request that failed.</param>
/// <param name="ErrorCode">The code of the error, such as <c>PSA2703</c>, or <see langword="null"/>.</param>
public sealed record ArtifactExportResult(JsonElement Result, ArtifactRecord? Artifact, string? ErrorCode);
