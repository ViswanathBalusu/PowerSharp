// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.Media;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Operations.Media;

/// <summary>What the media of <c>addMedia</c> and <c>replaceMedia</c> is.</summary>
public enum AddMediaKind
{
    /// <summary>A sound.</summary>
    Audio,

    /// <summary>A video.</summary>
    Video,
}

/// <summary>What is left out of the media, in milliseconds.</summary>
public sealed record MediaTrimJson
{
    /// <summary>Gets the time left out at the start.</summary>
    public long? Start { get; init; }

    /// <summary>Gets the time left out at the end, counted back from the end.</summary>
    public long? End { get; init; }
}

/// <summary>The fades of the media, in milliseconds.</summary>
public sealed record MediaFadeJson
{
    /// <summary>Gets the length of the fade at the start.</summary>
    public long? In { get; init; }

    /// <summary>Gets the length of the fade at the end.</summary>
    public long? Out { get; init; }
}

/// <summary>Adds a sound or a video (FR-MED-410).</summary>
public sealed record AddMediaOperation() : DeckOperation("addMedia")
{
    /// <summary>Gets the slide or group that receives the frame.</summary>
    public required string Parent { get; init; }

    /// <summary>Gets whether it is a sound or a video.</summary>
    [JsonConverter(typeof(AddMediaKindConverter))]
    public required AddMediaKind Kind { get; init; }

    /// <summary>Gets where the media comes from.</summary>
    public required MediaSourceSpecJson Source { get; init; }

    /// <summary>Gets the place of the frame.</summary>
    public required BoundsJson Bounds { get; init; }

    /// <summary>Gets the picture of the frame; a placeholder stands in without one.</summary>
    public MediaSourceSpecJson? Poster { get; init; }

    /// <summary>Gets how the media plays in a slide show; it needs a timing service.</summary>
    public MediaPlaybackJson? Playback { get; init; }

    /// <summary>Gets what is left out.</summary>
    public MediaTrimJson? Trim { get; init; }

    /// <summary>Gets the fades.</summary>
    public MediaFadeJson? Fade { get; init; }

    /// <summary>Gets the name of the shape.</summary>
    public string? Name { get; init; }

    /// <summary>Gets the alternative text.</summary>
    public string? AltText { get; init; }

    /// <summary>Gets whether a link to a local or network file is allowed; such a link breaks when the presentation is shared.</summary>
    public bool? AllowLocalLink { get; init; }
}

internal sealed class AddMediaKindConverter() : JsonStringEnumConverter<AddMediaKind>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

internal static class AddMediaOperations
{
    private const int MaxName = 255;
    private const int MaxAltText = 4_000;

    public static void Validate(AddMediaOperation operation, ValidationContext context)
    {
        Presentation presentation = context.Presentation;
        _ = AddShapeOperations.CheckParent(operation.Parent, "/parent", context);
        _ = operation.Bounds.TryResolve(context, "/bounds", presentation.SlideSize, out _);
        MediaKind kind = KindOf(operation.Kind);
        SourceUse use = kind == MediaKind.Audio ? SourceUse.Audio : SourceUse.Video;
        ResolvedSource? source = MediaSources.Resolve(context, operation.Source, "/source", use, operation.AllowLocalLink == true);
        if (source is { Link: null } && MediaSources.MediaTypeOf(context, source, kind, "/source") is null)
        {
            source = null;
        }

        if (operation.Poster is { } poster && MediaSources.Resolve(context, poster, "/poster", SourceUse.Picture) is { } picture)
        {
            _ = MediaSources.IsPicture(context, picture, "/poster");
        }

        if (operation.Playback is { } playback)
        {
            SetMediaPlaybackOperations.Check(context, playback, kind, "/playback");
        }

        TimeSpan? duration = source is null ? null : MediaSources.DurationOf(presentation, source);
        CheckTimes(context, operation.Trim, operation.Fade, duration);
        CheckText(context, operation.Name, "/name", MaxName);
        CheckText(context, operation.AltText, "/altText", MaxAltText);
    }

    public static void Apply(AddMediaOperation operation, ApplyContext context)
    {
        Presentation presentation = context.Presentation;
        ShapeCollection parent = AddShapeOperations.ParentOf(context.ResolveReference<object>(operation.Parent))!;
        SlideSize slide = presentation.SlideSize;
        var bounds = new Rect2D(operation.Bounds.X.Resolve(slide.Width), operation.Bounds.Y.Resolve(slide.Height), operation.Bounds.Width.Resolve(slide.Width), operation.Bounds.Height.Resolve(slide.Height));
        MediaKind kind = KindOf(operation.Kind);
        ResolvedSource resolved = MediaSources.Take(operation.Source);
        MediaSource source = resolved.Link is { } link ? new LinkedMedia(link) : new EmbeddedMedia(MediaSources.Embed(presentation, resolved, kind));
        PowerSharp.Pictures.ImageReference? poster = operation.Poster is { } image ? MediaSources.AddPicture(presentation, MediaSources.Take(image)) : null;
        MediaFrame frame = kind == MediaKind.Audio ? parent.AddAudio(source, bounds, poster) : parent.AddVideo(source, bounds, poster);
        if (operation.Name is { } name)
        {
            frame.Name = name;
        }

        if (operation.AltText is { } altText)
        {
            frame.AltText = altText;
        }

        if (operation.Trim is { } trim)
        {
            frame.Trim = new MediaTrim(MediaTargets.Milliseconds(trim.Start ?? 0), MediaTargets.Milliseconds(trim.End ?? 0));
        }

        if (operation.Fade is { } fade)
        {
            frame.Fade = new MediaFade(MediaTargets.Milliseconds(fade.In ?? 0), MediaTargets.Milliseconds(fade.Out ?? 0));
        }

        context.ReportCreated(ElementRef.Of(frame));
        if (operation.Playback is { } playback)
        {
            MediaPlaybackApplier.Apply(frame, SetMediaPlaybackOperations.ChangeOf(playback));
        }
    }

    private static MediaKind KindOf(AddMediaKind kind)
    {
        return kind == AddMediaKind.Audio ? MediaKind.Audio : MediaKind.Video;
    }

    private static void CheckTimes(ValidationContext context, MediaTrimJson? trim, MediaFadeJson? fade, TimeSpan? duration)
    {
        bool ok = MediaTargets.CheckTime(context, trim?.Start, duration, "/trim/start");
        ok &= MediaTargets.CheckTime(context, trim?.End, duration, "/trim/end");
        _ = MediaTargets.CheckTime(context, fade?.In, duration, "/fade/in");
        _ = MediaTargets.CheckTime(context, fade?.Out, duration, "/fade/out");
        if (ok && trim is not null)
        {
            MediaTargets.CheckTrim(context, MediaTargets.Milliseconds(trim.Start ?? 0), MediaTargets.Milliseconds(trim.End ?? 0), duration, "/trim");
        }
    }

    private static void CheckText(ValidationContext context, string? text, string pointer, int max)
    {
        if (text is not null && text.Length > max)
        {
            MediaOperationErrors.OutOfRange(context, pointer, "The text is longer than " + max.ToString(System.Globalization.CultureInfo.InvariantCulture) + " characters.", "Shorten it.");
        }
    }
}
