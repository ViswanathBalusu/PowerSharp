// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Ai;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.Vision;

namespace PowerSharp.Agents;

/// <summary>
/// What a front end shows next to the image of a slide: its content as a view, the findings, and how it looked before (FR-AGT-169, FR-AGT-170, FR-AGT-171). It only reads.
/// </summary>
internal sealed class SlideViewService(AgentHostOptions options, WorkspaceCatalog workspaces, WorkspaceSnapshots snapshots)
{
    // Nothing of an earlier state may stay in a cache that is keyed by the version of the deck.
    private readonly SlideRenderer _renderer = new(options.Limits, cache: null);

    internal async ValueTask<string> GetViewAsync(
        Principal principal, string workspaceId, ElementRef slide, DetailLevel detail, CancellationToken cancellationToken)
    {
        if (!Enum.IsDefined(detail))
        {
            throw HostErrors.Rejected("There is no such level of detail.", "/detail");
        }

        using WorkspaceAccess access = await workspaces.AcquireAsync(principal, workspaceId, exclusive: false, cancellationToken).ConfigureAwait(false);
        return await access.ReadDeckAsync(
            open =>
            {
                RequireSlide(open.Presentation, slide);
                var describe = new DescribeOptions(detail, [slide], IncludeNotes: true, IncludeHidden: true)
                {
                    Layout = detail >= DetailLevel.Layout ? new Rendering.RenderingLayoutProvider(open.Measurement) : null,
                };
                return open.Presentation.Describe(describe).ToJson();
            },
            cancellationToken).ConfigureAwait(false);
    }

    internal async ValueTask<LintPage> GetLintAsync(Principal principal, string workspaceId, LintQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (query.Offset < 0)
        {
            throw HostErrors.Rejected("The offset is not negative.", "/offset");
        }

        if (query.Limit is < 1 or > LintQuery.MaxLimit)
        {
            throw HostErrors.Rejected("One part of the list has 1 to 200 findings.", "/limit");
        }

        using WorkspaceAccess access = await workspaces.AcquireAsync(principal, workspaceId, exclusive: false, cancellationToken, WorkspacePart.State).ConfigureAwait(false);
        TimeProvider clock = access.State.Clock;
        return await access.ReadDeckAsync(open => Lint(open, query, clock, cancellationToken), cancellationToken).ConfigureAwait(false);
    }

    internal async ValueTask<SlideComparison> CompareAsync(
        Principal principal, string workspaceId, ElementRef slide, SlideBaseline baseline, SlideImageOptions size, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(slide);
        ArgumentNullException.ThrowIfNull(baseline);
        ArgumentNullException.ThrowIfNull(size);
        ImageSizing.Check(size);
        using WorkspaceAccess access = await workspaces.AcquireAsync(principal, workspaceId, exclusive: false, cancellationToken, WorkspacePart.State).ConfigureAwait(false);
        TimeProvider clock = access.State.Clock;
        if (baseline.Snapshot is not { } number)
        {
            // The session lets one call at a time use a deck, so nobody sees it while it shows its earlier state.
            return await access.ReadDeckAsync(
                open =>
                {
                    int count = open.CountSince(baseline.Version!.Value) ?? throw HostErrors.Rejected("The deck cannot go back to this version any more.", "/fromVersion");
                    VisionImage? after = Draw(open.Presentation, slide, size, clock, cancellationToken);
                    VisionImage? before = open.ReadEarlier(count, deck => Draw(deck, slide, size, clock, cancellationToken));
                    return Combine(slide, before, after, baseline.Version.Value, open.Presentation.Version);
                },
                cancellationToken).ConfigureAwait(false);
        }

        using Presentation snapshot = await snapshots.LoadAsync(access.Workspace, number, "/snapshot", cancellationToken).ConfigureAwait(false);
        VisionImage? then = Draw(snapshot, slide, size, clock, cancellationToken);
        return await access.ReadDeckAsync(
            open => Combine(slide, then, Draw(open.Presentation, slide, size, clock, cancellationToken), 0, open.Presentation.Version), cancellationToken).ConfigureAwait(false);
    }

    private static LintPage Lint(OpenDeck open, LintQuery query, TimeProvider clock, CancellationToken cancellationToken)
    {
        Presentation deck = open.Presentation;
        if (query.Slide is { } slide)
        {
            RequireSlide(deck, slide);
        }

        IReadOnlyList<LintFinding> all = [];
        bool isIncomplete = false;
        try
        {
            all = open.Linter.Lint(deck, new LintOptions { Limits = open.Limits, TimeProvider = clock }, cancellationToken).Findings;
        }
        catch (PowerSharpException)
        {
            // As in the state: a deck that takes too long to check is still a deck to work on.
            isIncomplete = true;
        }

        // A finding of a rule for the whole deck can be about a slide, so the filter goes by what the finding is about.
        LintFinding[] onSlide = query.Slide is null ? [.. all] : [.. all.Where(finding => SlideOf(finding) == query.Slide.Scope.Id)];
        var counts = new LintCounts(Count(DiagnosticSeverity.Error), Count(DiagnosticSeverity.Warning), onSlide.Count(static item => item.Severity < DiagnosticSeverity.Warning));

        // Findings on the deck come first, then slide by slide, and in the order of the linter within a slide.
        var places = deck.Slides.Select(static (item, place) => (item.Id, place)).ToDictionary(static item => item.Id, static item => item.place);
        LintFinding[] found =
        [
            .. onSlide.Where(finding => query.Severity is null || finding.Severity == query.Severity)
                .OrderByDescending(static finding => finding.Severity)
                .ThenBy(finding => SlideOf(finding) is { } id && places.TryGetValue(id, out int place) ? place : -1),
        ];
        return new LintPage(deck.Version, found.Length, counts, isIncomplete, [.. found.Skip(query.Offset).Take(query.Limit).Select(finding => new LintItem(finding, TitleOf(finding)))]);

        int Count(DiagnosticSeverity severity)
        {
            return onSlide.Count(finding => finding.Severity == severity);
        }

        string TitleOf(LintFinding finding)
        {
            return open.Linter.Registry.TryGetRule(finding.RuleId, out LintRuleDescriptor? rule) ? rule.Info.MessageTemplate : finding.RuleId;
        }
    }

    private static uint? SlideOf(LintFinding finding)
    {
        return finding.Ref.Scope.Kind is RefScopeKind.Slide or RefScopeKind.Notes ? finding.Ref.Scope.Id : null;
    }

    private static void RequireSlide(Presentation deck, ElementRef slide)
    {
        if (slide is null || slide != new ElementRef(slide.Scope) || slide.Scope.Kind != RefScopeKind.Slide || deck.Slides.FindById(slide.Scope.Id) is null)
        {
            throw HostErrors.UnknownSlide("/slide");
        }
    }

    private VisionImage? Draw(Presentation deck, ElementRef slide, SlideImageOptions size, TimeProvider clock, CancellationToken cancellationToken)
    {
        return slide.Scope.Kind == RefScopeKind.Slide && deck.Slides.FindById(slide.Scope.Id) is { } present
            ? present.RenderForVision(_renderer.OptionsFor(deck, size, clock), cancellationToken)
            : null;
    }

    private static SlideComparison Combine(ElementRef slide, VisionImage? before, VisionImage? after, long earlier, long version)
    {
        if (before is null && after is null)
        {
            throw HostErrors.UnknownSlide("/slide");
        }

        // After a change of the slide size there is nothing to compare point by point.
        VisionDiff? diff = before is not null && after is not null && (before.Width, before.Height, before.Region) == (after.Width, after.Height, after.Region)
            ? before.RenderDiff(after)
            : null;
        return new SlideComparison(
            slide,
            version,
            before is null ? null : SlideImage.Of(before, slide, 0, earlier),
            after is null ? null : SlideImage.Of(diff?.Image ?? after, slide, 0, version),
            diff?.ChangedRefs ?? [],
            diff?.ChangedPixels == 0);
    }
}
