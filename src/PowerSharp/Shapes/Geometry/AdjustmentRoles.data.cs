// Copyright (c) PowerSharp contributors. Licensed under the MIT license.
//
// Team-authored table (spec 09 FR-SHP-086, T09.22.07): the role of every adjust value of every preset shape, in avLst order. It is
// not generated. Each role was set by reading what the value does in the preset's own guide formulas and which handle moves it
// (ECMA-376 Part 1, presetShapeDefinitions.xml), not from the name of the value; AdjustmentRoleTests checks the table against the
// compiled definitions wherever that can be computed, and the judgement calls are listed in the remarks of AdjustmentRoles (AdjustmentRoles.cs).
// A preset that is not listed has no adjust value.

using R = PowerSharp.Shapes.Geometry.AdjustmentRole;

namespace PowerSharp.Shapes.Geometry;

internal static partial class AdjustmentRoles
{
    private static AdjustmentRole[] Author(PresetShape preset)
    {
        return preset switch
        {
            // The line of a callout has two points: where it starts at the text box and where it ends at the target.
            PresetShape.Callout1 or
                PresetShape.AccentCallout1 or
                PresetShape.BorderCallout1 or
                PresetShape.AccentBorderCallout1 =>
                [R.StartPointY, R.StartPointX, R.AttachY, R.AttachX],
            // Three points: start, one bend and the target.
            PresetShape.Callout2 or
                PresetShape.AccentCallout2 or
                PresetShape.BorderCallout2 or
                PresetShape.AccentBorderCallout2 =>
                [R.StartPointY, R.StartPointX, R.ConnectorPoint1Y, R.ConnectorPoint1X, R.AttachY, R.AttachX],
            // Four points: start, two bends and the target.
            PresetShape.Callout3 or
                PresetShape.AccentCallout3 or
                PresetShape.BorderCallout3 or
                PresetShape.AccentBorderCallout3 =>
                [R.StartPointY, R.StartPointX, R.ConnectorPoint1Y, R.ConnectorPoint1X, R.ConnectorPoint2Y, R.ConnectorPoint2X, R.AttachY, R.AttachX],
            // The pointer of a speech-bubble callout ends at (adj1, adj2) from the centre.
            PresetShape.WedgeRectangleCallout or
                PresetShape.WedgeEllipseCallout or
                PresetShape.CloudCallout =>
                [R.AttachX, R.AttachY],
            // As the other speech bubbles, and adj3 rounds the corners of the box.
            PresetShape.WedgeRoundRectangleCallout =>
                [R.AttachX, R.AttachY, R.CornerSize],
            // Sweeps: where they start and where they end.
            PresetShape.Pie or
                PresetShape.Chord or
                PresetShape.Arc =>
                [R.StartAngle, R.EndAngle],
            // The ring segment adds the thickness of the ring (polar radius handle).
            PresetShape.BlockArc =>
                [R.StartAngle, R.EndAngle, R.Thickness],
            // Block arrows with a shaft and a head: shaft thickness, head length.
            PresetShape.RightArrow or
                PresetShape.LeftArrow or
                PresetShape.UpArrow or
                PresetShape.DownArrow or
                PresetShape.StripedRightArrow or
                PresetShape.NotchedRightArrow or
                PresetShape.LeftRightArrow or
                PresetShape.UpDownArrow =>
                [R.ArrowTailThickness, R.ArrowheadLength],
            // Arrows with a bend or several heads: shaft thickness, head width, head length.
            PresetShape.BentUpArrow or
                PresetShape.LeftUpArrow or
                PresetShape.LeftRightUpArrow or
                PresetShape.QuadArrow or
                PresetShape.CurvedRightArrow or
                PresetShape.CurvedLeftArrow or
                PresetShape.CurvedUpArrow or
                PresetShape.CurvedDownArrow =>
                [R.ArrowTailThickness, R.ArrowheadWidth, R.ArrowheadLength],
            // The bent and U-turn arrows add the radius of the bend.
            PresetShape.BentArrow =>
                [R.ArrowTailThickness, R.ArrowheadWidth, R.ArrowheadLength, R.Radius],
            PresetShape.UTurnArrow =>
                [R.ArrowTailThickness, R.ArrowheadWidth, R.ArrowheadLength, R.Radius, R.VerticalSize],
            // Arrow callouts: the arrow of three values and the text box.
            PresetShape.LeftArrowCallout or
                PresetShape.RightArrowCallout or
                PresetShape.LeftRightArrowCallout =>
                [R.ArrowTailThickness, R.ArrowheadWidth, R.ArrowheadLength, R.CalloutWidth],
            PresetShape.UpArrowCallout or
                PresetShape.DownArrowCallout or
                PresetShape.UpDownArrowCallout =>
                [R.ArrowTailThickness, R.ArrowheadWidth, R.ArrowheadLength, R.CalloutHeight],
            PresetShape.QuadArrowCallout =>
                [R.ArrowTailThickness, R.ArrowheadWidth, R.ArrowheadLength, R.CalloutSize],
            // Circular arrows: shaft thickness, angular length of the head, end angle, start angle, head width.
            PresetShape.CircularArrow or
                PresetShape.LeftCircularArrow or
                PresetShape.LeftRightCircularArrow =>
                [R.ArrowTailThickness, R.ArrowheadLength, R.EndAngle, R.StartAngle, R.ArrowheadWidth],
            PresetShape.SwooshArrow =>
                [R.ArrowheadWidth, R.ArrowheadLength],
            // Elbow and curved connectors: the position of each bend, along x or y as the handle moves it.
            PresetShape.BentConnector3 or
                PresetShape.CurvedConnector3 =>
                [R.ConnectorBendPositionX],
            PresetShape.BentConnector4 or
                PresetShape.CurvedConnector4 =>
                [R.ConnectorBendPositionX, R.ConnectorBendPositionY],
            PresetShape.BentConnector5 or
                PresetShape.CurvedConnector5 =>
                [R.ConnectorBendPositionX, R.ConnectorBendPositionY, R.ConnectorBendPositionX],
            // Rectangles with one corner treated.
            PresetShape.Round1Rectangle or
                PresetShape.Snip1Rectangle =>
                [R.RightUpCorner],
            // Corners treated in diagonal pairs.
            PresetShape.Round2DiagonalRectangle or
                PresetShape.SnipRoundRectangle or
                PresetShape.Snip2DiagonalRectangle =>
                [R.LeftUpCorner, R.RightUpCorner],
            // Corners treated in pairs on one side.
            PresetShape.Round2SameRectangle or
                PresetShape.Snip2SameRectangle =>
                [R.UpCorners, R.DownCorners],
            // One treatment for every corner of the outline.
            PresetShape.RoundRectangle or
                PresetShape.Octagon or
                PresetShape.Plaque or
                PresetShape.FoldedCorner or
                PresetShape.LeftBracket or
                PresetShape.RightBracket or
                PresetShape.BracketPair or
                PresetShape.Plus =>
                [R.CornerSize],
            PresetShape.Donut or
                PresetShape.NoSmoking or
                PresetShape.Moon or
                PresetShape.Bevel or
                PresetShape.Frame or
                PresetShape.MathPlus or
                PresetShape.MathMultiply =>
                [R.Thickness],
            // Two bars measured on different axes.
            PresetShape.HalfFrame or
                PresetShape.Corner =>
                [R.HorizontalThickness, R.VerticalThickness],
            PresetShape.MathMinus =>
                [R.HorizontalThickness],
            PresetShape.MathEqual =>
                [R.HorizontalThickness, R.VerticalSize],
            PresetShape.MathNotEqual =>
                [R.HorizontalThickness, R.Angle, R.VerticalSize],
            PresetShape.MathDivide =>
                [R.HorizontalThickness, R.VerticalSize, R.Radius],
            PresetShape.Cube or
                PresetShape.Can or
                PresetShape.Sun =>
                [R.Depth],
            PresetShape.Gear6 or
                PresetShape.Gear9 =>
                [R.Depth, R.Thickness],
            PresetShape.Triangle or
                PresetShape.Teardrop or
                PresetShape.DiagonalStripe =>
                [R.ShapePartOffset],
            PresetShape.LeftBrace or
                PresetShape.RightBrace =>
                [R.Radius, R.ShapePartOffset],
            PresetShape.Star4 or
                PresetShape.Star8 or
                PresetShape.Star12 or
                PresetShape.Star16 or
                PresetShape.Star24 or
                PresetShape.Star32 or
                PresetShape.BracePair or
                PresetShape.VerticalScroll or
                PresetShape.HorizontalScroll =>
                [R.Radius],
            // Stars and polygons with fitting factors: hf and vf have no handle.
            PresetShape.Star5 or
                PresetShape.Star7 =>
                [R.Radius, R.Custom, R.Custom],
            PresetShape.Star6 or
                PresetShape.Star10 =>
                [R.Radius, R.Custom],
            PresetShape.Hexagon =>
                [R.HorizontalSize, R.Custom],
            PresetShape.Pentagon or
                PresetShape.Heptagon =>
                [R.Custom, R.Custom],
            PresetShape.Decagon =>
                [R.Custom],
            PresetShape.HomePlate or
                PresetShape.Chevron =>
                [R.ArrowheadLength],
            PresetShape.Parallelogram or
                PresetShape.Trapezoid =>
                [R.Top],
            PresetShape.NonIsoscelesTrapezoid =>
                [R.Top, R.Top],
            PresetShape.Wave or
                PresetShape.DoubleWave =>
                [R.Curvature, R.ShapePartOffset],
            PresetShape.SmileyFace =>
                [R.Curvature],
            PresetShape.Ribbon or
                PresetShape.Ribbon2 =>
                [R.VerticalSize, R.HorizontalSize],
            PresetShape.EllipseRibbon or
                PresetShape.EllipseRibbon2 =>
                [R.Curvature, R.HorizontalSize, R.VerticalSize],
            PresetShape.LeftRightRibbon =>
                [R.HorizontalThickness, R.ArrowheadLength, R.VerticalSize],
            _ => [],
        };
    }
}
