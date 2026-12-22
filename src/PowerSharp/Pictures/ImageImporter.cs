// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formatting;
using PowerSharp.RichText;

namespace PowerSharp.Pictures;

/// <summary>
/// The image part of the cross-presentation importer (spec 01 §6.1, spec 14 FR-IMG-052): whoever copies nodes from another presentation maps every image handle of what it copies
/// through one instance. The first handle of an image takes the image into the target collection, by its <see cref="Primitives.Blobs.BlobId"/> (an image the target already has
/// is reused), and every handle comes back bound to the target, so that nothing of the copy reads from the source presentation any more.
/// </summary>
/// <remarks>
/// <para>
/// The importer of nodes passes every picture fill, blip, effect list and background through <c>Map</c> before it assigns it to the copy, clones text bodies with
/// <see cref="TextMap"/>, and calls <see cref="CopyPreservedUsages"/> for every pair of a node and its copy. Writers ask the collection which image a relationship of preserved
/// content leads to, so the preserved payloads of the copy follow the handles of the target without being rewritten.
/// </para>
/// <para>A handle that the source presentation cannot resolve (FR-IMG-003) is left as it is. Within one presentation every handle is left as it is.</para>
/// </remarks>
internal sealed class ImageImporter
{
    private readonly Presentation _source;
    private readonly Presentation _target;
    private readonly Dictionary<ImageReference, ImageReference> _mapped = [];

    /// <summary>Initializes the importer of one import from one presentation into another.</summary>
    /// <param name="source">The presentation that the copied nodes come from.</param>
    /// <param name="target">The presentation that receives the copies.</param>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> or <paramref name="target"/> is <see langword="null"/>.</exception>
    internal ImageImporter(Presentation source, Presentation target)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(target);
        _source = source;
        _target = target;
    }

    /// <summary>Gets the map that text bodies, paragraphs and list styles are cloned with, so that their picture bullets and picture fills are bound to the target.</summary>
    internal TextCloneMap TextMap => new(image: reference => Map(reference));

    /// <summary>Takes the image of a handle into the target.</summary>
    /// <param name="reference">A handle of the source presentation.</param>
    /// <returns>The handle of the image in the target.</returns>
    /// <exception cref="Primitives.Diagnostics.ResourceLimitExceededException">The bytes do not fit the blob store of the target.</exception>
    internal ImageReference Map(ImageReference reference)
    {
        if (reference.IsDefault || ReferenceEquals(_source, _target))
        {
            return reference;
        }

        if (_mapped.TryGetValue(reference, out ImageReference known))
        {
            return known;
        }

        if (_source.Images.Find(reference) is not { } image)
        {
            return reference;
        }

        ImageReference own = _target.Images.Import(image).Reference;
        _mapped.Add(reference, own);
        return own;
    }

    /// <summary>Takes the images of a fill into the target.</summary>
    /// <param name="fill">The fill of the source.</param>
    /// <returns>The fill for the copy; <paramref name="fill"/> itself when it holds no image.</returns>
    internal Fill Map(Fill fill)
    {
        ArgumentNullException.ThrowIfNull(fill);
        var handles = new HashSet<ImageReference>();
        ImageHandles.VisitBlips(fill, blip => AddHandles(blip, handles));
        foreach (ImageReference handle in handles)
        {
            fill = ImageHandles.Replace(fill, handle, Map(handle));
        }

        return fill;
    }

    /// <summary>Takes the images of a blip and of its effects into the target; the link stays as it is.</summary>
    /// <param name="blip">The blip of the source.</param>
    /// <returns>The blip for the copy.</returns>
    internal Blip Map(Blip blip)
    {
        ArgumentNullException.ThrowIfNull(blip);
        return ((PictureFill)Map(new PictureFill(blip))).Blip;
    }

    /// <summary>Takes the images of the fill overlay of an effect list, or of an effect graph, into the target.</summary>
    /// <param name="effects">The effects of the source, or <see langword="null"/>.</param>
    /// <returns>The effects for the copy.</returns>
    internal EffectProperties? Map(EffectProperties? effects)
    {
        var handles = new HashSet<ImageReference>();
        ImageHandles.VisitBlips(effects, blip => AddHandles(blip, handles), relationship =>
        {
            if (relationship.Image is { IsDefault: false } image)
            {
                handles.Add(image);
            }
        });

        foreach (ImageReference handle in handles)
        {
            effects = ImageHandles.Replace(effects, handle, Map(handle));
        }

        return effects;
    }

    /// <summary>Takes the images of the fill and the effects of a background into the target.</summary>
    /// <param name="properties">The background properties of the source.</param>
    /// <returns>The background properties for the copy.</returns>
    internal BackgroundProperties Map(BackgroundProperties properties)
    {
        ArgumentNullException.ThrowIfNull(properties);
        return properties with { Fill = Map(properties.Fill), Effects = Map(properties.Effects) };
    }

    /// <summary>Records for a copy the images that the preserved content of its source refers to, taking them into the target.</summary>
    /// <param name="source">A node of the source presentation.</param>
    /// <param name="copy">Its copy in the target presentation.</param>
    internal void CopyPreservedUsages(ModelNode source, ModelNode copy)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(copy);
        foreach ((string relationshipId, ImageReference image) in _source.Images.PreservedUsagesOf(source))
        {
            _target.Images.AddPreservedUsage(Map(image), copy, relationshipId);
        }
    }

    private static void AddHandles(Blip blip, HashSet<ImageReference> handles)
    {
        foreach (ImageReference? image in (ReadOnlySpan<ImageReference?>)[blip.Image, blip.SvgImage, blip.ImageLayer?.Original])
        {
            if (image is { IsDefault: false } handle)
            {
                handles.Add(handle);
            }
        }
    }
}
