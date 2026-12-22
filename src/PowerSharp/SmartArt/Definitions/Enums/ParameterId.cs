// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.ComponentModel;

namespace PowerSharp.SmartArt;

/// <summary>The identifier of an algorithm parameter (<c>dgm:param@type</c>); <c>ST_ParameterId</c> of ECMA-376 Part 1 section 21.4.</summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public enum ParameterId
{
    /// <summary>The token <c>horzAlign</c>.</summary>
    HorizontalAlignment = 0,

    /// <summary>The token <c>vertAlign</c>.</summary>
    VerticalAlignment = 1,

    /// <summary>The token <c>chDir</c>.</summary>
    ChildDirection = 2,

    /// <summary>The token <c>chAlign</c>.</summary>
    ChildAlignment = 3,

    /// <summary>The token <c>secChAlign</c>.</summary>
    SecondaryChildAlignment = 4,

    /// <summary>The token <c>linDir</c>.</summary>
    LinearDirection = 5,

    /// <summary>The token <c>secLinDir</c>.</summary>
    SecondaryLinearDirection = 6,

    /// <summary>The token <c>stElem</c>.</summary>
    StartingElement = 7,

    /// <summary>The token <c>bendPt</c>.</summary>
    BendPoint = 8,

    /// <summary>The token <c>connRout</c>.</summary>
    ConnectorRouting = 9,

    /// <summary>The token <c>begSty</c>.</summary>
    BeginArrowheadStyle = 10,

    /// <summary>The token <c>endSty</c>.</summary>
    EndArrowheadStyle = 11,

    /// <summary>The token <c>dim</c>.</summary>
    ConnectorDimension = 12,

    /// <summary>The token <c>rotPath</c>.</summary>
    RotationPath = 13,

    /// <summary>The token <c>ctrShpMap</c>.</summary>
    CenterShapeMapping = 14,

    /// <summary>The token <c>nodeHorzAlign</c>.</summary>
    NodeHorizontalAlignment = 15,

    /// <summary>The token <c>nodeVertAlign</c>.</summary>
    NodeVerticalAlignment = 16,

    /// <summary>The token <c>fallback</c>.</summary>
    Fallback = 17,

    /// <summary>The token <c>txDir</c>.</summary>
    TextDirection = 18,

    /// <summary>The token <c>pyraAcctPos</c>.</summary>
    PyramidAccentPosition = 19,

    /// <summary>The token <c>pyraAcctTxMar</c>.</summary>
    PyramidAccentTextMargin = 20,

    /// <summary>The token <c>txBlDir</c>.</summary>
    TextBlockDirection = 21,

    /// <summary>The token <c>txAnchorHorz</c>.</summary>
    TextAnchorHorizontal = 22,

    /// <summary>The token <c>txAnchorVert</c>.</summary>
    TextAnchorVertical = 23,

    /// <summary>The token <c>txAnchorHorzCh</c>.</summary>
    TextAnchorHorizontalChildren = 24,

    /// <summary>The token <c>txAnchorVertCh</c>.</summary>
    TextAnchorVerticalChildren = 25,

    /// <summary>The token <c>parTxLTRAlign</c>.</summary>
    ParentTextLeftToRightAlignment = 26,

    /// <summary>The token <c>parTxRTLAlign</c>.</summary>
    ParentTextRightToLeftAlignment = 27,

    /// <summary>The token <c>shpTxLTRAlignCh</c>.</summary>
    ShapeTextLeftToRightAlignmentChildren = 28,

    /// <summary>The token <c>shpTxRTLAlignCh</c>.</summary>
    ShapeTextRightToLeftAlignmentChildren = 29,

    /// <summary>The token <c>autoTxRot</c>.</summary>
    AutoTextRotation = 30,

    /// <summary>The token <c>grDir</c>.</summary>
    GrowDirection = 31,

    /// <summary>The token <c>flowDir</c>.</summary>
    FlowDirection = 32,

    /// <summary>The token <c>contDir</c>.</summary>
    ContinueDirection = 33,

    /// <summary>The token <c>bkpt</c>.</summary>
    Breakpoint = 34,

    /// <summary>The token <c>off</c>.</summary>
    Offset = 35,

    /// <summary>The token <c>hierAlign</c>.</summary>
    HierarchyAlignment = 36,

    /// <summary>The token <c>bkPtFixedVal</c>.</summary>
    BreakpointFixedValue = 37,

    /// <summary>The token <c>stBulletLvl</c>.</summary>
    StartBulletLevel = 38,

    /// <summary>The token <c>stAng</c>.</summary>
    StartAngle = 39,

    /// <summary>The token <c>spanAng</c>.</summary>
    SpanAngle = 40,

    /// <summary>The token <c>ar</c>.</summary>
    AspectRatio = 41,

    /// <summary>The token <c>lnSpPar</c>.</summary>
    LineSpacingParent = 42,

    /// <summary>The token <c>lnSpAfParP</c>.</summary>
    LineSpacingAfterParentParagraph = 43,

    /// <summary>The token <c>lnSpCh</c>.</summary>
    LineSpacingChildren = 44,

    /// <summary>The token <c>lnSpAfChP</c>.</summary>
    LineSpacingAfterChildParagraph = 45,

    /// <summary>The token <c>rtShortDist</c>.</summary>
    RouteShortestDistance = 46,

    /// <summary>The token <c>alignTx</c>.</summary>
    AlignText = 47,

    /// <summary>The token <c>pyraLvlNode</c>.</summary>
    PyramidLevelNode = 48,

    /// <summary>The token <c>pyraAcctBkgdNode</c>.</summary>
    PyramidAccentBackgroundNode = 49,

    /// <summary>The token <c>pyraAcctTxNode</c>.</summary>
    PyramidAccentTextNode = 50,

    /// <summary>The token <c>srcNode</c>.</summary>
    SourceNode = 51,

    /// <summary>The token <c>dstNode</c>.</summary>
    DestinationNode = 52,

    /// <summary>The token <c>begPts</c>.</summary>
    BeginPoints = 53,

    /// <summary>The token <c>endPts</c>.</summary>
    EndPoints = 54,

    /// <summary>A token the schema does not define; the preservation data of the owning object keeps it.</summary>
    Unknown = 55,
}
