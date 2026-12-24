// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Ai;

namespace PowerSharp.Agents;

public sealed partial class AgentHost
{
    private readonly Dictionary<ChangeChannel, WorkspaceSessionProvider> _providers = [];

    /// <summary>Gets the shared state of a workspace as it is now (FR-AGT-070).</summary>
    /// <param name="principal">Who asks.</param>
    /// <param name="workspaceId">The workspace. Its deck is loaded when it is not in memory.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The state. <see cref="WatchAsync"/> goes on from its <see cref="AgentUiState.Seq"/>.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="AgentHostException">The principal has no such workspace (<c>PSA4101</c>), or it cannot be loaded (<c>PSA4114</c>).</exception>
    /// <exception cref="ObjectDisposedException">The host was disposed.</exception>
    public async ValueTask<AgentUiState> GetStateAsync(Principal principal, string workspaceId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(principal);
        ArgumentNullException.ThrowIfNull(workspaceId);
        using WorkspaceAccess access = await _workspaces.AcquireAsync(principal, workspaceId, exclusive: false, cancellationToken, WorkspacePart.State).ConfigureAwait(false);
        return access.State.Current;
    }

    /// <summary>Gets a question of a run that is open, with all that somebody needs to answer it; the state has only its title (FR-AGT-130).</summary>
    /// <param name="principal">Who asks.</param>
    /// <param name="workspaceId">The workspace.</param>
    /// <param name="interactionId">The ID of the interaction.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The interaction.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="AgentHostException">
    /// The principal has no such workspace (<c>PSA4101</c>), or no question with the ID is open there (<c>PSA4104</c>), also when it was answered or its time is over.
    /// </exception>
    /// <exception cref="ObjectDisposedException">The host was disposed.</exception>
    public async ValueTask<Interaction> GetInteractionAsync(Principal principal, string workspaceId, string interactionId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(principal);
        ArgumentNullException.ThrowIfNull(workspaceId);
        ArgumentNullException.ThrowIfNull(interactionId);
        using WorkspaceAccess access = await _workspaces.AcquireAsync(principal, workspaceId, exclusive: false, cancellationToken, WorkspacePart.Record).ConfigureAwait(false);
        return access.Workspace.Run?.Interactions.FindOpen(interactionId) ?? throw HostErrors.InteractionUnknown();
    }

    /// <summary>
    /// Watches a workspace: every change of its deck, from whatever door it comes, and every update of its shared state, in order (FR-AGT-052).
    /// </summary>
    /// <remarks>
    /// <para>
    /// The stream goes on after <paramref name="afterSequence"/> while the host has all events since then
    /// (<see cref="AgentHostLimits.MaxRetainedWorkspaceEvents"/>, <see cref="AgentHostLimits.MaxRetainedWorkspaceBytes"/>). Otherwise it begins with a
    /// <see cref="WorkspaceReset"/>. That is also so when the workspace was loaded again in the meantime.
    /// </para>
    /// <para>
    /// The stream ends when the workspace is deleted, when the host is disposed, and when the reader falls so far behind that more events wait than
    /// <see cref="AgentHostLimits.MaxQueuedEvents"/> or <see cref="AgentHostLimits.MaxQueuedBytes"/> allow. A reader that wants to go on calls again with the last
    /// <see cref="WorkspaceEvent.Sequence"/> that it has; when the workspace is gone, that call fails.
    /// </para>
    /// <para>
    /// A workspace that somebody watches stays in memory. End the enumeration, or cancel it, when it is not needed any more.
    /// </para>
    /// </remarks>
    /// <param name="principal">Who watches.</param>
    /// <param name="workspaceId">The workspace. Its deck is loaded when it is not in memory.</param>
    /// <param name="afterSequence">The number of the last event or state that the caller has. Any number that the host does not know gives a reset, as 0 does.</param>
    /// <param name="cancellationToken">Ends the stream with an <see cref="OperationCanceledException"/>.</param>
    /// <returns>The events. The failures come when the first is asked for.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="AgentHostException">The principal has no such workspace (<c>PSA4101</c>), or it cannot be loaded (<c>PSA4114</c>).</exception>
    /// <exception cref="ObjectDisposedException">The host was disposed.</exception>
    public IAsyncEnumerable<WorkspaceEvent> WatchAsync(
        Principal principal, string workspaceId, long afterSequence = 0, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(principal);
        ArgumentNullException.ThrowIfNull(workspaceId);
        return ReadAsync(principal, workspaceId, afterSequence, cancellationToken);
    }

    /// <summary>
    /// Gets what serves the workspaces of each principal as open decks to another front end, such as an MCP server next to the host (FR-AGT-023).
    /// </summary>
    /// <remarks>
    /// <para>
    /// The handle of a deck stays the same for as long as the workspace exists, whether its deck is in memory or not; the deck is loaded when a call needs it. A call
    /// waits for the workspace like any other, and what it changes is in the shared state and with the subscribers when it returns. The change has the kind
    /// <see cref="ChangeOriginKind.Agent"/> and the given channel, whatever the caller says about itself.
    /// </para>
    /// <para>
    /// The sessions neither open, create, build nor close a deck: workspaces are made and deleted through <see cref="Workspaces"/>. A session belongs to the host and
    /// lists the workspaces that the principal had when the front end last asked for the session.
    /// </para>
    /// </remarks>
    /// <param name="channel">The door that the front end is.</param>
    /// <returns>The provider, which is the same for the same channel. Its principal is the <see cref="Principal.Id"/>, which the front end takes from the authenticated request.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="channel"/> is not a defined value.</exception>
    public IPresentationSessionProvider GetSessionProvider(ChangeChannel channel)
    {
        if (!Enum.IsDefined(channel))
        {
            throw new ArgumentOutOfRangeException(nameof(channel));
        }

        lock (_providers)
        {
            if (!_providers.TryGetValue(channel, out WorkspaceSessionProvider? provider))
            {
                provider = new WorkspaceSessionProvider(_workspaces, Options.Session, channel);
                _workspaces.Observe(provider);
                _providers.Add(channel, provider);
            }

            return provider;
        }
    }

    /// <summary>
    /// Gets the rules of the host for changes that come through a front end without runs, such as an MCP server on <see cref="GetSessionProvider"/>: the
    /// <see cref="AgentHostOptions.Approval"/> decide, from the dry run of a change, whether a person has to approve it, and an <c>undo</c> takes back nothing but the latest changes of the same front end.
    /// </summary>
    /// <remarks>
    /// Set it as <see cref="ToolsetOptions.Approval"/> together with <see cref="ApprovalScope.EveryChange"/>. The MCP server of <c>PowerSharp.Mcp</c> asks the person behind a client that supports
    /// elicitation about what needs an approval; for every other client such a change is refused.
    /// </remarks>
    /// <param name="channel">The door that the front end is.</param>
    /// <returns>The handler.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="channel"/> is not a defined value.</exception>
    public IApprovalHandler GetApprovalHandler(ChangeChannel channel)
    {
        return Enum.IsDefined(channel) ? new ExternalDoorPolicy(_workspaces, Options.Approval, channel) : throw new ArgumentOutOfRangeException(nameof(channel));
    }

    private async IAsyncEnumerable<WorkspaceEvent> ReadAsync(
        Principal principal, string workspaceId, long afterSequence, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        WorkspaceState.Subscription subscription;
        using (WorkspaceAccess access = await _workspaces.AcquireAsync(principal, workspaceId, exclusive: false, cancellationToken, WorkspacePart.State).ConfigureAwait(false))
        {
            subscription = access.Subscribe(afterSequence);
        }

        using (subscription)
        {
            while (await subscription.Queue.TakeAsync(cancellationToken).ConfigureAwait(false) is { } item)
            {
                yield return item;
            }
        }
    }
}
