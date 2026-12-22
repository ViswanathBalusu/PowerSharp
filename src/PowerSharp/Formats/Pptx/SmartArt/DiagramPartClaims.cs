// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Packaging.Opc;

namespace PowerSharp.Formats.Pptx.SmartArt;

/// <summary>
/// The diagram parts that the frames of a package use. The first frame of a part has it; a later one gets copies when its page is written (SR-SMA-006), so its page is marked as changed.
/// </summary>
/// <param name="markChanged">Marks a page part as one that the next save must write from the model.</param>
internal sealed class DiagramPartClaims(Action<PartName> markChanged)
{
    private readonly HashSet<PartName> _claimed = [];

    /// <summary>Tells whether a frame has a part.</summary>
    /// <param name="part">The part.</param>
    /// <returns><see langword="true"/> when an earlier frame uses it.</returns>
    public bool IsClaimed(PartName part)
    {
        return _claimed.Contains(part);
    }

    /// <summary>Marks a page as one that the next save writes.</summary>
    /// <param name="page">The page.</param>
    public void MarkChanged(PartName page)
    {
        markChanged(page);
    }

    /// <summary>Claims the parts of a frame.</summary>
    /// <param name="page">The page that shows the frame.</param>
    /// <param name="parts">The parts of its diagram.</param>
    /// <returns>Those that an earlier frame has, or <see langword="null"/> when there are none.</returns>
    public IReadOnlySet<PartName>? Claim(PartName page, IEnumerable<PartName> parts)
    {
        ArgumentNullException.ThrowIfNull(parts);
        HashSet<PartName>? shared = null;
        foreach (PartName part in parts)
        {
            if (!_claimed.Add(part))
            {
                _ = (shared ??= []).Add(part);
            }
        }

        if (shared is not null)
        {
            markChanged(page);
        }

        return shared;
    }
}
