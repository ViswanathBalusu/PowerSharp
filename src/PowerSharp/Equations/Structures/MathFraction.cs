// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Equations;

/// <summary>
/// A fraction: a numerator over a denominator, in one of four forms (<c>m:f</c>, <c>CT_F</c> of ECMA-376-1 section 22.1.2; spec 19
/// section 3.3, FR-MTH-026, SR-MTH-026).
/// </summary>
/// <remarks>
/// <para>
/// The structure has the arguments <see cref="Numerator"/> and <see cref="Denominator"/>. <see cref="Kind"/> is declared or
/// <see langword="null"/>; <see cref="EffectiveKind"/> reports <see cref="MathFractionKind.Bar"/> when none is declared.
/// </para>
/// </remarks>
public sealed class MathFraction : MathNode
{
    /// <summary>The kind of an <c>m:f</c> without <c>m:type</c>: a stacked fraction with a bar (SR-MTH-026).</summary>
    internal const MathFractionKind DefaultKind = MathFractionKind.Bar;

    private MathEnumSlot<MathFractionKind>? _kind;

    /// <summary>Initializes a detached fraction with an empty numerator and denominator that declares no property.</summary>
    public MathFraction()
    {
        Numerator = CreateArgument();
        Denominator = CreateArgument();
    }

    /// <summary>
    /// Gets or sets the declared kind of the fraction (<c>m:fPr/m:type</c>), or <see langword="null"/>. A value that a file holds
    /// and the schema does not define reads as <see cref="MathFractionKind.Unknown"/> and is written back as it was read.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a member of <see cref="MathFractionKind"/>; nothing changes.</exception>
    /// <exception cref="ArgumentException">The value is <see cref="MathFractionKind.Unknown"/> and the property holds no unknown token; nothing changes.</exception>
    public MathFractionKind? Kind
    {
        get => _kind?.Value;
        set => MathProperties.SetEnum(this, MathTokens.FractionKinds, ref _kind, value, nameof(value));
    }

    /// <summary>Gets <see cref="Kind"/> when declared with a schema member, otherwise the default <see cref="MathFractionKind.Bar"/>.</summary>
    public MathFractionKind EffectiveKind => MathProperties.Resolve(MathTokens.FractionKinds, _kind, DefaultKind);

    /// <summary>Gets the numerator (<c>m:num</c>).</summary>
    public MathArgument Numerator { get; }

    /// <summary>Gets the denominator (<c>m:den</c>).</summary>
    public MathArgument Denominator { get; }

    /// <summary>Gets the attribute value of <see cref="Kind"/> for writers: the raw token of an unknown value, or <see langword="null"/> when none is declared.</summary>
    internal string? KindToken => MathProperties.ToToken(MathTokens.FractionKinds, _kind);

    /// <inheritdoc/>
    internal override void CollectArguments(List<MathArgument> arguments)
    {
        arguments.Add(Numerator);
        arguments.Add(Denominator);
    }

    /// <summary>Creates a detached deep copy: the declared values, both arguments, the control properties and the preserved content (FR-MTH-009).</summary>
    /// <returns>The copy, which has no owner.</returns>
    public override MathFraction Clone()
    {
        var copy = new MathFraction { _kind = _kind };
        copy.Numerator.CopyFrom(Numerator);
        copy.Denominator.CopyFrom(Denominator);
        CopyCommonTo(copy);
        return copy;
    }

    /// <summary>Sets <see cref="Kind"/> from the <c>m:val</c> attribute of a file; a token that the schema does not define is kept as <c>Unknown</c>. For readers.</summary>
    /// <param name="token">The attribute value.</param>
    /// <exception cref="ArgumentNullException"><paramref name="token"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="token"/> is empty or not valid XML text.</exception>
    internal void SetKindFromToken(string token)
    {
        MathProperties.SetEnumFromToken(this, MathTokens.FractionKinds, ref _kind, token, nameof(token));
    }
}
