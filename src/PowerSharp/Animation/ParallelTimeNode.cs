// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Animation;

/// <summary>
/// A time container whose children run in parallel (<c>p:par</c>, spec 20 sections 3.1 and 3.4, FR-ANI-003, SR-ANI-010). The root
/// of a timing tree is one of these; so is every click group, with group, after group and effect of the canonical structure of
/// section 6.2.
/// </summary>
/// <remarks>The common time node (<c>p:cTn</c>) that every time node owns is added by T20.04.03.</remarks>
public sealed class ParallelTimeNode : TimeNode
{
    /// <summary>Initializes a detached parallel container without children.</summary>
    public ParallelTimeNode()
    {
    }

    /// <inheritdoc />
    internal override bool IsContainer => true;
}
