// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Ai;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Agents;

/// <summary>
/// The rules of a host for changes that come through a door without runs, such as an MCP server (FR-AGT-365): which of them need a person, by the same policy and the same dry run
/// as in a run, and that nothing is taken back but the latest changes of that door. It asks nobody: a front end that can ask does, and without one such a change is refused.
/// </summary>
internal sealed class ExternalDoorPolicy(WorkspaceCatalog workspaces, AgentHostOptions options, ChangeChannel channel) : IApprovalTriage
{
    private readonly ApprovalDecider _decider = new(options.Approval, options.Approval.ModeFor(channel));
    private readonly BroughtTargets _brought = new(options.Session);

    public async ValueTask<ApprovalDecision> RequestApprovalAsync(ApprovalRequest request, CancellationToken cancellationToken)
    {
        return (await TriageAsync(request, cancellationToken).ConfigureAwait(false)).Decision
            ?? ApprovalDecision.Refuse("A person has to approve this change, and your client cannot ask. Make a smaller change, or use a client that supports elicitation.");
    }

    public async ValueTask<(ApprovalDecision? Decision, ApprovalRequest Request)> TriageAsync(ApprovalRequest request, CancellationToken cancellationToken)
    {
        if (request.Deck is not { } deck || PowerSharpToolFunction.CurrentCall?.Principal is not { } name)
        {
            // The front end has to say for whom it calls, and a door makes no decks.
            return (ApprovalDecision.Refuse("The change belongs to no workspace of a person."), request);
        }

        var principal = new Principal(name);
        try
        {
            return await TriageAsync(request, deck, principal, cancellationToken).ConfigureAwait(false);
        }
        catch (AgentHostException exception)
        {
            throw new ToolFailureException(exception.Code.ToString() == AgentHostCodes.WorkspaceNotFound
                ? ToolError.NoDeck(deck.ToString())
                : new ToolError(exception.Code.ToString(), exception.Message));
        }
    }

    private async ValueTask<(ApprovalDecision? Decision, ApprovalRequest Request)> TriageAsync(
        ApprovalRequest request, DeckHandle deck, Principal principal, CancellationToken cancellationToken)
    {
        // Alone, so that the deck cannot change between a look at it and the save. The change itself comes later, and only at the version that was looked at.
        using WorkspaceAccess access = await workspaces.AcquireAsync(principal, Workspace.IdOf(deck), exclusive: true, cancellationToken).ConfigureAwait(false);
        (ElementRef[] slides, ChangeSet[] history) = await access.UseAsync(
            static open => (open.Presentation.Slides.Select(ElementRef.Of).ToArray(), open.History.ChangeSets.ToArray()), cancellationToken).ConfigureAwait(false);
        if (request.Tool == ToolDispatcher.UndoName && !access.Workspace.UndoGuardOf(channel).MayUndo(history, ApprovalDecider.StepsOf(request.Arguments)))
        {
            throw new ToolFailureException(ToolError.Of(PsaCodes.StaleRead) with
            {
                Pointer = "/steps",
                Hint = "You can take back only changes that you made and that nobody changed the deck after. Look at the deck again, and change it with apply_operations instead.",
            });
        }

        ChangeImpact? impact = request.DryRun is { } dryRun ? ImpactAnalyzer.Analyze(dryRun) : null;
        bool brings = _decider.Inspects(request) && await FindBroughtAsync(access, request.Batch!, cancellationToken).ConfigureAwait(false);
        if (_decider.Decide(request, impact, slides.Length, brings, access.Workspace.UndoGuardOf(channel).HasUndone) == ApprovalNeed.None)
        {
            return (ApprovalDecision.Approved, request);
        }

        // A save can fit text and so give the deck another version. The answer would then be about a deck that is no longer there, so the save that is due comes before the question.
        long before = await access.ReadAsync(static open => open.Version, cancellationToken).ConfigureAwait(false);
        await workspaces.SaveAsync(access).ConfigureAwait(false);
        long after = await access.ReadAsync(static open => open.Version, cancellationToken).ConfigureAwait(false);
        return (null, request with
        {
            Summary = impact is null
                ? request.Summary
                : ImpactSummaryWriter.Write(ImpactSummaryWriter.Order(impact.Slides, slides), impact, ExternalTargets.IsIn(request.Arguments), brings),
            DeckVersion = request.DeckVersion == before ? after : request.DeckVersion,
        });
    }

    // Slides can come from another workspace of the same person that is in memory. It has its own lock, so it is copied before it is looked at.
    private async ValueTask<bool> FindBroughtAsync(WorkspaceAccess access, ApplyRequest batch, CancellationToken cancellationToken)
    {
        PresentationSession session = access.Workspace.Owner.Session;
        var sources = new Dictionary<string, Presentation>(StringComparer.Ordinal);
        try
        {
            foreach (string name in batch.Operations.Select(AttachedDecks.NameOf).OfType<string>().Distinct(StringComparer.Ordinal).Take(options.Session.MaxOpenDecks))
            {
                if (!DeckHandle.TryParse(name, out DeckHandle deck) || !session.Contains(deck))
                {
                    continue;
                }

                var file = SpoolFile.Create();
                await using (file.ConfigureAwait(false))
                {
                    _ = await session.UseWhileAsync(
                        deck,
                        async open =>
                        {
                            await open.Presentation.SaveAsync(file.Rewind(), DocumentFormat.Pptx, cancellationToken: cancellationToken).ConfigureAwait(false);
                            return true;
                        },
                        cancellationToken).ConfigureAwait(false);
                    sources.Add(name, await _brought.LoadAsync(file, cancellationToken).ConfigureAwait(false));
                }
            }

            return await _brought.FindAsync(stream => access.WriteAsync(stream, cancellationToken), batch, sources, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is PowerSharpException or DeckNotOpenException)
        {
            // Closed in the meantime, or it cannot be read again: nobody can tell what it brings.
            return true;
        }
        finally
        {
            foreach (Presentation source in sources.Values)
            {
                source.Dispose();
            }
        }
    }
}
