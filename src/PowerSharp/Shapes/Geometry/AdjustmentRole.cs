// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Shapes.Geometry;

/// <summary>
/// What an adjust value of a preset shape does to the shape, in words an editor or an agent can show (spec 09 section 3.5,
/// FR-SHP-085 and FR-SHP-086): returned by <see cref="AdjustmentInfo.Role"/>.
/// </summary>
/// <remarks>
/// <para>
/// The role of every adjust value of every preset comes from a table the team wrote by reading what the value does in the preset's
/// own guide formulas and which handle moves it (<c>AdjustmentRoles.data.cs</c>); a role is never derived from the name of the
/// value. A role says what a value controls, not how it is measured: the measure is <see cref="AdjustmentUnit"/>, and the same role
/// can be measured against different sides in different presets.
/// </para>
/// <para>
/// The axis a role names (<c>X</c>, <c>Y</c>, horizontal, vertical) is the axis of the shape's own coordinate system, before
/// rotation and flips.
/// </para>
/// What a guide of <c>a:avLst</c> (ECMA-376 Part 1, section 20.1.9) changes in the outline; the role is not stored.
/// </remarks>
public enum AdjustmentRole
{
    /// <summary>
    /// The value has no meaning shared with other presets: a tuning number of one preset, such as the aspect factors the regular
    /// polygons and stars use to fit the bounding box.
    /// </summary>
    Custom,

    /// <summary>
    /// How far the treatment of a corner (rounding, cutting, folding, notching) reaches from the corner, for all corners that have
    /// one, or for the one corner treatment the preset has.
    /// </summary>
    CornerSize,

    /// <summary>
    /// The corner treatment at the top-left corner; for the rectangles with corners in diagonal pairs, the pair that holds the
    /// top-left and the bottom-right corner.
    /// </summary>
    LeftUpCorner,

    /// <summary>
    /// The corner treatment at the top-right corner; for the rectangles with corners in diagonal pairs, the pair that holds the
    /// top-right and the bottom-left corner.
    /// </summary>
    RightUpCorner,

    /// <summary>The corner treatment of both top corners together.</summary>
    UpCorners,

    /// <summary>The corner treatment of both bottom corners together.</summary>
    DownCorners,

    /// <summary>
    /// The thickness of a band, ring, rim or crescent, measured across the band, where one value governs the whole band (a frame, a
    /// ring, a bevel, the bars of a plus sign).
    /// </summary>
    Thickness,

    /// <summary>The thickness of the shaft (tail) of an arrow, measured across its direction.</summary>
    ArrowTailThickness,

    /// <summary>
    /// The length of the head of an arrow, or of the pointed end of a pentagon or chevron, measured along the direction of the shape;
    /// an angle for the circular arrows, whose head spans an arc.
    /// </summary>
    ArrowheadLength,

    /// <summary>The width of the head of an arrow, measured across its direction.</summary>
    ArrowheadWidth,

    /// <summary>
    /// The radius of a circular feature: the bend of an arrow, the curl of a brace or a scroll, the dots of a division sign, the
    /// inner points of a star.
    /// </summary>
    Radius,

    /// <summary>How far a part reaches into the shape: the receding side of a cube, the top of a can, the rays of the sun, the teeth of a gear.</summary>
    Depth,

    /// <summary>
    /// Where a distinguished part (the apex of a triangle, the tip of a teardrop, the middle point of a brace, the phase of a wave)
    /// sits, measured from its reference along one axis of the shape.
    /// </summary>
    ShapePartOffset,

    /// <summary>An angle that is neither the start nor the end of a sweep: the slant of the slash of the not-equal sign.</summary>
    Angle,

    /// <summary>The angle at which an arc, sector, segment or circular arrow starts, clockwise from the positive x axis.</summary>
    StartAngle,

    /// <summary>The angle at which an arc, sector, segment or circular arrow ends, clockwise from the positive x axis.</summary>
    EndAngle,

    /// <summary>The x position of the point where the line of a callout starts, on or beside the text box.</summary>
    StartPointX,

    /// <summary>The y position of the point where the line of a callout starts, on or beside the text box.</summary>
    StartPointY,

    /// <summary>The x position of the first bend of a callout line that has more than one segment (its second point).</summary>
    ConnectorPoint1X,

    /// <summary>The y position of the first bend of a callout line that has more than one segment (its second point).</summary>
    ConnectorPoint1Y,

    /// <summary>The x position of the second bend of a callout line that has three segments (its third point).</summary>
    ConnectorPoint2X,

    /// <summary>The y position of the second bend of a callout line that has three segments (its third point).</summary>
    ConnectorPoint2Y,

    /// <summary>The x position of a bend of an elbow or curved connector, as a fraction of its width.</summary>
    ConnectorBendPositionX,

    /// <summary>The y position of a bend of an elbow or curved connector, as a fraction of its height.</summary>
    ConnectorBendPositionY,

    /// <summary>The x position of the point a callout refers to: the tip of its pointer or the far end of its line.</summary>
    AttachX,

    /// <summary>The y position of the point a callout refers to: the tip of its pointer or the far end of its line.</summary>
    AttachY,

    /// <summary>The height of the text box of an arrow callout that points up or down.</summary>
    CalloutHeight,

    /// <summary>The width of the text box of an arrow callout that points left or right.</summary>
    CalloutWidth,

    /// <summary>The size of the text box of an arrow callout that points in all four directions, in both axes at once.</summary>
    CalloutSize,

    /// <summary>How strongly an outline curves: the amplitude of a wave, the mouth of a face, the sag of an elliptical ribbon.</summary>
    Curvature,

    /// <summary>The thickness of a horizontal bar or band, measured vertically (the bars of an equal sign, the bottom bar of a corner).</summary>
    HorizontalThickness,

    /// <summary>The thickness of a vertical bar or band, measured horizontally (the left bar of a corner or half frame).</summary>
    VerticalThickness,

    /// <summary>The height of a part of the shape: the gap between the bars of an equal sign, the folds of a ribbon, the return leg of a U-turn arrow.</summary>
    VerticalSize,

    /// <summary>The width of a part of the shape: the middle band of a ribbon, the inset of the side points of a hexagon.</summary>
    HorizontalSize,

    /// <summary>How far the top edge of a tapered or slanted shape is inset or shifted horizontally from the corresponding bottom corner.</summary>
    Top,
}
