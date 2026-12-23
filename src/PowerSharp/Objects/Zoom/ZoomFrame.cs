// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Shapes;

namespace PowerSharp.Objects;

/// <summary>What a zoom shows.</summary>
public enum ZoomImageKind
{
    /// <summary><c>preview</c>: a picture of the target.</summary>
    Preview = 0,

    /// <summary><c>cover</c>: a chosen picture.</summary>
    Cover = 1,
}

/// <summary>The base of slide and section zooms (spec 15 section 4.11, FR-MED-160, FR-MED-161).</summary>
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
    public bool ReturnToParent
    {
        get => _returnToParent;
        set => ModelProperty.Set(this, ref _returnToParent, value);
    }

    /// <summary>Gets or sets whether the zoom shows the background of the target.</summary>
    public bool ShowBackground
    {
        get => _showBackground;
        set => ModelProperty.Set(this, ref _showBackground, value);
    }

    /// <summary>Gets or sets the duration of the zoom transition.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The duration is negative.</exception>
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
    public PictureFill? Image
    {
        get => _image;
        set => ModelProperty.Set(this, ref _image, value);
    }

    /// <summary>Gets the outline and effects of the zoom (FR-MED-169).</summary>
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
