// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.ComponentModel;

namespace PowerSharp.SmartArt;

/// <summary>A choice between branches (<c>dgm:choose</c>; SR-SMA-058).</summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public sealed class ChooseElement : LayoutElement
{
    private readonly IReadOnlyList<IfElement> _branches = [];

    internal ChooseElement()
    {
    }

    /// <summary>Gets the name (<c>@name</c>), or <see langword="null"/> when absent.</summary>
    public string? Name { get; internal init; }

    /// <summary>Gets the <c>dgm:if</c> branches in document order.</summary>
    public IReadOnlyList<IfElement> Branches
    {
        get => _branches;
        internal init => _branches = DefinitionList.Copy(value);
    }

    /// <summary>Gets the <c>dgm:else</c> branch, or <see langword="null"/>.</summary>
    public ElseElement? Else { get; internal init; }
}

/// <summary>A conditional branch (<c>dgm:if</c>; SR-SMA-058).</summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public sealed class IfElement
{
    private readonly IReadOnlyList<LayoutElement> _children = [];

    internal IfElement()
    {
    }

    /// <summary>Gets the name (<c>@name</c>), or <see langword="null"/> when absent.</summary>
    public string? Name { get; internal init; }

    /// <summary>Gets the iteration that selects the points the function looks at.</summary>
    public Iteration Iteration { get; internal init; }

    /// <summary>Gets the function (<c>@func</c>).</summary>
    public FunctionType Function { get; internal init; }

    /// <summary>Gets the variable of the function (<c>@arg</c>), or <see langword="null"/> when absent.</summary>
    public LayoutVariableKind? Argument { get; internal init; }

    /// <summary>Gets the comparison (<c>@op</c>).</summary>
    public FunctionOperator Operator { get; internal init; }

    /// <summary>Gets the compared value as written (<c>@val</c>): an integer, a boolean or a token.</summary>
    public string Value { get; internal init; } = string.Empty;

    /// <summary>Gets the children in document order.</summary>
    public IReadOnlyList<LayoutElement> Children
    {
        get => _children;
        internal init => _children = DefinitionList.Copy(value);
    }

    /// <summary>Gets what the element keeps only to be written back.</summary>
    public DefinitionPreservation Preservation { get; internal init; } = DefinitionPreservation.None;
}

/// <summary>The branch taken when no <c>dgm:if</c> applies (<c>dgm:else</c>; SR-SMA-058).</summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public sealed class ElseElement
{
    private readonly IReadOnlyList<LayoutElement> _children = [];

    internal ElseElement()
    {
    }

    /// <summary>Gets the name (<c>@name</c>), or <see langword="null"/> when absent.</summary>
    public string? Name { get; internal init; }

    /// <summary>Gets the children in document order.</summary>
    public IReadOnlyList<LayoutElement> Children
    {
        get => _children;
        internal init => _children = DefinitionList.Copy(value);
    }

    /// <summary>Gets what the element keeps only to be written back.</summary>
    public DefinitionPreservation Preservation { get; internal init; } = DefinitionPreservation.None;
}
