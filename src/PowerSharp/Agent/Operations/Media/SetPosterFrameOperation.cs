// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Media;

namespace PowerSharp.AgentInterface.Operations.Media;

/// <summary>Gives a sound or video frame its picture (FR-MED-410).</summary>
public sealed record SetPosterFrameOperation() : DeckOperation("setPosterFrame")
{
    /// <summary>Gets the frame.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the picture: a blob, a data URI or a path.</summary>
    public required MediaSourceSpecJson Image { get; init; }
}

internal static class SetPosterFrameOperations
{
    public static void Validate(SetPosterFrameOperation operation, ValidationContext context)
    {
        _ = MediaTargets.TryFrame(context, operation.Target, out MediaFrame? _);
        if (MediaSources.Resolve(context, operation.Image, "/image", SourceUse.Picture) is { } picture)
        {
            _ = MediaSources.IsPicture(context, picture, "/image");
        }
    }

    public static void Apply(SetPosterFrameOperation operation, ApplyContext context)
    {
        MediaFrame frame = context.ResolveTarget<MediaFrame>(operation.Target);
        frame.SetPoster(MediaSources.AddPicture(context.Presentation, MediaSources.Take(operation.Image)));
        context.ReportChanged(ElementRef.Of(frame));
    }
}
