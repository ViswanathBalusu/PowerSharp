// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Ai;

namespace PowerSharp.Mcp.Client;

/// <summary>Asks the person behind the client only about what the host does not decide by itself (FR-AGT-365).</summary>
internal sealed class TriagedApprovalHandler(IApprovalTriage host, ElicitationApprovalHandler person) : IApprovalHandler
{
    public async ValueTask<ApprovalDecision> RequestApprovalAsync(ApprovalRequest request, CancellationToken cancellationToken)
    {
        // The host decides again when the answer comes: what the call does can be something else by then.
        (ApprovalDecision? decision, ApprovalRequest shown) = await host.TriageAsync(request, cancellationToken).ConfigureAwait(false);
        return decision ?? await person.RequestApprovalAsync(shown, cancellationToken).ConfigureAwait(false);
    }
}
