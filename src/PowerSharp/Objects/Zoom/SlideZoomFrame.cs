// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Shapes;

namespace PowerSharp.Objects;

/// <summary>A zoom to a slide (<c>…/powerpoint/2016/slidezoom</c>, FR-MED-160).</summary>
/// <remarks>Maps to <c>pslz:sldZm</c> ([MS-PPTX]).</remarks>
public sealed class SlideZoomFrame : ZoomFrame, IDetachedCopy
{
    private Slide _target;

    internal SlideZoomFrame(Slide target)
        : base(GraphicDataUriTable.SlideZoomUri)
    {
        _target = target;
        target.MayBeTarget = true;
    }

    /// <summary>Gets <see cref="ShapeKind.SlideZoom"/>.</summary>
    /// <remarks>Maps to <c>pslz:sldZm</c> ([MS-PPTX]).</remarks>
    public override ShapeKind Kind => ShapeKind.SlideZoom;

    private protected override ModelNode TargetNode => _target;

    /// <summary>Gets or sets the target slide. A removed slide stays the target (FR-MED-164).</summary>
    /// <exception cref="ArgumentException">The slide is of another presentation.</exception>
    /// <remarks>Maps to <c>pslz:sldZmObj@sldId</c> ([MS-PPTX]).</remarks>
    public Slide Target
    {
        get => _target;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            if (Presentation is { } presentation && !ReferenceEquals(value.HomePresentation, presentation))
            {
                throw new ArgumentException("The target slide is not in the presentation of the zoom.", nameof(value));
            }

            value.MayBeTarget = true;
            ModelProperty.Set(this, ref _target, value);
        }
    }

    Shape IDetachedCopy.CopyContent()
    {
        return CopyOptionsTo(new SlideZoomFrame(_target));
    }
}
