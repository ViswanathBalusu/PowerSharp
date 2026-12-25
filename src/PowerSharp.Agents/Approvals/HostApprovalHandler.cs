// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Ai;

namespace PowerSharp.Agents;

/// <summary>Refuses every change. It is what a tool of a run gets that is not called through the dispatcher, which should not happen.</summary>
internal sealed class ClosedApprovalHandler : IApprovalHandler
{
    internal static ClosedApprovalHandler Instance { get; } = new();

    public ValueTask<ApprovalDecision> RequestApprovalAsync(ApprovalRequest request, CancellationToken cancellationToken)
    {
        return ValueTask.FromResult(ApprovalDecision.Refuse());
    }
}

/// <summary>
/// Approves or refuses the change of one tool call (FR-AGT-134, FR-AGT-140): the decider says whether a person has to be asked, and the answer of the person counts for this
/// call, these arguments and this version of the deck only.
/// </summary>
/// <param name="decider">Decides whether somebody is asked.</param>
/// <param name="gate">Asks.</param>
/// <param name="run">The run.</param>
/// <param name="decks">The deck of the run.</param>
/// <param name="tool">The tool that is called.</param>
/// <param name="callId">The ID of the call.</param>
/// <param name="explanation">What the model said with the call, or <see langword="null"/>.</param>
/// <param name="previews">Draws the slides before and after the change.</param>
/// <param name="brought">Finds the targets that slides or a theme bring.</param>
internal sealed class HostApprovalHandler(
    ApprovalDecider decider, InteractionGate gate, AgentRun run, RunDecks decks, PowerSharpToolFunction tool, string callId, string? explanation, ApprovalPreviewRenderer previews,
    BroughtTargets brought) : IApprovalHandler
{
    /// <summary>Gets what the change does, or <see langword="null"/> when it has no dry run or was not made ready.</summary>
    internal ChangeImpact? Impact { get; private set; }

    /// <summary>Gets whether a person has approved the change.</summary>
    internal bool IsApproved { get; private set; }

    /// <summary>Gets whether a person has declined it.</summary>
    internal bool IsDeclined { get; private set; }

    /// <summary>Gets what the person said with a decline, or <see langword="null"/>.</summary>
    internal string? Comment { get; private set; }

    public async ValueTask<ApprovalDecision> RequestApprovalAsync(ApprovalRequest request, CancellationToken cancellationToken)
    {
        // Followed from here on: a save on the way to the question can give the deck another version, too.
        var proposed = new ObservedVersion();
        proposed.Observe(request.DeckVersion);
        run.Proposed = proposed;
        try
        {
            ElementRef[] slides = await decks.ReadAsync(static deck => deck.Slides.Select(ElementRef.Of).ToArray(), cancellationToken).ConfigureAwait(false);
            ChangeImpact? impact = request.DryRun is { } dryRun ? ImpactAnalyzer.Analyze(dryRun) : null;
            Impact = impact;
            bool brings = decider.Inspects(request) && await FindBroughtAsync(request.Batch!, cancellationToken).ConfigureAwait(false);
            ApprovalNeed need = decider.Decide(request, impact, slides.Length, brings, run.UndoGuard.HasUndone);
            if (need == ApprovalNeed.None)
            {
                return ApprovalDecision.Approved with { DeckVersion = proposed.Value };
            }

            Question question = need == ApprovalNeed.Review
                ? OutlineReview.Ask((BuildFromOutlineTool)tool, request, slides.Length, explanation)
                : Ask(request, impact, slides, proposed, brings);
            (Interaction interaction, InteractionResponse response) = await gate.AskAsync(question, callId, cancellationToken).ConfigureAwait(false);
            (IsApproved, Comment) = ReadDecision(response);
            IsDeclined = !IsApproved;
            if (IsDeclined)
            {
                return ApprovalDecision.Refuse();
            }

            decks.ApprovedBy = interaction.Id;
            return ApprovalDecision.Approved with
            {
                DeckVersion = proposed.Value,
                Outline = need == ApprovalNeed.Review ? OutlineReview.GetEdited(response.Payload!.Value) : null,
            };
        }
        finally
        {
            run.Proposed = null;
        }
    }

    /// <summary>Reads an answer that matches the schema of a decision. No answer counts as a decline.</summary>
    internal static (bool IsApproved, string? Comment) ReadDecision(InteractionResponse response)
    {
        return response is { Status: InteractionStatus.Resolved, Payload: { } payload }
            ? (payload.GetProperty("approved"u8).ValueKind == JsonValueKind.True, payload.TryGetProperty("comment"u8, out JsonElement comment) ? comment.GetString() : null)
            : (false, null);
    }

    // What was tried on the deck is made on a copy, so nobody has to wait for it but the run.
    private async ValueTask<bool> FindBroughtAsync(ApplyRequest batch, CancellationToken cancellationToken)
    {
        IReadOnlyDictionary<string, Presentation> sources = await decks.OpenSourcesAsync(batch.Operations, cancellationToken).ConfigureAwait(false);
        return await brought.FindAsync(stream => decks.WriteAsync(stream, cancellationToken), batch, sources, cancellationToken).ConfigureAwait(false);
    }

    private Question Ask(ApprovalRequest request, ChangeImpact? impact, IReadOnlyList<ElementRef> deck, ObservedVersion proposed, bool brings)
    {
        bool isExport = tool is ExportTool;
        SlideImpact[] slides = impact is null ? [] : ImpactSummaryWriter.Order(impact.Slides, deck);
        bool isOutside = !isExport && ExternalTargets.IsIn(request.Arguments);
        string summary = impact is null ? request.Summary : ImpactSummaryWriter.Write(slides, impact, isOutside, brings, decider.Run);
        var payload = new ApprovalPayload(
            tool.Name,
            summary,
            Array.AsReadOnly(slides.Length > ImpactSummaryWriter.MaxSlides ? slides[..ImpactSummaryWriter.MaxSlides] : slides),
            request.DeckVersion,
            ApprovalDigest.Compute(request.Arguments, request.DeckVersion))
        {
            MoreSlides = Math.Max(0, slides.Length - ImpactSummaryWriter.MaxSlides),
            Explanation = explanation,

            // An export leaves the deck as it is: what matters is what is asked for. Of an address outside the deck only the arguments tell which one it is.
            Arguments = isExport || isOutside ? request.Arguments : null,
        };
        return new Question(InteractionKind.Approval, isExport ? "Export the deck?" : "Make this change to the deck?", summary, ResponseSchemas.Approval, payload)
        {
            Preview = impact is not null && request.Batch is { } batch
                ? (access, cancellationToken) => PreviewAsync(access, batch, slides, impact.IsBeyondSlides, proposed.Value!.Value, cancellationToken)
                : null,
        };
    }

    private async ValueTask<ApprovalPreviews?> PreviewAsync(
        WorkspaceAccess access, ApplyRequest batch, IReadOnlyList<SlideImpact> slides, bool isBeyondSlides, long version, CancellationToken cancellationToken)
    {
        IReadOnlyDictionary<string, Presentation> sources = await decks.OpenSourcesAsync(batch.Operations, cancellationToken).ConfigureAwait(false);
        var proposal = new ApplyRequest(batch.Operations, batch.Options with { SourceDecks = sources });
        return await previews.RenderAsync(access, proposal, slides, isBeyondSlides, version, cancellationToken).ConfigureAwait(false);
    }
}
