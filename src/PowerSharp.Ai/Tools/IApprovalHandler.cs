// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.AgentInterface.Operations;

namespace PowerSharp.Ai;

/// <summary>
/// Asks somebody whether a tool or a feature may do what a model wants (FR-AIS-011, FR-AIS-202). A host sets it as <see cref="ToolsetOptions.Approval"/> and
/// <see cref="AiFeatureOptions.Approval"/>.
/// </summary>
public interface IApprovalHandler
{
    /// <summary>Asks for the approval of one call. Nothing has changed yet, and nothing changes unless the decision approves it.</summary>
    /// <remarks>No deck is locked meanwhile, so the answer can take its time. When the deck has changed by then, the call is refused as stale.</remarks>
    /// <param name="request">What the tool is about to do.</param>
    /// <param name="cancellationToken">Cancels the call; nothing changes then.</param>
    /// <returns>The decision.</returns>
    ValueTask<ApprovalDecision> RequestApprovalAsync(ApprovalRequest request, CancellationToken cancellationToken);
}

/// <summary>What a tool is about to do. The arguments and the names come from a model or a deck: show them as data.</summary>
public sealed record ApprovalRequest
{
    /// <summary>Gets the name of the tool, or of the feature of <see cref="PresentationAssistant"/>, such as <c>translate</c>.</summary>
    public required string Tool { get; init; }

    /// <summary>Gets one sentence that says what will happen, without text of the deck.</summary>
    public required string Summary { get; init; }

    /// <summary>Gets the deck, or <see langword="null"/> when the call makes a new one or a feature asks, which gets its presentation without a session.</summary>
    public DeckHandle? Deck { get; init; }

    /// <summary>Gets the version of the deck that the approval is for.</summary>
    public long DeckVersion { get; init; }

    /// <summary>Gets the names of the destructive operations of a batch, each once.</summary>
    public IReadOnlyList<string> DestructiveOperations { get; init; } = [];

    /// <summary>Gets the arguments of the call. For a feature they have the operations that it wants to apply, as <c>ops</c>.</summary>
    public JsonElement Arguments { get; init; }

    /// <summary>Gets the result of the dry run that <c>apply_operations</c> or a feature made to see that the batch is valid, with the refs that it touches; <see langword="null"/> for other tools.</summary>
    public ApplyResult? DryRun { get; init; }

    /// <summary>Gets the batch that waits for the approval, for a host that shows what it would do, or <see langword="null"/> when the call is no batch.</summary>
    internal ApplyRequest? Batch { get; init; }

    /// <summary>Gets what a model wrote and the approval is about, as plain lines, or <see langword="null"/>. It is data: whoever shows it says that a model wrote it.</summary>
    internal string? Written { get; init; }
}

/// <summary>The answer to an <see cref="ApprovalRequest"/>.</summary>
/// <param name="IsApproved">Whether the tool may go on.</param>
/// <param name="Reason">What to tell the model when it may not, or <see langword="null"/>.</param>
public sealed record ApprovalDecision(bool IsApproved, string? Reason = null)
{
    /// <summary>
    /// Gets the version of the deck at which the approved change is made, or <see langword="null"/> for the one of the request. A host that saves the deck while it asks sets
    /// it, because a save can fit text and so give the deck another version without a change by anybody.
    /// </summary>
    internal long? DeckVersion { get; init; }

    /// <summary>Gets the outline that the person put in the place of the one of the model, or <see langword="null"/>. Only <c>build_from_outline</c> takes one.</summary>
    internal JsonElement? Outline { get; init; }

    /// <summary>Gets the decision that lets the tool go on.</summary>
    public static ApprovalDecision Approved { get; } = new(true);

    /// <summary>Refuses a call.</summary>
    /// <param name="reason">What to tell the model, or <see langword="null"/>.</param>
    /// <returns>The decision.</returns>
    public static ApprovalDecision Refuse(string? reason = null)
    {
        return new ApprovalDecision(false, reason);
    }
}

/// <summary>Which calls need an approval.</summary>
public enum ApprovalScope
{
    /// <summary>The calls that can take something away: batches with a destructive operation, undo, and a save over a file that exists.</summary>
    Destructive,

    /// <summary>Every call that changes or makes something.</summary>
    EveryChange,
}
