// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.ComponentModel;

namespace PowerSharp.SmartArt;

/// <summary>A loop over data points (<c>dgm:forEach</c>; SR-SMA-057).</summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public sealed class ForEachElement : LayoutElement
{
    private readonly IReadOnlyList<LayoutElement> _children = [];

    internal ForEachElement()
    {
    }

    /// <summary>Gets the name (<c>@name</c>), or <see langword="null"/> when absent.</summary>
    public string? Name { get; internal init; }

    /// <summary>Gets the name of the reused loop (<c>@ref</c>), or <see langword="null"/> when absent.</summary>
    public string? Ref { get; internal init; }

    /// <summary>Gets the iteration that selects the points.</summary>
    public Iteration Iteration { get; internal init; }

    /// <summary>Gets the children in document order.</summary>
    public IReadOnlyList<LayoutElement> Children
    {
        get => _children;
        internal init => _children = DefinitionList.Copy(value);
    }
}
