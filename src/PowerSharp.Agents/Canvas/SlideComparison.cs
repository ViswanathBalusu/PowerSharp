// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.AgentInterface;

namespace PowerSharp.Agents;

/// <summary>The earlier state that a slide is compared with: a version that undo still reaches, or a snapshot.</summary>
public sealed record SlideBaseline
{
    private SlideBaseline(long? version, int? snapshot)
    {
        Version = version;
        Snapshot = snapshot;
    }

    /// <summary>Gets the version, or <see langword="null"/>.</summary>
    public long? Version { get; }

    /// <summary>Gets the number of the snapshot, or <see langword="null"/>.</summary>
    public int? Snapshot { get; }

    /// <summary>Compares with a version of the deck.</summary>
    /// <param name="version">A version from before or after a change that undo can take back.</param>
    /// <returns>The state.</returns>
    public static SlideBaseline OfVersion(long version)
    {
        return new SlideBaseline(version, null);
    }

    /// <summary>Compares with a snapshot.</summary>
    /// <param name="number">The <see cref="WorkspaceSnapshot.Number"/>.</param>
    /// <returns>The state.</returns>
    public static SlideBaseline OfSnapshot(int number)
    {
        return new SlideBaseline(null, number);
    }
}

/// <summary>A slide as it was and as it is (FR-AGT-171).</summary>
/// <param name="Slide">The slide.</param>
/// <param name="DeckVersion">The version of the present deck.</param>
/// <param name="Before">The slide as it was, or <see langword="null"/> when the earlier deck did not have it.</param>
/// <param name="After">The slide as it is, with an outline around what is different, or <see langword="null"/> when the present deck does not have it.</param>
/// <param name="Changed">The elements that look different. It is empty when one of the images is missing.</param>
/// <param name="IsSame">Whether both images are there and nobody could tell them apart.</param>
public sealed record SlideComparison(
    ElementRef Slide, long DeckVersion, SlideImage? Before, SlideImage? After, IReadOnlyList<ElementRef> Changed, bool IsSame);
