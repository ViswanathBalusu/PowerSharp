// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.Media;

namespace PowerSharp.AgentInterface.Operations.Media;

/// <summary>The format of a caption file.</summary>
public enum CaptionFileFormat
{
    /// <summary>WebVTT.</summary>
    Vtt,

    /// <summary>SubRip, which is stored as WebVTT.</summary>
    Srt,
}

/// <summary>Adds a caption track to a video from a WebVTT or SubRip file (FR-MED-413).</summary>
public sealed record AddCaptionsOperation() : DeckOperation("addCaptions")
{
    /// <summary>Gets the video frame.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the caption file: a blob, a data URI or a path.</summary>
    public required MediaSourceSpecJson Source { get; init; }

    /// <summary>Gets the format of the file.</summary>
    [JsonConverter(typeof(CaptionFileFormatConverter))]
    public required CaptionFileFormat Format { get; init; }

    /// <summary>Gets the label of the track.</summary>
    public required string Label { get; init; }

    /// <summary>Gets the BCP 47 language of the track.</summary>
    public string? Language { get; init; }
}

internal sealed class CaptionFileFormatConverter() : JsonStringEnumConverter<CaptionFileFormat>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

internal static class AddCaptionsOperations
{
    private const int MaxLabel = 255;

    public static void Validate(AddCaptionsOperation operation, ValidationContext context)
    {
        _ = MediaTargets.TryFrame(context, operation.Target, out VideoFrame? _);
        CheckTrack(context, operation.Label, operation.Language);
        if (MediaSources.Resolve(context, operation.Source, "/source", SourceUse.Captions) is not { } source)
        {
            return;
        }

        try
        {
            byte[] file = Read(context.Presentation, source);
            if (operation.Format == CaptionFileFormat.Srt)
            {
                _ = SrtConverter.Convert(file);
            }
            else
            {
                var document = WebVttDocument.Parse(file);
                if (!document.IsValid)
                {
                    WebVttError first = document.Errors[0];
                    MediaOperationErrors.Report(context, MediaOperationErrors.InvalidCaptions, "/source", "Line " + first.Line.ToString(System.Globalization.CultureInfo.InvariantCulture) + ": " + first.Message);
                }
            }
        }
        catch (ArgumentException exception)
        {
            MediaOperationErrors.Report(context, MediaOperationErrors.InvalidCaptions, "/source", exception.Message);
        }
    }

    public static void Apply(AddCaptionsOperation operation, ApplyContext context)
    {
        VideoFrame video = context.ResolveTarget<VideoFrame>(operation.Target);
        using var file = new MemoryStream(Read(context.Presentation, MediaSources.Take(operation.Source)), writable: false);
        context.ReportChanged(ElementRef.Of(video));
        _ = operation.Format == CaptionFileFormat.Srt
            ? video.Captions.AddSrt(file, operation.Label, operation.Language)
            : video.Captions.AddWebVtt(file, operation.Label, operation.Language);
    }

    public static void CheckTrack(ValidationContext context, string label, string? language)
    {
        if (label.Length is 0 or > MaxLabel)
        {
            MediaOperationErrors.OutOfRange(context, "/label", "A label has 1 to 255 characters.", "Name the track, for example by its language.");
        }

        if (language is not null)
        {
            try
            {
                CaptionTrack.CheckLanguage(language, nameof(language));
            }
            catch (ArgumentException)
            {
                MediaOperationErrors.OutOfRange(context, "/language", "The language is not a well-formed BCP 47 tag.", "Give a tag such as en or de-CH.");
            }
        }
    }

    private static byte[] Read(Presentation presentation, ResolvedSource source)
    {
        using Stream content = presentation.Blobs.Get(source.Blob).OpenRead();
        if (content.Length > WebVttParser.MaxBytes)
        {
            throw new ArgumentException("The file is larger than the caption limit of 10 MiB.");
        }

        byte[] file = new byte[(int)content.Length];
        content.ReadExactly(file);
        return file;
    }
}
