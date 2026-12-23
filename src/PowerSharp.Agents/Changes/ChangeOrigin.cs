// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Agents;

/// <summary>Who made a change.</summary>
public enum ChangeOriginKind
{
    /// <summary>A person, through a front end.</summary>
    User = 0,

    /// <summary>An agent: a run of the host, or a model that works through another door.</summary>
    Agent = 1,

    /// <summary>The host itself.</summary>
    System = 2,
}

/// <summary>
/// Where a change of a deck came from (FR-AGT-051). The host makes it from the authenticated call and the running run; nothing in it comes from what a client
/// or a model sends.
/// </summary>
public sealed record ChangeOrigin
{
    internal ChangeOrigin(ChangeOriginKind kind, ChangeChannel channel, string? runId, Principal principal)
    {
        Kind = kind;
        Channel = channel;
        RunId = runId;
        Principal = principal;
    }

    /// <summary>Gets who made the change.</summary>
    public ChangeOriginKind Kind { get; }

    /// <summary>Gets the door through which the change came in.</summary>
    public ChangeChannel Channel { get; }

    /// <summary>Gets the run that made the change, or <see langword="null"/> when no run did.</summary>
    public string? RunId { get; }

    /// <summary>Gets the principal, who is the owner of the workspace.</summary>
    public Principal Principal { get; }
}
