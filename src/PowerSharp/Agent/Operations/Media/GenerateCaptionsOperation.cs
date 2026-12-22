// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Media;

namespace PowerSharp.AgentInterface.Operations.Media;

/// <summary>Lets the caption generator of the host write a track for a video (FR-MED-413).</summary>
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
        var request = new CaptionGenerationRequest { Label = operation.Label, Language = operation.Language };
        _ = video.Captions.GenerateAsync(context.Presentation.CaptionGenerator!, request, CancellationToken.None).AsTask().GetAwaiter().GetResult();
    }
}
