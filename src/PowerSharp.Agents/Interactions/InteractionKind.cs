// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Agents;

/// <summary>What the host asks a person in the middle of a run (FR-AGT-130).</summary>
public enum InteractionKind
{
    /// <summary>Whether a change may be made.</summary>
    Approval = 0,

    /// <summary>Whether a deck may be built from an outline, which the person can edit.</summary>
    OutlineReview = 1,

    /// <summary>Values for a few fields.</summary>
    Input = 2,

    /// <summary>One of several options.</summary>
    Choice = 3,
}

/// <summary>How an interaction ended.</summary>
public enum InteractionStatus
{
    /// <summary>The person answered.</summary>
    Resolved = 0,

    /// <summary>The person did not answer: the interaction was cancelled or expired.</summary>
    Cancelled = 1,
}
