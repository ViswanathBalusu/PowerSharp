// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.SmartArt;

/// <summary>Makes the model IDs of new points and connections (FR-SMA-026).</summary>
internal static class ModelIdAllocator
{
    /// <summary>Allocates an ID that no point or connection of the diagram has.</summary>
    /// <param name="ids">The identifier service of the presentation, which owns the seed and undoes the allocation with its transaction.</param>
    /// <param name="data">The data model that gets the item. Its document point names the counter, so that the IDs of a diagram do not depend on edits of other ones.</param>
    /// <returns>A GUID in braces and upper case.</returns>
    internal static string Allocate(DeterministicIds ids, SmartArtDataModel data)
    {
        ArgumentNullException.ThrowIfNull(ids);
        ArgumentNullException.ThrowIfNull(data);
        string kind = Kind(data);
        while (true)
        {
            // The same file gives the same seed after a reload, so an ID of an earlier session can come again.
            string id = ids.NewGuid(kind).ToString("B").ToUpperInvariant();
            if (data.FindPoint(id) is null && data.FindConnection(id) is null)
            {
                return id;
            }
        }
    }

    /// <summary>Allocates many IDs without a look into the model, whose index a change of the model throws away.</summary>
    /// <param name="ids">The identifier service.</param>
    /// <param name="kind">The result of <see cref="Kind"/> for the model before the first change.</param>
    /// <param name="used">The IDs that are taken, compared without case; the new one is added.</param>
    /// <returns>A GUID in braces and upper case.</returns>
    internal static string Allocate(DeterministicIds ids, string kind, HashSet<string> used)
    {
        ArgumentNullException.ThrowIfNull(ids);
        ArgumentNullException.ThrowIfNull(used);
        while (true)
        {
            string id = ids.NewGuid(kind).ToString("B").ToUpperInvariant();
            if (used.Add(id))
            {
                return id;
            }
        }
    }

    /// <summary>Gets the name of the counter of a diagram.</summary>
    /// <param name="data">The data model.</param>
    /// <returns>The name.</returns>
    internal static string Kind(SmartArtDataModel data)
    {
        ArgumentNullException.ThrowIfNull(data);
        return "smartArt:" + data.Tree.Document?.ModelId.ToUpperInvariant();
    }
}
