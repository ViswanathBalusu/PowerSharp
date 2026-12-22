// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Text.Json;
using PowerSharp.Media;

namespace PowerSharp.AgentInterface.Operations.Media;

/// <summary>Removes a caption track from a video (FR-MED-413).</summary>
public sealed record RemoveCaptionsOperation() : DeckOperation("removeCaptions")
{
    /// <summary>Gets the video frame.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the track: its index from 0, or its label.</summary>
    public required CaptionSelectorJson Caption { get; init; }
}

internal static class RemoveCaptionsOperations
{
    public static void Validate(RemoveCaptionsOperation operation, ValidationContext context)
    {
        if (MediaTargets.TryFrame(context, operation.Target, out VideoFrame? video) && Find(video, operation.Caption.Value) is null)
        {
            context.Report(
                PsaCodes.UnknownTarget,
                "/caption",
                "The video has no such caption track.",
                ElementRef.Of(video).ToString(),
                [.. video.Captions.Select(static track => track.Label)],
                null,
                "Give the index of a track from 0, or its label.");
        }
    }

    public static void Apply(RemoveCaptionsOperation operation, ApplyContext context)
    {
        VideoFrame video = context.ResolveTarget<VideoFrame>(operation.Target);
        context.ReportChanged(ElementRef.Of(video));
        video.Captions.Remove(Find(video, operation.Caption.Value)!);
    }

    private static CaptionTrack? Find(VideoFrame video, JsonElement caption)
    {
        return caption.ValueKind switch
        {
            JsonValueKind.Number => caption.TryGetInt32(out int index) && index >= 0 && index < video.Captions.Count ? video.Captions[index] : null,
            JsonValueKind.String => video.Captions.FirstOrDefault(track => string.Equals(track.Label, caption.GetString(), StringComparison.Ordinal)),
            _ => null,
        };
    }
}
