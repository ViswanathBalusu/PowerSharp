// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Ai;

namespace PowerSharp.Mcp.Tool;

/// <summary>The answer of <c>--approval allow</c> and <c>--approval deny</c>. It is used only when the client cannot ask a person.</summary>
/// <param name="approves">The answer.</param>
/// <param name="mayOverwrite">Whether files may be replaced in any case.</param>
internal sealed class FixedApproval(bool approves, bool mayOverwrite) : IApprovalHandler
{
    public ValueTask<ApprovalDecision> RequestApprovalAsync(ApprovalRequest request, CancellationToken cancellationToken)
    {
        return ValueTask.FromResult(
            approves || (mayOverwrite && request.Tool is ("save_presentation" or "export_presentation"))
                ? ApprovalDecision.Approved
                : ApprovalDecision.Refuse("The server refuses destructive calls (--approval deny)."));
    }
}
