// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.AgentInterface;
using PowerSharp.Ai;

namespace PowerSharp.Agents;

/// <summary>Makes the <see cref="DeckChange"/>s of one workspace from the notifications of its session (FR-AGT-050). It is used by one thread at a time.</summary>
/// <param name="principal">The owner of the workspace.</param>
/// <param name="clock">The clock.</param>
/// <param name="start">The number after which the changes are counted.</param>
internal sealed class ChangeFeed(Principal principal, TimeProvider clock, long start)
{
    private long _sequence = start;

    /// <summary>Tells whether a notification is about a change. Saving a deck leaves its version as it is.</summary>
    internal static bool IsChange(SessionCommit commit)
    {
        return commit.Kind is not (SessionCommitKind.Save or SessionCommitKind.Close);
    }

    /// <summary>Gets the IDs of the slides that the refs of a change are on, also of deleted ones, or <see langword="null"/> when the change is not scoped to slides.</summary>
    internal static HashSet<uint>? SlidesOf(SessionCommit commit)
    {
        var slides = new HashSet<uint>();

        // A change that names nothing can have altered anything.
        return Add(commit.Created) && Add(commit.Changed) && Add(commit.Deleted) && slides.Count > 0 ? slides : null;

        bool Add(IReadOnlyList<ElementRef> refs)
        {
            foreach (ElementRef item in refs)
            {
                if (item.Scope.Kind is not (RefScopeKind.Slide or RefScopeKind.Notes))
                {
                    return false;
                }

                _ = slides.Add(item.Scope.Id);
            }

            return true;
        }
    }

    internal DeckChange Next(SessionCommit commit, IReadOnlyList<ElementRef> slides)
    {
        return new DeckChange(
            ++_sequence,
            clock.GetUtcNow(),
            commit,
            slides,
            OriginScope.Parse(commit.Origin).ToOrigin(principal));
    }
}
