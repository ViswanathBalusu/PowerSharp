// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Animation;

/// <summary>
/// A time container of which at most one child is active at a time (<c>p:excl</c>, spec 20 sections 3.1 and 3.4, FR-ANI-003,
/// SR-ANI-010).
/// </summary>
/// <remarks>The common time node (<c>p:cTn</c>) that every time node owns is added by T20.04.03.</remarks>
public sealed class ExclusiveTimeNode : TimeNode
{
    /// <summary>Initializes a detached exclusive container without children.</summary>
    public ExclusiveTimeNode()
    {
    }

    /// <inheritdoc />
    internal override bool IsContainer => true;
}
