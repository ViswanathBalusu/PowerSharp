// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Pictures;
using PowerSharp.Shapes;

namespace PowerSharp.Media;

/// <summary>
/// A picture that plays sound or video (<c>p:pic</c> with a media element in <c>p:nvPr</c>, spec 15 section 3.2, IR-MED-001). Its picture is the poster of a video or the icon of a sound, so the
/// image, the crop and the formatting are those of a <see cref="PictureFrame"/>.
/// </summary>
[ModelHierarchy]
public abstract partial class MediaFrame : PictureFrame, IDetachedCopy
{
    private MediaTrim _trim;
    private MediaFade _fade;

    private protected MediaFrame()
    {
    }

    /// <summary>Gets whether the frame plays sound or video.</summary>
    public abstract MediaKind MediaKind { get; }

    /// <summary>Gets or sets what playback leaves out (<c>p14:trim</c>).</summary>
    /// <exception cref="ArgumentOutOfRangeException">A time is negative.</exception>
    public MediaTrim Trim
    {
        get => _trim;
        set
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value.Start, TimeSpan.Zero, nameof(value));
            ArgumentOutOfRangeException.ThrowIfLessThan(value.End, TimeSpan.Zero, nameof(value));
            ModelProperty.Set(this, ref _trim, value);
        }
    }

    /// <summary>Gets or sets how the media fades (<c>p14:fade</c>).</summary>
    /// <exception cref="ArgumentOutOfRangeException">A time is negative.</exception>
    public MediaFade Fade
    {
        get => _fade;
        set
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value.In, TimeSpan.Zero, nameof(value));
            ArgumentOutOfRangeException.ThrowIfLessThan(value.Out, TimeSpan.Zero, nameof(value));
            ModelProperty.Set(this, ref _fade, value);
        }
    }

    // The shape cloner copies what every picture has.
    Shape IDetachedCopy.CopyContent()
    {
        MediaFrame copy = CreateCopy();
        copy._trim = _trim;
        copy._fade = _fade;
        return copy;
    }

    private protected abstract MediaFrame CreateCopy();
}
