// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.ComponentModel;

namespace PowerSharp.SmartArt;

/// <summary>A navigation step of an iteration (<c>axis</c>); <c>ST_AxisType</c> of ECMA-376 Part 1 section 21.4.</summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public enum AxisType
{
    /// <summary>The token <c>self</c>.</summary>
    Self = 0,

    /// <summary>The token <c>ch</c>.</summary>
    Child = 1,

    /// <summary>The token <c>des</c>.</summary>
    Descendant = 2,

    /// <summary>The token <c>desOrSelf</c>.</summary>
    DescendantOrSelf = 3,

    /// <summary>The token <c>par</c>.</summary>
    Parent = 4,

    /// <summary>The token <c>ancst</c>.</summary>
    Ancestor = 5,

    /// <summary>The token <c>ancstOrSelf</c>.</summary>
    AncestorOrSelf = 6,

    /// <summary>The token <c>followSib</c>.</summary>
    FollowingSibling = 7,

    /// <summary>The token <c>precedSib</c>.</summary>
    PrecedingSibling = 8,

    /// <summary>The token <c>follow</c>.</summary>
    Following = 9,

    /// <summary>The token <c>preced</c>.</summary>
    Preceding = 10,

    /// <summary>The token <c>root</c>.</summary>
    Root = 11,

    /// <summary>The token <c>none</c>.</summary>
    None = 12,

    /// <summary>A token the schema does not define; the preservation data of the owning object keeps it.</summary>
    Unknown = 13,
}
