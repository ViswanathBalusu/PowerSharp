// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.ComponentModel;

namespace PowerSharp.SmartArt;

/// <summary>Horizontal alignment of an algorithm parameter; <c>ST_DiagramHorizontalAlignment</c> of ECMA-376 Part 1 section 21.4.</summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public enum DiagramHorizontalAlignment
{
    /// <summary>The token <c>l</c>.</summary>
    Left = 0,

    /// <summary>The token <c>ctr</c>.</summary>
    Center = 1,

    /// <summary>The token <c>r</c>.</summary>
    Right = 2,

    /// <summary>The token <c>none</c>.</summary>
    None = 3,

    /// <summary>A token the schema does not define; the preservation data of the owning object keeps it.</summary>
    Unknown = 4,
}

/// <summary>Vertical alignment of an algorithm parameter; <c>ST_VerticalAlignment</c> of ECMA-376 Part 1 section 21.4.</summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public enum DiagramVerticalAlignment
{
    /// <summary>The token <c>t</c>.</summary>
    Top = 0,

    /// <summary>The token <c>mid</c>.</summary>
    Middle = 1,

    /// <summary>The token <c>b</c>.</summary>
    Bottom = 2,

    /// <summary>The token <c>none</c>.</summary>
    None = 3,

    /// <summary>A token the schema does not define; the preservation data of the owning object keeps it.</summary>
    Unknown = 4,
}

/// <summary>Direction of children; <c>ST_ChildDirection</c> of ECMA-376 Part 1 section 21.4.</summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public enum DiagramChildDirection
{
    /// <summary>The token <c>horz</c>.</summary>
    Horizontal = 0,

    /// <summary>The token <c>vert</c>.</summary>
    Vertical = 1,

    /// <summary>A token the schema does not define; the preservation data of the owning object keeps it.</summary>
    Unknown = 2,
}

/// <summary>Alignment of children; <c>ST_ChildAlignment</c> of ECMA-376 Part 1 section 21.4.</summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public enum DiagramChildAlignment
{
    /// <summary>The token <c>t</c>.</summary>
    Top = 0,

    /// <summary>The token <c>b</c>.</summary>
    Bottom = 1,

    /// <summary>The token <c>l</c>.</summary>
    Left = 2,

    /// <summary>The token <c>r</c>.</summary>
    Right = 3,

    /// <summary>A token the schema does not define; the preservation data of the owning object keeps it.</summary>
    Unknown = 4,
}

/// <summary>Alignment of secondary children; <c>ST_SecondaryChildAlignment</c> of ECMA-376 Part 1 section 21.4.</summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public enum DiagramSecondaryChildAlignment
{
    /// <summary>The token <c>none</c>.</summary>
    None = 0,

    /// <summary>The token <c>t</c>.</summary>
    Top = 1,

    /// <summary>The token <c>b</c>.</summary>
    Bottom = 2,

    /// <summary>The token <c>l</c>.</summary>
    Left = 3,

    /// <summary>The token <c>r</c>.</summary>
    Right = 4,

    /// <summary>A token the schema does not define; the preservation data of the owning object keeps it.</summary>
    Unknown = 5,
}

/// <summary>Direction of a linear flow; <c>ST_LinearDirection</c> of ECMA-376 Part 1 section 21.4.</summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public enum DiagramLinearDirection
{
    /// <summary>The token <c>fromL</c>.</summary>
    FromLeft = 0,

    /// <summary>The token <c>fromR</c>.</summary>
    FromRight = 1,

    /// <summary>The token <c>fromT</c>.</summary>
    FromTop = 2,

    /// <summary>The token <c>fromB</c>.</summary>
    FromBottom = 3,

    /// <summary>A token the schema does not define; the preservation data of the owning object keeps it.</summary>
    Unknown = 4,
}

/// <summary>Secondary direction of a linear flow; <c>ST_SecondaryLinearDirection</c> of ECMA-376 Part 1 section 21.4.</summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public enum DiagramSecondaryLinearDirection
{
    /// <summary>The token <c>none</c>.</summary>
    None = 0,

    /// <summary>The token <c>fromL</c>.</summary>
    FromLeft = 1,

    /// <summary>The token <c>fromR</c>.</summary>
    FromRight = 2,

    /// <summary>The token <c>fromT</c>.</summary>
    FromTop = 3,

    /// <summary>The token <c>fromB</c>.</summary>
    FromBottom = 4,

    /// <summary>A token the schema does not define; the preservation data of the owning object keeps it.</summary>
    Unknown = 5,
}

/// <summary>The element a flow starts with; <c>ST_StartingElement</c> of ECMA-376 Part 1 section 21.4.</summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public enum DiagramStartingElement
{
    /// <summary>The token <c>node</c>.</summary>
    Node = 0,

    /// <summary>The token <c>trans</c>.</summary>
    Transition = 1,

    /// <summary>A token the schema does not define; the preservation data of the owning object keeps it.</summary>
    Unknown = 2,
}

/// <summary>Rotation of shapes along a path; <c>ST_RotationPath</c> of ECMA-376 Part 1 section 21.4.</summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public enum DiagramRotationPath
{
    /// <summary>The token <c>none</c>.</summary>
    None = 0,

    /// <summary>The token <c>alongPath</c>.</summary>
    AlongPath = 1,

    /// <summary>A token the schema does not define; the preservation data of the owning object keeps it.</summary>
    Unknown = 2,
}

/// <summary>The node a cycle places at its center; <c>ST_CenterShapeMapping</c> of ECMA-376 Part 1 section 21.4.</summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public enum DiagramCenterShapeMapping
{
    /// <summary>The token <c>none</c>.</summary>
    None = 0,

    /// <summary>The token <c>fNode</c>.</summary>
    FirstNode = 1,

    /// <summary>A token the schema does not define; the preservation data of the owning object keeps it.</summary>
    Unknown = 2,
}

/// <summary>Where a connector bends; <c>ST_BendPoint</c> of ECMA-376 Part 1 section 21.4.</summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public enum DiagramBendPoint
{
    /// <summary>The token <c>beg</c>.</summary>
    Begin = 0,

    /// <summary>The token <c>def</c>.</summary>
    Default = 1,

    /// <summary>The token <c>end</c>.</summary>
    End = 2,

    /// <summary>A token the schema does not define; the preservation data of the owning object keeps it.</summary>
    Unknown = 3,
}

/// <summary>Routing of a connector; <c>ST_ConnectorRouting</c> of ECMA-376 Part 1 section 21.4.</summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public enum DiagramConnectorRouting
{
    /// <summary>The token <c>stra</c>.</summary>
    Straight = 0,

    /// <summary>The token <c>bend</c>.</summary>
    Bend = 1,

    /// <summary>The token <c>curve</c>.</summary>
    Curve = 2,

    /// <summary>The token <c>longCurve</c>.</summary>
    LongCurve = 3,

    /// <summary>A token the schema does not define; the preservation data of the owning object keeps it.</summary>
    Unknown = 4,
}

/// <summary>Arrowhead of a connector end; <c>ST_ArrowheadStyle</c> of ECMA-376 Part 1 section 21.4.</summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public enum DiagramArrowheadStyle
{
    /// <summary>The token <c>auto</c>.</summary>
    Automatic = 0,

    /// <summary>The token <c>arr</c>.</summary>
    Arrow = 1,

    /// <summary>The token <c>noArr</c>.</summary>
    NoArrow = 2,

    /// <summary>A token the schema does not define; the preservation data of the owning object keeps it.</summary>
    Unknown = 3,
}

/// <summary>Dimension of a connector; <c>ST_ConnectorDimension</c> of ECMA-376 Part 1 section 21.4.</summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public enum DiagramConnectorDimension
{
    /// <summary>The token <c>1D</c>.</summary>
    OneDimensional = 0,

    /// <summary>The token <c>2D</c>.</summary>
    TwoDimensional = 1,

    /// <summary>The token <c>cust</c>.</summary>
    Custom = 2,

    /// <summary>A token the schema does not define; the preservation data of the owning object keeps it.</summary>
    Unknown = 3,
}

/// <summary>Connection point of a connector end; <c>ST_ConnectorPoint</c> of ECMA-376 Part 1 section 21.4.</summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public enum DiagramConnectorPoint
{
    /// <summary>The token <c>auto</c>.</summary>
    Automatic = 0,

    /// <summary>The token <c>bCtr</c>.</summary>
    BottomCenter = 1,

    /// <summary>The token <c>ctr</c>.</summary>
    Center = 2,

    /// <summary>The token <c>midL</c>.</summary>
    MiddleLeft = 3,

    /// <summary>The token <c>midR</c>.</summary>
    MiddleRight = 4,

    /// <summary>The token <c>tCtr</c>.</summary>
    TopCenter = 5,

    /// <summary>The token <c>bL</c>.</summary>
    BottomLeft = 6,

    /// <summary>The token <c>bR</c>.</summary>
    BottomRight = 7,

    /// <summary>The token <c>tL</c>.</summary>
    TopLeft = 8,

    /// <summary>The token <c>tR</c>.</summary>
    TopRight = 9,

    /// <summary>The token <c>radial</c>.</summary>
    Radial = 10,

    /// <summary>A token the schema does not define; the preservation data of the owning object keeps it.</summary>
    Unknown = 11,
}

/// <summary>Horizontal alignment of a node in its slot; <c>ST_NodeHorizontalAlignment</c> of ECMA-376 Part 1 section 21.4.</summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public enum DiagramNodeHorizontalAlignment
{
    /// <summary>The token <c>l</c>.</summary>
    Left = 0,

    /// <summary>The token <c>ctr</c>.</summary>
    Center = 1,

    /// <summary>The token <c>r</c>.</summary>
    Right = 2,

    /// <summary>A token the schema does not define; the preservation data of the owning object keeps it.</summary>
    Unknown = 3,
}

/// <summary>Vertical alignment of a node in its slot; <c>ST_NodeVerticalAlignment</c> of ECMA-376 Part 1 section 21.4.</summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public enum DiagramNodeVerticalAlignment
{
    /// <summary>The token <c>t</c>.</summary>
    Top = 0,

    /// <summary>The token <c>mid</c>.</summary>
    Middle = 1,

    /// <summary>The token <c>b</c>.</summary>
    Bottom = 2,

    /// <summary>A token the schema does not define; the preservation data of the owning object keeps it.</summary>
    Unknown = 3,
}

/// <summary>The dimensions that scaling may shrink; <c>ST_FallbackDimension</c> of ECMA-376 Part 1 section 21.4.</summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public enum DiagramFallbackDimension
{
    /// <summary>The token <c>1D</c>.</summary>
    OneDimensional = 0,

    /// <summary>The token <c>2D</c>.</summary>
    TwoDimensional = 1,

    /// <summary>A token the schema does not define; the preservation data of the owning object keeps it.</summary>
    Unknown = 2,
}

/// <summary>Order of text levels; <c>ST_TextDirection</c> of ECMA-376 Part 1 section 21.4.</summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public enum DiagramTextDirection
{
    /// <summary>The token <c>fromT</c>.</summary>
    FromTop = 0,

    /// <summary>The token <c>fromB</c>.</summary>
    FromBottom = 1,

    /// <summary>A token the schema does not define; the preservation data of the owning object keeps it.</summary>
    Unknown = 2,
}

/// <summary>Side of the accent shapes of a pyramid; <c>ST_PyramidAccentPosition</c> of ECMA-376 Part 1 section 21.4.</summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public enum DiagramPyramidAccentPosition
{
    /// <summary>The token <c>bef</c>.</summary>
    Before = 0,

    /// <summary>The token <c>aft</c>.</summary>
    After = 1,

    /// <summary>A token the schema does not define; the preservation data of the owning object keeps it.</summary>
    Unknown = 2,
}

/// <summary>Alignment of the accent text of a pyramid; <c>ST_PyramidAccentTextMargin</c> of ECMA-376 Part 1 section 21.4.</summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public enum DiagramPyramidAccentTextMargin
{
    /// <summary>The token <c>step</c>.</summary>
    Step = 0,

    /// <summary>The token <c>stack</c>.</summary>
    Stack = 1,

    /// <summary>A token the schema does not define; the preservation data of the owning object keeps it.</summary>
    Unknown = 2,
}

/// <summary>Direction of a text block; <c>ST_TextBlockDirection</c> of ECMA-376 Part 1 section 21.4.</summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public enum DiagramTextBlockDirection
{
    /// <summary>The token <c>horz</c>.</summary>
    Horizontal = 0,

    /// <summary>The token <c>vert</c>.</summary>
    Vertical = 1,

    /// <summary>A token the schema does not define; the preservation data of the owning object keeps it.</summary>
    Unknown = 2,
}

/// <summary>Horizontal text anchor; <c>ST_TextAnchorHorizontal</c> of ECMA-376 Part 1 section 21.4.</summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public enum DiagramTextAnchorHorizontal
{
    /// <summary>The token <c>none</c>.</summary>
    None = 0,

    /// <summary>The token <c>ctr</c>.</summary>
    Center = 1,

    /// <summary>A token the schema does not define; the preservation data of the owning object keeps it.</summary>
    Unknown = 2,
}

/// <summary>Vertical text anchor; <c>ST_TextAnchorVertical</c> of ECMA-376 Part 1 section 21.4.</summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public enum DiagramTextAnchorVertical
{
    /// <summary>The token <c>t</c>.</summary>
    Top = 0,

    /// <summary>The token <c>mid</c>.</summary>
    Middle = 1,

    /// <summary>The token <c>b</c>.</summary>
    Bottom = 2,

    /// <summary>A token the schema does not define; the preservation data of the owning object keeps it.</summary>
    Unknown = 3,
}

/// <summary>Alignment of text; <c>ST_DiagramTextAlignment</c> of ECMA-376 Part 1 section 21.4.</summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public enum DiagramTextAlignment
{
    /// <summary>The token <c>l</c>.</summary>
    Left = 0,

    /// <summary>The token <c>ctr</c>.</summary>
    Center = 1,

    /// <summary>The token <c>r</c>.</summary>
    Right = 2,

    /// <summary>A token the schema does not define; the preservation data of the owning object keeps it.</summary>
    Unknown = 3,
}

/// <summary>Automatic rotation of text; <c>ST_AutoTextRotation</c> of ECMA-376 Part 1 section 21.4.</summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public enum DiagramAutoTextRotation
{
    /// <summary>The token <c>none</c>.</summary>
    None = 0,

    /// <summary>The token <c>upr</c>.</summary>
    Upright = 1,

    /// <summary>The token <c>grav</c>.</summary>
    Gravity = 2,

    /// <summary>A token the schema does not define; the preservation data of the owning object keeps it.</summary>
    Unknown = 3,
}

/// <summary>The corner a snake starts at; <c>ST_GrowDirection</c> of ECMA-376 Part 1 section 21.4.</summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public enum DiagramGrowDirection
{
    /// <summary>The token <c>tL</c>.</summary>
    TopLeft = 0,

    /// <summary>The token <c>tR</c>.</summary>
    TopRight = 1,

    /// <summary>The token <c>bL</c>.</summary>
    BottomLeft = 2,

    /// <summary>The token <c>bR</c>.</summary>
    BottomRight = 3,

    /// <summary>A token the schema does not define; the preservation data of the owning object keeps it.</summary>
    Unknown = 4,
}

/// <summary>Whether a snake flows in rows or columns; <c>ST_FlowDirection</c> of ECMA-376 Part 1 section 21.4.</summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public enum DiagramFlowDirection
{
    /// <summary>The token <c>row</c>.</summary>
    Row = 0,

    /// <summary>The token <c>col</c>.</summary>
    Column = 1,

    /// <summary>A token the schema does not define; the preservation data of the owning object keeps it.</summary>
    Unknown = 2,
}

/// <summary>Direction of the following lines of a snake; <c>ST_ContinueDirection</c> of ECMA-376 Part 1 section 21.4.</summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public enum DiagramContinueDirection
{
    /// <summary>The token <c>revDir</c>.</summary>
    ReverseDirection = 0,

    /// <summary>The token <c>sameDir</c>.</summary>
    SameDirection = 1,

    /// <summary>A token the schema does not define; the preservation data of the owning object keeps it.</summary>
    Unknown = 2,
}

/// <summary>How a snake breaks its lines; <c>ST_Breakpoint</c> of ECMA-376 Part 1 section 21.4.</summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public enum DiagramBreakpoint
{
    /// <summary>The token <c>endCnv</c>.</summary>
    EndOfCanvas = 0,

    /// <summary>The token <c>bal</c>.</summary>
    Balanced = 1,

    /// <summary>The token <c>fixed</c>.</summary>
    Fixed = 2,

    /// <summary>A token the schema does not define; the preservation data of the owning object keeps it.</summary>
    Unknown = 3,
}

/// <summary>Placement of an incomplete line; <c>ST_Offset</c> of ECMA-376 Part 1 section 21.4.</summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public enum DiagramOffset
{
    /// <summary>The token <c>ctr</c>.</summary>
    Center = 0,

    /// <summary>The token <c>off</c>.</summary>
    Offset = 1,

    /// <summary>A token the schema does not define; the preservation data of the owning object keeps it.</summary>
    Unknown = 2,
}

/// <summary>Alignment of a hierarchy branch; <c>ST_HierarchyAlignment</c> of ECMA-376 Part 1 section 21.4.</summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public enum DiagramHierarchyAlignment
{
    /// <summary>The token <c>tL</c>.</summary>
    TopLeft = 0,

    /// <summary>The token <c>tR</c>.</summary>
    TopRight = 1,

    /// <summary>The token <c>tCtrCh</c>.</summary>
    TopCenterChild = 2,

    /// <summary>The token <c>tCtrDes</c>.</summary>
    TopCenterDescendants = 3,

    /// <summary>The token <c>bL</c>.</summary>
    BottomLeft = 4,

    /// <summary>The token <c>bR</c>.</summary>
    BottomRight = 5,

    /// <summary>The token <c>bCtrCh</c>.</summary>
    BottomCenterChild = 6,

    /// <summary>The token <c>bCtrDes</c>.</summary>
    BottomCenterDescendants = 7,

    /// <summary>The token <c>lT</c>.</summary>
    LeftTop = 8,

    /// <summary>The token <c>lB</c>.</summary>
    LeftBottom = 9,

    /// <summary>The token <c>lCtrCh</c>.</summary>
    LeftCenterChild = 10,

    /// <summary>The token <c>lCtrDes</c>.</summary>
    LeftCenterDescendants = 11,

    /// <summary>The token <c>rT</c>.</summary>
    RightTop = 12,

    /// <summary>The token <c>rB</c>.</summary>
    RightBottom = 13,

    /// <summary>The token <c>rCtrCh</c>.</summary>
    RightCenterChild = 14,

    /// <summary>The token <c>rCtrDes</c>.</summary>
    RightCenterDescendants = 15,

    /// <summary>A token the schema does not define; the preservation data of the owning object keeps it.</summary>
    Unknown = 16,
}

/// <summary>How a color list spreads over shapes (<c>meth</c>); <c>ST_ClrAppMethod</c> of ECMA-376 Part 1 section 21.4.</summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public enum ColorApplicationMethod
{
    /// <summary>The token <c>span</c>.</summary>
    Span = 0,

    /// <summary>The token <c>cycle</c>.</summary>
    Cycle = 1,

    /// <summary>The token <c>repeat</c>.</summary>
    Repeat = 2,

    /// <summary>A token the schema does not define; the preservation data of the owning object keeps it.</summary>
    Unknown = 3,
}

/// <summary>Direction of hue interpolation (<c>hueDir</c>); <c>ST_HueDir</c> of ECMA-376 Part 1 section 21.4.</summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public enum HueDirection
{
    /// <summary>The token <c>cw</c>.</summary>
    Clockwise = 0,

    /// <summary>The token <c>ccw</c>.</summary>
    CounterClockwise = 1,

    /// <summary>A token the schema does not define; the preservation data of the owning object keeps it.</summary>
    Unknown = 2,
}
