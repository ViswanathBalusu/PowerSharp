// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Frozen;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Rendering.Scene;

/// <summary>What the bands of a gradient of the kind "shape" look like in PowerPoint.</summary>
internal enum ShapeGradientForm
{
    /// <summary>They follow the outline.</summary>
    Outline,

    /// <summary>They follow the bounds of the outline.</summary>
    Rectangle,

    /// <summary>They follow an ellipse that fills the box.</summary>
    Ellipse,

    /// <summary>They are the circles of the kind "circle".</summary>
    Circle,
}

/// <summary>Tells which form a shape has.</summary>
/// <remarks>
/// Measured on slides that PowerPoint exported, with the default adjustments of every preset: lines, custom geometries and many presets, the arrows for example, show circles.
/// Others, in which the rays from the focus meet the sides of the box, show rectangles. The rest follow their outline.
/// </remarks>
internal static class ShapeGradientForms
{
    private static readonly FrozenSet<PresetShape> s_circles = FrozenSet.ToFrozenSet<PresetShape>(
    [
        PresetShape.Chevron,
        PresetShape.BlockArc,
        PresetShape.Donut,
        PresetShape.NoSmoking,
        PresetShape.RightArrow,
        PresetShape.LeftArrow,
        PresetShape.UpArrow,
        PresetShape.DownArrow,
        PresetShape.StripedRightArrow,
        PresetShape.NotchedRightArrow,
        PresetShape.BentUpArrow,
        PresetShape.LeftRightArrow,
        PresetShape.UpDownArrow,
        PresetShape.LeftUpArrow,
        PresetShape.LeftRightUpArrow,
        PresetShape.QuadArrow,
        PresetShape.LeftArrowCallout,
        PresetShape.RightArrowCallout,
        PresetShape.UpArrowCallout,
        PresetShape.DownArrowCallout,
        PresetShape.LeftRightArrowCallout,
        PresetShape.UpDownArrowCallout,
        PresetShape.QuadArrowCallout,
        PresetShape.BentArrow,
        PresetShape.UTurnArrow,
        PresetShape.CircularArrow,
        PresetShape.LeftCircularArrow,
        PresetShape.LeftRightCircularArrow,
        PresetShape.CurvedRightArrow,
        PresetShape.CurvedLeftArrow,
        PresetShape.CurvedUpArrow,
        PresetShape.CurvedDownArrow,
        PresetShape.SwooshArrow,
        PresetShape.LightningBolt,
        PresetShape.Sun,
        PresetShape.Moon,
        PresetShape.SmileyFace,
        PresetShape.LeftBrace,
        PresetShape.RightBrace,
        PresetShape.BracePair,
        PresetShape.WedgeRectangleCallout,
        PresetShape.WedgeRoundRectangleCallout,
        PresetShape.WedgeEllipseCallout,
        PresetShape.CloudCallout,
        PresetShape.Ribbon,
        PresetShape.Ribbon2,
        PresetShape.EllipseRibbon,
        PresetShape.EllipseRibbon2,
        PresetShape.LeftRightRibbon,
        PresetShape.VerticalScroll,
        PresetShape.HorizontalScroll,
        PresetShape.Wave,
        PresetShape.DoubleWave,
        PresetShape.FlowChartDocument,
        PresetShape.FlowChartMultidocument,
        PresetShape.FlowChartPunchedTape,
        PresetShape.FlowChartMagneticDisk,
        PresetShape.FlowChartDisplay,
        PresetShape.Funnel,
        PresetShape.MathDivide,
        PresetShape.MathNotEqual,
    ]);

    private static readonly FrozenSet<PresetShape> s_rectangles = FrozenSet.ToFrozenSet<PresetShape>(
    [
        PresetShape.RightTriangle,
        PresetShape.RoundRectangle,
        PresetShape.Round1Rectangle,
        PresetShape.Round2SameRectangle,
        PresetShape.Round2DiagonalRectangle,
        PresetShape.SnipRoundRectangle,
        PresetShape.Snip1Rectangle,
        PresetShape.Snip2SameRectangle,
        PresetShape.Snip2DiagonalRectangle,
        PresetShape.Pie,
        PresetShape.Cube,
        PresetShape.FoldedCorner,
        PresetShape.Bevel,
        PresetShape.Frame,
        PresetShape.HalfFrame,
        PresetShape.Corner,
        PresetShape.DiagonalStripe,
        PresetShape.LeftBracket,
        PresetShape.RightBracket,
        PresetShape.BracketPair,
        PresetShape.FlowChartManualInput,
        PresetShape.FlowChartPunchedCard,
        PresetShape.FlowChartCollate,
        PresetShape.FlowChartAlternateProcess,
        PresetShape.ActionButtonHome,
        PresetShape.ActionButtonHelp,
        PresetShape.ActionButtonInformation,
        PresetShape.ActionButtonForwardNext,
        PresetShape.ActionButtonBackPrevious,
        PresetShape.ActionButtonEnd,
        PresetShape.ActionButtonBeginning,
        PresetShape.ActionButtonReturn,
        PresetShape.ActionButtonDocument,
        PresetShape.ActionButtonSound,
        PresetShape.ActionButtonMovie,
        PresetShape.MathEqual,
    ]);

    /// <summary>Gets the form for a geometry.</summary>
    internal static ShapeGradientForm Of(ShapeGeometry geometry)
    {
        return geometry switch
        {
            PresetGeometry { Preset: PresetShape.Ellipse or PresetShape.FlowChartConnector or PresetShape.FlowChartOr or PresetShape.FlowChartSummingJunction } => ShapeGradientForm.Ellipse,
            PresetGeometry preset when s_rectangles.Contains(preset.Preset) => ShapeGradientForm.Rectangle,
            PresetGeometry preset when !s_circles.Contains(preset.Preset) => ShapeGradientForm.Outline,
            _ => ShapeGradientForm.Circle,
        };
    }
}
