// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Formatting;

// The seven image effects of a:blip that work on the alpha channel (FR-FMT-150, SR-FMT-080 to SR-FMT-084; the pixel math is
// FR-FMT-151 to FR-FMT-157). Each record keeps the attributes as declared; a reader clamps declared values to the range of the simple
// type before it creates the record, and the defaults below are the schema defaults of ECMA-376 Part 1 section 20.1.8.

/// <summary>
/// The <c>a:alphaBiLevel</c> image effect: sets the alpha of every pixel to 1 where it is at or above <see cref="Threshold"/> and to 0
/// elsewhere (FR-FMT-151).
/// </summary>
/// <param name="Threshold">The alpha threshold (<c>thresh</c>, <c>ST_PositiveFixedPercentage</c>); the attribute is required, so there is no default.</param>
/// <remarks>Maps to the image effects of <c>a:blip</c> (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
public sealed record AlphaBiLevelEffect(Ratio Threshold) : ImageEffect;

/// <summary>The <c>a:alphaCeiling</c> image effect: sets the alpha of every pixel with an alpha above 0 to 1 (FR-FMT-152). It has no attributes.</summary>
/// <remarks>Maps to the image effects of <c>a:blip</c> (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
public sealed record AlphaCeilingEffect : ImageEffect;

/// <summary>The <c>a:alphaFloor</c> image effect: sets the alpha of every pixel with an alpha below 1 to 0 (FR-FMT-153). It has no attributes.</summary>
/// <remarks>Maps to the image effects of <c>a:blip</c> (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
public sealed record AlphaFloorEffect : ImageEffect;

/// <summary>
/// The <c>a:alphaInv</c> image effect: replaces the alpha by one minus the alpha and, when it declares a color, replaces the color of
/// every pixel by that color (FR-FMT-154, SR-FMT-082).
/// </summary>
/// <param name="Color">The optional color child, or <see langword="null"/> when the effect declares none (the schema default).</param>
/// <remarks>Maps to the image effects of <c>a:blip</c> (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
public sealed record AlphaInverseEffect(ColorSpec? Color = null) : ImageEffect;

/// <summary>
/// The <c>a:alphaMod</c> image effect: multiplies the alpha by the alpha that its container produces on the same input (FR-FMT-155,
/// SR-FMT-083). The container is the preserved effect tree of <c>a:cont</c>; effects in it other than image effects are approximated when
/// the image is rendered.
/// </summary>
/// <remarks>Maps to the image effects of <c>a:blip</c> (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
public sealed record AlphaModulateEffect : ImageEffect
{
    private readonly EffectContainer _container;

    /// <summary>Initializes an alpha-modulate effect.</summary>
    /// <param name="container">The <c>a:cont</c> container.</param>
    /// <exception cref="ArgumentNullException"><paramref name="container"/> is <see langword="null"/>.</exception>
    /// <remarks>Part of the mapping of the image effects of <c>a:blip</c> (ECMA-376 Part 1).</remarks>
    public AlphaModulateEffect(EffectContainer container)
    {
        ArgumentNullException.ThrowIfNull(container);
        _container = container;
    }

    /// <summary>Gets the <c>a:cont</c> container.</summary>
    /// <exception cref="ArgumentNullException">The value assigned in an object initializer or <see langword="with"/> expression is <see langword="null"/>.</exception>
    /// <remarks>Part of the mapping of the image effects of <c>a:blip</c> (ECMA-376 Part 1).</remarks>
    public EffectContainer Container
    {
        get => _container;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            _container = value;
        }
    }

    /// <summary>Deconstructs the effect into its container.</summary>
    /// <param name="container">The container.</param>
    /// <remarks>Part of the mapping of the image effects of <c>a:blip</c> (ECMA-376 Part 1).</remarks>
    public void Deconstruct(out EffectContainer container)
    {
        container = _container;
    }
}

/// <summary>
/// The <c>a:alphaModFix</c> image effect: multiplies the alpha of every pixel by <see cref="Amount"/> and clamps it to 1 (FR-FMT-156,
/// SR-FMT-084). The declared amount may exceed 100 percent.
/// </summary>
/// <remarks>Maps to the image effects of <c>a:blip</c> (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
public sealed record AlphaModulateFixedEffect : ImageEffect
{
    /// <summary>Initializes an alpha-modulate-fixed effect with the schema default amount of 100 percent (100,000 units).</summary>
    /// <remarks>Part of the mapping of the image effects of <c>a:blip</c> (ECMA-376 Part 1).</remarks>
    public AlphaModulateFixedEffect()
        : this(Ratio.One)
    {
    }

    /// <summary>Initializes an alpha-modulate-fixed effect.</summary>
    /// <param name="amount">The factor (<c>amt</c>, <c>ST_PositivePercentage</c>), where 100,000 leaves the alpha unchanged.</param>
    /// <remarks>Part of the mapping of the image effects of <c>a:blip</c> (ECMA-376 Part 1).</remarks>
    public AlphaModulateFixedEffect(Ratio amount)
    {
        Amount = amount;
    }

    /// <summary>Gets the factor the alpha is multiplied by (<c>amt</c>); 100 percent when the attribute is absent.</summary>
    /// <remarks>Part of the mapping of the image effects of <c>a:blip</c> (ECMA-376 Part 1).</remarks>
    public Ratio Amount { get; init; }

    /// <summary>Deconstructs the effect into its amount.</summary>
    /// <param name="amount">The factor.</param>
    /// <remarks>Part of the mapping of the image effects of <c>a:blip</c> (ECMA-376 Part 1).</remarks>
    public void Deconstruct(out Ratio amount)
    {
        amount = Amount;
    }
}

/// <summary>The <c>a:alphaRepl</c> image effect: sets the alpha of every pixel to <see cref="Alpha"/> (FR-FMT-157, SR-FMT-084).</summary>
/// <param name="Alpha">The new alpha (<c>a</c>, <c>ST_PositiveFixedPercentage</c>); the attribute is required, so there is no default.</param>
/// <remarks>Maps to the image effects of <c>a:blip</c> (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
public sealed record AlphaReplaceEffect(Ratio Alpha) : ImageEffect;
