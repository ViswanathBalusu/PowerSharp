// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Pictures;
using PowerSharp.Shapes;

namespace PowerSharp.Media;

/// <summary>
/// A picture that shows the camera of the presenter (spec 15, FR-MED-220): it fills a cameo placeholder. The markup that says so is kept as it is, and the picture renders in its place.
/// </summary>
/// <remarks>Maps to <c>p232:cameo</c> ([MS-PPTX]).</remarks>
public sealed class CameraFeedFrame : PictureFrame, IDetachedCopy
{
    internal CameraFeedFrame(PreservedPayload extension)
    {
        Extension = extension;
    }

    /// <summary>Gets the extension that marks the camera feed, as it is in the file (SR-MED-090).</summary>
    /// <remarks>Maps to <c>p232:cameo</c> ([MS-PPTX]).</remarks>
    public PreservedPayload Extension { get; }

    /// <inheritdoc/>
    /// <remarks>Maps to <c>p232:cameo</c> ([MS-PPTX]).</remarks>
    public override ShapeKind Kind => ShapeKind.CameraFeed;

    // The shape cloner copies what every picture has.
    Shape IDetachedCopy.CopyContent()
    {
        return new CameraFeedFrame(Extension);
    }
}
