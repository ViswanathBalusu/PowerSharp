// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Agents;

/// <summary>What the host tells about a workspace to its owner.</summary>
/// <param name="Id">The ID.</param>
/// <param name="Title">The title. It is text of a person, and empty when the stored record cannot be read.</param>
/// <param name="CreatedAt">When the workspace was created.</param>
/// <param name="UpdatedAt">When it was last renamed or saved after a change.</param>
/// <param name="DeckVersion">The version of the deck. It starts again when the deck was loaded again.</param>
/// <param name="IsLoaded">Whether the deck is in memory.</param>
/// <param name="HasUnsavedChanges">Whether the deck in memory has changes that are not in the store yet.</param>
/// <param name="CanUndo">Whether the newest change can be undone. The history does not survive when the deck leaves the memory (FR-AGT-028).</param>
/// <param name="CanRedo">Whether a change that was undone can be made again.</param>
/// <param name="ErrorCode"><c>PSA4114</c> when the workspace could not be read or saved, or <see langword="null"/>.</param>
/// <param name="SlideCount">The number of slides.</param>
public sealed record WorkspaceInfo(
    string Id,
    string Title,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    long DeckVersion,
    bool IsLoaded = false,
    bool HasUnsavedChanges = false,
    bool CanUndo = false,
    bool CanRedo = false,
    string? ErrorCode = null,
    int SlideCount = 0)
{
    /// <summary>The most characters of a title.</summary>
    public const int MaxTitleLength = 200;
}
