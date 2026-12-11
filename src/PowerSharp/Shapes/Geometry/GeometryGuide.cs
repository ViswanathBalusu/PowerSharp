// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Shapes.Geometry;

/// <summary>
/// A named formula: an adjust value (<c>a:avLst/a:gd</c>) or a guide (<c>a:gdLst/a:gd</c>) of ECMA-376 Part 1 section 20.1.9.11
/// (spec 09 section 3.5).
/// </summary>
/// <remarks>
/// <para>
/// Guides are evaluated in definition order, adjust values first; a formula sees the built-in guides (spec 09 section 6.6), and a
/// guide also sees the adjust values and the guides before it (FR-SHP-118). A name may repeat a built-in or an earlier name: the
/// later definition shadows the earlier one for the formulas after it (FR-SHP-121). Equality compares the name ordinally and the
/// formulas by value.
/// </para>
/// <para>
/// The default value has an empty name and the formula <c>val 0</c>.
/// </para>
/// </remarks>
public readonly record struct GeometryGuide
{
    private static readonly GuideFormula s_zero = new(GuideOperator.Value, GeometryValue.Of(0));

    private readonly string? _name;
    private readonly GuideFormula? _formula;

    /// <summary>Initializes a guide.</summary>
    /// <param name="name">The name (<c>a:gd@name</c>), which formulas and coordinates use to refer to the guide.</param>
    /// <param name="formula">The formula (<c>a:gd@fmla</c>).</param>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> or <paramref name="formula"/> is <see langword="null"/>.</exception>
    public GeometryGuide(string name, GuideFormula formula)
    {
        Name = name;
        Formula = formula;
    }

    /// <summary>Gets the name (<c>a:gd@name</c>).</summary>
    /// <exception cref="ArgumentNullException">The value set is <see langword="null"/>.</exception>
    public string Name
    {
        get => _name ?? string.Empty;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            _name = value;
        }
    }

    /// <summary>Gets the formula (<c>a:gd@fmla</c>).</summary>
    /// <exception cref="ArgumentNullException">The value set is <see langword="null"/>.</exception>
    public GuideFormula Formula
    {
        get => _formula ?? s_zero;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            _formula = value;
        }
    }

    /// <summary>Tells whether another guide has the same name (ordinal) and an equal formula.</summary>
    /// <param name="other">The other guide.</param>
    /// <returns><see langword="true"/> when the guides are equal.</returns>
    public bool Equals(GeometryGuide other)
    {
        return string.Equals(Name, other.Name, StringComparison.Ordinal) && Formula.Equals(other.Formula);
    }

    /// <summary>Gets a hash code of the name and the formula.</summary>
    /// <returns>The hash code.</returns>
    public override int GetHashCode()
    {
        return HashCode.Combine(StringComparer.Ordinal.GetHashCode(Name), Formula);
    }

    /// <summary>Deconstructs the guide into its name and formula.</summary>
    /// <param name="name">The name.</param>
    /// <param name="formula">The formula.</param>
    public void Deconstruct(out string name, out GuideFormula formula)
    {
        name = Name;
        formula = Formula;
    }
}
