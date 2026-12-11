// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Equations;

/// <summary>
/// An n-ary operator, such as a sum, a product or an integral, with limits and a body (<c>m:nary</c>, <c>CT_Nary</c> of ECMA-376-1
/// section 22.1.2; spec 19 section 3.3, FR-MTH-031, SR-MTH-032).
/// </summary>
/// <remarks>
/// <para>
/// The structure has the arguments <see cref="Subscript"/>, <see cref="Superscript"/> and <see cref="Base"/>. Every property is
/// declared or <see langword="null"/>; the <c>Effective</c> properties report the defaults. The default operator is the integral
/// U+222B. The default limit location depends on the effective operator (spec 19 section 6.1): <see cref="MathLimitLocation.SubSuperscript"/>
/// for the integral operators U+222B to U+2233 and U+2A0B to U+2A1C, <see cref="MathLimitLocation.UnderOver"/> for every other one,
/// also for an operator that is declared empty.
/// </para>
/// </remarks>
public sealed class MathNary : MathNode
{
    /// <summary>The operator of an <c>m:nary</c> without <c>m:chr</c>: INTEGRAL, U+222B (SR-MTH-032).</summary>
    internal const string DefaultOperator = "\u222B";

    private MathEnumSlot<MathLimitLocation>? _limitLocation;
    private string? _operator;
    private bool? _grow;
    private bool? _hideSubscript;
    private bool? _hideSuperscript;

    /// <summary>Initializes a detached n-ary operator with empty arguments that declares no property.</summary>
    public MathNary()
    {
        Subscript = CreateArgument();
        Superscript = CreateArgument();
        Base = CreateArgument();
    }

    /// <summary>
    /// Gets or sets the declared operator character (<c>m:naryPr/m:chr</c>): one Unicode code point; the empty string declares an
    /// operator without a glyph. <see langword="null"/> declares nothing.
    /// </summary>
    /// <exception cref="ArgumentException">The value has more than one code point or is not valid XML 1.0 text; nothing changes.</exception>
    public string? Operator
    {
        get => _operator;
        set
        {
            MathProperties.ThrowIfInvalidCharacter(value, nameof(value));
            _ = ModelProperty.Set(this, ref _operator, value);
        }
    }

    /// <summary>
    /// Gets or sets the declared place of the limits (<c>m:limLoc</c>), or <see langword="null"/>, which leaves it to the operator
    /// (<see cref="EffectiveLimitLocation"/>). A value that a file holds and the schema does not define reads as
    /// <see cref="MathLimitLocation.Unknown"/> and is written back as it was read.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a member of <see cref="MathLimitLocation"/>; nothing changes.</exception>
    /// <exception cref="ArgumentException">The value is <see cref="MathLimitLocation.Unknown"/> and the property holds no unknown token; nothing changes.</exception>
    public MathLimitLocation? LimitLocation
    {
        get => _limitLocation?.Value;
        set => MathProperties.SetEnum(this, MathTokens.LimitLocations, ref _limitLocation, value, nameof(value));
    }

    /// <summary>Gets or sets the declared flag that makes the operator grow with its body (<c>m:grow</c>).</summary>
    public bool? Grow
    {
        get => _grow;
        set => ModelProperty.Set(this, ref _grow, value);
    }

    /// <summary>Gets or sets the declared flag that hides the lower limit (<c>m:subHide</c>).</summary>
    public bool? HideSubscript
    {
        get => _hideSubscript;
        set => ModelProperty.Set(this, ref _hideSubscript, value);
    }

    /// <summary>Gets or sets the declared flag that hides the upper limit (<c>m:supHide</c>).</summary>
    public bool? HideSuperscript
    {
        get => _hideSuperscript;
        set => ModelProperty.Set(this, ref _hideSuperscript, value);
    }

    /// <summary>Gets <see cref="Operator"/> when declared (the empty string means no glyph), otherwise the default U+222B.</summary>
    public string EffectiveOperator => _operator ?? DefaultOperator;

    /// <summary>
    /// Gets <see cref="LimitLocation"/> when declared with a schema member, otherwise the location that the effective operator
    /// takes: <see cref="MathLimitLocation.SubSuperscript"/> for an integral operator, <see cref="MathLimitLocation.UnderOver"/> for
    /// every other one.
    /// </summary>
    public MathLimitLocation EffectiveLimitLocation => MathProperties.Resolve(MathTokens.LimitLocations, _limitLocation, DefaultLimitLocation(EffectiveOperator));

    /// <summary>Gets <see cref="Grow"/> when declared, otherwise the default <see langword="false"/>.</summary>
    public bool EffectiveGrow => _grow ?? false;

    /// <summary>Gets <see cref="HideSubscript"/> when declared, otherwise the default <see langword="false"/>.</summary>
    public bool EffectiveHideSubscript => _hideSubscript ?? false;

    /// <summary>Gets <see cref="HideSuperscript"/> when declared, otherwise the default <see langword="false"/>.</summary>
    public bool EffectiveHideSuperscript => _hideSuperscript ?? false;

    /// <summary>Gets the lower limit (<c>m:sub</c>).</summary>
    public MathArgument Subscript { get; }

    /// <summary>Gets the upper limit (<c>m:sup</c>).</summary>
    public MathArgument Superscript { get; }

    /// <summary>Gets the body the operator applies to (<c>m:e</c>).</summary>
    public MathArgument Base { get; }

    /// <summary>Gets the attribute value of <see cref="LimitLocation"/> for writers: the raw token of an unknown value, or <see langword="null"/> when none is declared.</summary>
    internal string? LimitLocationToken => MathProperties.ToToken(MathTokens.LimitLocations, _limitLocation);

    /// <summary>
    /// Returns the limit location an n-ary operator takes when <c>m:limLoc</c> is absent (spec 19 section 6.1): the limits of an
    /// integral operator (U+222B to U+2233, U+2A0B to U+2A1C) are a subscript and a superscript, those of every other operator,
    /// including none, are under and over.
    /// </summary>
    /// <param name="operatorCharacter">The operator character, or the empty string.</param>
    /// <returns>The default location.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="operatorCharacter"/> is <see langword="null"/>.</exception>
    internal static MathLimitLocation DefaultLimitLocation(string operatorCharacter)
    {
        ArgumentNullException.ThrowIfNull(operatorCharacter);
        if (operatorCharacter.Length != 1)
        {
            return MathLimitLocation.UnderOver;
        }

        char c = operatorCharacter[0];
        bool integral = (c >= '\u222B' && c <= '\u2233') || (c >= '\u2A0B' && c <= '\u2A1C');
        return integral ? MathLimitLocation.SubSuperscript : MathLimitLocation.UnderOver;
    }

    /// <inheritdoc/>
    internal override void CollectArguments(List<MathArgument> arguments)
    {
        arguments.Add(Subscript);
        arguments.Add(Superscript);
        arguments.Add(Base);
    }

    /// <summary>Creates a detached deep copy: the declared values, the three arguments, the control properties and the preserved content (FR-MTH-009).</summary>
    /// <returns>The copy, which has no owner.</returns>
    public override MathNary Clone()
    {
        var copy = new MathNary
        {
            _operator = _operator,
            _limitLocation = _limitLocation,
            _grow = _grow,
            _hideSubscript = _hideSubscript,
            _hideSuperscript = _hideSuperscript,
        };
        copy.Subscript.CopyFrom(Subscript);
        copy.Superscript.CopyFrom(Superscript);
        copy.Base.CopyFrom(Base);
        CopyCommonTo(copy);
        return copy;
    }

    /// <summary>Sets <see cref="LimitLocation"/> from the <c>m:val</c> attribute of a file; a token that the schema does not define is kept as <c>Unknown</c>. For readers.</summary>
    /// <param name="token">The attribute value.</param>
    /// <exception cref="ArgumentNullException"><paramref name="token"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="token"/> is empty or not valid XML text.</exception>
    internal void SetLimitLocationFromToken(string token)
    {
        MathProperties.SetEnumFromToken(this, MathTokens.LimitLocations, ref _limitLocation, token, nameof(token));
    }
}
