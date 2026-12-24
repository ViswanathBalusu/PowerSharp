// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formats.Conversion;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Ppt.Writer.Losses;

/// <summary>The shape effects that PPT cannot hold exactly (spec 22 FR-PPT-354). The outer shadow of an offset shadow is not among them: PPT holds it.</summary>
internal enum PptShapeEffect
{
    /// <summary>A glow (<c>a:glow</c>).</summary>
    Glow = 0,

    /// <summary>A soft edge (<c>a:softEdge</c>).</summary>
    SoftEdge = 1,

    /// <summary>A reflection (<c>a:reflection</c>).</summary>
    Reflection = 2,

    /// <summary>An inner shadow (<c>a:innerShdw</c>).</summary>
    InnerShadow = 3,

    /// <summary>A preset shadow (<c>a:prstShdw</c>).</summary>
    PresetShadow = 4,

    /// <summary>An outer shadow with skew or scale, which gives a perspective shadow.</summary>
    PerspectiveShadow = 5,

    /// <summary>A 3-D bevel, top or bottom (<c>a:bevelT</c>, <c>a:bevelB</c>).</summary>
    Bevel = 6,

    /// <summary>A 3-D surface material (<c>prstMaterial</c>).</summary>
    Material = 7,

    /// <summary>3-D lighting (<c>a:lightRig</c>).</summary>
    Lighting = 8,

    /// <summary>An artistic effect of a picture (<c>a:artisticXxx</c>).</summary>
    ArtisticEffect = 9,

    /// <summary>A blur (<c>a:blur</c>), a fill overlay (<c>a:fillOverlay</c>) or an effect graph (<c>a:effectDag</c>).</summary>
    Other = 10,

    /// <summary>A recoloring of a picture that no picture property of the format has, such as a duotone.</summary>
    Recoloring = 11,
}

/// <summary>
/// Where the effect loss rules read the effects of a shape from. The shape model does not hold effects, 3-D settings or picture effects yet
/// (spec 10 sections 5 to 7, T10.03.01); the model owners implement this interface when they land, and <see cref="None"/> says that no shape has any.
/// </summary>
internal interface IPptEffectSource
{
    /// <summary>Gets the effects of a shape that PPT cannot hold exactly, one entry for each effect or setting the shape declares.</summary>
    /// <param name="shape">The shape.</param>
    /// <returns>The effects; empty when the shape has none.</returns>
    IReadOnlyList<PptShapeEffect> GetEffects(Shape shape);

    /// <summary>The source of a model that holds no shape effect.</summary>
    internal static IPptEffectSource None { get; } = new NoEffects();

    private sealed class NoEffects : IPptEffectSource
    {
        public IReadOnlyList<PptShapeEffect> GetEffects(Shape shape)
        {
            return [];
        }
    }
}

/// <summary>
/// The loss rule of shape effects (spec 22 section 4.16, FR-PPT-354): every effect that PPT has no exact record for is planned as
/// <c>PS2241</c>, with a feature key per effect. Glow, soft edge, reflection, inner shadow, 3-D bevel, material, lighting and artistic effects have no
/// binary equivalent and are dropped; preset and perspective shadows are approximated by the offset shadow that PPT holds.
/// </summary>
/// <remarks>
/// The feature keys are <c>effect.glow</c>, <c>effect.softEdge</c>, <c>effect.reflection</c>, <c>effect.innerShadow</c>, <c>shadow.preset</c>,
/// <c>shadow.perspective</c>, <c>effect.bevel</c>, <c>effect.material</c>, <c>effect.lighting</c> and <c>effect.artistic</c>. The rule reports one loss
/// per feature and shape and counts in <see cref="ConversionLoss.Occurrences"/> the entries the source lists.
/// </remarks>
internal sealed class EffectLossRules : IPptLossRule
{
    private const string Code = "PS2241";

    private static readonly Feature[] s_features =
    [
        new(ConversionLossKind.Dropped, LossSeverity.Major, "effect.glow", "omitted"),
        new(ConversionLossKind.Dropped, LossSeverity.Major, "effect.softEdge", "omitted"),
        new(ConversionLossKind.Dropped, LossSeverity.Major, "effect.reflection", "omitted"),
        new(ConversionLossKind.Dropped, LossSeverity.Major, "effect.innerShadow", "omitted"),
        new(ConversionLossKind.Approximated, LossSeverity.Minor, "shadow.preset", "written as an offset shadow"),
        new(ConversionLossKind.Approximated, LossSeverity.Minor, "shadow.perspective", "written as an offset shadow"),
        new(ConversionLossKind.Dropped, LossSeverity.Major, "effect.bevel", "omitted"),
        new(ConversionLossKind.Dropped, LossSeverity.Minor, "effect.material", "omitted"),
        new(ConversionLossKind.Dropped, LossSeverity.Minor, "effect.lighting", "omitted"),
        new(ConversionLossKind.Dropped, LossSeverity.Major, "effect.artistic", "omitted"),
        new(ConversionLossKind.Dropped, LossSeverity.Major, "effect.other", "omitted"),
        new(ConversionLossKind.Dropped, LossSeverity.Major, "picture.recoloring", "omitted"),
    ];

    private readonly IPptEffectSource _source;

    /// <summary>Initializes the rule for a model that holds no shape effect.</summary>
    internal EffectLossRules()
        : this(IPptEffectSource.None)
    {
    }

    /// <summary>Initializes the rule with the source of the shape effects.</summary>
    /// <param name="source">The source.</param>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is <see langword="null"/>.</exception>
    internal EffectLossRules(IPptEffectSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        _source = source;
    }

    /// <inheritdoc/>
    public void Plan(object element, PptLossRecorder recorder)
    {
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(recorder);
        if (element is not Shape shape)
        {
            return;
        }

        IReadOnlyList<PptShapeEffect> effects = _source.GetEffects(shape);
        if (effects.Count == 0)
        {
            return;
        }

        Span<int> counts = stackalloc int[s_features.Length];
        foreach (PptShapeEffect effect in effects)
        {
            if ((uint)effect < (uint)s_features.Length)
            {
                counts[(int)effect]++;
            }
        }

        for (int i = 0; i < counts.Length; i++)
        {
            if (counts[i] > 0)
            {
                Feature feature = s_features[i];
                recorder.Report(Code, feature.Kind, feature.Severity, feature.Key, feature.Action, counts[i]);
            }
        }
    }

    private readonly record struct Feature(ConversionLossKind Kind, LossSeverity Severity, string Key, string Action);
}
