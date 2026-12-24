// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.AgentInterface;

namespace PowerSharp.Agents;

/// <summary>What a change did, in the words that a front end can translate. A change can be of several kinds.</summary>
public enum ChangeKind
{
    /// <summary>Something else, or something that this host does not know.</summary>
    Other = 0,

    /// <summary>The deck of a snapshot was restored.</summary>
    Restored = 1,

    /// <summary>Slides were added.</summary>
    SlidesAdded = 2,

    /// <summary>Slides were deleted.</summary>
    SlidesDeleted = 3,

    /// <summary>Slides were put in another order, or into sections.</summary>
    SlidesMoved = 4,

    /// <summary>Slides were hidden or shown.</summary>
    SlidesHidden = 5,

    /// <summary>Text was changed.</summary>
    Text = 6,

    /// <summary>The notes were changed.</summary>
    Notes = 7,

    /// <summary>The description of pictures and other elements for people who do not see them was changed.</summary>
    AltText = 8,

    /// <summary>Elements were moved, resized or put in another order.</summary>
    Arrangement = 9,

    /// <summary>Elements were added.</summary>
    ElementsAdded = 10,

    /// <summary>Elements were deleted.</summary>
    ElementsDeleted = 11,

    /// <summary>Tables were changed.</summary>
    Tables = 12,

    /// <summary>Charts were changed.</summary>
    Charts = 13,

    /// <summary>Colors, fonts or other formatting was changed.</summary>
    Formatting = 14,

    /// <summary>The theme, layouts or masters were changed.</summary>
    Design = 15,

    /// <summary>Animations or transitions were changed.</summary>
    Animation = 16,

    /// <summary>Comments were changed.</summary>
    Comments = 17,

    /// <summary>The slide size, the properties or other settings of the deck were changed.</summary>
    Settings = 18,
}

/// <summary>Whether a change is a part of the present deck.</summary>
public enum ChangeStatus
{
    /// <summary>It is older than the undo history, or was given up by an undo and another change after it.</summary>
    Unknown = 0,

    /// <summary>It is in the deck, and an undo can take it back.</summary>
    Present = 1,

    /// <summary>It was taken back, and a redo can make it again.</summary>
    Undone = 2,
}

/// <summary>A change of a workspace from its operation log (FR-AGT-171).</summary>
/// <param name="Sequence">The number of the change in the log of the workspace.</param>
/// <param name="Time">When it was made.</param>
/// <param name="Origin">Who made it.</param>
/// <param name="Channel">The door through which it came.</param>
/// <param name="VersionBefore">The version of the deck before. The versions begin again when a deck is loaded again.</param>
/// <param name="VersionAfter">The version after.</param>
/// <param name="Kinds">What it did, without repetition, the most important first.</param>
/// <param name="Summary">The same in English. Every word is one of the host: no text of the deck is in it.</param>
public sealed record ChangeEntry(
    long Sequence,
    DateTimeOffset Time,
    ChangeOriginKind Origin,
    ChangeChannel Channel,
    long VersionBefore,
    long VersionAfter,
    IReadOnlyList<ChangeKind> Kinds,
    string Summary)
{
    /// <summary>Gets the run that made the change, or <see langword="null"/>.</summary>
    public string? RunId { get; init; }

    /// <summary>Gets the slides that the change names, at most <see cref="MaxSlides"/>. They may have been deleted since.</summary>
    public IReadOnlyList<ElementRef> Slides { get; init; } = [];

    /// <summary>Gets the number of the snapshot that was restored, or <see langword="null"/>.</summary>
    public int? Snapshot { get; init; }

    /// <summary>Gets whether the change is a part of the present deck.</summary>
    public ChangeStatus Status { get; init; }

    /// <summary>
    /// Gets how many changes an undo has to take back so that this one is gone, or <see langword="null"/> when undo does not get there. When there is a number, a slide can be
    /// compared with <see cref="VersionBefore"/>.
    /// </summary>
    public int? UndoSteps { get; init; }

    /// <summary>The most slides in <see cref="Slides"/>.</summary>
    public const int MaxSlides = 50;
}

/// <summary>A part of the list of changes, the newest first.</summary>
/// <param name="DeckVersion">The version of the deck that the list was made for.</param>
/// <param name="Total">How many changes the log has.</param>
/// <param name="Changes">The changes of this part.</param>
public sealed record ChangePage(long DeckVersion, int Total, IReadOnlyList<ChangeEntry> Changes);
