// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Threading;
using System.Threading.Tasks;
using PowerSharp.AgentInterface;
using PowerSharp.Rendering.Vision;

namespace PowerSharp.Agents;

/// <summary>
/// Shows the slides of workspaces to the people who own them: images, thumbnails, maps of what is where on an image, and the pictures of a change that waits for an approval
/// (FR-AGT-160, FR-AGT-161, FR-AGT-162, FR-AGT-136).
/// </summary>
/// <remarks>
/// Images are the plain slide, without marks, badges or outlines: a front end draws its selection over them. A workspace, slide or question that the principal does not have is
/// not found, whether or not somebody else has it.
/// </remarks>
public interface ICanvasService
{
    /// <summary>Draws a slide.</summary>
    /// <param name="principal">Who asks.</param>
    /// <param name="workspaceId">The workspace.</param>
    /// <param name="slide">The slide. A hidden one is drawn like any other.</param>
    /// <param name="options">The box that the image has to fit into, and the format.</param>
    /// <param name="cancellationToken">Cancels the drawing.</param>
    /// <returns>The image. The same slide, <see cref="SlideImage.Rev"/>, size and format give the same bytes for as long as the deck stays in memory.</returns>
    /// <exception cref="AgentHostException">The principal has no such workspace (<c>PSA4101</c>), the deck has no such slide (<c>PSA3803</c>), or the box is empty (<c>PSA4110</c>).</exception>
    ValueTask<SlideImage> GetSlideImageAsync(
        Principal principal, string workspaceId, ElementRef slide, SlideImageOptions options, CancellationToken cancellationToken = default);

    /// <summary>Draws a slide small, by the same rules as <see cref="GetSlideImageAsync"/>.</summary>
    /// <param name="principal">Who asks.</param>
    /// <param name="workspaceId">The workspace.</param>
    /// <param name="slide">The slide.</param>
    /// <param name="longEdge">The length of the longer edge in pixels.</param>
    /// <param name="format">The format.</param>
    /// <param name="cancellationToken">Cancels the drawing.</param>
    /// <returns>The image.</returns>
    /// <exception cref="AgentHostException">As for <see cref="GetSlideImageAsync"/>.</exception>
    ValueTask<SlideImage> GetThumbnailAsync(
        Principal principal,
        string workspaceId,
        ElementRef slide,
        int longEdge = SlideImageOptions.DefaultThumbnailEdge,
        VisionImageFormat format = VisionImageFormat.Png,
        CancellationToken cancellationToken = default);

    /// <summary>Tells what is where on the image of a slide.</summary>
    /// <param name="principal">Who asks.</param>
    /// <param name="workspaceId">The workspace.</param>
    /// <param name="slide">The slide.</param>
    /// <param name="options">The options that the image is asked for with; the map has its size.</param>
    /// <param name="scope"><see cref="MarkScope.TopLevelShapes"/>, or <see cref="MarkScope.AllShapes"/> to have the members of groups too.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The map. It has no text of the deck.</returns>
    /// <exception cref="AgentHostException">As for <see cref="GetSlideImageAsync"/>, or the scope is another one (<c>PSA4110</c>).</exception>
    ValueTask<HitMap> GetHitMapAsync(
        Principal principal,
        string workspaceId,
        ElementRef slide,
        SlideImageOptions options,
        MarkScope scope = MarkScope.TopLevelShapes,
        CancellationToken cancellationToken = default);

    /// <summary>Gives a picture of a change that waits for an approval, as <see cref="ApprovalPayload.Previews"/> lists them.</summary>
    /// <param name="principal">Who asks.</param>
    /// <param name="workspaceId">The workspace.</param>
    /// <param name="interactionId">The question.</param>
    /// <param name="number">The number of the picture.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The picture. It was drawn when the question was asked and shows exactly what the approval counts for.</returns>
    /// <exception cref="AgentHostException">
    /// The principal has no such workspace (<c>PSA4101</c>), or no such question is open in it, or the question has no such picture (<c>PSA4104</c>).
    /// </exception>
    ValueTask<SlideImage> GetApprovalPreviewAsync(
        Principal principal, string workspaceId, string interactionId, int number, CancellationToken cancellationToken = default);
}
