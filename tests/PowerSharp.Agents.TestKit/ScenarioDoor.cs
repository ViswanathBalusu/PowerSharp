// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Agents.TestKit;

/// <summary>
/// The way into the host that a scenario takes. This one is the host itself. The tests of an adapter or of the server override the methods, so that the same scenarios go through
/// their protocol, and give back the events that they read from it.
/// </summary>
public class ScenarioDoor
{
    /// <summary>Starts a run and reads one segment of it.</summary>
    /// <param name="host">The host.</param>
    /// <param name="request">The request.</param>
    /// <returns>The events.</returns>
    public virtual IAsyncEnumerable<AgentEvent> StartAsync(AgentHost host, RunRequest request)
    {
        ArgumentNullException.ThrowIfNull(host);
        return host.StartRunAsync(request);
    }

    /// <summary>Answers the questions of a run that waits, and reads its next segment.</summary>
    /// <param name="host">The host.</param>
    /// <param name="request">The answers.</param>
    /// <returns>The events.</returns>
    public virtual IAsyncEnumerable<AgentEvent> ResumeAsync(AgentHost host, ResumeRequest request)
    {
        ArgumentNullException.ThrowIfNull(host);
        return host.ResumeRunAsync(request);
    }

    /// <summary>Reads on where a segment has ended.</summary>
    /// <param name="host">The host.</param>
    /// <param name="principal">Who asks.</param>
    /// <param name="runId">The run.</param>
    /// <param name="afterSequence">The number of the last event that is known.</param>
    /// <returns>The events.</returns>
    public virtual IAsyncEnumerable<AgentEvent> AttachAsync(AgentHost host, Principal principal, string runId, long afterSequence)
    {
        ArgumentNullException.ThrowIfNull(host);
        return host.AttachAsync(principal, runId, afterSequence);
    }
}
