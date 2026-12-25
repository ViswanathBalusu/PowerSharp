// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;

namespace PowerSharp.Agents;

public sealed partial class AgentHost
{
    /// <summary>Gets the runs, for tests.</summary>
    internal RunRegistry Runs { get; }

    private IReadOnlyList<string>? _toolNames;

    /// <summary>
    /// Gets the names of the tools that every run of this host is offered, in the order in which the model gets them: those of PowerSharp that <see cref="AgentHostOptions.Tools"/> lets through,
    /// <see cref="AgentHostOptions.ExtraTools"/>, and the tools of the host itself.
    /// </summary>
    public IReadOnlyList<string> ToolNames => _toolNames ??= Options.GetToolNames();

    /// <summary>
    /// Starts a run of the deck agent in a workspace: the message of the person goes into the thread, and the agent works on the deck until it is finished
    /// (spec 41 section 6.1).
    /// </summary>
    /// <remarks>
    /// <para>
    /// The run starts when the first event is asked for. The events begin with <see cref="RunStarted"/> and a <see cref="StateSnapshot"/> and end with
    /// <see cref="RunFinished"/> or <see cref="RunFailed"/>. By then the messages are in the thread and the workspace is saved. When the outcome is
    /// <see cref="RunOutcome.Waiting"/>, the run has a question to a person and goes on with <see cref="ResumeRunAsync"/>.
    /// </para>
    /// <para>
    /// Ending the enumeration, or cancelling it, cancels the run, except for a run that came through <see cref="ChangeChannel.A2A"/>, which goes on. What the run
    /// changed before stays in the deck and can be undone.
    /// </para>
    /// <para>
    /// A reader that falls so far behind that more events wait than <see cref="AgentHostLimits.MaxQueuedEvents"/> or <see cref="AgentHostLimits.MaxQueuedBytes"/> allow
    /// gets no more of them. A run that came through <see cref="ChangeChannel.AgUi"/> is cancelled then; every other goes on, and <see cref="AttachAsync"/> has its events.
    /// </para>
    /// </remarks>
    /// <param name="request">The request.</param>
    /// <param name="cancellationToken">Cancels the start, and later the run.</param>
    /// <returns>The events of the run. The failures come when the first is asked for.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="request"/> or a member of it is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The channel is not a defined value.</exception>
    /// <exception cref="AgentHostException">
    /// The principal has no such workspace or thread (<c>PSA4101</c>), the workspace has a run (<c>PSA4102</c>) or one that waits for a person (<c>PSA4103</c>), the
    /// request is not valid (<c>PSA4110</c>), or a store failed (<c>PSA4114</c>).
    /// </exception>
    /// <exception cref="ObjectDisposedException">The host was disposed.</exception>
    public IAsyncEnumerable<AgentEvent> StartRunAsync(RunRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.Principal, nameof(request));
        ArgumentNullException.ThrowIfNull(request.WorkspaceId, nameof(request));
        ArgumentNullException.ThrowIfNull(request.ThreadId, nameof(request));
        ArgumentNullException.ThrowIfNull(request.Input, nameof(request));
        ArgumentNullException.ThrowIfNull(request.EarlierMessages, nameof(request));
        ArgumentNullException.ThrowIfNull(request.Context, nameof(request));
        ArgumentNullException.ThrowIfNull(request.ClientToolResults, nameof(request));
        return Enum.IsDefined(request.Channel) ? RunAsync(request, cancellationToken) : throw new ArgumentOutOfRangeException(nameof(request));
    }

    /// <summary>Finds what the host remembers of a run, whether it goes on or has ended.</summary>
    /// <remarks>
    /// The host remembers the last 1,000 runs of a principal, and 10,000 in all, in memory only: a restart forgets them, and so does the deletion of the workspace. The events of a
    /// run are gone earlier, as <see cref="AttachAsync"/> says.
    /// </remarks>
    /// <param name="principal">Who asks.</param>
    /// <param name="runId">The run.</param>
    /// <returns>The run as it is now, or <see langword="null"/> when the principal has no such run.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public RunRecord? FindRun(Principal principal, string runId)
    {
        ArgumentNullException.ThrowIfNull(principal);
        ArgumentNullException.ThrowIfNull(runId);
        return _workspaces.RunLedger.FindRecord(principal, runId);
    }

    /// <summary>Gets the runs of a principal that the host remembers (<see cref="FindRun"/>), in the order in which they were started.</summary>
    /// <param name="principal">Who asks.</param>
    /// <returns>The runs as they are now.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="principal"/> is <see langword="null"/>.</exception>
    public IReadOnlyList<RunRecord> GetRuns(Principal principal)
    {
        ArgumentNullException.ThrowIfNull(principal);
        return _workspaces.RunLedger.List(principal);
    }

    /// <summary>
    /// Waits until a run works no more: it has ended, or it waits for the answer of a person. Whoever waits is no reader of the run, so one that nobody attends still ends after
    /// <see cref="AgentHostLimits.SubscriberTimeout"/>.
    /// </summary>
    /// <param name="principal">Who asks.</param>
    /// <param name="runId">The run.</param>
    /// <param name="cancellationToken">Ends the wait and does nothing to the run.</param>
    /// <returns>A task that ends when the run works no more.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="AgentHostException">The principal has no such run, or it has ended and is gone (<c>PSA4101</c>).</exception>
    /// <exception cref="ObjectDisposedException">The host was disposed.</exception>
    public async ValueTask WaitForRunAsync(Principal principal, string runId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(principal);
        ArgumentNullException.ThrowIfNull(runId);
        await Runs.Find(principal, runId).Pause.WaitAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Delivers the events of a run, from any point of it that the host still has (FR-AGT-104).</summary>
    /// <remarks>
    /// <para>
    /// When some of the events after <paramref name="afterSequence"/> are gone (<see cref="AgentHostLimits.MaxRetainedRunEvents"/>,
    /// <see cref="AgentHostLimits.MaxRetainedRunBytes"/>), the stream begins with a <see cref="StateSnapshot"/> under the number of the last event that it stands for. The
    /// messages are in the thread when the run has ended.
    /// </para>
    /// <para>
    /// The host has a run while it goes on, and after its end until another one begins in the workspace or the workspace leaves the memory. Ending the enumeration does
    /// nothing to the run.
    /// </para>
    /// </remarks>
    /// <param name="principal">Who asks.</param>
    /// <param name="runId">The run.</param>
    /// <param name="afterSequence">The number of the last event that the caller has, or 0 for all.</param>
    /// <param name="cancellationToken">Ends the stream with an <see cref="OperationCanceledException"/>.</param>
    /// <returns>The events, up to the end of the run. The failures come when the first is asked for.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="AgentHostException">The principal has no such run (<c>PSA4101</c>).</exception>
    /// <exception cref="ObjectDisposedException">The host was disposed.</exception>
    public IAsyncEnumerable<AgentEvent> AttachAsync(Principal principal, string runId, long afterSequence = 0, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(principal);
        ArgumentNullException.ThrowIfNull(runId);
        return FollowAsync(principal, runId, afterSequence, cancellationToken);
    }

    /// <summary>
    /// Lets a run work longer than <see cref="RunRequest.WorkUntil"/> says, because its owner has signed in again. An end before the present one changes nothing, and so does the call for a run that
    /// has ended.
    /// </summary>
    /// <param name="principal">Who asks.</param>
    /// <param name="runId">The run.</param>
    /// <param name="workUntil">When the new sign-in ends, or <see langword="null"/> when it does not.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="AgentHostException">The principal has no such run, or it has ended and is gone (<c>PSA4101</c>).</exception>
    public void ExtendRun(Principal principal, string runId, DateTimeOffset? workUntil)
    {
        ArgumentNullException.ThrowIfNull(principal);
        ArgumentNullException.ThrowIfNull(runId);
        Runs.Find(principal, runId).Deadline.Extend(workUntil);
    }

    /// <summary>
    /// Cancels a run and waits until it has ended (FR-AGT-098). A batch of operations that is being applied is taken back; those before it stay and can be undone. For a run
    /// that has ended already nothing happens.
    /// </summary>
    /// <param name="principal">Who asks.</param>
    /// <param name="runId">The run.</param>
    /// <param name="cancellationToken">Ends the wait. The run is cancelled all the same.</param>
    /// <returns>A task that ends when the run has ended and its workspace is saved.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="AgentHostException">The principal has no such run (<c>PSA4101</c>).</exception>
    /// <exception cref="ObjectDisposedException">The host was disposed.</exception>
    public async ValueTask CancelRunAsync(Principal principal, string runId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(principal);
        ArgumentNullException.ThrowIfNull(runId);
        await Runs.Find(principal, runId).CancelAsync(cancellationToken).ConfigureAwait(false);
    }

    private async IAsyncEnumerable<AgentEvent> RunAsync(RunRequest request, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        (AgentRun run, RunEventLog.Subscription events) = await Runs.StartAsync(request, cancellationToken).ConfigureAwait(false);
        await foreach (AgentEvent item in ReadSegmentAsync(run, events, cancellationToken).ConfigureAwait(false))
        {
            yield return item;
        }
    }

    // Reads up to the end of a segment. A reader who goes away before that takes the run with it, unless the run goes on without readers or has another one.
    private static async IAsyncEnumerable<AgentEvent> ReadSegmentAsync(
        AgentRun run, RunEventLog.Subscription events, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        bool isGone = true;
        int hasLeft = 0;
        try
        {
            using (events)
            {
                if (run.Context.Channel == ChangeChannel.AgUi)
                {
                    // A reader that is stuck with an event does not come here to learn that it is too slow. The run must not go on for it until then (FR-AGT-510).
                    events.WhenTooSlow(() => Leave(true));
                }

                while (await events.Queue.TakeAsync(cancellationToken).ConfigureAwait(false) is { } item)
                {
                    // Whoever has got the last event may leave.
                    isGone = !item.IsLast;
                    yield return item;
                }

                // The reader was too slow. A door that can bring it back lets the run go on.
                isGone = isGone && run.Context.Channel == ChangeChannel.AgUi;
            }
        }
        finally
        {
            Leave(isGone && run.Context.Channel != ChangeChannel.A2A);
        }

        void Leave(bool isRunLeft)
        {
            if (Interlocked.Exchange(ref hasLeft, 1) == 0)
            {
                run.Leave(isRunLeft);
            }
        }
    }

    private async IAsyncEnumerable<AgentEvent> FollowAsync(
        Principal principal, string runId, long afterSequence, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        using RunEventLog.Subscription events = Runs.Find(principal, runId).Events.Subscribe(afterSequence);
        while (await events.Queue.TakeAsync(cancellationToken).ConfigureAwait(false) is { } item)
        {
            yield return item;
        }
    }
}
