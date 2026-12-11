// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;

namespace PowerSharp.Equations;

/// <summary>
/// A radical: a root sign over a base with an optional degree (<c>m:rad</c>, <c>CT_Rad</c> of ECMA-376-1 section 22.1.2; spec 19
/// section 3.3, FR-MTH-033, SR-MTH-034).
/// </summary>
/// <remarks>
/// <para>
/// The structure has the arguments <see cref="Degree"/> and <see cref="Base"/>; the degree exists even when it is hidden.
/// <see cref="HideDegree"/> is declared or <see langword="null"/>; <see cref="EffectiveHideDegree"/> reports
/// <see langword="false"/> when none is declared.
/// </para>
/// </remarks>
public sealed class MathRadical : MathNode
{
    private bool? _hideDegree;

    /// <summary>Initializes a detached radical with an empty degree and base that declares no property.</summary>
    public MathRadical()
    {
        Degree = CreateArgument();
        Base = CreateArgument();
    }

    /// <summary>Gets or sets the declared flag that hides the degree, as for a square root (<c>m:radPr/m:degHide</c>).</summary>
    public bool? HideDegree
    {
        get => _hideDegree;
        set => ModelProperty.Set(this, ref _hideDegree, value);
    }

    /// <summary>Gets <see cref="HideDegree"/> when declared, otherwise the default <see langword="false"/>.</summary>
    public bool EffectiveHideDegree => _hideDegree ?? false;

    /// <summary>Gets the degree of the root (<c>m:deg</c>).</summary>
    public MathArgument Degree { get; }

    /// <summary>Gets the radicand (<c>m:e</c>).</summary>
    public MathArgument Base { get; }

    /// <inheritdoc/>
    internal override void CollectArguments(List<MathArgument> arguments)
    {
        arguments.Add(Degree);
        arguments.Add(Base);
    }

    /// <summary>Creates a detached deep copy: the declared values, both arguments, the control properties and the preserved content (FR-MTH-009).</summary>
    /// <returns>The copy, which has no owner.</returns>
    public override MathRadical Clone()
    {
        var copy = new MathRadical { _hideDegree = _hideDegree };
        copy.Degree.CopyFrom(Degree);
        copy.Base.CopyFrom(Base);
        CopyCommonTo(copy);
        return copy;
    }
}
