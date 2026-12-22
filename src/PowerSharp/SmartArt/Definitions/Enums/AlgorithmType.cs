// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.ComponentModel;

namespace PowerSharp.SmartArt;

/// <summary>The placement algorithm of a layout node (<c>dgm:alg@type</c>); <c>ST_AlgorithmType</c> of ECMA-376 Part 1 section 21.4.</summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public enum AlgorithmType
{
    /// <summary>The token <c>composite</c>.</summary>
    Composite = 0,

    /// <summary>The token <c>conn</c>.</summary>
    Connector = 1,

    /// <summary>The token <c>cycle</c>.</summary>
    Cycle = 2,

    /// <summary>The token <c>hierChild</c>.</summary>
    HierarchyChild = 3,

    /// <summary>The token <c>hierRoot</c>.</summary>
    HierarchyRoot = 4,

    /// <summary>The token <c>pyra</c>.</summary>
    Pyramid = 5,

    /// <summary>The token <c>lin</c>.</summary>
    Linear = 6,

    /// <summary>The token <c>sp</c>.</summary>
    Space = 7,

    /// <summary>The token <c>tx</c>.</summary>
    Text = 8,

    /// <summary>The token <c>snake</c>.</summary>
    Snake = 9,

    /// <summary>A token the schema does not define; the preservation data of the owning object keeps it.</summary>
    Unknown = 10,
}

/// <summary>The z-order of the children of a layout node (<c>dgm:layoutNode@chOrder</c>); <c>ST_ChildOrderType</c> of ECMA-376 Part 1 section 21.4.</summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public enum ChildOrder
{
    /// <summary>The token <c>b</c>.</summary>
    Bottom = 0,

    /// <summary>The token <c>t</c>.</summary>
    Top = 1,

    /// <summary>A token the schema does not define; the preservation data of the owning object keeps it.</summary>
    Unknown = 2,
}

/// <summary>The non-preset shape types of <c>dgm:shape@type</c>; <c>ST_OutputShapeType</c> of ECMA-376 Part 1 section 21.4.</summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public enum OutputShapeType
{
    /// <summary>The token <c>none</c>.</summary>
    None = 0,

    /// <summary>The token <c>conn</c>.</summary>
    Connector = 1,

    /// <summary>A token the schema does not define; the preservation data of the owning object keeps it.</summary>
    Unknown = 2,
}
