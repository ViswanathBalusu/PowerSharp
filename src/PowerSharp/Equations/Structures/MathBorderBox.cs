// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;

namespace PowerSharp.Equations;

/// <summary>
/// A border drawn around a base, with optional strike lines (<c>m:borderBox</c>, <c>CT_BorderBox</c> of ECMA-376-1 section 22.1.2;
/// spec 19 section 3.3, FR-MTH-022, SR-MTH-022).
/// </summary>
/// <remarks>
/// <para>
/// The structure has the argument <see cref="Base"/>. Each of the four hide flags and the four strike flags is declared or
/// <see langword="null"/>; every flag is off when it is not declared, which the <c>Effective</c> properties report.
/// </para>
/// </remarks>
public sealed class MathBorderBox : MathNode
{
    private bool? _hideTop;
    private bool? _hideBottom;
    private bool? _hideLeft;
    private bool? _hideRight;
    private bool? _strikeHorizontal;
    private bool? _strikeVertical;
    private bool? _strikeBottomLeftToTopRight;
    private bool? _strikeTopLeftToBottomRight;

    /// <summary>Initializes a detached border box with an empty base that declares no property.</summary>
    public MathBorderBox()
    {
        Base = CreateArgument();
    }

    /// <summary>Gets or sets the declared flag that hides the top edge (<c>m:borderBoxPr/m:hideTop</c>).</summary>
    public bool? HideTop
    {
        get => _hideTop;
        set => ModelProperty.Set(this, ref _hideTop, value);
    }

    /// <summary>Gets or sets the declared flag that hides the bottom edge (<c>m:hideBot</c>).</summary>
    public bool? HideBottom
    {
        get => _hideBottom;
        set => ModelProperty.Set(this, ref _hideBottom, value);
    }

    /// <summary>Gets or sets the declared flag that hides the left edge (<c>m:hideLeft</c>).</summary>
    public bool? HideLeft
    {
        get => _hideLeft;
        set => ModelProperty.Set(this, ref _hideLeft, value);
    }

    /// <summary>Gets or sets the declared flag that hides the right edge (<c>m:hideRight</c>).</summary>
    public bool? HideRight
    {
        get => _hideRight;
        set => ModelProperty.Set(this, ref _hideRight, value);
    }

    /// <summary>Gets or sets the declared flag that strikes the base with a horizontal line (<c>m:strikeH</c>).</summary>
    public bool? StrikeHorizontal
    {
        get => _strikeHorizontal;
        set => ModelProperty.Set(this, ref _strikeHorizontal, value);
    }

    /// <summary>Gets or sets the declared flag that strikes the base with a vertical line (<c>m:strikeV</c>).</summary>
    public bool? StrikeVertical
    {
        get => _strikeVertical;
        set => ModelProperty.Set(this, ref _strikeVertical, value);
    }

    /// <summary>Gets or sets the declared flag that strikes the base with a diagonal from the bottom left to the top right (<c>m:strikeBLTR</c>).</summary>
    public bool? StrikeBottomLeftToTopRight
    {
        get => _strikeBottomLeftToTopRight;
        set => ModelProperty.Set(this, ref _strikeBottomLeftToTopRight, value);
    }

    /// <summary>Gets or sets the declared flag that strikes the base with a diagonal from the top left to the bottom right (<c>m:strikeTLBR</c>).</summary>
    public bool? StrikeTopLeftToBottomRight
    {
        get => _strikeTopLeftToBottomRight;
        set => ModelProperty.Set(this, ref _strikeTopLeftToBottomRight, value);
    }

    /// <summary>Gets <see cref="HideTop"/> when declared, otherwise the default <see langword="false"/>.</summary>
    public bool EffectiveHideTop => _hideTop ?? false;

    /// <summary>Gets <see cref="HideBottom"/> when declared, otherwise the default <see langword="false"/>.</summary>
    public bool EffectiveHideBottom => _hideBottom ?? false;

    /// <summary>Gets <see cref="HideLeft"/> when declared, otherwise the default <see langword="false"/>.</summary>
    public bool EffectiveHideLeft => _hideLeft ?? false;

    /// <summary>Gets <see cref="HideRight"/> when declared, otherwise the default <see langword="false"/>.</summary>
    public bool EffectiveHideRight => _hideRight ?? false;

    /// <summary>Gets <see cref="StrikeHorizontal"/> when declared, otherwise the default <see langword="false"/>.</summary>
    public bool EffectiveStrikeHorizontal => _strikeHorizontal ?? false;

    /// <summary>Gets <see cref="StrikeVertical"/> when declared, otherwise the default <see langword="false"/>.</summary>
    public bool EffectiveStrikeVertical => _strikeVertical ?? false;

    /// <summary>Gets <see cref="StrikeBottomLeftToTopRight"/> when declared, otherwise the default <see langword="false"/>.</summary>
    public bool EffectiveStrikeBottomLeftToTopRight => _strikeBottomLeftToTopRight ?? false;

    /// <summary>Gets <see cref="StrikeTopLeftToBottomRight"/> when declared, otherwise the default <see langword="false"/>.</summary>
    public bool EffectiveStrikeTopLeftToBottomRight => _strikeTopLeftToBottomRight ?? false;

    /// <summary>Gets the argument that carries the border (<c>m:e</c>).</summary>
    public MathArgument Base { get; }

    /// <inheritdoc/>
    internal override void CollectArguments(List<MathArgument> arguments)
    {
        arguments.Add(Base);
    }

    /// <summary>Creates a detached deep copy: the declared values, the base, the control properties and the preserved content (FR-MTH-009).</summary>
    /// <returns>The copy, which has no owner.</returns>
    public override MathBorderBox Clone()
    {
        var copy = new MathBorderBox
        {
            _hideTop = _hideTop,
            _hideBottom = _hideBottom,
            _hideLeft = _hideLeft,
            _hideRight = _hideRight,
            _strikeHorizontal = _strikeHorizontal,
            _strikeVertical = _strikeVertical,
            _strikeBottomLeftToTopRight = _strikeBottomLeftToTopRight,
            _strikeTopLeftToBottomRight = _strikeTopLeftToBottomRight,
        };
        copy.Base.CopyFrom(Base);
        CopyCommonTo(copy);
        return copy;
    }
}
