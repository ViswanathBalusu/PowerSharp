// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using PowerSharp.Packaging.Opc;
using PowerSharp.Pictures;
using PowerSharp.Primitives;

namespace PowerSharp.Formatting;

/// <summary>
/// The effect graph of a shape, group, text run, table cell or background (<c>a:effectDag</c>, FR-FMT-129, SR-FMT-070): a tree of containers, effects and
/// references, which a file may have in place of an <see cref="EffectList"/>. PowerSharp reads, reports and preserves the graph and renders it
/// approximately; it does not edit it (spec 10 section 3.4 invariant 5). A property that holds one keeps it, gets an <see cref="EffectList"/> in its place, or
/// is set to <see langword="null"/>.
/// </summary>
/// <remarks>
/// <para>
/// Only a reader creates an <see cref="EffectDag"/>, and <see cref="Root"/> cannot be replaced in a copy. The record holds the element as the file wrote it, which
/// a writer gives back unchanged, with the image relationships of the part that is written, so what <see cref="Root"/> does not show (an unknown attribute,
/// an extension) is not lost.
/// </para>
/// <para>
/// Two graphs are equal when their trees are equal. When <see cref="IsComplete"/> is <see langword="false"/> the tree does not tell everything, and the text of
/// the elements, with the images and links that it names, decides as well.
/// </para>
/// </remarks>
public sealed record EffectDag : EffectProperties
{
    // Creates the graph that a reader read.
    internal EffectDag(EffectContainer root, EffectDagSource source, bool isComplete)
    {
        Root = root;
        Source = source;
        IsComplete = isComplete;
    }

    /// <summary>Gets the root container: the type, the name and the children of <c>a:effectDag</c> in document order.</summary>
    /// <remarks>Part of the mapping of <c>a:effectDag</c> (ECMA-376 Part 1).</remarks>
    public EffectContainer Root { get; }

    /// <summary>
    /// Gets a value that tells whether <see cref="Root"/> holds every child of every container. It is <see langword="false"/> when a container has an element that is not
    /// in the <c>EG_Effect</c> group, which the tree leaves out, and when the graph is nested deeper than 32 containers or has more than 10,000 elements: <see cref="Root"/>
    /// then has no children. The file content is preserved in either case.
    /// </summary>
    /// <remarks>Part of the mapping of <c>a:effectDag</c> (ECMA-376 Part 1).</remarks>
    public bool IsComplete { get; }

    // The element as the file wrote it, which the writer gives back.
    internal EffectDagSource Source { get; }

    /// <summary>Tells whether another effect graph has an equal tree, and the same text with the same images and links when a tree is not complete.</summary>
    /// <param name="other">The graph to compare with.</param>
    /// <returns><see langword="true"/> when the graphs are equal.</returns>
    /// <remarks>Part of the mapping of <c>a:effectDag</c> (ECMA-376 Part 1).</remarks>
    public bool Equals(EffectDag? other)
    {
        return other is not null
            && IsComplete == other.IsComplete
            && Root.Equals(other.Root)
            && (IsComplete
                || (string.Equals(Source.Xml, other.Source.Xml, StringComparison.Ordinal) && Source.Relationships.AsSpan().SequenceEqual(other.Source.Relationships.AsSpan())));
    }

    /// <summary>Gets a hash code over the tree.</summary>
    /// <returns>The hash code.</returns>
    /// <remarks>Part of the mapping of <c>a:effectDag</c> (ECMA-376 Part 1).</remarks>
    public override int GetHashCode()
    {
        return HashCode.Combine(Root, IsComplete);
    }
}

/// <summary>An <c>a:effectDag</c> or <c>a:cont</c> element as a file wrote it, with what the relationship identifiers inside it led to.</summary>
/// <param name="Xml">The element as raw XML.</param>
/// <param name="Relationships">The relationships that the element names, each once; the writer creates them in the part that it writes.</param>
/// <remarks>Maps to the effects of DrawingML (<c>a:effectLst</c>, <c>a:effectDag</c>) (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
internal sealed record EffectDagSource(string Xml, ImmutableArray<EffectDagRelationship> Relationships)
{
    /// <summary>Gets a value indicating whether the text has an <c>mc:AlternateContent</c> block with a branch that the tree does not show, which is lost when something else takes the place of the element.</summary>
    /// <remarks>Part of the mapping of the effects of DrawingML (<c>a:effectLst</c>, <c>a:effectDag</c>) (ECMA-376 Part 1).</remarks>
    public bool HasOtherBranches { get; init; }
}

/// <summary>What a relationship identifier inside an <see cref="EffectDagSource"/> led to when it was read: an image, a link, or neither.</summary>
/// <param name="Id">The identifier as written.</param>
/// <param name="Image">The image of an internal relationship, or <see langword="null"/>.</param>
/// <param name="Link">The target of an external relationship, or <see langword="null"/>.</param>
/// <remarks>Maps to the effects of DrawingML (<c>a:effectLst</c>, <c>a:effectDag</c>) (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
internal readonly record struct EffectDagRelationship(string Id, ImageReference? Image, Uri? Link)
{
    /// <summary>Gets the relationship when the part that was read has one that is neither an image nor a linked image (a hyperlink, a missing image part), or <see langword="null"/>.</summary>
    /// <remarks>Part of the mapping of the effects of DrawingML (<c>a:effectLst</c>, <c>a:effectDag</c>) (ECMA-376 Part 1).</remarks>
    public Relationship? Other { get; init; }
}

/// <summary>A container inside an effect container (<c>a:cont</c>, SR-FMT-070).</summary>
/// <param name="Container">The container, with its type, name and children.</param>
/// <remarks>Maps to the effects of DrawingML (<c>a:effectLst</c>, <c>a:effectDag</c>) (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
public sealed record DagContainer(EffectContainer Container) : DagEffect
{
    private readonly EffectContainer _container = EffectArgument.NotNull(Container, nameof(Container));

    /// <summary>Gets the container, with its type, name and children.</summary>
    /// <exception cref="ArgumentNullException">The value assigned in a <see langword="with"/> expression is <see langword="null"/>.</exception>
    /// <remarks>Part of the mapping of the effects of DrawingML (<c>a:effectLst</c>, <c>a:effectDag</c>) (ECMA-376 Part 1).</remarks>
    public EffectContainer Container
    {
        get => _container;
        init => _container = EffectArgument.NotNull(value, nameof(value));
    }

    internal override int ContainerDepth => _container.Depth;
}

/// <summary>A reference to an effect container by its name, or to one of the inputs that the format defines (<c>a:effect</c>, SR-FMT-070).</summary>
/// <param name="Reference">
/// The reference as written (<c>ref</c>): the <see cref="EffectContainer.Name"/> of a container, or <c>fill</c>, <c>line</c>, <c>fillLine</c> or <c>children</c>.
/// <see langword="null"/> when the file leaves the required attribute out.
/// </param>
/// <remarks>Maps to the effects of DrawingML (<c>a:effectLst</c>, <c>a:effectDag</c>) (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
public sealed record DagEffectReference(string? Reference) : DagEffect;

/// <summary>
/// One of the eight effects that an <see cref="EffectList"/> also has, as a child of an effect container (<c>a:blur</c>, <c>a:fillOverlay</c>, <c>a:glow</c>,
/// <c>a:innerShdw</c>, <c>a:outerShdw</c>, <c>a:prstShdw</c>, <c>a:reflection</c>, <c>a:softEdge</c>; FR-FMT-130).
/// </summary>
/// <remarks>Maps to the effects of DrawingML (<c>a:effectLst</c>, <c>a:effectDag</c>) (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
public sealed record DagListEffect : DagEffect
{
    private readonly EffectList _effect;

    /// <summary>Initializes a list effect.</summary>
    /// <param name="effect">The effect: a list that declares exactly one of its eight members.</param>
    /// <exception cref="ArgumentNullException"><paramref name="effect"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="effect"/> declares no member or more than one.</exception>
    /// <remarks>Part of the mapping of the effects of DrawingML (<c>a:effectLst</c>, <c>a:effectDag</c>) (ECMA-376 Part 1).</remarks>
    public DagListEffect(EffectList effect)
    {
        _effect = Check(effect, nameof(effect));
    }

    /// <summary>Gets the effect, as a list that declares exactly one of its eight members.</summary>
    /// <exception cref="ArgumentNullException">The value assigned in an object initializer or <see langword="with"/> expression is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The value assigned declares no member or more than one.</exception>
    /// <remarks>Part of the mapping of the effects of DrawingML (<c>a:effectLst</c>, <c>a:effectDag</c>) (ECMA-376 Part 1).</remarks>
    public EffectList Effect
    {
        get => _effect;
        init => _effect = Check(value, nameof(value));
    }

    internal override int ContainerDepth => _effect.FillOverlay is { } overlay ? DagFill.GetContainerDepth(overlay.Fill) : 0;

    /// <summary>Deconstructs the record into its effect.</summary>
    /// <param name="effect">The effect.</param>
    /// <remarks>Part of the mapping of the effects of DrawingML (<c>a:effectLst</c>, <c>a:effectDag</c>) (ECMA-376 Part 1).</remarks>
    public void Deconstruct(out EffectList effect)
    {
        effect = _effect;
    }

    private static EffectList Check(EffectList effect, string paramName)
    {
        ArgumentNullException.ThrowIfNull(effect, paramName);
        int count = (effect.Blur is null ? 0 : 1) + (effect.FillOverlay is null ? 0 : 1) + (effect.Glow is null ? 0 : 1) + (effect.InnerShadow is null ? 0 : 1)
            + (effect.OuterShadow is null ? 0 : 1) + (effect.PresetShadow is null ? 0 : 1) + (effect.Reflection is null ? 0 : 1) + (effect.SoftEdge is null ? 0 : 1);
        return count == 1 ? effect : throw new ArgumentException("A list effect of a container declares exactly one effect.", paramName);
    }
}

/// <summary>
/// An effect that <c>a:blip</c> also has, as a child of an effect container: the records of <see cref="ImageEffect"/> (SR-FMT-070). <c>a:blur</c> and
/// <c>a:fillOverlay</c>, which an effect list has too, read as <see cref="DagListEffect"/>.
/// </summary>
/// <param name="Effect">The effect.</param>
/// <remarks>Maps to the effects of DrawingML (<c>a:effectLst</c>, <c>a:effectDag</c>) (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
public sealed record DagImageEffect(ImageEffect Effect) : DagEffect
{
    private readonly ImageEffect _effect = EffectArgument.NotNull(Effect, nameof(Effect));

    /// <summary>Gets the effect.</summary>
    /// <exception cref="ArgumentNullException">The value assigned in a <see langword="with"/> expression is <see langword="null"/>.</exception>
    /// <remarks>Part of the mapping of the effects of DrawingML (<c>a:effectLst</c>, <c>a:effectDag</c>) (ECMA-376 Part 1).</remarks>
    public ImageEffect Effect
    {
        get => _effect;
        init => _effect = EffectArgument.NotNull(value, nameof(value));
    }

    internal override int ContainerDepth => _effect switch
    {
        AlphaModulateEffect modulate => modulate.Container.Depth,
        FillOverlayImageEffect overlay => DagFill.GetContainerDepth(overlay.Fill),
        _ => 0,
    };
}

/// <summary>Grows or shrinks the alpha outline of the input (<c>a:alphaOutset</c>, SR-FMT-070).</summary>
/// <param name="Radius">The distance (<c>rad</c>, <c>ST_Coordinate</c>, default 0); a negative one shrinks the outline.</param>
/// <remarks>Maps to the effects of DrawingML (<c>a:effectLst</c>, <c>a:effectDag</c>) (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
public sealed record DagAlphaOutset(Length Radius = default) : DagEffect;

/// <summary>Blends the result of a container with the input (<c>a:blend</c>, SR-FMT-070).</summary>
/// <param name="Blend">The blend mode (<c>blend</c>, required).</param>
/// <param name="Container">The container (<c>a:cont</c>, required).</param>
/// <remarks>Maps to the effects of DrawingML (<c>a:effectLst</c>, <c>a:effectDag</c>) (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
public sealed record DagBlend(BlendMode Blend, EffectContainer Container) : DagEffect
{
    private readonly EffectContainer _container = EffectArgument.NotNull(Container, nameof(Container));

    /// <summary>Gets the container.</summary>
    /// <exception cref="ArgumentNullException">The value assigned in a <see langword="with"/> expression is <see langword="null"/>.</exception>
    /// <remarks>Part of the mapping of the effects of DrawingML (<c>a:effectLst</c>, <c>a:effectDag</c>) (ECMA-376 Part 1).</remarks>
    public EffectContainer Container
    {
        get => _container;
        init => _container = EffectArgument.NotNull(value, nameof(value));
    }

    internal override int ContainerDepth => _container.Depth;
}

/// <summary>Replaces the colors of the input with a fill (<c>a:fill</c>, SR-FMT-070).</summary>
/// <param name="Fill">The fill: any of the six fill kinds.</param>
/// <remarks>Maps to the effects of DrawingML (<c>a:effectLst</c>, <c>a:effectDag</c>) (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
public sealed record DagFill(Fill Fill) : DagEffect
{
    private readonly Fill _fill = EffectArgument.NotNull(Fill, nameof(Fill));

    /// <summary>Gets the fill.</summary>
    /// <exception cref="ArgumentNullException">The value assigned in a <see langword="with"/> expression is <see langword="null"/>.</exception>
    /// <remarks>Part of the mapping of the effects of DrawingML (<c>a:effectLst</c>, <c>a:effectDag</c>) (ECMA-376 Part 1).</remarks>
    public Fill Fill
    {
        get => _fill;
        init => _fill = EffectArgument.NotNull(value, nameof(value));
    }

    internal override int ContainerDepth => GetContainerDepth(_fill);

    // The deepest container in the image effects of a fill; overlays nest fills, so they are walked with a stack.
    internal static int GetContainerDepth(Fill fill)
    {
        if (fill is not PictureFill { Blip.Effects.Count: > 0 } first)
        {
            return 0;
        }

        int depth = 0;
        var pending = new Stack<PictureFill>();
        pending.Push(first);
        while (pending.TryPop(out PictureFill? picture))
        {
            foreach (ImageEffect effect in picture.Blip.Effects)
            {
                if (effect is AlphaModulateEffect modulate)
                {
                    depth = Math.Max(depth, modulate.Container.Depth);
                }
                else if (effect is FillOverlayImageEffect { Fill: PictureFill inner })
                {
                    pending.Push(inner);
                }
            }
        }

        return depth;
    }
}

/// <summary>Moves the input by a fraction of its size (<c>a:relOff</c>, SR-FMT-070).</summary>
/// <param name="OffsetX">The horizontal offset (<c>tx</c>, <c>ST_Percentage</c>, default 0).</param>
/// <param name="OffsetY">The vertical offset (<c>ty</c>, <c>ST_Percentage</c>, default 0).</param>
/// <remarks>Maps to the effects of DrawingML (<c>a:effectLst</c>, <c>a:effectDag</c>) (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
public sealed record DagRelativeOffset(Ratio OffsetX = default, Ratio OffsetY = default) : DagEffect;

/// <summary>Scales, skews and moves the input (<c>a:xfrm</c> as an effect, SR-FMT-070).</summary>
/// <param name="ScaleX">The horizontal scale (<c>sx</c>, <c>ST_Percentage</c>, default 100 percent); a negative one mirrors.</param>
/// <param name="ScaleY">The vertical scale (<c>sy</c>, <c>ST_Percentage</c>, default 100 percent); a negative one mirrors.</param>
/// <param name="SkewX">The horizontal skew (<c>kx</c>, <c>ST_FixedAngle</c>, default 0).</param>
/// <param name="SkewY">The vertical skew (<c>ky</c>, <c>ST_FixedAngle</c>, default 0).</param>
/// <param name="OffsetX">The horizontal offset (<c>tx</c>, <c>ST_Coordinate</c>, default 0).</param>
/// <param name="OffsetY">The vertical offset (<c>ty</c>, <c>ST_Coordinate</c>, default 0).</param>
/// <remarks>Maps to the effects of DrawingML (<c>a:effectLst</c>, <c>a:effectDag</c>) (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
public sealed record DagTransform(
    Ratio ScaleX,
    Ratio ScaleY,
    Angle SkewX = default,
    Angle SkewY = default,
    Length OffsetX = default,
    Length OffsetY = default) : DagEffect
{
    /// <summary>Gets the transform with every attribute at its schema default, which leaves the input as it is.</summary>
    /// <remarks>Part of the mapping of the effects of DrawingML (<c>a:effectLst</c>, <c>a:effectDag</c>) (ECMA-376 Part 1).</remarks>
    public static DagTransform Identity { get; } = new(Ratio.One, Ratio.One);
}
