// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Ai;

namespace PowerSharp.Agents;

/// <summary>What a person is asked about a call.</summary>
internal enum ApprovalNeed
{
    /// <summary>Nothing: the call can be made at once.</summary>
    None = 0,

    /// <summary>Whether the change may be made.</summary>
    Approval = 1,

    /// <summary>Whether the deck may be built from the outline, which the person can edit.</summary>
    Review = 2,
}

/// <summary>
/// Decides whether a change of a run needs a person (FR-AGT-134): by the policy of the host and by what the dry run of the change shows. The arguments of the call and the words
/// of the model have no part in it, except that a target outside the deck is found in the arguments. A decider belongs to one run and counts what the run has changed.
/// </summary>
internal sealed class ApprovalDecider(ApprovalPolicy policy, ApprovalMode mode)
{
    /// <summary>Gets what the run has changed since the last approval.</summary>
    internal RunImpact Run { get; } = new();

    /// <summary>Decides about a tool of PowerSharp.</summary>
    /// <param name="request">What the tool wants to do.</param>
    /// <param name="impact">What its dry run shows, or <see langword="null"/> when it has none.</param>
    /// <param name="slides">How many slides the deck has.</param>
    internal ApprovalNeed Decide(ApprovalRequest request, ChangeImpact? impact, int slides)
    {
        if (mode == ApprovalMode.None)
        {
            return ApprovalNeed.None;
        }

        if (request.Tool == BuildFromOutlineTool.ToolName)
        {
            // Without the review a build is a change like others: it takes every slide of the deck away.
            return policy.ReviewOutline ? ApprovalNeed.Review
                : mode == ApprovalMode.Impact && slides == 0 && !ExternalTargets.IsIn(request.Arguments) ? ApprovalNeed.None
                : ApprovalNeed.Approval;
        }

        // An undo has no dry run. RunUndoGuard has made sure before that it takes back nothing but the latest batches of the same run.
        bool isFree = mode == ApprovalMode.Impact
            && (request.Tool == ToolDispatcher.UndoName || (impact is not null && IsSmall(impact) && !ExternalTargets.IsIn(request.Arguments)));
        return isFree ? ApprovalNeed.None : ApprovalNeed.Approval;
    }

    /// <summary>Decides about a tool of the application, whose effect the host cannot compute (FR-AGT-110).</summary>
    internal bool NeedsApproval(ExtraToolAdapter tool)
    {
        return mode != ApprovalMode.None && !tool.IsReadOnly && !tool.IsTrusted;
    }

    private bool IsSmall(ChangeImpact impact)
    {
        return impact.DeletedSlides == 0
            && Run.DeletedElements + impact.DeletedElements <= policy.MaxDeletedElements
            && Run.CountChangedSlides(impact) <= policy.MaxChangedSlides
            && !impact.IsBeyondSlides;
    }
}
