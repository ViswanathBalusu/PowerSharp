// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.Ai;

namespace PowerSharp.Agents;

/// <summary>What the state takes from the deck.</summary>
/// <param name="Version">The version of the deck.</param>
/// <param name="Etag">The tag of the deck.</param>
/// <param name="SlideSize">The size of the slides.</param>
/// <param name="CanUndo">Whether the history has a change to undo.</param>
/// <param name="CanRedo">Whether the history has a change to make again.</param>
/// <param name="Slides">The slides.</param>
/// <param name="Lint">The findings.</param>
/// <param name="Affected">The slides that the change affected.</param>
internal sealed record DeckFacts(
    long Version,
    string Etag,
    SlideDimensions SlideSize,
    bool CanUndo,
    bool CanRedo,
    IReadOnlyList<SlideSummary> Slides,
    LintSummary Lint,
    IReadOnlyList<ElementRef> Affected);

/// <summary>Makes the state of a workspace from its deck, and the next one after a change (FR-AGT-074). It is used by one thread at a time.</summary>
internal sealed class StateBuilder(AgentHostOptions options)
{
    /// <summary>The most refs of <see cref="StateFocus.Refs"/>.</summary>
    internal const int MaxFocusRefs = 20;

    private readonly SlideSummaryIndex _slides = new();
    private readonly LintIndex _lint = new(options.Limits.MaxLintFindings, options.TimeProvider);

    /// <summary>Reads the deck. The caller has its lock.</summary>
    /// <param name="deck">The deck.</param>
    /// <param name="commit">The change after which it is read, or <see langword="null"/> the first time.</param>
    internal DeckFacts Read(OpenDeck deck, SessionCommit? commit)
    {
        Presentation presentation = deck.Presentation;
        HashSet<uint>? touched = commit is null ? null : ChangeFeed.SlidesOf(commit);

        // The change names its own version: the deck can be further already when several changes were made in one go.
        IReadOnlyList<ElementRef> affected = _slides.Update(presentation, commit?.VersionAfter ?? presentation.Version, touched);
        _lint.Update(deck, touched);
        _slides.SetLint(_lint.CountsOf);
        SlideSize size = presentation.SlideSize;
        return new DeckFacts(
            presentation.Version,
            deck.ETag,
            new SlideDimensions(size.Width.Emu, size.Height.Emu),
            deck.History.CanUndo,
            deck.History.CanRedo,
            _slides.Slides,
            _lint.Summary,
            affected);
    }

    /// <summary>Gets what the running run changed last (FR-AGT-075).</summary>
    internal static StateFocus? FocusAfter(AgentUiState state, DeckChange? change)
    {
        if (state.Run is not { IsActive: true } run)
        {
            return null;
        }

        StateFocus? focus = change is not null && change.Origin.RunId == run.Id && FocusOf(change) is { } found ? found : state.Focus;
        return focus is not null && state.Slides.Any(slide => slide.Ref == focus.Slide) ? focus : null;
    }

    private static StateFocus? FocusOf(DeckChange change)
    {
        ElementRef? last = Refs().LastOrDefault();
        if (last is null)
        {
            return null;
        }

        var scope = RefScope.Slide(last.Scope.Id);
        ElementRef[] refs = [.. Refs().Where(item => item.Scope.Id == scope.Id && (item.Scope.Kind != RefScopeKind.Slide || item.Steps.Count > 0)).Take(MaxFocusRefs)];
        return new StateFocus(new ElementRef(scope), Array.AsReadOnly(refs));

        IEnumerable<ElementRef> Refs()
        {
            // After a deletion there is only its place to show.
            IEnumerable<ElementRef> present = change.Created.Concat(change.Changed).Where(IsOnSlide);
            return present.Any() ? present : change.Deleted.Where(item => IsOnSlide(item) && item.Steps.Count > 0).Select(item => new ElementRef(RefScope.Slide(item.Scope.Id)));
        }
    }

    private static bool IsOnSlide(ElementRef item)
    {
        return item.Scope.Kind is RefScopeKind.Slide or RefScopeKind.Notes;
    }
}
