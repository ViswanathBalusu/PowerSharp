// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Rendering.Vision;

namespace PowerSharp.Agents;

/// <summary>The canvas of the host. It only reads: several images of a workspace can be drawn at the same time, and none while the deck changes.</summary>
internal sealed partial class CanvasService(WorkspaceCatalog workspaces, SlideRenderer renderer) : ICanvasService
{
    public async ValueTask<SlideImage> GetSlideImageAsync(
        Principal principal, string workspaceId, ElementRef slide, SlideImageOptions options, CancellationToken cancellationToken = default)
    {
        (VisionImage image, long rev, long version, string etag) = await RenderAsync(
            principal, workspaceId, slide, options, MarkScope.TopLevelShapes, cancellationToken).ConfigureAwait(false);
        return SlideImage.Of(image, slide, rev, version, etag);
    }

    public async ValueTask<HitMap> GetHitMapAsync(
        Principal principal,
        string workspaceId,
        ElementRef slide,
        SlideImageOptions options,
        MarkScope scope = MarkScope.TopLevelShapes,
        CancellationToken cancellationToken = default)
    {
        if (scope is not (MarkScope.TopLevelShapes or MarkScope.AllShapes))
        {
            throw HostErrors.Rejected("A hit map has the top-level shapes or all shapes.", "/scope");
        }

        (VisionImage image, long rev, long version, _) = await RenderAsync(principal, workspaceId, slide, options, scope, cancellationToken).ConfigureAwait(false);
        return HitMap.Of(image, slide, rev, version);
    }

    public async ValueTask<SlideImage> GetApprovalPreviewAsync(
        Principal principal, string workspaceId, string interactionId, int number, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(interactionId);
        using WorkspaceAccess access = await workspaces.AcquireAsync(principal, workspaceId, exclusive: false, cancellationToken, WorkspacePart.Record).ConfigureAwait(false);
        return access.Workspace.Run?.Interactions.FindPreviews(interactionId) is { } previews && number >= 0 && number < previews.Images.Count
            ? previews.Images[number]
            : throw HostErrors.InteractionUnknown();
    }

    private async ValueTask<(VisionImage Image, long Rev, long Version, string Etag)> RenderAsync(
        Principal principal, string workspaceId, ElementRef slide, SlideImageOptions options, MarkScope scope, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(slide);
        ArgumentNullException.ThrowIfNull(options);
        ImageSizing.Check(options);

        // The lock for reading keeps the state and the deck at one version, and changes out until the image is drawn.
        using WorkspaceAccess access = await workspaces.AcquireAsync(principal, workspaceId, exclusive: false, cancellationToken, WorkspacePart.State).ConfigureAwait(false);
        AgentUiState state = access.State.Current;
        SlideSummary summary = state.Slides.FirstOrDefault(item => item.Ref == slide)
            ?? throw HostErrors.UnknownSlide("/slide");
        TimeProvider clock = access.State.Clock;
        return await access.ReadAsync(
            deck =>
            {
                VisionImage image = deck.Slides.FindById(slide.Scope.Id)!.RenderForVision(renderer.OptionsFor(deck, options, clock, scope), cancellationToken);
                return (image, summary.Rev, deck.Version, state.Workspace.Etag);
            },
            cancellationToken).ConfigureAwait(false);
    }
}
