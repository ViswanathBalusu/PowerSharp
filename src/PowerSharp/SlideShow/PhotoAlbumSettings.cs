// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp;

/// <summary>
/// The settings of a presentation made as a photo album (<c>p:photoAlbum</c>, <c>CT_PhotoAlbum</c> of ECMA-376 part 1 section
/// 19.2.1, spec 07 section 4.14, FR-DOM-264, SR-DOM-008). A presentation has them as <see cref="Presentation.PhotoAlbum"/>, or
/// <see langword="null"/> when it is no photo album.
/// </summary>
/// <remarks>
/// Every setting is a nullable declared value with an <c>Effective…</c> counterpart for the schema default (AP3). The settings
/// are the album options the editor remembers; they do not create or change the slides.
/// </remarks>
public sealed class PhotoAlbumSettings : ModelNode
{
    private bool? _blackAndWhite;
    private bool? _showCaptions;
    private PhotoAlbumLayout? _layout;
    private PhotoAlbumFrameShape? _frameShape;

    /// <summary>Initializes settings that declare nothing.</summary>
    public PhotoAlbumSettings()
    {
    }

    /// <summary>
    /// Gets or sets the declared <c>bw</c>: whether the pictures are shown in black and white. <see langword="null"/> when
    /// undeclared; the schema default is <see langword="false"/>.
    /// </summary>
    public bool? BlackAndWhite
    {
        get => _blackAndWhite;
        set => ModelProperty.Set(this, ref _blackAndWhite, value);
    }

    /// <summary>
    /// Gets or sets the declared <c>showCaptions</c>: whether the pictures have captions. <see langword="null"/> when
    /// undeclared; the schema default is <see langword="false"/>.
    /// </summary>
    public bool? ShowCaptions
    {
        get => _showCaptions;
        set => ModelProperty.Set(this, ref _showCaptions, value);
    }

    /// <summary>
    /// Gets or sets the declared <c>layout</c>: the arrangement of the pictures. <see langword="null"/> when undeclared; the
    /// schema default is <see cref="PhotoAlbumLayout.FitToSlide"/>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a member of <see cref="PhotoAlbumLayout"/>.</exception>
    public PhotoAlbumLayout? Layout
    {
        get => _layout;
        set
        {
            if (value is { } layout)
            {
                ModelProperty.ThrowIfUndefined(layout, nameof(value));
            }

            ModelProperty.Set(this, ref _layout, value);
        }
    }

    /// <summary>
    /// Gets or sets the declared <c>frame</c>: the shape of the picture frames. <see langword="null"/> when undeclared; the
    /// schema default is <see cref="PhotoAlbumFrameShape.FrameStyle1"/>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a member of <see cref="PhotoAlbumFrameShape"/>.</exception>
    public PhotoAlbumFrameShape? FrameShape
    {
        get => _frameShape;
        set
        {
            if (value is { } shape)
            {
                ModelProperty.ThrowIfUndefined(shape, nameof(value));
            }

            ModelProperty.Set(this, ref _frameShape, value);
        }
    }

    /// <summary>Gets <see cref="BlackAndWhite"/>, or <see langword="false"/> when it is undeclared.</summary>
    public bool EffectiveBlackAndWhite => _blackAndWhite ?? false;

    /// <summary>Gets <see cref="ShowCaptions"/>, or <see langword="false"/> when it is undeclared.</summary>
    public bool EffectiveShowCaptions => _showCaptions ?? false;

    /// <summary>Gets <see cref="Layout"/>, or <see cref="PhotoAlbumLayout.FitToSlide"/> when it is undeclared.</summary>
    public PhotoAlbumLayout EffectiveLayout => _layout ?? PhotoAlbumLayout.FitToSlide;

    /// <summary>Gets <see cref="FrameShape"/>, or <see cref="PhotoAlbumFrameShape.FrameStyle1"/> when it is undeclared.</summary>
    public PhotoAlbumFrameShape EffectiveFrameShape => _frameShape ?? PhotoAlbumFrameShape.FrameStyle1;

    /// <inheritdoc/>
    internal override string DiagnosticName => "PhotoAlbumSettings";
}
