// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;

namespace PowerSharp.Equations;

/// <summary>
/// A phantom: content that takes part in the layout but may be hidden, or may leave out its width, ascent or descent
/// (<c>m:phant</c>, <c>CT_Phant</c> of ECMA-376-1 section 22.1.2; spec 19 section 3.3, FR-MTH-032, SR-MTH-033).
/// </summary>
/// <remarks>
/// <para>
/// The structure has the argument <see cref="Base"/>. Every flag is declared or <see langword="null"/>; the <c>Effective</c>
/// properties report the defaults: <see cref="Show"/> is on, the other flags are off.
/// </para>
/// </remarks>
public sealed class MathPhantom : MathNode
{
    /// <summary>The value of <see cref="Show"/> of an <c>m:phant</c> without <c>m:show</c>: on (SR-MTH-033).</summary>
    internal const bool DefaultShow = true;

    private bool? _show;
    private bool? _zeroWidth;
    private bool? _zeroAscent;
    private bool? _zeroDescent;
    private bool? _transparent;

    /// <summary>Initializes a detached phantom with an empty base that declares no property.</summary>
    public MathPhantom()
    {
        Base = CreateArgument();
    }

    /// <summary>Gets or sets the declared flag that shows the content (<c>m:phantPr/m:show</c>); off makes the content invisible but keeps its space.</summary>
    public bool? Show
    {
        get => _show;
        set => ModelProperty.Set(this, ref _show, value);
    }

    /// <summary>Gets or sets the declared flag that gives the content no width (<c>m:zeroWid</c>).</summary>
    public bool? ZeroWidth
    {
        get => _zeroWidth;
        set => ModelProperty.Set(this, ref _zeroWidth, value);
    }

    /// <summary>Gets or sets the declared flag that gives the content no ascent (<c>m:zeroAsc</c>).</summary>
    public bool? ZeroAscent
    {
        get => _zeroAscent;
        set => ModelProperty.Set(this, ref _zeroAscent, value);
    }

    /// <summary>Gets or sets the declared flag that gives the content no descent (<c>m:zeroDesc</c>).</summary>
    public bool? ZeroDescent
    {
        get => _zeroDescent;
        set => ModelProperty.Set(this, ref _zeroDescent, value);
    }

    /// <summary>Gets or sets the declared flag that draws the content transparently (<c>m:transp</c>).</summary>
    public bool? Transparent
    {
        get => _transparent;
        set => ModelProperty.Set(this, ref _transparent, value);
    }

    /// <summary>Gets <see cref="Show"/> when declared, otherwise the default <see langword="true"/>.</summary>
    public bool EffectiveShow => _show ?? DefaultShow;

    /// <summary>Gets <see cref="ZeroWidth"/> when declared, otherwise the default <see langword="false"/>.</summary>
    public bool EffectiveZeroWidth => _zeroWidth ?? false;

    /// <summary>Gets <see cref="ZeroAscent"/> when declared, otherwise the default <see langword="false"/>.</summary>
    public bool EffectiveZeroAscent => _zeroAscent ?? false;

    /// <summary>Gets <see cref="ZeroDescent"/> when declared, otherwise the default <see langword="false"/>.</summary>
    public bool EffectiveZeroDescent => _zeroDescent ?? false;

    /// <summary>Gets <see cref="Transparent"/> when declared, otherwise the default <see langword="false"/>.</summary>
    public bool EffectiveTransparent => _transparent ?? false;

    /// <summary>Gets the argument that is laid out as a phantom (<c>m:e</c>).</summary>
    public MathArgument Base { get; }

    /// <inheritdoc/>
    internal override void CollectArguments(List<MathArgument> arguments)
    {
        arguments.Add(Base);
    }

    /// <summary>Creates a detached deep copy: the declared values, the base, the control properties and the preserved content (FR-MTH-009).</summary>
    /// <returns>The copy, which has no owner.</returns>
    public override MathPhantom Clone()
    {
        var copy = new MathPhantom
        {
            _show = _show,
            _zeroWidth = _zeroWidth,
            _zeroAscent = _zeroAscent,
            _zeroDescent = _zeroDescent,
            _transparent = _transparent,
        };
        copy.Base.CopyFrom(Base);
        CopyCommonTo(copy);
        return copy;
    }
}
