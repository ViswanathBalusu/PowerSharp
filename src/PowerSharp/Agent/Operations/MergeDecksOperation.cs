// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using PowerSharp.AgentInterface.Tools;
using PowerSharp.Diffing;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.AgentInterface.Operations;

/// <summary>
/// The operation <c>mergeDecks</c> (spec 40 section 12, FR-ENH-006, FR-ENH-904): makes a new deck from two that started from the same one and returns its handle. It changes no open deck, so it
/// does not run in the engine of the operations; a host resolves deck handles and keeps the new deck.
/// </summary>
public static class MergeDecksOperation
{
    /// <summary>Merges open decks.</summary>
    /// <param name="baseDeck">The handle of the deck that both sides started from (<c>base</c>).</param>
    /// <param name="ours">The handle of one side.</param>
    /// <param name="theirs">The handle of the other side.</param>
    /// <param name="policy">What happens with conflicts: <c>fail</c> (the default), <c>preferOurs</c>, <c>preferTheirs</c> or <c>keepBoth</c>.</param>
    /// <param name="findDeck">Returns the open deck of a handle, or <see langword="null"/>.</param>
    /// <param name="keepDeck">Keeps the new deck, which it then owns, and returns its handle. It is called at most once, and not after an error.</param>
    /// <returns>
    /// The handle, the report (<see cref="MergeResult.ToJson"/>) and the slides, or the error: <c>PSA4011</c> with the report when there are conflicts and the policy is <c>fail</c>,
    /// <c>PSA4010</c> when a deck is not open, <c>PSA3805</c> for another invalid request.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="findDeck"/> or <paramref name="keepDeck"/> is <see langword="null"/>.</exception>
    public static NewDeckResult Run(string? baseDeck, string? ours, string? theirs, string? policy, Func<string, Presentation?> findDeck, Func<Presentation, string> keepDeck)
    {
        ArgumentNullException.ThrowIfNull(findDeck);
        ArgumentNullException.ThrowIfNull(keepDeck);
        MergePolicy? chosen = policy switch
        {
            null or "fail" => MergePolicy.Fail,
            "preferOurs" => MergePolicy.PreferOurs,
            "preferTheirs" => MergePolicy.PreferTheirs,
            "keepBoth" => MergePolicy.KeepBoth,
            _ => null,
        };
        if (chosen is not { } known)
        {
            return NewDeckResult.Failed(
                PsaCodes.SchemaViolation, "/policy", PsaCodes.Format(PsaCodes.SchemaViolation, "'" + MessageText.Sanitize(policy!) + "' is not one of fail, preferOurs, preferTheirs, keepBoth."));
        }

        if (Find(baseDeck) is not { } start)
        {
            return NotOpen("/base", baseDeck);
        }

        if (Find(ours) is not { } mine)
        {
            return NotOpen("/ours", ours);
        }

        if (Find(theirs) is not { } other)
        {
            return NotOpen("/theirs", theirs);
        }

        MergeResult result = Presentation.Merge(start, mine, other, new MergeOptions { Policy = known });
        string report = result.ToJson();
        return result.Merged is { } merged
            ? NewDeckResult.Keep(merged, report, keepDeck)
            : NewDeckResult.Failed(
                "PSA4011", "/policy", PsaCodes.Format("PSA4011", string.Create(CultureInfo.InvariantCulture, $"The number of conflicts is {result.Conflicts.Count}; the report lists them.")), report);

        Presentation? Find(string? handle)
        {
            return !string.IsNullOrEmpty(handle) && findDeck(handle) is { IsDisposed: false } deck ? deck : null;
        }

        static NewDeckResult NotOpen(string pointer, string? handle)
        {
            return NewDeckResult.Failed("PSA4010", pointer, PsaCodes.Format("PSA4010", "The handle is '" + MessageText.Sanitize(handle ?? string.Empty) + "'."));
        }
    }
}
