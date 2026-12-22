// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Media;

namespace PowerSharp.AgentInterface.Operations.Media;

/// <summary>Gives a sound or video frame other media; its place, picture and settings stay (FR-MED-410).</summary>
public sealed record ReplaceMediaOperation() : DeckOperation("replaceMedia")
{
    /// <summary>Gets the frame.</summary>
    public required string Target { get; init; }

    /// <summary>Gets where the new media comes from.</summary>
    public required MediaSourceSpecJson Source { get; init; }

    /// <summary>Gets whether a link to a local or network file is allowed.</summary>
    public bool? AllowLocalLink { get; init; }
}

internal static class ReplaceMediaOperations
{
    public static void Validate(ReplaceMediaOperation operation, ValidationContext context)
    {
        if (!MediaTargets.TryFrame(context, operation.Target, out MediaFrame? frame))
        {
            return;
        }

        SourceUse use = frame.MediaKind == MediaKind.Audio ? SourceUse.Audio : SourceUse.Video;
        if (MediaSources.Resolve(context, operation.Source, "/source", use, operation.AllowLocalLink == true) is { Link: null } source)
        {
            _ = MediaSources.MediaTypeOf(context, source, frame.MediaKind, "/source");
        }
    }

    public static void Apply(ReplaceMediaOperation operation, ApplyContext context)
    {
        MediaFrame frame = context.ResolveTarget<MediaFrame>(operation.Target);
        ResolvedSource source = MediaSources.Take(operation.Source);
        frame.Source = source.Link is { } link ? new LinkedMedia(link) : new EmbeddedMedia(MediaSources.Embed(context.Presentation, source, frame.MediaKind));
        context.ReportChanged(ElementRef.Of(frame));
    }
}
