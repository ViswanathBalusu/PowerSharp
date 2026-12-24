// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Text.Json;
using PowerSharp.AgentInterface;

namespace PowerSharp.Diffing;

/// <summary>What the sides of a merge did to one thing.</summary>
internal enum MergeDecision
{
    /// <summary>Theirs did not change it, or both sides did the same: the merged deck is right as it is.</summary>
    Keep,

    /// <summary>Only theirs changed it.</summary>
    Take,

    /// <summary>Both sides changed it in different ways.</summary>
    Conflict,
}

/// <summary>Where a conflict is.</summary>
/// <param name="Kind">The kind of the element.</param>
/// <param name="Base">The ref in the base deck.</param>
/// <param name="Ours">The ref in ours.</param>
/// <param name="Theirs">The ref in theirs.</param>
internal readonly record struct MergePlace(DiffElementKind Kind, ElementRef? Base, ElementRef? Ours, ElementRef? Theirs);

/// <summary>Collects the conflicts of a merge and settles each by the policy (spec 40 FR-ENH-007, T40.04.04).</summary>
internal sealed class ConflictResolver(MergePolicy policy)
{
    private readonly List<MergeConflict> _conflicts = [];

    /// <summary>Gets the conflicts so far.</summary>
    public IReadOnlyList<MergeConflict> Conflicts => _conflicts;

    /// <summary>Compares the three states of one thing.</summary>
    public static MergeDecision Decide(object? ancestor, object? ours, object? theirs)
    {
        return Equals(ancestor, theirs) || Equals(ours, theirs) ? MergeDecision.Keep : Equals(ancestor, ours) ? MergeDecision.Take : MergeDecision.Conflict;
    }

    /// <summary>Adds a conflict about a value.</summary>
    /// <returns>Which side the merged deck follows. For <see cref="MergeResolution.Both"/> the caller adds the copy of theirs.</returns>
    public MergeResolution Add(MergePlace place, string property, JsonElement was, JsonElement ours, JsonElement theirs, bool canCopy = true)
    {
        MergeResolution resolution = policy switch
        {
            MergePolicy.Fail => MergeResolution.Unresolved,
            MergePolicy.PreferTheirs => MergeResolution.Theirs,
            MergePolicy.KeepBoth when canCopy => MergeResolution.Both,
            _ => MergeResolution.Ours,
        };
        Add(place, property, was, ours, theirs, resolution, isUnsupported: false);
        return resolution;
    }

    /// <summary>Adds the conflict that one side deleted what the other edited.</summary>
    /// <param name="place">The element. The ref of the side that deleted it is <see langword="null"/>.</param>
    /// <param name="was">The element in the base deck.</param>
    /// <param name="edited">The element of the side that edited it.</param>
    /// <returns>Which side the merged deck follows. With <see cref="MergePolicy.KeepBoth"/> it is the one that edited.</returns>
    public MergeResolution AddDeletion(MergePlace place, JsonElement was, JsonElement edited)
    {
        MergeResolution resolution = policy switch
        {
            MergePolicy.Fail => MergeResolution.Unresolved,
            MergePolicy.PreferTheirs => MergeResolution.Theirs,
            MergePolicy.KeepBoth when place.Ours is null => MergeResolution.Theirs,
            _ => MergeResolution.Ours,
        };
        JsonElement gone = ChangeSink.Quote(null);
        Add(place, MergeConflict.Existence, was, place.Ours is null ? gone : edited, place.Theirs is null ? gone : edited, resolution, isUnsupported: false);
        return resolution;
    }

    /// <summary>Adds a change of theirs that the merge cannot carry over.</summary>
    public void Refuse(MergePlace place, string property, JsonElement was, JsonElement ours, JsonElement theirs)
    {
        Add(place, property, was, ours, theirs, policy == MergePolicy.Fail ? MergeResolution.Unresolved : MergeResolution.Ours, isUnsupported: true);
    }

    private void Add(MergePlace place, string property, JsonElement was, JsonElement ours, JsonElement theirs, MergeResolution resolution, bool isUnsupported)
    {
        _conflicts.Add(new MergeConflict(place.Kind, property)
        {
            BaseRef = place.Base,
            OursRef = place.Ours,
            TheirsRef = place.Theirs,
            BaseValue = was,
            OursValue = ours,
            TheirsValue = theirs,
            Resolution = resolution,
            IsUnsupported = isUnsupported,
        });
    }
}
