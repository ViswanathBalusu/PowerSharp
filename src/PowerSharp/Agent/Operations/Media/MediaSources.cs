// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using PowerSharp.Media;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Resources;

namespace PowerSharp.AgentInterface.Operations.Media;

/// <summary>What a source names: a blob of the presentation with its type, or the address of a link.</summary>
internal sealed record ResolvedSource(BlobId Blob, string? ContentType, Uri? Link);

/// <summary>What the source is used for, which decides what it may be.</summary>
internal enum SourceUse
{
    Audio,
    Video,
    Picture,
    Captions,
    File,
}

/// <summary>
/// Turns a <see cref="MediaSourceSpecJson"/> into bytes in the blob store, or into a link. The validator resolves; the applier takes what was resolved, so that the resolver of the caller is
/// asked once. Bytes of a source that no operation uses stay in the store and are not saved.
/// </summary>
internal static class MediaSources
{
    private const int MaxLink = 2_083;
    private static readonly ConditionalWeakTable<MediaSourceSpecJson, ResolvedSource> s_resolved = [];

    public static ResolvedSource Take(MediaSourceSpecJson spec)
    {
        return s_resolved.TryGetValue(spec, out ResolvedSource? source) ? source : throw new InvalidOperationException("The source was not resolved by the validator.");
    }

    public static ResolvedSource? Resolve(ValidationContext context, MediaSourceSpecJson? spec, string pointer, SourceUse use, bool allowLocalLink = false)
    {
        int given = spec is null ? 0 : new[] { spec.Blob, spec.DataUri, spec.Path, spec.Link }.Count(static member => member is not null);
        if (spec is null || given != 1)
        {
            context.Report(PsaCodes.SchemaViolation, pointer, "A source has exactly one of blob, dataUri, path and link.", null, ["blob", "dataUri", "path", "link"], null, "Give one member.");
            return null;
        }

        ResolvedSource? source = spec switch
        {
            { Link: { } link } => FromLink(context, link, pointer + "/link", use, allowLocalLink),
            { Blob: { } blob } => FromBlob(context, blob, pointer + "/blob", use),
            { DataUri: { } data } => data.StartsWith("data:", StringComparison.OrdinalIgnoreCase)
                ? FromResolver(context, data, pointer + "/dataUri", use)
                : NotFound(context, pointer + "/dataUri", "A data URI starts with data:."),
            _ => FromPath(context, spec.Path!, pointer + "/path", use),
        };
        if (source is not null)
        {
            s_resolved.AddOrUpdate(spec, source);
        }

        return source;
    }

    /// <summary>Gets the duration that the headers of resolved media give, or <see langword="null"/>.</summary>
    public static TimeSpan? DurationOf(Presentation presentation, ResolvedSource source)
    {
        if (source.Link is not null)
        {
            return null;
        }

        using Stream content = presentation.Blobs.Get(source.Blob).OpenRead();
        return MediaProbe.Read(content).Duration;
    }

    private static ResolvedSource? NotFound(ValidationContext context, string pointer, string detail)
    {
        MediaOperationErrors.Report(context, MediaOperationErrors.SourceNotFound, pointer, detail);
        return null;
    }

    private static ResolvedSource? FromLink(ValidationContext context, string link, string pointer, SourceUse use, bool allowLocalLink)
    {
        if (use is SourceUse.Picture or SourceUse.Captions or SourceUse.File)
        {
            return NotFound(context, pointer, "Pictures and caption files are embedded; give blob, dataUri or path.");
        }

        if (link.Length is 0 or > MaxLink || !Uri.TryCreate(link, UriKind.RelativeOrAbsolute, out Uri? target))
        {
            return NotFound(context, pointer, "The link is not a URI.");
        }

        bool isLocal = link[0] is '/' or '\\' || (link.Length > 1 && link[1] == ':') || (target.IsAbsoluteUri && (target.IsFile || target.IsUnc));
        if (isLocal && !allowLocalLink)
        {
            MediaOperationErrors.Report(context, MediaOperationErrors.LinkNotAllowed, pointer, "Embed the file, or set allowLocalLink.");
            return null;
        }

        return new ResolvedSource(default, null, target);
    }

    private static ResolvedSource? FromBlob(ValidationContext context, string reference, string pointer, SourceUse use)
    {
        int colon = reference.IndexOf(':', StringComparison.Ordinal);
        string hex = reference[(colon + 1)..];
        if (colon >= 0 && !reference.AsSpan(0, colon).SequenceEqual("image"))
        {
            return NotFound(context, pointer, "A blob ref is image: and hexadecimal digits.");
        }

        if (hex.Length is < 8 or > 64 || !hex.All(char.IsAsciiHexDigit))
        {
            return NotFound(context, pointer, "A blob ref has 8 to 64 hexadecimal digits.");
        }

        Presentation presentation = context.Presentation;
        IEnumerable<ResolvedSource> candidates = use == SourceUse.Picture
            ? presentation.Images.Select(static image => new ResolvedSource(image.Reference.Id, image.ContentType, null))
            : presentation.Media.Select(static asset => new ResolvedSource(asset.Data, asset.ContentType, null));
        ResolvedSource[] found = [.. candidates.Where(candidate => candidate.Blob.ToString().StartsWith(hex, StringComparison.OrdinalIgnoreCase)).DistinctBy(static candidate => candidate.Blob).Take(2)];
        return found.Length == 1 ? found[0] : NotFound(context, pointer, found.Length == 0 ? "The presentation has no such blob." : "The digits name more than one blob; give more of them.");
    }

    private static ResolvedSource? FromPath(ValidationContext context, string path, string pointer, SourceUse use)
    {
        return context.Resources is null
            ? NotFound(context, pointer, "No resolver reads paths; the caller sets ApplyOptions.Resources.")
            : FromResolver(context, path, pointer, use);
    }

    private static ResolvedSource? FromResolver(ValidationContext context, string target, string pointer, SourceUse use)
    {
        ResourceKind kind = use switch
        {
            SourceUse.Audio => ResourceKind.Audio,
            SourceUse.Picture => ResourceKind.Image,
            SourceUse.File => ResourceKind.OleObject,
            _ => ResourceKind.Video,
        };
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Callback(static _ => DiagnosticAction.Continue)));
        using var cache = new ResourceCache();
        ResourceResolutionOptions options = context.Resources is { } resolver ? new ResourceResolutionOptions { Resolver = resolver } : new ResourceResolutionOptions();
        var service = new ResourceResolutionService(options, scope, context.Presentation.Blobs, cache);
        ResourceOutcome outcome;
        try
        {
            outcome = service.ResolveAsync(new ResourceReference(kind, ResourcePurpose.Embed, target)).AsTask().GetAwaiter().GetResult();
        }
        catch (ArgumentException)
        {
            return NotFound(context, pointer, "The source cannot be read.");
        }

        return outcome.IsResolved
            ? new ResolvedSource(outcome.Blob!.Value, outcome.MediaType, null)
            : NotFound(context, pointer, "The resolver did not give the content (" + outcome.Status + ").");
    }

    /// <summary>Checks that resolved bytes are media of the wanted kind (PSA1501) and gives their content type.</summary>
    public static string? MediaTypeOf(ValidationContext context, ResolvedSource source, MediaKind kind, string pointer)
    {
        byte[] head = Head(context.Presentation, source.Blob);
        string? declared = source.ContentType is { } type && (type.StartsWith("audio/", StringComparison.OrdinalIgnoreCase) || type.StartsWith("video/", StringComparison.OrdinalIgnoreCase)) ? type : null;
        (string ContentType, string? Extension)? described = MediaSniffer.Describe(head, declared, null);
        if (described is { } media && MediaAsset.KindOf(media.ContentType) == kind)
        {
            return media.ContentType;
        }

        MediaOperationErrors.Report(
            context,
            MediaOperationErrors.UnrecognizedMedia,
            pointer,
            "Recognized are MP4, QuickTime, WAVE, AVI, ASF, MPEG, Ogg, FLAC, AIFF and MIDI; give the content type in a data URI to add something else.",
            expected: [kind == MediaKind.Audio ? "audio" : "video"],
            found: described?.ContentType);
        return null;
    }

    public static bool IsPicture(ValidationContext context, ResolvedSource source, string pointer)
    {
        if (ImageSniffer.DetectFormat(Head(context.Presentation, source.Blob)) != ImageFormat.Unknown)
        {
            return true;
        }

        MediaOperationErrors.Report(context, MediaOperationErrors.UnrecognizedMedia, pointer, "The data is not a picture that is recognized.");
        return false;
    }

    public static MediaAsset Embed(Presentation presentation, ResolvedSource source, MediaKind kind)
    {
        string? declared = source.ContentType is { } type && (type.StartsWith("audio/", StringComparison.OrdinalIgnoreCase) || type.StartsWith("video/", StringComparison.OrdinalIgnoreCase)) ? type : null;
        using Stream content = presentation.Blobs.Get(source.Blob).OpenRead();
        return presentation.Media.Add(content, declared, kind);
    }

    public static PowerSharp.Pictures.ImageReference AddPicture(Presentation presentation, ResolvedSource source)
    {
        using Stream content = presentation.Blobs.Get(source.Blob).OpenRead();
        return presentation.Images.Add(content).Reference;
    }

    private static byte[] Head(Presentation presentation, BlobId blob)
    {
        using Stream content = presentation.Blobs.Get(blob).OpenRead();
        byte[] head = new byte[(int)Math.Min(content.Length, 64 * 1024)];
        content.ReadExactly(head);
        return head;
    }
}
