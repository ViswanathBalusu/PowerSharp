// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.ComponentModel;

namespace PowerSharp.SmartArt;

/// <summary>The points an iteration or constraint keeps (<c>ptType</c>); <c>ST_ElementType</c> of ECMA-376 Part 1 section 21.4.</summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public enum ElementTypeFilter
{
    /// <summary>The token <c>all</c>.</summary>
    All = 0,

    /// <summary>The token <c>doc</c>.</summary>
    Document = 1,

    /// <summary>The token <c>node</c>.</summary>
    Node = 2,

    /// <summary>The token <c>norm</c>.</summary>
    Normal = 3,

    /// <summary>The token <c>nonNorm</c>.</summary>
    NonNormal = 4,

    /// <summary>The token <c>asst</c>.</summary>
    Assistant = 5,

    /// <summary>The token <c>nonAsst</c>.</summary>
    NonAssistant = 6,

    /// <summary>The token <c>parTrans</c>.</summary>
    ParentTransition = 7,

    /// <summary>The token <c>pres</c>.</summary>
    Presentation = 8,

    /// <summary>The token <c>sibTrans</c>.</summary>
    SiblingTransition = 9,

    /// <summary>A token the schema does not define; the preservation data of the owning object keeps it.</summary>
    Unknown = 10,
}
