// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.ComponentModel;

namespace PowerSharp.SmartArt;

/// <summary>The value that a constraint or rule sets (<c>dgm:constr@type</c>); <c>ST_ConstraintType</c> of ECMA-376 Part 1 section 21.4.</summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public enum ConstraintType
{
    /// <summary>The token <c>none</c>.</summary>
    None = 0,

    /// <summary>The token <c>alignOff</c>.</summary>
    AlignmentOffset = 1,

    /// <summary>The token <c>begMarg</c>.</summary>
    BeginMargin = 2,

    /// <summary>The token <c>bendDist</c>.</summary>
    BendDistance = 3,

    /// <summary>The token <c>begPad</c>.</summary>
    BeginPadding = 4,

    /// <summary>The token <c>b</c>.</summary>
    Bottom = 5,

    /// <summary>The token <c>bMarg</c>.</summary>
    BottomMargin = 6,

    /// <summary>The token <c>bOff</c>.</summary>
    BottomOffset = 7,

    /// <summary>The token <c>ctrX</c>.</summary>
    CenterX = 8,

    /// <summary>The token <c>ctrXOff</c>.</summary>
    CenterXOffset = 9,

    /// <summary>The token <c>ctrY</c>.</summary>
    CenterY = 10,

    /// <summary>The token <c>ctrYOff</c>.</summary>
    CenterYOffset = 11,

    /// <summary>The token <c>connDist</c>.</summary>
    ConnectorDistance = 12,

    /// <summary>The token <c>diam</c>.</summary>
    Diameter = 13,

    /// <summary>The token <c>endMarg</c>.</summary>
    EndMargin = 14,

    /// <summary>The token <c>endPad</c>.</summary>
    EndPadding = 15,

    /// <summary>The token <c>h</c>.</summary>
    Height = 16,

    /// <summary>The token <c>hArH</c>.</summary>
    ArrowheadHeight = 17,

    /// <summary>The token <c>hOff</c>.</summary>
    HeightOffset = 18,

    /// <summary>The token <c>l</c>.</summary>
    Left = 19,

    /// <summary>The token <c>lMarg</c>.</summary>
    LeftMargin = 20,

    /// <summary>The token <c>lOff</c>.</summary>
    LeftOffset = 21,

    /// <summary>The token <c>r</c>.</summary>
    Right = 22,

    /// <summary>The token <c>rMarg</c>.</summary>
    RightMargin = 23,

    /// <summary>The token <c>rOff</c>.</summary>
    RightOffset = 24,

    /// <summary>The token <c>primFontSz</c>.</summary>
    PrimaryFontSize = 25,

    /// <summary>The token <c>pyraAcctRatio</c>.</summary>
    PyramidAccentRatio = 26,

    /// <summary>The token <c>secFontSz</c>.</summary>
    SecondaryFontSize = 27,

    /// <summary>The token <c>sibSp</c>.</summary>
    SiblingSpacing = 28,

    /// <summary>The token <c>secSibSp</c>.</summary>
    SecondarySiblingSpacing = 29,

    /// <summary>The token <c>sp</c>.</summary>
    Spacing = 30,

    /// <summary>The token <c>stemThick</c>.</summary>
    StemThickness = 31,

    /// <summary>The token <c>t</c>.</summary>
    Top = 32,

    /// <summary>The token <c>tMarg</c>.</summary>
    TopMargin = 33,

    /// <summary>The token <c>tOff</c>.</summary>
    TopOffset = 34,

    /// <summary>The token <c>userA</c>.</summary>
    UserA = 35,

    /// <summary>The token <c>userB</c>.</summary>
    UserB = 36,

    /// <summary>The token <c>userC</c>.</summary>
    UserC = 37,

    /// <summary>The token <c>userD</c>.</summary>
    UserD = 38,

    /// <summary>The token <c>userE</c>.</summary>
    UserE = 39,

    /// <summary>The token <c>userF</c>.</summary>
    UserF = 40,

    /// <summary>The token <c>userG</c>.</summary>
    UserG = 41,

    /// <summary>The token <c>userH</c>.</summary>
    UserH = 42,

    /// <summary>The token <c>userI</c>.</summary>
    UserI = 43,

    /// <summary>The token <c>userJ</c>.</summary>
    UserJ = 44,

    /// <summary>The token <c>userK</c>.</summary>
    UserK = 45,

    /// <summary>The token <c>userL</c>.</summary>
    UserL = 46,

    /// <summary>The token <c>userM</c>.</summary>
    UserM = 47,

    /// <summary>The token <c>userN</c>.</summary>
    UserN = 48,

    /// <summary>The token <c>userO</c>.</summary>
    UserO = 49,

    /// <summary>The token <c>userP</c>.</summary>
    UserP = 50,

    /// <summary>The token <c>userQ</c>.</summary>
    UserQ = 51,

    /// <summary>The token <c>userR</c>.</summary>
    UserR = 52,

    /// <summary>The token <c>userS</c>.</summary>
    UserS = 53,

    /// <summary>The token <c>userT</c>.</summary>
    UserT = 54,

    /// <summary>The token <c>userU</c>.</summary>
    UserU = 55,

    /// <summary>The token <c>userV</c>.</summary>
    UserV = 56,

    /// <summary>The token <c>userW</c>.</summary>
    UserW = 57,

    /// <summary>The token <c>userX</c>.</summary>
    UserX = 58,

    /// <summary>The token <c>userY</c>.</summary>
    UserY = 59,

    /// <summary>The token <c>userZ</c>.</summary>
    UserZ = 60,

    /// <summary>The token <c>w</c>.</summary>
    Width = 61,

    /// <summary>The token <c>wArH</c>.</summary>
    ArrowheadWidth = 62,

    /// <summary>The token <c>wOff</c>.</summary>
    WidthOffset = 63,

    /// <summary>A token the schema does not define; the preservation data of the owning object keeps it.</summary>
    Unknown = 64,
}

/// <summary>The layout nodes a constraint applies to (<c>for</c>, <c>refFor</c>); <c>ST_ConstraintRelationship</c> of ECMA-376 Part 1 section 21.4.</summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public enum ConstraintRelationship
{
    /// <summary>The token <c>self</c>.</summary>
    Self = 0,

    /// <summary>The token <c>ch</c>.</summary>
    Child = 1,

    /// <summary>The token <c>des</c>.</summary>
    Descendant = 2,

    /// <summary>A token the schema does not define; the preservation data of the owning object keeps it.</summary>
    Unknown = 3,
}

/// <summary>The comparison of a constraint (<c>dgm:constr@op</c>); <c>ST_BoolOperator</c> of ECMA-376 Part 1 section 21.4.</summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public enum BoolOperator
{
    /// <summary>The token <c>none</c>.</summary>
    None = 0,

    /// <summary>The token <c>equ</c>.</summary>
    Equal = 1,

    /// <summary>The token <c>gte</c>.</summary>
    GreaterThanOrEqual = 2,

    /// <summary>The token <c>lte</c>.</summary>
    LessThanOrEqual = 3,

    /// <summary>A token the schema does not define; the preservation data of the owning object keeps it.</summary>
    Unknown = 4,
}
