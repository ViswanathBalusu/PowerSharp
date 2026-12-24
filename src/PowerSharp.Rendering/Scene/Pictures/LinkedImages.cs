// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Concurrent;
using System.Globalization;
using System.IO;
using System.Threading;
using PowerSharp.Diagnostics;
using PowerSharp.Media;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Resources;

namespace PowerSharp.Rendering.Scene;

/// <summary>The bytes that a link stands for, in the blob store of the presentation, and what their header says.</summary>
internal sealed record LinkedImage(BlobId Blob, ImageInfo Info);

/// <summary>
/// Resolves linked pictures for a session through <see cref="RenderOptions.Resources"/> and nothing else: the library never opens a link itself
/// (FR-SCN-217, FR-IMG-073). Each link is resolved once, and a link that cannot be resolved is reported once with PS1405.
/// </summary>
internal sealed class LinkedImages
{
    private static readonly string[] s_accepted = ["image/*", "application/octet-stream"];

    private readonly ConcurrentDictionary<string, Lazy<LinkedImage?>> _images = new(StringComparer.Ordinal);

    internal LinkedImage? Resolve(PageBuildState page, Uri link, string elementRef)
    {
        string target = link.OriginalString;
        if (!_images.TryGetValue(target, out Lazy<LinkedImage?>? image))
        {
            // A session asks for no more links than its limits allow.
            if (_images.Count >= ResourceLimits.Server.MaxExternalResources)
            {
                Report(page, target, elementRef);
                return null;
            }

            image = _images.GetOrAdd(target, _ => new Lazy<LinkedImage?>(() => Load(page, target, elementRef), LazyThreadSafetyMode.ExecutionAndPublication));
        }

        try
        {
            return image.Value;
        }
        catch (OperationCanceledException)
        {
            // A canceled build must not decide what later builds see.
            _ = _images.TryRemove(target, out _);
            throw;
        }
    }

    /// <summary>Asks once for the frame of a video at a time, and gives it a link that stands for it in this session.</summary>
    /// <returns>The link, or <see langword="null"/> when there is no frame or it is no picture.</returns>
    internal Uri? AddFrame(PageBuildState page, IVideoFrameSource source, VideoFrame video, TimeSpan time)
    {
        string media = video.Source switch
        {
            EmbeddedMedia embedded => embedded.Asset.Data.ToString(),
            LinkedMedia linked => linked.Target.OriginalString,
            _ => string.Empty,
        };
        var link = new Uri(string.Create(CultureInfo.InvariantCulture, $"powersharp-frame:{Uri.EscapeDataString(media)}/{time.Ticks}"));
        LinkedImage? image = _images.GetOrAdd(link.OriginalString, _ => new Lazy<LinkedImage?>(
            () =>
            {
                if (source.GetFrame(video, time, page.CancellationToken) is not { } bytes || !ImageSniffer.TryIdentify(bytes.Span, out ImageInfo? info))
                {
                    return null;
                }

                return new LinkedImage(page.Snapshot.Presentation.Blobs.Add(bytes.Span), info);
            },
            LazyThreadSafetyMode.PublicationOnly)).Value;
        return image is null ? null : link;
    }

    /// <summary>Reads a picture of the file that only a part which is not drawn as such refers to, as the fallback of a frame, and gives it a link that stands for it in this session.</summary>
    /// <param name="page">The page.</param>
    /// <param name="part">The part of the package, or <see langword="null"/>.</param>
    /// <returns>The link, or <see langword="null"/> when the part is not there or holds no picture of pixels.</returns>
    internal Uri? AddPart(PageBuildState page, OpcPart? part)
    {
        if (part is null)
        {
            return null;
        }

        var link = new Uri("powersharp-part:" + Uri.EscapeDataString(part.Name.Value));
        LinkedImage? image = _images.GetOrAdd(link.OriginalString, _ => new Lazy<LinkedImage?>(
            () =>
            {
                try
                {
                    using var bytes = new MemoryStream();
                    using (Stream content = part.OpenRead())
                    {
                        content.CopyTo(bytes);
                    }

                    ReadOnlySpan<byte> read = bytes.GetBuffer().AsSpan(0, (int)bytes.Length);
                    return ImageSniffer.TryIdentify(read, out ImageInfo? info) && info.Format is not (ImageFormat.Emf or ImageFormat.Wmf or ImageFormat.Svg)
                        ? new LinkedImage(page.Snapshot.Presentation.Blobs.Add(read), info)
                        : null;
                }
                catch (CorruptDocumentException)
                {
                    // The package layer has reported the damage (PS0610).
                    return null;
                }
            },
            LazyThreadSafetyMode.ExecutionAndPublication)).Value;
        return image is null ? null : link;
    }

    internal void Clear()
    {
        _images.Clear();
    }

    private static LinkedImage? Load(PageBuildState page, string target, string elementRef)
    {
        if (page.Options.Resources is { } resolver)
        {
            Presentation presentation = page.Snapshot.Presentation;
            using var scope = new OperationScope(
                ResourceLimits.Server with { MaxDuration = null },
                new DiagnosticsReporter(DiagnosticsSinks.Null),
                cancellation: page.CancellationToken);
            using var cache = new ResourceCache();
            var service = new ResourceResolutionService(new ResourceResolutionOptions { Resolver = resolver }, scope, presentation.Blobs, cache);
            var reference = new ResourceReference(ResourceKind.Image, ResourcePurpose.Render, target) { OwnerRef = elementRef, AcceptedMediaTypes = s_accepted };
            ResourceOutcome outcome = service.ResolveAsync(reference, page.CancellationToken).AsTask().GetAwaiter().GetResult();
            if (outcome.IsResolved && outcome.Blob is { } blob)
            {
                using Stream content = presentation.Blobs.Get(blob).OpenRead();
                if (ImageSniffer.TryIdentify(content, out ImageInfo? info))
                {
                    return new LinkedImage(blob, info);
                }
            }
        }

        Report(page, target, elementRef);
        return null;
    }

    private static void Report(PageBuildState page, string target, string elementRef)
    {
        page.Snapshot.Reporter.Report(
            DiagnosticDescriptors.LinkedImageUnresolved,
            new DiagnosticLocation(PageIndex: page.Request.Page.Index),
            deduplicationKey: "link " + target,
            elementRef: elementRef);
    }
}
