// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.ComponentModel;

namespace PowerSharp.SmartArt;

/// <summary>A layout node (<c>dgm:layoutNode</c>; SR-SMA-053).</summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public sealed class LayoutNode : LayoutElement
{
    private readonly IReadOnlyList<LayoutElement> _children = [];

    internal LayoutNode()
    {
    }

    /// <summary>Gets the name (<c>@name</c>); empty when absent.</summary>
    public string Name { get; internal init; } = string.Empty;

    /// <summary>Gets the style label (<c>@styleLbl</c>), or <see langword="null"/> when absent.</summary>
    public string? StyleLabel { get; internal init; }

    /// <summary>Gets the z-order of the children (<c>@chOrder</c>).</summary>
    public ChildOrder ChildOrder { get; internal init; }

    /// <summary>Gets the node that this one moves with (<c>@moveWith</c>), or <see langword="null"/> when absent.</summary>
    public string? MoveWith { get; internal init; }

    /// <summary>Gets the children in document order.</summary>
    public IReadOnlyList<LayoutElement> Children
    {
        get => _children;
        internal init => _children = DefinitionList.Copy(value);
    }
}
