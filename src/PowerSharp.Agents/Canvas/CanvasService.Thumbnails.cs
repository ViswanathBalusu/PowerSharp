// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Threading;
using System.Threading.Tasks;
using PowerSharp.AgentInterface;
using PowerSharp.Rendering.Vision;

namespace PowerSharp.Agents;

/// <content>Thumbnails (FR-AGT-162): slide images in a square box, so that the longer edge has the length that was asked for.</content>
internal sealed partial class CanvasService
{
    public ValueTask<SlideImage> GetThumbnailAsync(
        Principal principal,
        string workspaceId,
        ElementRef slide,
        int longEdge = SlideImageOptions.DefaultThumbnailEdge,
        VisionImageFormat format = VisionImageFormat.Png,
        CancellationToken cancellationToken = default)
    {
        return GetSlideImageAsync(principal, workspaceId, slide, new SlideImageOptions(longEdge, longEdge, format), cancellationToken);
    }
}
