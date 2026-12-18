// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text;

namespace PowerSharp.Formatting;

// The container of an effect DAG (a:effectDag, a:cont; spec 10 section 3.3, FR-FMT-129, FR-FMT-150). T10.03.04 needs only the container
// itself, because AlphaModulateEffect holds one; T10.03.03 adds the concrete DagEffect records of every EG_Effect element and the
// mapping. The container is immutable: the child list is copied when it is created and compared by element.

/// <summary>How the children of an <see cref="EffectContainer"/> combine (<c>ST_EffectContainerType</c>).</summary>
public enum EffectContainerType
{
    /// <summary>The children are siblings: each works on the same input and their results are merged (<c>sib</c>, the schema default).</summary>
    Sibling = 0,

    /// <summary>The children form a tree: each child works on the result of the one before it (<c>tree</c>).</summary>
    Tree = 1,
}

/// <summary>
/// One child of an <see cref="EffectContainer"/>: an effect, a nested container or a reference of the <c>EG_Effect</c> group. The
/// concrete records are added with the effect DAG model (T10.03.03); the base constructor is not accessible outside the assembly.
/// </summary>
[ModelHierarchy]
public abstract record DagEffect
{
    private protected DagEffect()
    {
    }
}

/// <summary>
/// An effect container (<c>a:cont</c> or the root of <c>a:effectDag</c>): the children of <c>EG_Effect</c> in document order, how they
/// combine and an optional name.
/// </summary>
public sealed record EffectContainer
{
    private readonly IReadOnlyList<DagEffect> _children;

    /// <summary>Initializes an effect container.</summary>
    /// <param name="type">How the children combine (<c>type</c>); <see cref="EffectContainerType.Sibling"/> when the attribute is absent.</param>
    /// <param name="name">The optional name (<c>name</c>), or <see langword="null"/> when the file declares none.</param>
    /// <param name="children">The children in document order, or <see langword="null"/> for none. The list is copied.</param>
    /// <exception cref="ArgumentException"><paramref name="children"/> has a <see langword="null"/> element.</exception>
    public EffectContainer(EffectContainerType type = EffectContainerType.Sibling, string? name = null, IReadOnlyList<DagEffect>? children = null)
    {
        Type = type;
        Name = name;
        _children = ValueLists.Copy(children, nameof(children));
    }

    /// <summary>Gets how the children combine.</summary>
    public EffectContainerType Type { get; init; }

    /// <summary>Gets the optional name, or <see langword="null"/> when the file declares none.</summary>
    public string? Name { get; init; }

    /// <summary>Gets the children in document order.</summary>
    /// <exception cref="ArgumentNullException">The value assigned in an object initializer or <see langword="with"/> expression is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The value assigned has a <see langword="null"/> element.</exception>
    public IReadOnlyList<DagEffect> Children
    {
        get => _children;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            _children = ValueLists.Copy(value, nameof(value));
        }
    }

    /// <summary>Deconstructs the container into its members.</summary>
    /// <param name="type">How the children combine.</param>
    /// <param name="name">The name.</param>
    /// <param name="children">The children.</param>
    public void Deconstruct(out EffectContainerType type, out string? name, out IReadOnlyList<DagEffect> children)
    {
        type = Type;
        name = Name;
        children = _children;
    }

    /// <summary>Tells whether another container has equal members; the children are compared element by element.</summary>
    /// <param name="other">The container to compare with.</param>
    /// <returns><see langword="true"/> when all members are equal.</returns>
    public bool Equals(EffectContainer? other)
    {
        return other is not null
            && Type == other.Type
            && string.Equals(Name, other.Name, StringComparison.Ordinal)
            && ValueLists.SequenceEqual(_children, other._children);
    }

    /// <summary>Gets a hash code over the members that <see cref="Equals(EffectContainer)"/> compares.</summary>
    /// <returns>The hash code.</returns>
    public override int GetHashCode()
    {
        return HashCode.Combine(Type, Name, ValueLists.GetHashCode(_children));
    }

    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("Type = ").Append(Type)
            .Append(", Name = ").Append(Name ?? "null")
            .Append(", Children = ").Append(_children.Count);
        return true;
    }
}
