// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;

namespace PowerSharp.Animation;

/// <summary>Keeps the build list in step with the effects (FR-ANI-125, FR-ANI-126).</summary>
internal static class BuildListMaintenance
{
    /// <summary>Gets the entry of a shape and a group, and creates it when there is none. PowerPoint orders the entries by shape ID and group ID, so a new one goes before the first that is greater.</summary>
    /// <param name="timing">The timing.</param>
    /// <param name="shapeId">The ID of the shape.</param>
    /// <param name="groupId">The ID of the group.</param>
    /// <param name="create">Creates the entry for the two IDs.</param>
    /// <returns>The entry.</returns>
    public static BuildEntry GetOrAdd(SlideTiming timing, uint shapeId, uint groupId, Func<uint, uint, BuildEntry> create)
    {
        if (timing.Builds.Find(shapeId, groupId) is { } existing)
        {
            return existing;
        }

        BuildEntry entry = create(shapeId, groupId);
        int index = 0;
        while (index < timing.Builds.Count && (timing.Builds[index].ShapeId, timing.Builds[index].GroupId).CompareTo((shapeId, groupId)) < 0)
        {
            index++;
        }

        timing.Builds.Insert(index, entry);
        return entry;
    }

    /// <summary>Removes the entry of a shape and a group when no effect belongs to it any more.</summary>
    /// <param name="timing">The timing.</param>
    /// <param name="shapeId">The ID of the shape.</param>
    /// <param name="groupId">The ID of the group.</param>
    /// <returns>Whether an entry was removed.</returns>
    public static bool RemoveUnused(SlideTiming timing, uint shapeId, uint groupId)
    {
        if (timing.BuildsOrNull?.Find(shapeId, groupId) is not { } entry)
        {
            return false;
        }

        foreach (TimeNode effect in EffectNodes.Of(timing))
        {
            if (effect.Timing.GroupId == groupId && EffectNodes.ShapeOf(effect) == shapeId)
            {
                return false;
            }
        }

        return timing.Builds.Remove(entry);
    }

    /// <summary>Gets the ID of a new group of a shape: the one after the highest that an entry or an effect of the shape has, as PowerPoint numbers them.</summary>
    /// <param name="timing">The timing.</param>
    /// <param name="shapeId">The ID of the shape.</param>
    /// <returns>The ID, 0 for the first group.</returns>
    public static uint NextGroupId(SlideTiming timing, uint shapeId)
    {
        var used = new HashSet<uint>();
        if (timing.BuildsOrNull is { } builds)
        {
            foreach (BuildEntry entry in builds)
            {
                if (entry.ShapeId == shapeId)
                {
                    _ = used.Add(entry.GroupId);
                }
            }
        }

        foreach (TimeNode effect in EffectNodes.Of(timing))
        {
            if (effect.Timing.GroupId is { } group && EffectNodes.ShapeOf(effect) == shapeId)
            {
                _ = used.Add(group);
            }
        }

        // A file can have the highest number there is; then a free one has to do.
        uint next = used.Count == 0 ? 0 : used.Max();
        next = used.Count > 0 && next < uint.MaxValue ? next + 1 : 0;
        while (used.Contains(next))
        {
            next++;
        }

        return next;
    }
}
