// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Collections.Immutable;
using PowerSharp.Formatting;

namespace PowerSharp.Pictures;

/// <summary>
/// The image handles inside the chapter 10 formatting records (FR-IMG-070): finds them for <see cref="PresentationImage.Usages"/> and replaces them for
/// <see cref="ImageCollection.ReplaceEverywhere"/>. A picture fill holds the three handles of its <see cref="Blip"/>, and a fill overlay, of the blip or of an effect list,
/// holds another fill. The containers of an effect graph and of an alpha-modulate effect hold fills and overlays as well.
/// </summary>
/// <remarks>
/// The records are immutable, so a replacement gives a new record with everything else unchanged, or the same instance when nothing refers to the old image. Fills nest only
/// through overlays, as deep as the XML reader or the caller nested them, and through containers, which nest at most <see cref="EffectContainer.MaxDepth"/> deep.
/// </remarks>
internal static class ImageHandles
{
    /// <summary>Adds the handles of a fill to a list, in the order raster image, SVG image, layer original, overlays.</summary>
    /// <param name="fill">The fill, or <see langword="null"/>.</param>
    /// <param name="node">The node that is reported as the user.</param>
    /// <param name="kind">The kind of the use.</param>
    /// <param name="uses">The list that receives the handles; <c>default(ImageReference)</c> refers to no image and is left out.</param>
    internal static void Collect(Fill? fill, ModelNode node, ImageUsageKind kind, List<(ImageReference Reference, ImageUsage Usage)> uses)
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
            else if (effect is AlphaModulateEffect modulate)
            {
                Collect(modulate.Container, node, kind, uses);
            }
        }

        void Add(ImageReference? image, ImageUsageRole role)
        {
            if (image is { IsDefault: false } reference)
            {
                uses.Add((reference, new ImageUsage(node, kind, role)));
            }
        }
    }

    /// <summary>Adds the handles of the fill overlay of an effect list, or of the fills of an effect graph, to a list.</summary>
    /// <param name="effects">The effects, or <see langword="null"/>.</param>
    /// <param name="node">The node that is reported as the user.</param>
    /// <param name="kind">The kind of the use.</param>
    /// <param name="uses">The list that receives the handles.</param>
    internal static void Collect(EffectProperties? effects, ModelNode node, ImageUsageKind kind, List<(ImageReference Reference, ImageUsage Usage)> uses)
    {
        if (effects is EffectList { FillOverlay: { } overlay })
        {
            Collect(overlay.Fill, node, kind, uses);
        }
        else if (effects is EffectDag dag)
        {
            int first = uses.Count;
            Collect(dag.Root, node, kind, uses);

            // The text of the graph is written back, so an image that only the text names (the tree is not complete) is in use too.
            foreach (EffectDagRelationship relationship in dag.Source.Relationships)
            {
                if (relationship.Image is { IsDefault: false } image && uses.FindIndex(first, use => use.Reference == image) < 0)
                {
                    uses.Add((image, new ImageUsage(node, kind, ImageUsageRole.Image)));
                }
            }
        }
    }

    private static void Collect(EffectContainer container, ModelNode node, ImageUsageKind kind, List<(ImageReference Reference, ImageUsage Usage)> uses)
    {
        foreach (DagEffect child in container.Children)
        {
            switch (child)
            {
                case DagContainer nested:
                    Collect(nested.Container, node, kind, uses);
                    break;
                case DagBlend blend:
                    Collect(blend.Container, node, kind, uses);
                    break;
                case DagFill fill:
                    Collect(fill.Fill, node, kind, uses);
                    break;
                case DagListEffect list:
                    Collect(list.Effect, node, kind, uses);
                    break;
                case DagImageEffect { Effect: AlphaModulateEffect modulate }:
                    Collect(modulate.Container, node, kind, uses);
                    break;
                case DagImageEffect { Effect: FillOverlayImageEffect overlay }:
                    Collect(overlay.Fill, node, kind, uses);
                    break;
                default:
                    break;
            }
        }
    }

    /// <summary>Replaces an image in a fill.</summary>
    /// <param name="fill">The fill.</param>
    /// <param name="old">A handle of the image to replace.</param>
    /// <param name="replacement">The handle to use instead.</param>
    /// <returns>The new fill, or <paramref name="fill"/> when it does not refer to the image.</returns>
    internal static Fill Replace(Fill fill, ImageReference old, ImageReference replacement)
    {
        return fill is PictureFill picture ? Replace(picture, old, replacement) : fill;
    }

    /// <summary>Replaces an image in a picture fill, keeping the crop, the fill mode, the effects and every other member.</summary>
    /// <param name="fill">The fill.</param>
    /// <param name="old">A handle of the image to replace.</param>
    /// <param name="replacement">The handle to use instead.</param>
    /// <returns>The new fill, or <paramref name="fill"/> when it does not refer to the image.</returns>
    internal static PictureFill Replace(PictureFill fill, ImageReference old, ImageReference replacement)
    {
        Blip blip = fill.Blip;
        if (blip.Image == old)
        {
            blip = blip with { Image = replacement };
        }

        if (blip.SvgImage == old)
        {
            blip = blip with { SvgImage = replacement };
        }

        if (blip.ImageLayer is { } layer && layer.Original == old)
        {
            blip = blip with { ImageLayer = layer with { Original = replacement } };
        }

        ImageEffect[]? effects = null;
        for (int i = 0; i < blip.Effects.Count; i++)
        {
            ImageEffect replaced = Replace(blip.Effects[i], old, replacement);
            if (!ReferenceEquals(replaced, blip.Effects[i]))
            {
                effects ??= [.. blip.Effects];
                effects[i] = replaced;
            }
        }

        if (effects is not null)
        {
            blip = blip with { Effects = effects };
        }

        return ReferenceEquals(blip, fill.Blip) ? fill : fill with { Blip = blip };
    }

    private static ImageEffect Replace(ImageEffect effect, ImageReference old, ImageReference replacement)
    {
        switch (effect)
        {
            case FillOverlayImageEffect overlay:
                Fill fill = Replace(overlay.Fill, old, replacement);
                return ReferenceEquals(fill, overlay.Fill) ? effect : overlay with { Fill = fill };
            case AlphaModulateEffect modulate:
                EffectContainer container = Replace(modulate.Container, old, replacement);
                return ReferenceEquals(container, modulate.Container) ? effect : modulate with { Container = container };
            default:
                return effect;
        }
    }

    private static EffectContainer Replace(EffectContainer container, ImageReference old, ImageReference replacement)
    {
        DagEffect[]? children = null;
        for (int i = 0; i < container.Children.Count; i++)
        {
            DagEffect replaced = Replace(container.Children[i], old, replacement);
            if (!ReferenceEquals(replaced, container.Children[i]))
            {
                children ??= [.. container.Children];
                children[i] = replaced;
            }
        }

        return children is null ? container : container with { Children = children };
    }

    private static DagEffect Replace(DagEffect effect, ImageReference old, ImageReference replacement)
    {
        switch (effect)
        {
            case DagContainer nested:
                EffectContainer container = Replace(nested.Container, old, replacement);
                return ReferenceEquals(container, nested.Container) ? effect : nested with { Container = container };
            case DagBlend blend:
                EffectContainer blended = Replace(blend.Container, old, replacement);
                return ReferenceEquals(blended, blend.Container) ? effect : blend with { Container = blended };
            case DagFill child:
                Fill fill = Replace(child.Fill, old, replacement);
                return ReferenceEquals(fill, child.Fill) ? effect : child with { Fill = fill };
            case DagListEffect { Effect: { FillOverlay: { } overlay } list } child:
                Fill overlaid = Replace(overlay.Fill, old, replacement);
                return ReferenceEquals(overlaid, overlay.Fill) ? effect : child with { Effect = list with { FillOverlay = overlay with { Fill = overlaid } } };
            case DagImageEffect child:
                ImageEffect image = Replace(child.Effect, old, replacement);
                return ReferenceEquals(image, child.Effect) ? effect : child with { Effect = image };
            default:
                return effect;
        }
    }

    // The graph keeps its text: the identifiers in it lead to the other image from then on.
    private static EffectDag Replace(EffectDag dag, ImageReference old, ImageReference replacement)
    {
        ImmutableArray<EffectDagRelationship> relationships = dag.Source.Relationships;
        for (int i = 0; i < relationships.Length; i++)
        {
            if (relationships[i].Image == old)
            {
                relationships = relationships.SetItem(i, relationships[i] with { Image = replacement });
            }
        }

        return relationships == dag.Source.Relationships
            ? dag
            : new EffectDag(Replace(dag.Root, old, replacement), dag.Source with { Relationships = relationships }, dag.IsComplete);
    }

    /// <summary>Replaces an image in the fill and the effects of a background.</summary>
    /// <param name="properties">The background properties.</param>
    /// <param name="old">A handle of the image to replace.</param>
    /// <param name="replacement">The handle to use instead.</param>
    /// <returns>The new properties; equal to <paramref name="properties"/> when they do not refer to the image.</returns>
    internal static BackgroundProperties Replace(BackgroundProperties properties, ImageReference old, ImageReference replacement)
    {
        return properties with { Fill = Replace(properties.Fill, old, replacement), Effects = Replace(properties.Effects, old, replacement) };
    }

    /// <summary>Replaces an image in the fill overlay of an effect list or in an effect graph.</summary>
    /// <param name="effects">The effects, or <see langword="null"/>.</param>
    /// <param name="old">A handle of the image to replace.</param>
    /// <param name="replacement">The handle to use instead.</param>
    /// <returns>The new effects; equal to <paramref name="effects"/> when they do not refer to the image.</returns>
    internal static EffectProperties? Replace(EffectProperties? effects, ImageReference old, ImageReference replacement)
    {
        return effects switch
        {
            EffectList { FillOverlay: { } overlay } list => list with { FillOverlay = overlay with { Fill = Replace(overlay.Fill, old, replacement) } },
            EffectDag dag => Replace(dag, old, replacement),
            _ => effects,
        };
    }
}
