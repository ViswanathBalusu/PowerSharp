// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;

namespace PowerSharp.Agents;

public sealed partial class AgentHost
{
    /// <summary>Answers the questions of a run that waits, and lets it go on as the same run (FR-AGT-131).</summary>
    /// <remarks>
    /// <para>
    /// The answers are checked when the first event is asked for. One call answers all open questions. What is wrong with it changes neither the run nor the deck, so it can be
    /// sent again. The events are those from here on, like those of <see cref="StartRunAsync"/>, with numbers that follow on the ones before.
    /// </para>
    /// <para>
    /// The same answers sent twice, for example after a connection was lost, are applied once: the second call gets the same events (FR-AGT-132).
    /// </para>
    /// <para>
    /// Only this call answers a question. A message in the thread that says yes does not (FR-AGT-142).
    /// </para>
    /// </remarks>
    /// <param name="request">The request.</param>
    /// <param name="cancellationToken">Cancels the call, and later the run.</param>
    /// <returns>The events of the run from the answer up to its end, or up to its next question.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="request"/> or a member of it is <see langword="null"/>.</exception>
    /// <exception cref="AgentHostException">
    /// The principal has no such run (<c>PSA4101</c>), an open question has no answer (<c>PSA4103</c>), an answer names a question that is not open (<c>PSA4104</c>) or whose time
    /// is over (<c>PSA4105</c>), an answer does not match the schema of its question (<c>PSA4106</c>), or the request is not valid (<c>PSA4110</c>).
    /// </exception>
    /// <exception cref="ObjectDisposedException">The host was disposed.</exception>
    public IAsyncEnumerable<AgentEvent> ResumeRunAsync(ResumeRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.Principal, nameof(request));
        ArgumentNullException.ThrowIfNull(request.RunId, nameof(request));
        ArgumentNullException.ThrowIfNull(request.Responses, nameof(request));
        return ResumeAsync(request, cancellationToken);
    }

    private async IAsyncEnumerable<AgentEvent> ResumeAsync(ResumeRequest request, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        (AgentRun run, RunEventLog.Subscription events) = await Runs.ResumeAsync(request, cancellationToken).ConfigureAwait(false);
        await foreach (AgentEvent item in ReadSegmentAsync(run, events, cancellationToken).ConfigureAwait(false))
        {
            yield return item;
        }
    }
}
