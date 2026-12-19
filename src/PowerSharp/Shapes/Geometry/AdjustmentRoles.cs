// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Threading;

namespace PowerSharp.Shapes.Geometry;

/// <summary>
/// The role of each adjust value of a preset shape (spec 09 FR-SHP-086): the table of <c>AdjustmentRoles.data.cs</c>, built once
/// per preset on first use and shared.
/// </summary>
/// <remarks>
/// <para>
/// <b>How the roles were set.</b> Each value was read in the preset's own definition: the guides that use it and what they
/// compute, the handle that moves it and the axis or polar coordinate it moves (a handle with an x reference moves a horizontal
/// quantity), and the path it shapes. A role is not taken from the name (<c>adj1</c>, <c>adj2</c>), which carries no meaning.
/// </para>
/// <para>
/// <b>Judgement calls.</b> Where the definitions leave a choice, the table follows the effect the user sees:
/// the diagonal pairs of corners (<c>round2DiagRect</c>, <c>snip2DiagRect</c>) are named by the pair that holds the top-left or the
/// top-right corner; the corner of <c>plus</c>, <c>plaque</c>, <c>foldedCorner</c>, <c>octagon</c> and the brackets is a
/// <see cref="AdjustmentRole.CornerSize"/> although it notches, cuts, folds or rounds, while the curl of braces and scrolls is a
/// <see cref="AdjustmentRole.Radius"/>; <c>bevel</c> and the tooth of a gear are a <see cref="AdjustmentRole.Thickness"/> because
/// the value is a rim or tooth width; the rays of <c>sun</c> and the teeth of <c>gear6</c> and <c>gear9</c> are a
/// <see cref="AdjustmentRole.Depth"/>; <c>homePlate</c>, <c>chevron</c> and the angular length of the head of a circular arrow are
/// an <see cref="AdjustmentRole.ArrowheadLength"/>; <c>hexagon</c> inset is a <see cref="AdjustmentRole.HorizontalSize"/>; the
/// apex of <c>triangle</c>, the tip of <c>teardrop</c>, the cut of <c>diagStripe</c> and the phase of the waves are a
/// <see cref="AdjustmentRole.ShapePartOffset"/>; the slant of <c>trapezoid</c>, <c>nonIsoscelesTrapezoid</c> and
/// <c>parallelogram</c> is <see cref="AdjustmentRole.Top"/>; the amplitude of the waves, the mouth of <c>smileyFace</c> and the sag
/// of <c>ellipseRibbon</c> are a <see cref="AdjustmentRole.Curvature"/>; the intermediate points of the callout lines are
/// <see cref="AdjustmentRole.ConnectorPoint1X"/> and its siblings, and the third value of the five-segment connectors is a second
/// <see cref="AdjustmentRole.ConnectorBendPositionX"/>; the box of <c>quadArrowCallout</c> is a
/// <see cref="AdjustmentRole.CalloutSize"/> because one value sets both its sides; the bars of the math signs are a
/// <see cref="AdjustmentRole.HorizontalThickness"/> (the bars are horizontal), the gaps between them a
/// <see cref="AdjustmentRole.VerticalSize"/>, and the dots of <c>mathDivide</c> a <see cref="AdjustmentRole.Radius"/>.
/// </para>
/// </remarks>
internal static partial class AdjustmentRoles
{
    private static readonly AdjustmentRole[]?[] s_presets = new AdjustmentRole[]?[PresetShapeTokens.Count];

    /// <summary>Gets the roles of the adjust values of a preset, in <c>avLst</c> order.</summary>
    /// <param name="preset">The preset; <see cref="PresetShape.Unknown"/> is <c>rect</c>, which has none.</param>
    /// <returns>The roles, built on first use and shared; do not modify.</returns>
    internal static AdjustmentRole[] ForPreset(PresetShape preset)
    {
        int index = (uint)preset < PresetShapeTokens.Count ? (int)preset : (int)PresetShape.Rectangle;
        AdjustmentRole[]? roles = Volatile.Read(ref s_presets[index]);
        if (roles is null)
        {
            roles = Author((PresetShape)index);
            roles = Interlocked.CompareExchange(ref s_presets[index], roles, null) ?? roles;
        }

        return roles;
    }
}
