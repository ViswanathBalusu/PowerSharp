// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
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
        // The closure of the walk is made after this check, so that a fill that is not a picture allocates nothing.
        if (fill is PictureFill)
        {
            CollectPicture(fill, node, kind, uses);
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
            CollectDag(dag, node, kind, uses);
        }
    }

    /// <summary>
    /// Calls <paramref name="visit"/> for the blip of a picture fill and then for the blips that its image effects hold, depth first in the order of the effects. It is the one
    /// walk over the places where a fill holds another fill (a fill overlay, an alpha-modulate container), shared by <c>Collect</c> and by the reader of the external links of
    /// blips (<c>ModelExternalResourceSources</c>), so that the two cannot disagree about where a picture can be.
    /// </summary>
    /// <param name="fill">The fill, or <see langword="null"/>; a fill that is not a picture fill has no blip.</param>
    /// <param name="visit">The function that receives each blip.</param>
    internal static void VisitBlips(Fill? fill, Action<Blip> visit)
    {
        if (fill is not PictureFill { Blip: { } blip })
        {
            return;
        }

        visit(blip);
        foreach (ImageEffect effect in blip.Effects)
        {
            if (effect is FillOverlayImageEffect overlay)
            {
                VisitBlips(overlay.Fill, visit);
            }
            else if (effect is AlphaModulateEffect modulate)
            {
                VisitBlips(modulate.Container, visit);
            }
        }
    }

    /// <summary>
    /// Calls <paramref name="visit"/> for the blips that the fill overlay of an effect list or the tree of an effect graph holds, and then, for a graph, calls
    /// <paramref name="visitRelationship"/> for each relationship that the text of the graph names (the text of a graph is written back, so a relationship that no blip of the tree
    /// names is still in use).
    /// </summary>
    /// <param name="effects">The effects, or <see langword="null"/>.</param>
    /// <param name="visit">The function that receives each blip.</param>
    /// <param name="visitRelationship">The function that receives each relationship of the text of a graph, or <see langword="null"/> for none.</param>
    internal static void VisitBlips(EffectProperties? effects, Action<Blip> visit, Action<EffectDagRelationship>? visitRelationship = null)
    {
        if (effects is EffectList { FillOverlay: { } overlay })
        {
            VisitBlips(overlay.Fill, visit);
        }
        else if (effects is EffectDag dag)
        {
            VisitBlips(dag.Root, visit);
            if (visitRelationship is not null)
            {
                foreach (EffectDagRelationship relationship in dag.Source.Relationships)
                {
                    visitRelationship(relationship);
                }
            }
        }
    }

    private static void CollectPicture(Fill fill, ModelNode node, ImageUsageKind kind, List<(ImageReference Reference, ImageUsage Usage)> uses)
    {
        VisitBlips(fill, blip => AddHandles(blip, node, kind, uses));
    }

    private static void CollectDag(EffectDag dag, ModelNode node, ImageUsageKind kind, List<(ImageReference Reference, ImageUsage Usage)> uses)
    {
        int first = uses.Count;
        VisitBlips(dag.Root, blip => AddHandles(blip, node, kind, uses));

        // The text of the graph is written back, so an image that only the text names (the tree is not complete) is in use too.
        foreach (EffectDagRelationship relationship in dag.Source.Relationships)
        {
            if (relationship.Image is { IsDefault: false } image && uses.FindIndex(first, use => use.Reference == image) < 0)
            {
                uses.Add((image, new ImageUsage(node, kind, ImageUsageRole.Image)));
            }
        }
    }

    private static void AddHandles(Blip blip, ModelNode node, ImageUsageKind kind, List<(ImageReference Reference, ImageUsage Usage)> uses)
    {
        Add(blip.Image, ImageUsageRole.Image);
        Add(blip.SvgImage, ImageUsageRole.Svg);
        Add(blip.ImageLayer?.Original, ImageUsageRole.LayerOriginal);

        void Add(ImageReference? image, ImageUsageRole role)
        {
            if (image is { IsDefault: false } reference)
            {
                uses.Add((reference, new ImageUsage(node, kind, role)));
            }
        }
    }

    private static void VisitBlips(EffectContainer container, Action<Blip> visit)
    {
        foreach (DagEffect child in container.Children)
        {
            switch (child)
            {
                case DagContainer nested:
                    VisitBlips(nested.Container, visit);
                    break;
                case DagBlend blend:
                    VisitBlips(blend.Container, visit);
                    break;
                case DagFill fill:
                    VisitBlips(fill.Fill, visit);
                    break;
                case DagListEffect list:
                    VisitBlips(list.Effect, visit);
                    break;
                case DagImageEffect { Effect: AlphaModulateEffect modulate }:
                    VisitBlips(modulate.Container, visit);
                    break;
                case DagImageEffect { Effect: FillOverlayImageEffect overlay }:
                    VisitBlips(overlay.Fill, visit);
                    break;
                default:
                    break;
            }
        }
    }

    /// <summary>Gives a fill the images of another presentation.</summary>
    /// <param name="fill">The fill.</param>
    /// <param name="map">Gives the image for each image, or <see langword="null"/> when it has none.</param>
    /// <returns>The fill, <paramref name="fill"/> itself when no image changes, or <see langword="null"/> when an image has no counterpart.</returns>
    internal static Fill? Map(Fill fill, Func<ImageReference, ImageReference?> map)
    {
        if (fill is not PictureFill)
        {
            return fill;
        }

        var handles = new HashSet<ImageReference>();
        VisitBlips(fill, blip => AddTo(handles, blip));
        foreach (ImageReference handle in handles)
        {
            if (map(handle) is not { } image)
            {
                return null;
            }

            fill = Replace(fill, handle, image);
        }

        return fill;
    }

    /// <summary>Gives effects the images of another presentation.</summary>
    /// <param name="effects">The effects.</param>
    /// <param name="map">Gives the image for each image, or <see langword="null"/> when it has none.</param>
    /// <returns>The effects, <paramref name="effects"/> itself when no image changes, or <see langword="null"/> when an image has no counterpart.</returns>
    internal static EffectProperties? Map(EffectProperties effects, Func<ImageReference, ImageReference?> map)
    {
        if (effects is EffectList { FillOverlay: null })
        {
            return effects;
        }

        var handles = new HashSet<ImageReference>();
        VisitBlips(effects, blip => AddTo(handles, blip), relationship =>
        {
            if (relationship.Image is { IsDefault: false } image)
            {
                handles.Add(image);
            }
        });
        EffectProperties? result = effects;
        foreach (ImageReference handle in handles)
        {
            if (map(handle) is not { } image)
            {
                return null;
            }

            result = Replace(result, handle, image);
        }

        return result;
    }

    private static void AddTo(HashSet<ImageReference> handles, Blip blip)
    {
        foreach (ImageReference? handle in new[] { blip.Image, blip.SvgImage, blip.ImageLayer?.Original })
        {
            if (handle is { IsDefault: false } image)
            {
                handles.Add(image);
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
