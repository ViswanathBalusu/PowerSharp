// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Animation;

/// <summary>
/// The result of finding the time node that a <see cref="TimeCondition"/> refers to (<see cref="TimeCondition.Resolve"/>, spec 20
/// section 3.4, FR-ANI-043). A reference to a missing node is a failure result, not an exception.
/// </summary>
/// <param name="Status">Whether the node was found, and if not, why.</param>
/// <param name="Node">The node, or <see langword="null"/> unless <paramref name="Status"/> is <see cref="ConditionResolutionStatus.Resolved"/>.</param>
/// <param name="TimeNodeId">The ID the condition refers to, or <see langword="null"/> when its target is no time node reference.</param>
public readonly record struct ConditionResolution(ConditionResolutionStatus Status, TimeNode? Node, uint? TimeNodeId)
{
    /// <summary>Gets a value indicating whether the time node was found.</summary>
    public bool IsResolved => Status == ConditionResolutionStatus.Resolved;
}
