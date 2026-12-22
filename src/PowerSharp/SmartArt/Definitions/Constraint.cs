// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.ComponentModel;

namespace PowerSharp.SmartArt;

/// <summary>A constraint (<c>dgm:constr</c>; SR-SMA-059). The defaults are those of the schema.</summary>
/// <param name="Type">The constrained value (<c>type</c>).</param>
/// <param name="For">The nodes it applies to (<c>for</c>).</param>
/// <param name="ForName">The name of those nodes (<c>forName</c>), or <see langword="null"/>.</param>
/// <param name="PointType">The points it applies to (<c>ptType</c>).</param>
/// <param name="ReferenceType">The referenced value (<c>refType</c>).</param>
/// <param name="ReferenceFor">The referenced nodes (<c>refFor</c>).</param>
/// <param name="ReferenceForName">The name of the referenced nodes (<c>refForName</c>), or <see langword="null"/>.</param>
/// <param name="ReferencePointType">The referenced points (<c>refPtType</c>).</param>
/// <param name="Operator">The comparison (<c>op</c>).</param>
/// <param name="Value">The absolute value (<c>val</c>).</param>
/// <param name="Factor">The factor of the referenced value (<c>fact</c>).</param>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public sealed record Constraint(
    ConstraintType Type,
    ConstraintRelationship For = ConstraintRelationship.Self,
    string? ForName = null,
    ElementTypeFilter PointType = ElementTypeFilter.All,
    ConstraintType ReferenceType = ConstraintType.None,
    ConstraintRelationship ReferenceFor = ConstraintRelationship.Self,
    string? ReferenceForName = null,
    ElementTypeFilter ReferencePointType = ElementTypeFilter.All,
    BoolOperator Operator = BoolOperator.None,
    double Value = 0,
    double Factor = 1)
{
    /// <summary>Gets what the element keeps only to be written back.</summary>
    public DefinitionPreservation Preservation { get; internal init; } = DefinitionPreservation.None;
}

/// <summary>The constraints of a layout node (<c>dgm:constrLst</c>).</summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public sealed class ConstraintListElement : LayoutElement
{
    private readonly IReadOnlyList<Constraint> _constraints = [];

    internal ConstraintListElement()
    {
    }

    /// <summary>Gets the constraints in document order.</summary>
    public IReadOnlyList<Constraint> Constraints
    {
        get => _constraints;
        internal init => _constraints = DefinitionList.Copy(value);
    }
}
