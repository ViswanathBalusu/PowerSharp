// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Agents;

/// <summary>Where a run of the deck agent is (spec 41 section 6.1).</summary>
public enum RunState
{
    /// <summary>The agent works.</summary>
    Running = 0,

    /// <summary>The run waits for the answer of a person.</summary>
    Waiting = 1,

    /// <summary>The agent finished.</summary>
    Completed = 2,

    /// <summary>The run ended with an error. What it changed before stays.</summary>
    Failed = 3,

    /// <summary>The run was cancelled. What it changed before stays.</summary>
    Cancelled = 4,
}
