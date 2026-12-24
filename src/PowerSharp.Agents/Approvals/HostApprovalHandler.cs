// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Ai;

namespace PowerSharp.Agents;

/// <summary>
/// Decides whether a change of a run may be made (FR-AGT-134): by the policy of the host and the dry run of the change, never by what the model says about it.
/// </summary>
/// <remarks>Until a run can ask a person (story S41.04), a change that needs an approval is refused. It is never made without one.</remarks>
internal sealed class HostApprovalHandler(ApprovalPolicy policy, ApprovalMode mode) : IApprovalHandler
{
    internal const string Refusal = "This change needs the approval of a person, and nobody can be asked in this run. Do not try it in another way; tell the person what you wanted to change.";

    /// <summary>Gets whether a tool may be called whose effect the host cannot compute, such as an extra tool.</summary>
    internal bool AllowsUnknownEffect => mode == ApprovalMode.None;

    public ValueTask<ApprovalDecision> RequestApprovalAsync(ApprovalRequest request, CancellationToken cancellationToken)
    {
        return ValueTask.FromResult(IsAllowed(request) ? ApprovalDecision.Approved : ApprovalDecision.Refuse(Refusal));
    }

    private bool IsAllowed(ApprovalRequest request)
    {
        return mode switch
        {
            ApprovalMode.None => true,

            // An undo has no dry run. RunUndoGuard has made sure before that it takes back nothing but the latest batches of the same run.
            ApprovalMode.Impact when request.Tool == ToolDispatcher.UndoName => true,
            ApprovalMode.Impact => request.DryRun is { } dryRun && IsSmall(ImpactAnalyzer.Analyze(dryRun)),
            _ => false,
        };
    }

    private bool IsSmall(ChangeImpact impact)
    {
        return impact.DeletedSlides.Count == 0
            && impact.DeletedElements <= policy.MaxDeletedElements
            && impact.ChangedSlides.Count <= policy.MaxChangedSlides
            && !impact.IsBeyondSlides;
    }
}
