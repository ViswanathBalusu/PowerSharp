// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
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
/// of the model have no part in it, except that a target outside the deck is found in the arguments, and how many batches an undo takes back. A decider belongs to one run and
/// counts what the run has changed.
/// </summary>
internal sealed class ApprovalDecider(ApprovalPolicy policy, ApprovalMode mode)
{
    /// <summary>Gets what the run has changed since the last approval.</summary>
    internal RunImpact Run { get; } = new();

    /// <summary>Decides about a tool of PowerSharp.</summary>
    /// <param name="request">What the tool wants to do.</param>
    /// <param name="impact">What its dry run shows, or <see langword="null"/> when it has none.</param>
    /// <param name="slides">How many slides the deck has.</param>
    /// <param name="brings">Whether the call brings a target outside the deck from another presentation (<see cref="BroughtTargets"/>).</param>
    /// <param name="hasUndone">Whether the latest change of the run was an undo.</param>
    internal ApprovalNeed Decide(ApprovalRequest request, ChangeImpact? impact, int slides, bool brings, bool hasUndone)
    {
        if (mode == ApprovalMode.None)
        {
            return ApprovalNeed.None;
        }

        if (request.Tool == BuildFromOutlineTool.ToolName || request.Tool == PowerSharp.Ai.FeatureTools.Generate)
        {
            // Without the review a build is a change like others: it takes every slide of the deck away.
            return policy.ReviewOutline ? ApprovalNeed.Review
                : mode == ApprovalMode.Impact && slides == 0 && !ExternalTargets.IsIn(request.Arguments) ? ApprovalNeed.None
                : ApprovalNeed.Approval;
        }

        // An undo has no dry run. RunUndoGuard has made sure before that it takes back nothing but the latest batches of the same run. The very latest one is free; behind it can be
        // what the person asked for (D-166).
        bool isFree = mode == ApprovalMode.Impact
            && (request.Tool == ToolDispatcher.UndoName
                ? !hasUndone && StepsOf(request.Arguments) == 1
                : impact is not null && IsSmall(impact) && !brings && !ExternalTargets.IsIn(request.Arguments));
        return isFree ? ApprovalNeed.None : ApprovalNeed.Approval;
    }

    /// <summary>Tells whether it has to be found out what a batch brings from another presentation. Without questions nobody wants to know.</summary>
    internal bool Inspects(ApprovalRequest request)
    {
        return mode != ApprovalMode.None && request.Batch is { } batch && BroughtTargets.CanBring(batch.Operations);
    }

    /// <summary>Gets how many batches an undo takes back. A number that the host cannot read counts as very many, so that somebody is asked.</summary>
    internal static int StepsOf(JsonElement arguments)
    {
        return arguments.ValueKind != JsonValueKind.Object || !arguments.TryGetProperty("steps"u8, out JsonElement steps) ? 1 : steps.TryGetInt32(out int count) ? count : int.MaxValue;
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
