// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.ComponentModel;

namespace PowerSharp.SmartArt;

/// <summary>A rule (<c>dgm:rule</c>; SR-SMA-060). An absent number is <see cref="double.NaN"/>.</summary>
/// <param name="Type">The value that may change (<c>type</c>).</param>
/// <param name="For">The nodes it applies to (<c>for</c>).</param>
/// <param name="ForName">The name of those nodes (<c>forName</c>), or <see langword="null"/>.</param>
/// <param name="PointType">The points it applies to (<c>ptType</c>).</param>
/// <param name="Value">The limit (<c>val</c>).</param>
/// <param name="Factor">The limit as a factor (<c>fact</c>).</param>
/// <param name="Max">The maximum (<c>max</c>).</param>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public sealed record Rule(
    ConstraintType Type,
    ConstraintRelationship For = ConstraintRelationship.Self,
    string? ForName = null,
    ElementTypeFilter PointType = ElementTypeFilter.All,
    double Value = double.NaN,
    double Factor = double.NaN,
    double Max = double.NaN)
{
    /// <summary>Gets what the element keeps only to be written back.</summary>
    public DefinitionPreservation Preservation { get; internal init; } = DefinitionPreservation.None;
}

/// <summary>The rules of a layout node (<c>dgm:ruleLst</c>).</summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public sealed class RuleListElement : LayoutElement
{
    private readonly IReadOnlyList<Rule> _rules = [];

    internal RuleListElement()
    {
    }

    /// <summary>Gets the rules in document order.</summary>
    public IReadOnlyList<Rule> Rules
    {
        get => _rules;
        internal init => _rules = DefinitionList.Copy(value);
    }
}
