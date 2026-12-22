// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Immutable;
using PowerSharp.Charts;
using PowerSharp.Packaging.Opc;

namespace PowerSharp.Formats.Pptx.Charts;

/// <summary>The parts of one chart of a package (spec 16 section 5.1).</summary>
/// <param name="Chart">The chart part.</param>
/// <param name="Kind">The kind of the chart.</param>
/// <param name="RelationshipId">The relationship of the page to the chart part.</param>
/// <param name="Members">The parts that the relationships of the chart part lead to, in the order of the relationships.</param>
internal sealed record ChartPartSet(OpcPart Chart, ChartKind Kind, string RelationshipId, ImmutableArray<ChartPartMember> Members)
{
    /// <summary>Finds the first member of a family.</summary>
    /// <param name="family">The family.</param>
    /// <returns>The member, or <see langword="null"/>.</returns>
    public ChartPartMember? Find(ChartPartFamily family)
    {
        foreach (ChartPartMember member in Members)
        {
            if (member.Family == family)
            {
                return member;
            }
        }

        return null;
    }

    /// <summary>Finds the member that a relationship of the chart part leads to.</summary>
    /// <param name="relationshipId">The ID.</param>
    /// <returns>The member, or <see langword="null"/>.</returns>
    public ChartPartMember? FindById(string? relationshipId)
    {
        foreach (ChartPartMember member in Members)
        {
            if (string.Equals(member.Relationship.Id, relationshipId, System.StringComparison.Ordinal))
            {
                return member;
            }
        }

        return null;
    }
}

/// <summary>A part that a chart part refers to.</summary>
/// <param name="Family">The family, or <see langword="null"/> for a part that chapter 16 does not know.</param>
/// <param name="Relationship">The relationship of the chart part.</param>
/// <param name="Part">The part, or <see langword="null"/> for an external target and for a missing part.</param>
internal sealed record ChartPartMember(ChartPartFamily? Family, Relationship Relationship, OpcPart? Part);
