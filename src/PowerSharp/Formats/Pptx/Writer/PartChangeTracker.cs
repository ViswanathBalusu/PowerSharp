// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Collections.Immutable;
using PowerSharp.Packaging.Opc;

namespace PowerSharp.Formats.Pptx.Writer;

/// <summary>
/// Which parts of the source a save writes byte for byte, relationships parts included (T32.07.01, FR-SEC-161; spec 32 section 6.4). The flags come
/// from the model change notifications that <see cref="SourcePartTracker"/> records and from the part plan of the save, which decides from them what
/// is copied. Nothing is serialized to compare.
/// </summary>
internal sealed class PartChangeTracker
{
    private readonly HashSet<PartName> _unchanged = [];

    /// <summary>Reads the flags of a save.</summary>
    /// <param name="source">The parts of the source.</param>
    /// <param name="plan">The decisions of the save about them.</param>
    internal PartChangeTracker(SourcePartTracker source, DirtyPartPlan plan)
    {
        foreach (PartDecision decision in plan.Parts)
        {
            if (decision.Content.IsVerbatim && decision.Part.Source == decision.Part.Name)
            {
                _ = _unchanged.Add(decision.Part.Name);
                if (decision.Relationships is { IsVerbatim: true })
                {
                    _ = _unchanged.Add(decision.Part.Name.GetRelationshipsPartName());
                }
            }
        }

        if (plan.PackageRelationships.IsVerbatim)
        {
            _ = _unchanged.Add(PartName.PackageRelationships);
        }

        var changed = new List<PartName>();
        foreach (SourcePart part in source.Parts)
        {
            if (!part.IsReachable)
            {
                continue;
            }

            Add(part.Name);
            if (part.HasRelationshipsPart)
            {
                Add(part.Name.GetRelationshipsPartName());
            }
        }

        Add(PartName.PackageRelationships);
        changed.Sort(static (left, right) => left.CompareTo(right));
        Changed = [.. changed];

        void Add(PartName name)
        {
            if (!_unchanged.Contains(name))
            {
                changed.Add(name);
            }
        }
    }

    /// <summary>Gets the parts and relationships parts of the source that the save does not copy (rewritten or left out), in name order.</summary>
    internal ImmutableArray<PartName> Changed { get; }

    /// <summary>Gets whether a part or a relationships part of the source is written byte for byte.</summary>
    /// <param name="part">The name of the part or relationships part.</param>
    /// <returns><see langword="false"/> also for a name that the source does not have.</returns>
    internal bool IsUnchanged(PartName part)
    {
        return _unchanged.Contains(part);
    }
}
