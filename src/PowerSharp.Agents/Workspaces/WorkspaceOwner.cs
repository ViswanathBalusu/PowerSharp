// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using PowerSharp.Ai;

namespace PowerSharp.Agents;

/// <summary>What the host has in memory for one principal: a session of its own, so that no handle of a deck leads to the deck of somebody else.</summary>
internal sealed class WorkspaceOwner(Principal principal, PresentationSession session) : IDisposable
{
    internal Principal Principal { get; } = principal;

    internal PresentationSession Session { get; } = session;

    /// <summary>Gets the workspaces by ID. It is used only under the lock of <see cref="WorkspaceLoader"/>, like <see cref="Places"/>.</summary>
    internal Dictionary<string, Workspace> Workspaces { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets or sets the number of decks that are in memory or being loaded.</summary>
    internal int Places { get; set; }

    /// <summary>Gets what lets one call at a time look whether the ID of a thread is free and take it.</summary>
    internal SemaphoreSlim ThreadGate { get; } = new(1, 1);

    public void Dispose()
    {
        Session.Dispose();
        ThreadGate.Dispose();
    }
}
