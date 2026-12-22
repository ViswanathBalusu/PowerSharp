// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Frozen;
using System.Collections.Generic;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Objects.Vml;

/// <summary>The preset shapes of the <c>o:spt</c> shape types of VML, matched by the team from the MSOSPT values of [MS-ODRAW] section 2.4.24. A shape type that is not listed is drawn from its path.</summary>
internal static class VmlShapeTypeTable
{
    private static readonly FrozenDictionary<int, PresetShape> s_presets = new Dictionary<int, PresetShape>
    {
        [1] = PresetShape.Rectangle,
        [2] = PresetShape.RoundRectangle,
        [3] = PresetShape.Ellipse,
        [4] = PresetShape.Diamond,
        [5] = PresetShape.Triangle,
        [6] = PresetShape.RightTriangle,
        [7] = PresetShape.Parallelogram,
        [8] = PresetShape.Trapezoid,
        [9] = PresetShape.Hexagon,
        [10] = PresetShape.Octagon,
        [11] = PresetShape.Plus,
        [12] = PresetShape.Star5,
        [13] = PresetShape.RightArrow,
        [15] = PresetShape.HomePlate,
        [16] = PresetShape.Cube,
        [21] = PresetShape.Plaque,
        [22] = PresetShape.Can,
        [23] = PresetShape.Donut,
        [55] = PresetShape.Chevron,
        [56] = PresetShape.Pentagon,
        [57] = PresetShape.NoSmoking,
        [58] = PresetShape.Star8,
        [59] = PresetShape.Star16,
        [60] = PresetShape.Star32,
        [66] = PresetShape.LeftArrow,
        [67] = PresetShape.DownArrow,
        [68] = PresetShape.UpArrow,
        [69] = PresetShape.LeftRightArrow,
        [70] = PresetShape.UpDownArrow,
        [96] = PresetShape.SmileyFace,
        [109] = PresetShape.FlowChartProcess,
        [110] = PresetShape.FlowChartDecision,
        [116] = PresetShape.FlowChartTerminator,
        [120] = PresetShape.FlowChartConnector,
        [176] = PresetShape.FlowChartAlternateProcess,
        [183] = PresetShape.Sun,
        [184] = PresetShape.Moon,
        [202] = PresetShape.Rectangle,
    }.ToFrozenDictionary();

    /// <summary>Gets the preset of a shape type.</summary>
    /// <param name="shapeType">The <c>o:spt</c> value.</param>
    /// <param name="preset">The preset.</param>
    /// <returns>Whether the table lists it.</returns>
    internal static bool TryGet(int shapeType, out PresetShape preset)
    {
        return s_presets.TryGetValue(shapeType, out preset);
    }
}
