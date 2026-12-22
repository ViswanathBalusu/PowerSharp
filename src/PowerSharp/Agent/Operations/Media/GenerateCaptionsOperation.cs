// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Threading;
using PowerSharp.Media;

namespace PowerSharp.AgentInterface.Operations.Media;

/// <summary>
/// Lets the caption generator of the host write a track for a video (FR-MED-413). A dry run checks the operation and that a generator is registered, but never calls the generator, which may cost
/// money, take long or send the sound to a service: it reports the warning PSA1517, and the result shows a track with the label and no captions in the place of the generated one.
/// </summary>
public sealed record GenerateCaptionsOperation() : DeckOperation("generateCaptions")
{
    /// <summary>Gets the video frame.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the label of the new track.</summary>
    public required string Label { get; init; }

    /// <summary>Gets the BCP 47 language of the track.</summary>
    public string? Language { get; init; }
}

internal static class GenerateCaptionsOperations
{
    public static void Validate(GenerateCaptionsOperation operation, ValidationContext context)
    {
        AddCaptionsOperations.CheckTrack(context, operation.Label, operation.Language);
        if (MediaTargets.TryFrame(context, operation.Target, out VideoFrame? video) && video.Source.EmbeddedAsset is null)
        {
            MediaOperationErrors.Report(context, MediaOperationErrors.UnsupportedTarget, "/target", "The video is linked; captions are generated from embedded media.", ElementRef.Of(video).ToString());
        }

        if (context.Presentation.CaptionGenerator is null)
        {
            MediaOperationErrors.Report(context, MediaOperationErrors.NoCaptionGenerator, string.Empty, "The host sets Presentation.CaptionGenerator.");
        }
    }

    public static void Apply(GenerateCaptionsOperation operation, ApplyContext context)
    {
        VideoFrame video = context.ResolveTarget<VideoFrame>(operation.Target);
        context.ReportChanged(ElementRef.Of(video));
        if (context.IsDryRun)
        {
            // The empty track lets the rest of the batch find the track, as in a real run.
            using var empty = new MemoryStream("WEBVTT\n"u8.ToArray(), writable: false);
            _ = video.Captions.AddWebVtt(empty, operation.Label, operation.Language);
            context.ReportWarning(MediaOperationErrors.CaptionsNotGenerated, string.Empty, PsaCodes.Format(MediaOperationErrors.CaptionsNotGenerated, null), ElementRef.Of(video).ToString());
            return;
        }

        var request = new CaptionGenerationRequest { Label = operation.Label, Language = operation.Language };
        _ = video.Captions.GenerateAsync(context.Presentation.CaptionGenerator!, request, CancellationToken.None).AsTask().GetAwaiter().GetResult();
    }
}
