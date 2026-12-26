// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Shapes;

namespace PowerSharp.Objects;

/// <summary>What a zoom shows.</summary>
/// <remarks>Maps to <c>zmPr@imageType</c> of the zoom object ([MS-PPTX]).</remarks>
public enum ZoomImageKind
{
    /// <summary><c>preview</c>: a picture of the target.</summary>
    /// <remarks>Maps to <c>zmPr@imageType</c> of the zoom object ([MS-PPTX]).</remarks>
    Preview = 0,

    /// <summary><c>cover</c>: a chosen picture.</summary>
    /// <remarks>Maps to <c>zmPr@imageType</c> of the zoom object ([MS-PPTX]).</remarks>
    Cover = 1,
}

/// <summary>The base of slide and section zooms (spec 15 section 4.11, FR-MED-160, FR-MED-161).</summary>
/// <remarks>Maps to <c>pslz:sldZm</c> and <c>psez:sectionZm</c> ([MS-PPTX]).</remarks>
[ModelHierarchy]
public abstract partial class ZoomFrame : GraphicFrame, IPreviewImageOwner
{
    private ZoomImageKind _imageKind;
    private bool _returnToParent;
    private bool _showBackground = true;
    private TimeSpan _transitionDuration = TimeSpan.FromSeconds(1);
    private PictureFill? _image;
    private ShapeFormat? _format;

    private protected ZoomFrame(string graphicDataUri)
        : base(graphicDataUri)
    {
    }

    /// <summary>Gets whether the target slide or section was removed, so that the zoom leads nowhere and shows its stored image (FR-MED-164). Set another target, or remove the zoom.</summary>
    public bool IsStale => ZoomTargetTracker.IsMissing(TargetNode);

    private protected abstract ModelNode TargetNode { get; }

    /// <summary>Gets or sets what the zoom shows.</summary>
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

    /// <summary>Gets or sets whether the show returns to this slide after the target.</summary>
    /// <remarks>Maps to <c>zmPr@returnToParent</c> of the zoom object ([MS-PPTX]).</remarks>
    public bool ReturnToParent
    {
        get => _returnToParent;
        set => ModelProperty.Set(this, ref _returnToParent, value);
    }

    /// <summary>Gets or sets whether the zoom shows the background of the target.</summary>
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

    /// <summary>Gets the outline and effects of the zoom (FR-MED-169).</summary>
    /// <remarks>Maps to <c>zmPr/p166:spPr</c> of the zoom object ([MS-PPTX]).</remarks>
    public ShapeFormat FrameFormat => ShapeFormat.GetOrCreate(this, ref _format);

    internal ShapeFormat? FormatOrNull => System.Threading.Volatile.Read(ref _format);

    PictureFill? IPreviewImageOwner.PreviewImage
    {
        get => Image;
        set => Image = value;
    }

    private protected T CopyOptionsTo<T>(T copy)
        where T : ZoomFrame
    {
        ZoomFrame zoom = copy;
        zoom._imageKind = _imageKind;
        zoom._returnToParent = _returnToParent;
        zoom._showBackground = _showBackground;
        zoom._transitionDuration = _transitionDuration;
        zoom._image = _image;
        if (FormatOrNull is { } format)
        {
            zoom.FrameFormat.CopyStateFrom(format);
        }

        return copy;
    }
}
