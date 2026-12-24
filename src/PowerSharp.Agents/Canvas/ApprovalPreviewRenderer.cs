// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Ai;
using PowerSharp.Formats;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Progress;
using PowerSharp.Rendering.Vision;

namespace PowerSharp.Agents;

/// <summary>The pictures of a change that waits for an approval.</summary>
/// <param name="Slides">Which slides they show.</param>
/// <param name="Rest">How many further slides the change can touch.</param>
/// <param name="Images">The pictures by their numbers.</param>
internal sealed record ApprovalPreviews(IReadOnlyList<SlidePreview> Slides, int Rest, IReadOnlyList<SlideImage> Images)
{
    internal ApprovalPayload AddTo(ApprovalPayload payload)
    {
        return payload with { Previews = Slides, MoreSlidesWithoutPreview = Rest };
    }
}

/// <summary>
/// Draws the slides that a batch touches as they are and as they would be (RR-AGT-005). The batch is applied once more as a dry run, and the pictures of the result are drawn in
/// the moment before it is taken back. The caller has the lock of the workspace alone, so that nobody sees the deck in this state; it is never committed, so nobody is told.
/// </summary>
internal sealed class ApprovalPreviewRenderer(AgentHostOptions options)
{
    // Wide enough to read the text of a slide, next to a second one on a common screen.
    private const int Edge = 960;

    // Nothing of what is drawn here may stay in a cache: the proposed state has a version that a later change will have too.
    private readonly SlideRenderer _renderer = new(options.Limits, cache: null);

    /// <summary>Draws the pictures.</summary>
    /// <param name="access">The workspace, locked for the caller alone.</param>
    /// <param name="batch">The batch.</param>
    /// <param name="slides">What its dry run said about the slides, in the order in which they are shown.</param>
    /// <param name="isBeyondSlides">Whether the batch changes something that all slides can show.</param>
    /// <param name="version">The version of the deck that the approval will count for.</param>
    /// <param name="cancellationToken">Stops the drawing. The deck is as it was then, too.</param>
    /// <returns>The pictures, or <see langword="null"/> when the deck has another version by now or a limit was hit. The summary is there without them.</returns>
    internal async ValueTask<ApprovalPreviews?> RenderAsync(
        WorkspaceAccess access, ApplyRequest batch, IReadOnlyList<SlideImpact> slides, bool isBeyondSlides, long version, CancellationToken cancellationToken)
    {
        if (options.Approval.MaxPreviewSlides == 0)
        {
            return null;
        }

        try
        {
            return await access.UseAsync(open => Render(open, access, batch, slides, isBeyondSlides, version, cancellationToken), cancellationToken).ConfigureAwait(false);
        }
        catch (PowerSharpException)
        {
            // A slide that is too much for the limits of the renderer. The person decides by the summary, as without pictures.
            return null;
        }
    }

    private ApprovalPreviews? Render(
        OpenDeck open, WorkspaceAccess access, ApplyRequest batch, IReadOnlyList<SlideImpact> slides, bool isBeyondSlides, long version, CancellationToken cancellationToken)
    {
        Presentation deck = open.Presentation;
        TimeProvider clock = access.State.Clock;
        PresentationSessionOptions session = access.Workspace.Owner.Session.Options;
        if (deck.Version != version)
        {
            return null;
        }

        var touched = slides.Select(static slide => slide.Slide).ToList();
        if (isBeyondSlides)
        {
            touched.AddRange(deck.Slides.Select(ElementRef.Of).Except(touched).ToArray());
        }

        ElementRef[] shown = [.. touched.Take(options.Approval.MaxPreviewSlides)];
        Dictionary<ElementRef, VisionImage> before = Draw(deck, shown, clock, cancellationToken);
        Dictionary<ElementRef, VisionImage>? after = null;
        var atEnd = new BeforeRollback(() => after = Draw(deck, shown, clock, cancellationToken));
        ApplyOptions given = batch.Options;
        ApplyResult result = open.Engine.Apply(
            deck,
            batch.Operations,
            given with
            {
                DryRun = true,
                IfMatchVersion = version,
                Lint = false,
                ReturnDiff = false,
                Layout = ReferenceEquals(given.Layout, LayoutServices.None) ? session.Layout : given.Layout,
                Resources = given.Resources ?? session.Resources,
                SourceDecks = given.SourceDecks ?? FrozenDictionary<string, Presentation>.Empty,
                Progress = atEnd,
            },
            cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        return result.Status == ApplyStatus.Rejected || after is null ? null : Combine(shown, touched.Count - shown.Length, before, after, version);
    }

    private Dictionary<ElementRef, VisionImage> Draw(Presentation deck, IReadOnlyList<ElementRef> slides, TimeProvider clock, CancellationToken cancellationToken)
    {
        var images = new Dictionary<ElementRef, VisionImage>();
        VisionRenderOptions vision = _renderer.OptionsFor(deck, new SlideImageOptions(Edge, Edge), clock);
        foreach (ElementRef slide in slides)
        {
            if (deck.Slides.FindById(slide.Scope.Id) is { } present)
            {
                images.Add(slide, present.RenderForVision(vision, cancellationToken));
            }
        }

        return images;
    }

    private static ApprovalPreviews Combine(
        IReadOnlyList<ElementRef> slides, int rest, Dictionary<ElementRef, VisionImage> before, Dictionary<ElementRef, VisionImage> after, long version)
    {
        var images = new List<SlideImage>();
        var previews = new List<SlidePreview>();
        foreach (ElementRef slide in slides)
        {
            VisionImage? old = before.GetValueOrDefault(slide);
            VisionImage? proposed = after.GetValueOrDefault(slide);

            // After a change of the slide size there is nothing to compare point by point.
            VisionImage? outlined = old is not null && proposed is not null && (old.Width, old.Height, old.Region) == (proposed.Width, proposed.Height, proposed.Region)
                ? old.RenderDiff(proposed).Image
                : proposed;
            previews.Add(new SlidePreview(slide, Add(slide, old), Add(slide, outlined)));
        }

        return new ApprovalPreviews(previews.AsReadOnly(), rest, images.AsReadOnly());

        int? Add(ElementRef slide, VisionImage? image)
        {
            if (image is null)
            {
                return null;
            }

            images.Add(SlideImage.Of(image, slide, version, version));
            return images.Count - 1;
        }
    }

    // The engine reports that a batch is complete when all of it is applied and nothing of it is taken back yet.
    private sealed class BeforeRollback(Action draw) : IProgress<ProgressInfo>
    {
        public void Report(ProgressInfo value)
        {
            if (value.Fraction >= 1)
            {
                draw();
            }
        }
    }
}
