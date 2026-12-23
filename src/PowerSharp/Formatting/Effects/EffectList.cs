// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives;

namespace PowerSharp.Formatting;

/// <summary>
/// The declared effect properties of a shape, group, text run, table cell or chart element (<c>EG_EffectProperties</c>, spec 10
/// section 3.3, SR-FMT-060): an <see cref="EffectList"/> (<c>a:effectLst</c>) or an <see cref="EffectDag"/>
/// (<c>a:effectDag</c>). A <see langword="null"/> declaration means "inherit" and is never an <see cref="EffectProperties"/>.
/// Effect properties are immutable records with value equality and are shared between owners.
/// </summary>
/// <remarks>Maps to EG_EffectProperties (<c>a:effectLst</c>, <c>a:effectDag</c>) (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
[ModelHierarchy]
public abstract record EffectProperties
{
    private protected EffectProperties()
    {
    }
}

/// <summary>
/// The eight optional effects of <c>a:effectLst</c> (FR-FMT-120, SR-FMT-060, SR-FMT-061). A <see langword="null"/> member means the
/// list does not declare that effect. A list whose members are all <see langword="null"/> is the explicit "no effects"
/// declaration, <see cref="Empty"/> (written as <c>&lt;a:effectLst/&gt;</c>); it differs from a <see langword="null"/>
/// <see cref="EffectProperties"/>, which means "inherit". Enabling or disabling an effect is setting or clearing a member
/// with a <see langword="with"/> expression.
/// </summary>
/// <remarks>
/// The members are in schema order (<c>a:blur</c>, <c>a:fillOverlay</c>, <c>a:glow</c>, <c>a:innerShdw</c>, <c>a:outerShdw</c>,
/// <c>a:prstShdw</c>, <c>a:reflection</c>, <c>a:softEdge</c>); a file may list them in any order, the record has no order of its
/// own. Two lists are equal when all eight members are equal.
/// </remarks>
/// <param name="Blur">The blur (<c>a:blur</c>), or <see langword="null"/>.</param>
/// <param name="FillOverlay">The fill overlay (<c>a:fillOverlay</c>), or <see langword="null"/>.</param>
/// <param name="Glow">The glow (<c>a:glow</c>), or <see langword="null"/>.</param>
/// <param name="InnerShadow">The inner shadow (<c>a:innerShdw</c>), or <see langword="null"/>.</param>
/// <param name="OuterShadow">The outer shadow (<c>a:outerShdw</c>), or <see langword="null"/>.</param>
/// <param name="PresetShadow">The preset shadow (<c>a:prstShdw</c>), or <see langword="null"/>.</param>
/// <param name="Reflection">The reflection (<c>a:reflection</c>), or <see langword="null"/>.</param>
/// <param name="SoftEdge">The soft edge (<c>a:softEdge</c>), or <see langword="null"/>.</param>
public sealed record EffectList(
    Blur? Blur = null,
    FillOverlay? FillOverlay = null,
    Glow? Glow = null,
    InnerShadow? InnerShadow = null,
    OuterShadow? OuterShadow = null,
    PresetShadow? PresetShadow = null,
    Reflection? Reflection = null,
    SoftEdge? SoftEdge = null) : EffectProperties
{
    /// <summary>Gets the explicit "no effects" list: no member is declared. It is not <see langword="null"/>, and it is equal to <c>new EffectList()</c>.</summary>
    /// <remarks>Part of the mapping of <c>a:effectLst</c> (ECMA-376 Part 1).</remarks>
    public static EffectList Empty { get; } = new();

    /// <summary>Gets a value that tells whether no member is declared, which is the explicit "no effects" declaration of <see cref="Empty"/>.</summary>
    /// <remarks>Part of the mapping of <c>a:effectLst</c> (ECMA-376 Part 1).</remarks>
    public bool IsEmpty =>
        Blur is null && FillOverlay is null && Glow is null && InnerShadow is null
        && OuterShadow is null && PresetShadow is null && Reflection is null && SoftEdge is null;
}

// Argument checks shared by the effect records of spec 10 section 3.3. The records keep numeric members as given: a reader
// clamps out-of-range values from a file and reports PS1007 (spec 10 section 3.4 invariant 3), so the record never rejects a number.
internal static class EffectArgument
{
    internal static T NotNull<T>(T? value, string paramName)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(value, paramName);
        return value;
    }
}
