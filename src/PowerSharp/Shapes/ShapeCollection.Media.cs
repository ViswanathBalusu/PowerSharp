// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using PowerSharp.Formatting;
using PowerSharp.Media;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Shapes;

/// <content>The factories of audio and video frames (spec 15 sections 3.2 and 4.3, IR-MED-003, FR-MED-031, T15.02.04).</content>
public sealed partial class ShapeCollection
{
    // Made for PowerSharp: a dark frame of 160 by 90 pixels with a white triangle, and a gray loudspeaker of 64 by 64 pixels.
    private const string DefaultPoster = "iVBORw0KGgoAAAANSUhEUgAAAKAAAABaCAYAAAA/xl1SAAABuklEQVR4Xu3SQU7DQBREQU6T+98QFnyE1CgQO7Y7Yqql2iT2jBfv7Xa7vUPLW/4AVxIgVQKkSoBUCZAqAVIlQKoESJUAqRIgVQKkSoBUCZAqAVIlQKoESJUAqRIgVQKkSoBUCZAqAVIlQKoESJUAqRLg+Fr+zrkEOHL5P+cQ4Li3fI5jCXD8tnyW4whwPLJ8h+cJcGxZvst+Ahxbl++zjwDH3uU5bCPA8ezyPB4jwHHE8kz+JsBx5PJs7hPgOGN5Bz8JcJy5vItvAhxnL+/jkwDHVct7VyfAcfXy/lUJcDSW37AiAY7m8ltWIsDxCstvWoEAx6ssv+u/E+B4heU3rUCAo7n8lpUIcDSW37AiAY6rl/evSoDjquW9qxPgOHt5H58EOM5c3sU3AY4zlnfwkwDHkcuzuU+A44jlmfxNgOPZ5Xk8RoBj7/IcthHg2Lp8n30EOLYs32U/AY5Hlu/wPAGO35bPchwBjnvL5ziWAEcu/+ccAhzC6xAgVQKkSoBUCZAqAVIlQKoESJUAqRIgVQKkSoBUCZAqAVIlQKoESJUAqRIgVQKkSoBUCZAqAVIlQKoESJUAqRIgVR/scwhn612LSAAAAABJRU5ErkJggg==";
    private const string DefaultIcon = "iVBORw0KGgoAAAANSUhEUgAAAEAAAABACAYAAACqaXHeAAABmElEQVR4Xu2QQa7CUAwDuWbvf5D/xSKbETApaQISGckbnGeb3m7LsizLsizLsnyK4zj++NvPcP/znR8g8rt73mJi2Nd+gKlhUz2n4KjOYVM9aTioe9hUj8IhFO+vYqrnJRzxSHyTxXLMb4cDnonvsliO+a2w/JX4NovlmN8Gi018n8VyzG+BpRkxI4vlmH85LMyKOVksx3yFAV1ib2B3VV9hQJfYG9hd1VcY0CX2BnZX9RUGdIm9gd1VfYUBXWJvYHdVX2FAl9gb2F3VVxjQJfYGdlf1FQZ0ib2B3VV9hQFdYm9gd1VfYUCX2BvYXdVXGNAl9gZ2V/UVBnSJvYHdVX2FAV1ib2B3VV9hQJfYG9hd1VcY0CX2BnZX9RUGdIm9gd1V/ctg0VkxL4vlmH85LMyKOVksx/wWWJoRM7JYjvltsNjE91ksx/xWWP5KfJvFcsxvhwOeie+yWI75I3DEI/HNVUz1KBxC8f4qpnrScFD3sKmeU3BU57CpntNMDZvqeYuJYV/9Ae587bBJfv4DLMuyLMuyLB/gH5rErhLyB87/AAAAAElFTkSuQmCC";

#pragma warning disable RS0026 // The overloads differ in the type of the first argument.

    /// <summary>Adds a video that becomes a part of the file, in front of the other shapes.</summary>
    /// <param name="video">The video, from the position of the stream to its end; the stream is not disposed.</param>
    /// <param name="bounds">The frame, in the coordinates of this collection.</param>
    /// <param name="contentType">The content type, or <see langword="null"/> to take it from the data.</param>
    /// <param name="poster">The picture that is shown until the video plays, an image of the presentation; or <see langword="null"/> for a neutral one, because no picture is taken from the video.</param>
    /// <returns>The frame.</returns>
    /// <exception cref="ArgumentException">The data is no video, or its type is not known, or the poster is not an image of the presentation.</exception>
    /// <exception cref="InvalidOperationException">The collection is not in a presentation.</exception>
    public VideoFrame AddVideo(Stream video, Rect2D bounds, string? contentType = null, ImageReference? poster = null)
    {
        ArgumentNullException.ThrowIfNull(video);
        return AddVideo(presentation => new EmbeddedMedia(presentation.Media.Add(video, contentType, MediaKind.Video)), bounds, poster);
    }

    /// <summary>Adds a video that becomes a part of the file, in front of the other shapes.</summary>
    /// <param name="video">The video; it is copied.</param>
    /// <param name="bounds">The frame, in the coordinates of this collection.</param>
    /// <param name="contentType">The content type, or <see langword="null"/> to take it from the data.</param>
    /// <param name="poster">The picture that is shown until the video plays, an image of the presentation; or <see langword="null"/> for a neutral one, because no picture is taken from the video.</param>
    /// <returns>The frame.</returns>
    /// <exception cref="ArgumentException">The data is no video, or its type is not known, or the poster is not an image of the presentation.</exception>
    /// <exception cref="InvalidOperationException">The collection is not in a presentation.</exception>
    public VideoFrame AddVideo(ReadOnlyMemory<byte> video, Rect2D bounds, string? contentType = null, ImageReference? poster = null)
    {
        return AddVideo(presentation => new EmbeddedMedia(presentation.Media.Add(video, contentType, MediaKind.Video)), bounds, poster);
    }

    /// <summary>Adds a video frame with a source, such as a <see cref="LinkedMedia"/>, in front of the other shapes.</summary>
    /// <param name="source">The source. A link is written as it is and not followed.</param>
    /// <param name="bounds">The frame, in the coordinates of this collection.</param>
    /// <param name="poster">The picture that is shown until the video plays, an image of the presentation; or <see langword="null"/> for a neutral one.</param>
    /// <returns>The frame.</returns>
    /// <exception cref="ArgumentException">A video frame cannot play the source, or the source or the poster is not of the presentation.</exception>
    /// <exception cref="InvalidOperationException">The collection is not in a presentation.</exception>
    public VideoFrame AddVideo(MediaSource source, Rect2D bounds, ImageReference? poster = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        return AddVideo(presentation => CheckHome(source, presentation), bounds, poster);
    }

    /// <summary>Adds a sound that becomes a part of the file, in front of the other shapes.</summary>
    /// <param name="audio">The sound, from the position of the stream to its end; the stream is not disposed.</param>
    /// <param name="bounds">The frame of the icon, in the coordinates of this collection.</param>
    /// <param name="contentType">The content type, or <see langword="null"/> to take it from the data.</param>
    /// <param name="icon">The icon, an image of the presentation; or <see langword="null"/> for a loudspeaker.</param>
    /// <returns>The frame.</returns>
    /// <exception cref="ArgumentException">The data is no sound, or its type is not known, or the icon is not an image of the presentation.</exception>
    /// <exception cref="InvalidOperationException">The collection is not in a presentation.</exception>
    public AudioFrame AddAudio(Stream audio, Rect2D bounds, string? contentType = null, ImageReference? icon = null)
    {
        ArgumentNullException.ThrowIfNull(audio);
        return AddAudio(presentation => new EmbeddedMedia(presentation.Media.Add(audio, contentType, MediaKind.Audio)), bounds, icon);
    }

    /// <summary>Adds a sound that becomes a part of the file, in front of the other shapes.</summary>
    /// <param name="audio">The sound; it is copied.</param>
    /// <param name="bounds">The frame of the icon, in the coordinates of this collection.</param>
    /// <param name="contentType">The content type, or <see langword="null"/> to take it from the data.</param>
    /// <param name="icon">The icon, an image of the presentation; or <see langword="null"/> for a loudspeaker.</param>
    /// <returns>The frame.</returns>
    /// <exception cref="ArgumentException">The data is no sound, or its type is not known, or the icon is not an image of the presentation.</exception>
    /// <exception cref="InvalidOperationException">The collection is not in a presentation.</exception>
    public AudioFrame AddAudio(ReadOnlyMemory<byte> audio, Rect2D bounds, string? contentType = null, ImageReference? icon = null)
    {
        return AddAudio(presentation => new EmbeddedMedia(presentation.Media.Add(audio, contentType, MediaKind.Audio)), bounds, icon);
    }

    /// <summary>Adds an audio frame with a source, such as a <see cref="LinkedMedia"/> or <see cref="CdAudio"/>, in front of the other shapes.</summary>
    /// <param name="source">The source. A link is written as it is and not followed.</param>
    /// <param name="bounds">The frame of the icon, in the coordinates of this collection.</param>
    /// <param name="icon">The icon, an image of the presentation; or <see langword="null"/> for a loudspeaker.</param>
    /// <returns>The frame.</returns>
    /// <exception cref="ArgumentException">The source or the icon is not of the presentation.</exception>
    /// <exception cref="InvalidOperationException">The collection is not in a presentation.</exception>
    public AudioFrame AddAudio(MediaSource source, Rect2D bounds, ImageReference? icon = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        return AddAudio(presentation => CheckHome(source, presentation), bounds, icon);
    }

#pragma warning restore RS0026

    // The image that stands in where the caller gave no poster or icon (FR-MED-082).
    internal static BlobId PlaceholderBlob(MediaKind kind)
    {
        return BlobId.Compute(Convert.FromBase64String(kind == MediaKind.Video ? DefaultPoster : DefaultIcon));
    }

    // The same image as an image of the presentation, for a reader that finds none in the file.
    internal static ImageReference AddPlaceholderImage(Presentation presentation, MediaKind kind)
    {
        return presentation.Images.Add(Convert.FromBase64String(kind == MediaKind.Video ? DefaultPoster : DefaultIcon)).Reference;
    }

    private VideoFrame AddVideo(Func<Presentation, MediaSource> create, Rect2D bounds, ImageReference? poster)
    {
        (Presentation presentation, DeclaredTransform transform) = PrepareMedia(bounds, poster, nameof(poster));
        return AddMedia(new VideoFrame(create(presentation)), presentation, transform, poster, DefaultPoster, "Video");
    }

    private AudioFrame AddAudio(Func<Presentation, MediaSource> create, Rect2D bounds, ImageReference? icon)
    {
        (Presentation presentation, DeclaredTransform transform) = PrepareMedia(bounds, icon, nameof(icon));
        return AddMedia(new AudioFrame(create(presentation)), presentation, transform, icon, DefaultIcon, "Audio");
    }

    // Everything that can be wrong with the other arguments is found before the media is copied.
    private (Presentation Presentation, DeclaredTransform Transform) PrepareMedia(Rect2D bounds, ImageReference? picture, string paramName)
    {
        DeclaredTransform transform = CreateFrame(bounds, null, null, nameof(bounds));
        Presentation presentation = FindPresentation() ?? throw new InvalidOperationException("Media is added to a presentation, which this collection is not in.");
        if (picture is { } image && (image.IsDefault || presentation.Images.FindForUse(image) is null))
        {
            throw new ArgumentException("The picture is not an image of the presentation. Add it to Presentation.Images first.", paramName);
        }

        return (presentation, transform);
    }

    private static MediaSource CheckHome(MediaSource source, Presentation presentation)
    {
        return source.EmbeddedAsset is { } asset && !ReferenceEquals(asset.Home, presentation)
            ? throw new ArgumentException("The media belongs to another presentation. Add it to Presentation.Media first.", nameof(source))
            : source;
    }

    private TFrame AddMedia<TFrame>(TFrame frame, Presentation presentation, DeclaredTransform transform, ImageReference? picture, string fallback, string name)
        where TFrame : MediaFrame
    {
        ImageReference image = picture ?? presentation.Images.Add(Convert.FromBase64String(fallback)).Reference;
        frame.Fill = new PictureFill(new Blip { Image = image }, mode: new StretchMode(RelativeRect.None));
        frame.Locks = new PictureLocks(NoChangeAspect: true);
        frame.ClickAction = Hyperlink.StartStopMedia;
        frame.DeclaredTransform = transform;
        return InsertNew(Count, frame, name);
    }
}
