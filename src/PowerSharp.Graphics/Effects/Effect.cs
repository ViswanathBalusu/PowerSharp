// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Graphics.Effects;

/// <summary>
/// One image-space effect of a layer (spec 03 section 4.5, FR-DLS-043): one of the seven sealed records
/// <see cref="OuterShadowEffect"/>, <see cref="InnerShadowEffect"/>, <see cref="GlowEffect"/>, <see cref="SoftEdgeEffect"/>,
/// <see cref="ReflectionEffect"/>, <see cref="BlurEffect"/> and <see cref="FillOverlayEffect"/>.
/// </summary>
/// <remarks>
/// <para>
/// All lengths are points in page space after the layer's transform (FR-DLS-046) and all angles are radians measured from the
/// positive x axis toward the positive y axis of the page, which is clockwise on the y-down page, as the <c>dir</c> attribute
/// of DrawingML. An effect is immutable and compares by value: two effects are equal when they have the same kind and
/// equal fields (numbers compare with <c>==</c>, so <c>0</c> and <c>-0</c> are equal; a validated number is never NaN), and
/// equal effects have equal hash codes.
/// </para>
/// <para>
/// Constructors validate their arguments and throw <see cref="System.ArgumentOutOfRangeException"/> for a value that spec 03
/// section 4.5 excludes: radii and distances are finite and not negative, opacities and positions are in [0, 1], angles are
/// finite, scale factors are finite and not zero (a negative factor mirrors), and enumerations hold defined values. The
/// set of kinds is fixed: the constructor of the base record is not accessible outside this assembly. Because effects are immutable, one instance
/// can be shared by any number of stacks and read from any number of threads.
/// </para>
/// </remarks>
[ModelHierarchy]
public abstract record Effect
{
    private protected Effect()
    {
    }

    /// <summary>Gets the kind of the effect, which identifies its sealed record.</summary>
    public abstract EffectKind Kind { get; }
}
