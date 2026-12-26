// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Shapes;

namespace PowerSharp.Objects;

/// <summary>A zoom to a section (<c>…/powerpoint/2016/sectionzoom</c>, FR-MED-161).</summary>
/// <remarks>Maps to <c>psez:sectionZm</c> ([MS-PPTX]).</remarks>
public sealed class SectionZoomFrame : ZoomFrame, IDetachedCopy
{
    private Section _target;

    internal SectionZoomFrame(Section target)
        : base(GraphicDataUriTable.SectionZoomUri)
    {
        _target = target;
        target.MayBeTarget = true;
    }

    /// <summary>Gets <see cref="ShapeKind.SectionZoom"/>.</summary>
    /// <remarks>Maps to <c>psez:sectionZm</c> ([MS-PPTX]).</remarks>
    public override ShapeKind Kind => ShapeKind.SectionZoom;

    private protected override ModelNode TargetNode => _target;

    /// <summary>Gets or sets the target section, held by identity (FR-MED-165). A removed section stays the target.</summary>
    /// <exception cref="ArgumentException">The section is of another presentation.</exception>
    /// <remarks>Maps to <c>psez:sectionZmObj@sectionId</c> ([MS-PPTX]).</remarks>
    public Section Target
    {
        get => _target;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            if (Presentation is { } presentation && !ReferenceEquals(value.HomePresentation, presentation))
            {
                throw new ArgumentException("The target section is not in the presentation of the zoom.", nameof(value));
            }

            value.MayBeTarget = true;
            ModelProperty.Set(this, ref _target, value);
        }
    }

    Shape IDetachedCopy.CopyContent()
    {
        return CopyOptionsTo(new SectionZoomFrame(_target));
    }
}
