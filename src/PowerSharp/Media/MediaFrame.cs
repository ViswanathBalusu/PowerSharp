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
    private protected MediaFrame(MediaSource source)
    {
        _source = source;
        CheckSource(source, nameof(source));
    }

    // For the readers and for copies: the source that was read is made when it is asked for, so that a load does not look at the media.
    private protected MediaFrame(Lazy<MediaSource>? read)
    {
        _read = read;
    }

    /// <summary>Gets whether the frame plays sound or video.</summary>
    /// <remarks>Maps to <c>a:audioFile</c> and <c>a:videoFile</c> (ECMA-376 Part 1, PresentationML).</remarks>
    public abstract MediaKind MediaKind { get; }

    // The shape cloner copies what every picture has.
    Shape IDetachedCopy.CopyContent()
    {
        MediaFrame copy = CreateCopy(_read);
        copy._source = _source;
        copy._trim = _trim;
        copy._fade = _fade;
        copy._bookmarks = _bookmarks;
        return copy;
    }

    private protected abstract MediaFrame CreateCopy(Lazy<MediaSource>? read);
}
