// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.SmartArt;

namespace PowerSharp.Rendering.SmartArt.Algorithms;

/// <summary>The direction in which children follow each other.</summary>
/// <param name="IsRow">Whether they stand side by side.</param>
/// <param name="IsReversed">Whether the first child is at the right or at the bottom.</param>
internal readonly record struct FlowDirection(bool IsRow, bool IsReversed);

/// <summary>Turns the parameters that hold a reading direction into directions of the flow (FR-SMA-180). Text is never mirrored.</summary>
/// <remarks>
/// The layout variable <c>dir</c> has no effect of its own in PowerPoint 16.0 build 20625: a definition asks for it with <c>dgm:if func="var" arg="dir"</c> and
/// chooses other parameters, so an engine that mirrored as well would turn the flow back. <c>dgm:alg/@rev</c> is a revision number.
/// </remarks>
internal static class Reversal
{
    /// <summary>Gets the direction of <c>lin</c>.</summary>
    internal static FlowDirection OfLinear(LayoutItem item, DiagramLinearDirection defaultDirection = DiagramLinearDirection.FromLeft)
    {
        DiagramLinearDirection direction = item.Parameters.GetEnum(ParameterId.LinearDirection, defaultDirection);
        return new FlowDirection(
            direction is DiagramLinearDirection.FromLeft or DiagramLinearDirection.FromRight,
            direction is DiagramLinearDirection.FromRight or DiagramLinearDirection.FromBottom);
    }

    /// <summary>Gets the direction of the lines of <c>hierChild</c> (<c>secLinDir</c>), or <see langword="null"/> without one.</summary>
    internal static FlowDirection? OfSecondary(LayoutItem item)
    {
        return item.Parameters.GetEnum(ParameterId.SecondaryLinearDirection, DiagramSecondaryLinearDirection.None) switch
        {
            DiagramSecondaryLinearDirection.FromLeft => new FlowDirection(IsRow: true, IsReversed: false),
            DiagramSecondaryLinearDirection.FromRight => new FlowDirection(IsRow: true, IsReversed: true),
            DiagramSecondaryLinearDirection.FromTop => new FlowDirection(IsRow: false, IsReversed: false),
            DiagramSecondaryLinearDirection.FromBottom => new FlowDirection(IsRow: false, IsReversed: true),
            _ => null,
        };
    }

    /// <summary>Gets whether <c>snake</c> starts at the right and at the bottom.</summary>
    internal static (bool FromRight, bool FromBottom) OfSnake(LayoutItem item)
    {
        DiagramGrowDirection direction = item.Parameters.GetEnum(ParameterId.GrowDirection, DiagramGrowDirection.TopLeft);
        return (direction is DiagramGrowDirection.TopRight or DiagramGrowDirection.BottomRight, direction is DiagramGrowDirection.BottomLeft or DiagramGrowDirection.BottomRight);
    }

    /// <summary>Gets the span of <c>cycle</c> in degrees; it is negative when the children follow counterclockwise.</summary>
    internal static double OfCycle(LayoutItem item)
    {
        double span = item.Parameters.GetDouble(ParameterId.SpanAngle, 360);
        return double.IsFinite(span) ? double.Clamp(span, -360, 360) : 360;
    }
}
