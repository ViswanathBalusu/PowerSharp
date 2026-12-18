// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Diffing;

/// <summary>What happened to an element between the two decks of a <see cref="DeckDiff"/> (spec 40 FR-ENH-001).</summary>
public enum DiffChangeKind
{
    /// <summary>The element exists only in the after deck.</summary>
    Added,

    /// <summary>The element exists only in the before deck.</summary>
    Removed,

    /// <summary>
    /// The element exists in both decks and has another position: another place in the slide order, in the z-order of its slide or in another
    /// group.
    /// </summary>
    Moved,

    /// <summary>The element exists in both decks and one of its declared values differs.</summary>
    Changed,
}
