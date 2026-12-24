// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using PowerSharp.Formatting;
using PowerSharp.Media;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Resources;
using PowerSharp.Shapes;

namespace PowerSharp;

/// <summary>
/// Makes the elements of a presentation hold the content of their links (FR-DIA-243): the linked pictures of frames, fills, tables and backgrounds, and linked sounds and videos. The linked
/// pictures of bullets, text and effects have no place for embedded content that the writer keeps together with the rest, so they stay links.
/// </summary>
/// <remarks>The places are listed once, before the first change, so that a presentation in which very many pictures link to one file takes no more than one walk.</remarks>
internal sealed class ModelLinkEmbedder
{
    private readonly Presentation _presentation;
    private readonly Dictionary<(string? Owner, string Target), Queue<LinkedImageEmbedder.Slot>> _pictures = [];
    private readonly Dictionary<(string? Owner, string Target), MediaFrame> _media = [];
    private readonly Dictionary<BlobId, PresentationImage?> _images = [];

    internal ModelLinkEmbedder(Presentation presentation)
    {
        _presentation = presentation;
        foreach (LinkedImageEmbedder.Slot slot in LinkedImageEmbedder.ListSlots(presentation))
        {
            string target = ((PictureFill)slot.Read()!).Blip.Link!.OriginalString;
            ref Queue<LinkedImageEmbedder.Slot>? places = ref CollectionsMarshal.GetValueRefOrAddDefault(_pictures, (LinkedImageEmbedder.RefOf(slot), target), out _);
            (places ??= []).Enqueue(slot);
        }

        foreach (SlideBase page in ImageUsageTracker.EnumeratePages(presentation))
        {
            foreach (Shape shape in page.Shapes.Descendants())
            {
                if (shape is MediaFrame { Source: LinkedMedia media } frame)
                {
                    _ = _media.TryAdd((ModelExternalResourceSources.RefOf(frame, null), media.Target.OriginalString), frame);
                }
            }
        }
    }

    /// <summary>Replaces a link by its content.</summary>
    /// <param name="item">The link, as the inventory of the model lists it.</param>
    /// <param name="content">The content.</param>
    /// <returns>Whether the content took the place of the link: not when it is no picture or media of the kind of the link.</returns>
    internal bool TryEmbed(ExternalResourceInfo item, EmbeddedResourceContent content)
    {
        return item.Kind switch
        {
            ResourceKind.Image => TryEmbedPicture((item.OwnerRef, item.Target), content.Blob),
            ResourceKind.Audio => TryEmbedMedia((item.OwnerRef, item.Target), MediaKind.Audio, content.Blob),
            ResourceKind.Video => TryEmbedMedia((item.OwnerRef, item.Target), MediaKind.Video, content.Blob),
            _ => false,
        };
    }

    private bool TryEmbedPicture((string? Owner, string Target) place, BlobId blob)
    {
        if (!_pictures.TryGetValue(place, out Queue<LinkedImageEmbedder.Slot>? slots) || slots.Count == 0)
        {
            return false;
        }

        if (!_images.TryGetValue(blob, out PresentationImage? image))
        {
            image = LinkedImageEmbedder.TryAdd(_presentation, blob);
            _images.Add(blob, image);
        }

        // The link may have changed while the content was fetched.
        LinkedImageEmbedder.Slot slot = slots.Dequeue();
        if (image is null || slot.Read() is not PictureFill { Blip.Link: { } link } fill || !string.Equals(link.OriginalString, place.Target, StringComparison.Ordinal))
        {
            return false;
        }

        slot.Write(fill with { Blip = fill.Blip with { Image = image.Reference, Link = null } });
        return true;
    }

    private bool TryEmbedMedia((string? Owner, string Target) place, MediaKind kind, BlobId blob)
    {
        if (!_media.TryGetValue(place, out MediaFrame? frame)
            || frame.MediaKind != kind
            || frame.Source is not LinkedMedia media
            || !string.Equals(media.Target.OriginalString, place.Target, StringComparison.Ordinal))
        {
            return false;
        }

        // Only bytes that are media of this kind take the place of the link: what a resolver says about them is not enough.
        IBlobSource stored = _presentation.Blobs.Get(blob);
        byte[] head = new byte[(int)Math.Min(stored.Length, MediaSniffer.PrefixLength)];
        using (Stream data = stored.OpenRead())
        {
            data.ReadExactly(head);
        }

        if (MediaSniffer.Detect(head) is not { } found || found.Kind != kind)
        {
            return false;
        }

        frame.Source = new EmbeddedMedia(_presentation.Media.RegisterLoaded(blob, found.ContentType, found.Extension));
        return true;
    }
}
