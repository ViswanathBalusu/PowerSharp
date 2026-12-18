// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Blobs;

namespace PowerSharp.Pictures;

/// <summary>
/// The image handles inside the chapter 10 formatting records (FR-IMG-070): finds them for <see cref="PresentationImage.Usages"/> and replaces them for
/// <see cref="ImageCollection.ReplaceEverywhere"/>. A picture fill holds the three handles of its <see cref="Blip"/>, and a fill overlay, of the blip or of an effect list,
/// holds another fill.
/// </summary>
/// <remarks>
/// The records are immutable, so a replacement gives a new record with everything else unchanged, or the same instance when nothing refers to the old image. Fills nest only
/// through overlays, as deep as the XML reader or the caller nested them.
/// </remarks>
internal static class ImageHandles
{
    /// <summary>Adds the handles of a fill to a list, in the order raster image, SVG image, layer original, overlays.</summary>
    /// <param name="fill">The fill, or <see langword="null"/>.</param>
    /// <param name="node">The node that is reported as the user.</param>
    /// <param name="kind">The kind of the use.</param>
    /// <param name="uses">The list that receives the handles; <c>default(ImageReference)</c> refers to no image and is left out.</param>
    internal static void Collect(Fill? fill, ModelNode node, ImageUsageKind kind, List<(BlobId Id, ImageUsage Usage)> uses)
    {
        if (fill is not PictureFill { Blip: { } blip })
        {
            return;
        }

        Add(blip.Image, ImageUsageRole.Image);
        Add(blip.SvgImage, ImageUsageRole.Svg);
        Add(blip.ImageLayer?.Original, ImageUsageRole.LayerOriginal);
        foreach (ImageEffect effect in blip.Effects)
        {
            if (effect is FillOverlayImageEffect overlay)
            {
                Collect(overlay.Fill, node, kind, uses);
            }
        }

        void Add(ImageReference? image, ImageUsageRole role)
        {
            if (image is { IsDefault: false } reference)
            {
                uses.Add((reference.Id, new ImageUsage(node, kind, role)));
            }
        }
    }

    /// <summary>Adds the handles of the fill overlay of an effect list to a list.</summary>
    /// <param name="effects">The effects, or <see langword="null"/>.</param>
    /// <param name="node">The node that is reported as the user.</param>
    /// <param name="kind">The kind of the use.</param>
    /// <param name="uses">The list that receives the handles.</param>
    internal static void Collect(EffectProperties? effects, ModelNode node, ImageUsageKind kind, List<(BlobId Id, ImageUsage Usage)> uses)
    {
        if (effects is EffectList { FillOverlay: { } overlay })
        {
            Collect(overlay.Fill, node, kind, uses);
        }
    }

    /// <summary>Replaces an image in a fill.</summary>
    /// <param name="fill">The fill.</param>
    /// <param name="oldId">The identity of the image to replace.</param>
    /// <param name="replacement">The handle to use instead.</param>
    /// <returns>The new fill, or <paramref name="fill"/> when it does not refer to the image.</returns>
    internal static Fill Replace(Fill fill, BlobId oldId, ImageReference replacement)
    {
        return fill is PictureFill picture ? Replace(picture, oldId, replacement) : fill;
    }

    /// <summary>Replaces an image in a picture fill, keeping the crop, the fill mode, the effects and every other member.</summary>
    /// <param name="fill">The fill.</param>
    /// <param name="oldId">The identity of the image to replace.</param>
    /// <param name="replacement">The handle to use instead.</param>
    /// <returns>The new fill, or <paramref name="fill"/> when it does not refer to the image.</returns>
    internal static PictureFill Replace(PictureFill fill, BlobId oldId, ImageReference replacement)
    {
        Blip blip = fill.Blip;
        if (blip.Image?.Id == oldId)
        {
            blip = blip with { Image = replacement };
        }

        if (blip.SvgImage?.Id == oldId)
        {
            blip = blip with { SvgImage = replacement };
        }

        if (blip.ImageLayer is { } layer && layer.Original?.Id == oldId)
        {
            blip = blip with { ImageLayer = layer with { Original = replacement } };
        }

        ImageEffect[]? effects = null;
        for (int i = 0; i < blip.Effects.Count; i++)
        {
            if (blip.Effects[i] is FillOverlayImageEffect overlay
                && Replace(overlay.Fill, oldId, replacement) is var replaced
                && !ReferenceEquals(replaced, overlay.Fill))
            {
                effects ??= [.. blip.Effects];
                effects[i] = overlay with { Fill = replaced };
            }
        }

        if (effects is not null)
        {
            blip = blip with { Effects = effects };
        }

        return ReferenceEquals(blip, fill.Blip) ? fill : fill with { Blip = blip };
    }

    /// <summary>Replaces an image in the fill and the fill overlay of a background.</summary>
    /// <param name="properties">The background properties.</param>
    /// <param name="oldId">The identity of the image to replace.</param>
    /// <param name="replacement">The handle to use instead.</param>
    /// <returns>The new properties; equal to <paramref name="properties"/> when they do not refer to the image.</returns>
    internal static BackgroundProperties Replace(BackgroundProperties properties, BlobId oldId, ImageReference replacement)
    {
        EffectProperties? effects = properties.Effects;
        if (effects is EffectList { FillOverlay: { } overlay } list)
        {
            effects = list with { FillOverlay = overlay with { Fill = Replace(overlay.Fill, oldId, replacement) } };
        }

        return properties with { Fill = Replace(properties.Fill, oldId, replacement), Effects = effects };
    }
}
