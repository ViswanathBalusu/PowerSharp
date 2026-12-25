// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Ai;

namespace PowerSharp.Mcp.Client;

/// <summary>
/// Answers for a caller on another machine when the host has no approver and the client cannot ask a person (decision D-140, threat model gap G-05): what needs an approval
/// is refused.
/// </summary>
/// <param name="exports">The tools that write files.</param>
/// <param name="mayOverwrite">Whether the host lets files be replaced without an approval, which is its own decision and stands.</param>
internal sealed class UnattendedApprovalHandler(IReadOnlySet<string> exports, bool mayOverwrite) : IApprovalHandler
{
    public ValueTask<ApprovalDecision> RequestApprovalAsync(ApprovalRequest request, CancellationToken cancellationToken)
    {
        return ValueTask.FromResult(
            mayOverwrite && exports.Contains(request.Tool)
                ? ApprovalDecision.Approved
                : ApprovalDecision.Refuse("This needs an approval, and there is nobody to ask: the client shows no forms, and the server has no approver."));
    }
}
