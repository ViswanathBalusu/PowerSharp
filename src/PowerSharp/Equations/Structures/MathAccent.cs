// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Equations;

/// <summary>
/// An accent over a base, such as a hat or a tilde (<c>m:acc</c>, <c>CT_Acc</c> of ECMA-376-1 section 22.1.2; spec 19 section 3.3,
/// FR-MTH-020, SR-MTH-020).
/// </summary>
/// <remarks>
/// <para>
/// The structure has the argument <see cref="Base"/>, which it owns from its creation and never replaces. <see cref="Character"/>
/// is declared or <see langword="null"/>; <see cref="EffectiveCharacter"/> reports the default U+0302 when none is declared.
/// </para>
/// </remarks>
public sealed class MathAccent : MathNode
{
    /// <summary>The accent character of an <c>m:acc</c> without <c>m:chr</c>: COMBINING CIRCUMFLEX ACCENT, U+0302 (SR-MTH-020).</summary>
    internal const string DefaultCharacter = "\u0302";

    private string? _character;

    /// <summary>Initializes a detached accent with an empty base that declares no property.</summary>
    public MathAccent()
    {
        Base = CreateArgument();
    }

    /// <summary>
    /// Gets or sets the declared accent character (<c>m:accPr/m:chr</c>): one Unicode code point, combining or spacing; the empty
    /// string declares no character at all. <see langword="null"/> declares nothing.
    /// </summary>
    /// <exception cref="ArgumentException">The value has more than one code point or is not valid XML 1.0 text; nothing changes.</exception>
    public string? Character
    {
        get => _character;
        set
        {
            MathProperties.ThrowIfInvalidCharacter(value, nameof(value));
            _ = ModelProperty.Set(this, ref _character, value);
        }
    }

    /// <summary>Gets <see cref="Character"/> when declared, otherwise the default U+0302.</summary>
    public string EffectiveCharacter => _character ?? DefaultCharacter;

    /// <summary>Gets the argument that carries the accent (<c>m:e</c>).</summary>
    public MathArgument Base { get; }

    /// <inheritdoc/>
    internal override void CollectArguments(List<MathArgument> arguments)
    {
        arguments.Add(Base);
    }

    /// <summary>Creates a detached deep copy: the declared values, the base, the control properties and the preserved content (FR-MTH-009).</summary>
    /// <returns>The copy, which has no owner.</returns>
    public override MathAccent Clone()
    {
        var copy = new MathAccent { _character = _character };
        copy.Base.CopyFrom(Base);
        CopyCommonTo(copy);
        return copy;
    }
}
