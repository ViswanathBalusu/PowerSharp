// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Objects;

/// <summary>One section of a summary zoom (FR-MED-162).</summary>
/// <remarks>Maps to <c>psuz:summaryZmObj</c> ([MS-PPTX]).</remarks>
public sealed partial class SummaryZoomItem : ModelNode, IPreviewImageOwner
{
    private Section _target;
    private string? _title;
    private string? _description;
    private ZoomImageKind _imageKind;
    private bool _returnToParent;
    private bool _showBackground = true;
    private TimeSpan _transitionDuration = TimeSpan.FromSeconds(1);
    private PictureFill? _image;
    private Rect2D _bounds;
    private ShapeFormat? _format;

    internal SummaryZoomItem(Section target)
    {
        _target = target;
        target.MayBeTarget = true;
    }

    /// <summary>Gets or sets the section.</summary>
    /// <exception cref="ArgumentException">The section is of another presentation.</exception>
    /// <remarks>Maps to <c>psuz:summaryZmObj@sectionId</c> ([MS-PPTX]).</remarks>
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

    /// <summary>Gets whether the target section was removed (FR-MED-164).</summary>
    public bool IsStale => ZoomTargetTracker.IsMissing(_target);

    /// <summary>Gets or sets the title.</summary>
    /// <remarks>Maps to <c>psuz:summaryZmObj@title</c> ([MS-PPTX]).</remarks>
    public string? Title
    {
        get => _title;
        set => ModelProperty.Set(this, ref _title, value);
    }

    /// <summary>Gets or sets the description.</summary>
    /// <remarks>Maps to <c>psuz:summaryZmObj@descr</c> ([MS-PPTX]).</remarks>
    public string? Description
    {
        get => _description;
        set => ModelProperty.Set(this, ref _description, value);
    }

    /// <summary>Gets or sets what the item shows.</summary>
    /// <remarks>Maps to <c>zmPr@imageType</c> of the zoom object ([MS-PPTX]).</remarks>
    public ZoomImageKind ImageKind
    {
        get => _imageKind;
        set
        {
            ModelProperty.ThrowIfUndefined(value, nameof(value));
            ModelProperty.Set(this, ref _imageKind, value);
        }
    }

    /// <summary>Gets or sets whether the show returns to the summary after the section.</summary>
    /// <remarks>Maps to <c>zmPr@returnToParent</c> of the zoom object ([MS-PPTX]).</remarks>
    public bool ReturnToParent
    {
        get => _returnToParent;
        set => ModelProperty.Set(this, ref _returnToParent, value);
    }

    /// <summary>Gets or sets whether the item shows the background of its target.</summary>
    /// <remarks>Maps to <c>zmPr@showBg</c> of the zoom object ([MS-PPTX]).</remarks>
    public bool ShowBackground
    {
        get => _showBackground;
        set => ModelProperty.Set(this, ref _showBackground, value);
    }

    /// <summary>Gets or sets the duration of the zoom transition.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The duration is negative.</exception>
    /// <remarks>Maps to <c>zmPr@transitionDur</c> of the zoom object ([MS-PPTX]).</remarks>
    public TimeSpan TransitionDuration
    {
        get => _transitionDuration;
        set
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, TimeSpan.Zero);
            ModelProperty.Set(this, ref _transitionDuration, value);
        }
    }

    /// <summary>Gets or sets the stored picture.</summary>
    /// <remarks>Maps to <c>zmPr/p166:blipFill</c> of the zoom object ([MS-PPTX]).</remarks>
    public PictureFill? Image
    {
        get => _image;
        set => ModelProperty.Set(this, ref _image, value);
    }

    /// <summary>Gets or sets the place of the item inside the summary frame.</summary>
    /// <remarks>Maps to <c>psuz:summaryZmObj</c> ([MS-PPTX]).</remarks>
    public Rect2D Bounds
    {
        get => _bounds;
        set => ModelProperty.Set(this, ref _bounds, value);
    }

    /// <summary>Gets the outline and effects of the item (FR-MED-169).</summary>
    /// <remarks>Maps to <c>zmPr/p166:spPr</c> of the zoom object ([MS-PPTX]).</remarks>
    public ShapeFormat FrameFormat => ShapeFormat.GetOrCreate(this, ref _format);

    internal ShapeFormat? FormatOrNull => System.Threading.Volatile.Read(ref _format);

    PictureFill? IPreviewImageOwner.PreviewImage
    {
        get => Image;
        set => Image = value;
    }

    internal SummaryZoomItem Copy()
    {
        var copy = new SummaryZoomItem(_target)
        {
            _title = _title,
            _description = _description,
            _imageKind = _imageKind,
            _returnToParent = _returnToParent,
            _showBackground = _showBackground,
            _transitionDuration = _transitionDuration,
            _image = _image,
            _bounds = _bounds,
        };
        if (FormatOrNull is { } format)
        {
            copy.FrameFormat.CopyStateFrom(format);
        }

        return copy;
    }
}
