// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.ComponentModel;

namespace PowerSharp.SmartArt;

/// <summary>The function of a <c>dgm:if</c>; <c>ST_FunctionType</c> of ECMA-376 Part 1 section 21.4.</summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public enum FunctionType
{
    /// <summary>The token <c>cnt</c>.</summary>
    Count = 0,

    /// <summary>The token <c>pos</c>.</summary>
    Position = 1,

    /// <summary>The token <c>revPos</c>.</summary>
    ReversePosition = 2,

    /// <summary>The token <c>posEven</c>.</summary>
    PositionEven = 3,

    /// <summary>The token <c>posOdd</c>.</summary>
    PositionOdd = 4,

    /// <summary>The token <c>var</c>.</summary>
    Variable = 5,

    /// <summary>The token <c>depth</c>.</summary>
    Depth = 6,

    /// <summary>The token <c>maxDepth</c>.</summary>
    MaxDepth = 7,

    /// <summary>A token the schema does not define; the preservation data of the owning object keeps it.</summary>
    Unknown = 8,
}

/// <summary>The comparison of a <c>dgm:if</c>; <c>ST_FunctionOperator</c> of ECMA-376 Part 1 section 21.4.</summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public enum FunctionOperator
{
    /// <summary>The token <c>equ</c>.</summary>
    Equal = 0,

    /// <summary>The token <c>neq</c>.</summary>
    NotEqual = 1,

    /// <summary>The token <c>gt</c>.</summary>
    GreaterThan = 2,

    /// <summary>The token <c>lt</c>.</summary>
    LessThan = 3,

    /// <summary>The token <c>gte</c>.</summary>
    GreaterThanOrEqual = 4,

    /// <summary>The token <c>lte</c>.</summary>
    LessThanOrEqual = 5,

    /// <summary>A token the schema does not define; the preservation data of the owning object keeps it.</summary>
    Unknown = 6,
}

/// <summary>The variable a <c>dgm:if</c> reads (<c>arg</c>); <c>ST_VariableType</c> of ECMA-376 Part 1 section 21.4.</summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public enum LayoutVariableKind
{
    /// <summary>The token <c>none</c>.</summary>
    None = 0,

    /// <summary>The token <c>orgChart</c>.</summary>
    OrgChart = 1,

    /// <summary>The token <c>chMax</c>.</summary>
    ChildMax = 2,

    /// <summary>The token <c>chPref</c>.</summary>
    ChildPreferred = 3,

    /// <summary>The token <c>bulEnabled</c>.</summary>
    BulletEnabled = 4,

    /// <summary>The token <c>dir</c>.</summary>
    Direction = 5,

    /// <summary>The token <c>hierBranch</c>.</summary>
    HierarchyBranch = 6,

    /// <summary>The token <c>animOne</c>.</summary>
    AnimateOne = 7,

    /// <summary>The token <c>animLvl</c>.</summary>
    AnimateLevel = 8,

    /// <summary>The token <c>resizeHandles</c>.</summary>
    ResizeHandles = 9,

    /// <summary>A token the schema does not define; the preservation data of the owning object keeps it.</summary>
    Unknown = 10,
}

/// <summary>The value of the <c>dir</c> variable; <c>ST_Direction</c> of ECMA-376 Part 1 section 21.4.</summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public enum LayoutDirection
{
    /// <summary>The token <c>norm</c>.</summary>
    Normal = 0,

    /// <summary>The token <c>rev</c>.</summary>
    Reversed = 1,

    /// <summary>A token the schema does not define; the preservation data of the owning object keeps it.</summary>
    Unknown = 2,
}

/// <summary>The value of the <c>hierBranch</c> variable; <c>ST_HierBranchStyle</c> of ECMA-376 Part 1 section 21.4.</summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public enum OrgChartBranchStyle
{
    /// <summary>The token <c>std</c>.</summary>
    Standard = 0,

    /// <summary>The token <c>hang</c>.</summary>
    BothHanging = 1,

    /// <summary>The token <c>l</c>.</summary>
    LeftHanging = 2,

    /// <summary>The token <c>r</c>.</summary>
    RightHanging = 3,

    /// <summary>The token <c>init</c>.</summary>
    Initial = 4,

    /// <summary>A token the schema does not define; the preservation data of the owning object keeps it.</summary>
    Unknown = 5,
}

/// <summary>The value of the <c>animOne</c> variable; <c>ST_AnimOneStr</c> of ECMA-376 Part 1 section 21.4.</summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public enum AnimateOne
{
    /// <summary>The token <c>none</c>.</summary>
    None = 0,

    /// <summary>The token <c>one</c>.</summary>
    One = 1,

    /// <summary>The token <c>branch</c>.</summary>
    Branch = 2,

    /// <summary>A token the schema does not define; the preservation data of the owning object keeps it.</summary>
    Unknown = 3,
}

/// <summary>The value of the <c>animLvl</c> variable; <c>ST_AnimLvlStr</c> of ECMA-376 Part 1 section 21.4.</summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public enum AnimateLevel
{
    /// <summary>The token <c>none</c>.</summary>
    None = 0,

    /// <summary>The token <c>lvl</c>.</summary>
    Level = 1,

    /// <summary>The token <c>ctr</c>.</summary>
    Center = 2,

    /// <summary>A token the schema does not define; the preservation data of the owning object keeps it.</summary>
    Unknown = 3,
}

/// <summary>The value of the <c>resizeHandles</c> variable; <c>ST_ResizeHandlesStr</c> of ECMA-376 Part 1 section 21.4.</summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public enum ResizeHandles
{
    /// <summary>The token <c>exact</c>.</summary>
    Exact = 0,

    /// <summary>The token <c>rel</c>.</summary>
    Relative = 1,

    /// <summary>A token the schema does not define; the preservation data of the owning object keeps it.</summary>
    Unknown = 2,
}
