// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.AgentInterface;
using PowerSharp.Diagnostics;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Resources;
using PowerSharp.Shapes;
using PowerSharp.Tables;

namespace PowerSharp.Pictures;

/// <summary>What happened to one linked picture that was asked to be embedded (spec 14 FR-IMG-074).</summary>
/// <param name="OwnerRef">The reference of the shape, table cell or page whose picture it is, or <see langword="null"/> when it has none.</param>
/// <param name="Link">The link of the picture, as it was declared.</param>
/// <param name="Image">The image that the picture embeds now, or <see langword="null"/> when the link could not be resolved.</param>
/// <param name="Diagnostic">The <c>PS1405</c> warning of a link that could not be resolved, or <see langword="null"/>.</param>
public sealed record LinkedImageResult(string? OwnerRef, Uri Link, PresentationImage? Image, Diagnostic? Diagnostic)
{
    /// <summary>Gets a value indicating whether the bytes of the link are embedded now.</summary>
    public bool IsEmbedded => Image is not null;
}

public partial class PictureFrame
{
    /// <summary>
    /// Embeds the linked picture (spec 14 FR-IMG-074): resolves the link through the resolver, adds the bytes to the images of the presentation and makes the picture embed them.
    /// A link that cannot be resolved leaves the picture as it is.
    /// </summary>
    /// <param name="resolver">The resolver that the link is resolved through; nothing else opens it.</param>
    /// <param name="keepLink">Whether the link stays beside the embedded copy.</param>
    /// <param name="baseUri">The location of the presentation, which a relative link is resolved against, or <see langword="null"/>.</param>
    /// <returns>The result, or <see langword="null"/> when the picture has no link.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="resolver"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The frame is not part of a presentation.</exception>
    public LinkedImageResult? EmbedLinkedImage(IResourceResolver resolver, bool keepLink = false, Uri? baseUri = null)
    {
        return EmbedLinkedImageAsync(resolver, keepLink, baseUri, CancellationToken.None).AsTask().GetAwaiter().GetResult();
    }

    /// <summary>Embeds the linked picture as <see cref="EmbedLinkedImage"/> does, without blocking while the link is resolved.</summary>
    /// <param name="resolver">The resolver that the link is resolved through.</param>
    /// <param name="keepLink">Whether the link stays beside the embedded copy.</param>
    /// <param name="baseUri">The location of the presentation, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">A token that cancels the call.</param>
    /// <returns>The result, or <see langword="null"/> when the picture has no link.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="resolver"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The frame is not part of a presentation.</exception>
    public async ValueTask<LinkedImageResult?> EmbedLinkedImageAsync(IResourceResolver resolver, bool keepLink = false, Uri? baseUri = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(resolver);
        Presentation presentation = Presentation ?? throw new InvalidOperationException("The picture is not part of a presentation, so there is no image collection to embed into.");
        var slot = new LinkedImageEmbedder.Slot(this, null, () => Fill, fill => Fill = fill);
        IReadOnlyList<LinkedImageResult> results = await LinkedImageEmbedder.EmbedAsync(presentation, [slot], resolver, keepLink, baseUri, cancellationToken).ConfigureAwait(false);
        return results.Count == 0 ? null : results[0];
    }
}

public partial class ImageCollection
{
    /// <summary>
    /// Embeds every linked picture of the slides, layouts and masters (spec 14 FR-IMG-074): picture frames, the picture fills of shapes, tables, table cells and backgrounds.
    /// The links are resolved first, and the pictures then change together. A link that cannot be resolved leaves its picture as it is, and the others are still embedded.
    /// </summary>
    /// <param name="resolver">The resolver that the links are resolved through; nothing else opens them.</param>
    /// <param name="keepLink">Whether the links stay beside the embedded copies.</param>
    /// <param name="baseUri">The location of the presentation, which relative links are resolved against, or <see langword="null"/>.</param>
    /// <returns>One result for each linked picture, in document order.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="resolver"/> is <see langword="null"/>.</exception>
    public IReadOnlyList<LinkedImageResult> EmbedLinkedImages(IResourceResolver resolver, bool keepLink = false, Uri? baseUri = null)
    {
        return EmbedLinkedImagesAsync(resolver, keepLink, baseUri, CancellationToken.None).AsTask().GetAwaiter().GetResult();
    }

    /// <summary>Embeds every linked picture as <see cref="EmbedLinkedImages"/> does, without blocking while the links are resolved.</summary>
    /// <param name="resolver">The resolver that the links are resolved through.</param>
    /// <param name="keepLink">Whether the links stay beside the embedded copies.</param>
    /// <param name="baseUri">The location of the presentation, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">A token that cancels the call; no picture has changed then.</param>
    /// <returns>One result for each linked picture, in document order.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="resolver"/> is <see langword="null"/>.</exception>
    public ValueTask<IReadOnlyList<LinkedImageResult>> EmbedLinkedImagesAsync(IResourceResolver resolver, bool keepLink = false, Uri? baseUri = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(resolver);
        ThrowIfDisposed();
        return LinkedImageEmbedder.EmbedAsync(_presentation, LinkedImageEmbedder.ListSlots(_presentation), resolver, keepLink, baseUri, cancellationToken);
    }
}

/// <summary>Embeds the linked pictures of the places that hold a picture fill (spec 14 FR-IMG-071, FR-IMG-074).</summary>
internal static class LinkedImageEmbedder
{
    private static readonly string[] s_accepted = ["image/*", "application/octet-stream"];

    /// <summary>A place that holds a picture fill.</summary>
    /// <param name="Owner">The node that is named in the result.</param>
    /// <param name="Fallback">The node that is named when the owner has no reference.</param>
    /// <param name="Read">Reads the fill.</param>
    /// <param name="Write">Stores a fill.</param>
    internal readonly record struct Slot(ModelNode Owner, ModelNode? Fallback, Func<Fill?> Read, Action<PictureFill> Write);

    /// <summary>Lists the places of the pages that hold a picture fill, in document order.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <returns>The places.</returns>
    internal static List<Slot> ListSlots(Presentation presentation)
    {
        var slots = new List<Slot>();
        foreach (SlideBase page in ImageUsageTracker.EnumeratePages(presentation))
        {
            if (page.BackgroundOrNull is { Properties.Fill: PictureFill } background)
            {
                Add(page, null, () => background.Properties!.Fill, fill => background.Properties = background.Properties! with { Fill = fill });
            }

            foreach (Shape shape in page.Shapes.Descendants())
            {
                if (shape is PictureFrame frame)
                {
                    Add(frame, null, () => frame.Fill, fill => frame.Fill = fill);
                }

                Add(shape, null, () => ImageUsageTracker.GetFormatFill(shape), fill => ImageCollection.SetFormatFill(shape, fill));
                if (shape is Table table)
                {
                    Add(table, null, () => table.Background, fill => table.Background = fill);
                    foreach (TableRow row in table.Rows)
                    {
                        foreach (TableCell cell in row.Cells)
                        {
                            Add(cell, table, () => cell.FormatOrNull?.Fill, fill => cell.Format.Fill = fill);
                        }
                    }
                }
            }
        }

        return slots;

        void Add(ModelNode owner, ModelNode? fallback, Func<Fill?> read, Action<PictureFill> write)
        {
            if (read() is PictureFill { Blip.Link: not null })
            {
                slots.Add(new Slot(owner, fallback, read, write));
            }
        }
    }

    /// <summary>Resolves the links of some places and then makes them embed what was found.</summary>
    /// <param name="presentation">The presentation that receives the images.</param>
    /// <param name="slots">The places; one without a link gives no result.</param>
    /// <param name="resolver">The resolver.</param>
    /// <param name="keepLink">Whether the links stay.</param>
    /// <param name="baseUri">The location of the presentation, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">A token that cancels the call.</param>
    /// <returns>One result for each place with a link.</returns>
    internal static async ValueTask<IReadOnlyList<LinkedImageResult>> EmbedAsync(
        Presentation presentation,
        IReadOnlyList<Slot> slots,
        IResourceResolver resolver,
        bool keepLink,
        Uri? baseUri,
        CancellationToken cancellationToken)
    {
        var raised = new List<Diagnostic>();
        IDiagnosticsSink sink = DiagnosticsSinks.Callback(diagnostic =>
        {
            raised.Add(diagnostic);
            return DiagnosticAction.Continue;
        });
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        using var cache = new ResourceCache();
        var options = new ResourceResolutionOptions { Resolver = resolver, BaseUri = baseUri };
        var service = new ResourceResolutionService(options, scope, presentation.Blobs, cache);

        var results = new List<LinkedImageResult>(slots.Count);
        var changes = new List<(Slot Slot, Uri Link, ImageReference Image)>();
        foreach (Slot slot in slots)
        {
            if (slot.Read() is not PictureFill { Blip.Link: { } link })
            {
                continue;
            }

            cancellationToken.ThrowIfCancellationRequested();
            string? ownerRef = RefOf(slot);
            var reference = new ResourceReference(ResourceKind.Image, ResourcePurpose.Embed, link.OriginalString) { OwnerRef = ownerRef, AcceptedMediaTypes = s_accepted };
            ResourceOutcome outcome = await service.ResolveAsync(reference, cancellationToken).ConfigureAwait(false);
            PresentationImage? image = outcome.IsResolved ? TryAdd(presentation, outcome.Blob!.Value) : null;
            Diagnostic? failure = null;
            if (image is null)
            {
                scope.Diagnostics.Report(DiagnosticDescriptors.LinkedImageUnresolved, elementRef: ownerRef);
                failure = raised.FindLast(static diagnostic => diagnostic.Code == DiagnosticDescriptors.LinkedImageUnresolved.Code);
            }
            else
            {
                changes.Add((slot, link, image.Reference));
            }

            results.Add(new LinkedImageResult(ownerRef, link, image, failure));
        }

        if (changes.Count > 0)
        {
            PresentationVersion stamp = presentation.VersionStamp;
            using var mutation = MutationScope.Begin(stamp);
            stamp.BeginBatch();
            try
            {
                foreach ((Slot slot, Uri link, ImageReference image) in changes)
                {
                    // The fill is read again: resolving takes time, and a picture whose link changed in the meantime is left alone.
                    if (slot.Read() is PictureFill fill && ReferenceEquals(fill.Blip.Link, link))
                    {
                        slot.Write(fill with { Blip = fill.Blip with { Image = image, Link = keepLink ? link : null } });
                    }
                }
            }
            finally
            {
                stamp.EndBatch(presentation, changed: false);
            }
        }

        return results;
    }

    /// <summary>Adds the bytes of a blob to the images of the presentation; the result is <see langword="null"/> when they are not an image.</summary>
    internal static PresentationImage? TryAdd(Presentation presentation, BlobId blob)
    {
        using Stream content = presentation.Blobs.Get(blob).OpenRead();
        byte[] head = new byte[(int)Math.Min(content.Length, 64 * 1024)];
        content.ReadExactly(head);
        if (Primitives.Imaging.ImageSniffer.DetectFormat(head) == Primitives.Imaging.ImageFormat.Unknown)
        {
            return null;
        }

        content.Position = 0;
        return presentation.Images.Add(content);
    }

    /// <summary>Gets the reference that a place is reported under, or <see langword="null"/>.</summary>
    internal static string? RefOf(Slot slot)
    {
        if (ElementRef.TryOf(slot.Owner, out ElementRef? reference) || (slot.Fallback is not null && ElementRef.TryOf(slot.Fallback, out reference)))
        {
            return reference.ToString();
        }

        return null;
    }
}
