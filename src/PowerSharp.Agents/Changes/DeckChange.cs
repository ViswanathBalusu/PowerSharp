// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.AgentInterface;
using PowerSharp.Ai;

namespace PowerSharp.Agents;

/// <summary>
/// A committed change of the deck of a workspace, from whatever door it came (FR-AGT-050). It tells about something that has happened; whoever gets it can neither
/// stop nor alter the change.
/// </summary>
/// <remarks>
/// Compare versions only within one life of the workspace in memory: the version of the deck starts again when the deck is loaded again. <see cref="Sequence"/> goes
/// on.
/// </remarks>
public sealed record DeckChange
{
    internal DeckChange(long sequence, DateTimeOffset time, SessionCommit commit, IReadOnlyList<ElementRef> slides, ChangeOrigin origin)
    {
        Sequence = sequence;
        Time = time;
        Kind = commit.Kind;
        VersionBefore = commit.VersionBefore;
        VersionAfter = commit.VersionAfter;
        Created = commit.Created;
        Changed = commit.Changed;
        Deleted = commit.Deleted;
        Slides = slides;
        Origin = origin;
    }

    /// <summary>
    /// Gets the number of the change in its workspace. It increases by one with each change, and a workspace that is loaded again goes on with a higher one. It is not
    /// the number of the <see cref="WorkspaceEvent"/> that brings the change, because not every event has one.
    /// </summary>
    public long Sequence { get; }

    /// <summary>Gets when the host took notice of the change.</summary>
    public DateTimeOffset Time { get; }

    /// <summary>Gets what changed the deck. It is never a save or a close, which leave the version as it is.</summary>
    public SessionCommitKind Kind { get; }

    /// <summary>Gets the version of the deck before the change.</summary>
    public long VersionBefore { get; }

    /// <summary>Gets the version of the deck after the change.</summary>
    public long VersionAfter { get; }

    /// <summary>Gets the refs of the elements that the change created.</summary>
    public IReadOnlyList<ElementRef> Created { get; }

    /// <summary>Gets the refs of the elements that the change altered.</summary>
    public IReadOnlyList<ElementRef> Changed { get; }

    /// <summary>Gets the refs of the elements that the change deleted; they no longer resolve.</summary>
    public IReadOnlyList<ElementRef> Deleted { get; }

    /// <summary>
    /// Gets the refs of the affected slides, in the order of the deck: those whose <see cref="SlideSummary.Rev"/> the change advanced. They are the slides that it
    /// touched and those that have another place now, or every slide when the change is not scoped to slides. A deleted slide is in <see cref="Deleted"/> only.
    /// </summary>
    public IReadOnlyList<ElementRef> Slides { get; }

    /// <summary>Gets where the change came from.</summary>
    public ChangeOrigin Origin { get; }
}
