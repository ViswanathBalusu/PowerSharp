// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text;

namespace PowerSharp.Formatting;

// The container of an effect DAG (a:effectDag, a:cont; spec 10 section 3.3, FR-FMT-129, FR-FMT-150), which AlphaModulateEffect holds too. The
// records of the children are in EffectDag.cs. The container is immutable: the child list is copied when it is created and compared by element.

/// <summary>How the children of an <see cref="EffectContainer"/> combine (<c>ST_EffectContainerType</c>).</summary>
/// <remarks>Maps to ST_EffectContainerType (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
public enum EffectContainerType
{
    /// <summary>The children are siblings: each works on the same input and their results are merged (<c>sib</c>, the schema default).</summary>
    /// <remarks>A value of ST_EffectContainerType (ECMA-376 Part 1).</remarks>
    Sibling = 0,

    /// <summary>The children form a tree: each child works on the result of the one before it (<c>tree</c>).</summary>
    /// <remarks>A value of ST_EffectContainerType (ECMA-376 Part 1).</remarks>
    Tree = 1,
}

/// <summary>
/// One child of an <see cref="EffectContainer"/> (the <c>EG_Effect</c> group, SR-FMT-070). The sealed records that derive from this closed base are
/// <see cref="DagContainer"/> (<c>a:cont</c>), <see cref="DagEffectReference"/> (<c>a:effect</c>), <see cref="DagListEffect"/> (the eight effects that
/// <c>a:effectLst</c> also has), <see cref="DagImageEffect"/> (the effects that <c>a:blip</c> also has), <see cref="DagAlphaOutset"/>,
/// <see cref="DagBlend"/>, <see cref="DagFill"/>, <see cref="DagRelativeOffset"/> and <see cref="DagTransform"/>.
/// </summary>
/// <remarks>Maps to the effects of DrawingML (<c>a:effectLst</c>, <c>a:effectDag</c>) (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
[ModelHierarchy]
public abstract record DagEffect
{
    private protected DagEffect()
    {
    }

    // How many containers are nested inside the effect: the depth of the container it holds, 0 when it holds none.
    internal virtual int ContainerDepth => 0;
}

/// <summary>
/// An effect container (<c>a:cont</c> or the root of <c>a:effectDag</c>): the children of <c>EG_Effect</c> in document order, how they
/// combine and an optional name.
/// </summary>
/// <remarks>
/// Containers nest at most 32 deep (<c>MaxEffectDagDepth</c> of spec 10 section 8), those inside the effects of a picture fill included: a container that
/// would be deeper cannot be created, so that code that walks the tree needs no limit of its own.
/// </remarks>
public sealed record EffectContainer
{
    /// <summary>
    /// The most containers that nest, the outermost included (<c>MaxEffectDagDepth</c> of spec 10 section 8). The generated resource limits of chapter 05 have no member
    /// for it yet, so it is a constant until they have.
    /// </summary>
    /// <remarks>Part of the mapping of CT_EffectContainer (ECMA-376 Part 1).</remarks>
    internal const int MaxDepth = 32;

    private readonly IReadOnlyList<DagEffect> _children;

    /// <summary>Initializes an effect container.</summary>
    /// <param name="type">How the children combine (<c>type</c>); <see cref="EffectContainerType.Sibling"/> when the attribute is absent.</param>
    /// <param name="name">The optional name (<c>name</c>), or <see langword="null"/> when the file declares none.</param>
    /// <param name="children">The children in document order, or <see langword="null"/> for none. The list is copied.</param>
    /// <exception cref="ArgumentException"><paramref name="children"/> has a <see langword="null"/> element, or containers that nest deeper than 32 with this one.</exception>
    /// <remarks>Part of the mapping of CT_EffectContainer (ECMA-376 Part 1).</remarks>
    public EffectContainer(EffectContainerType type = EffectContainerType.Sibling, string? name = null, IReadOnlyList<DagEffect>? children = null)
    {
        Type = type;
        Name = name;
        _children = ValueLists.Copy(children, nameof(children));
        Depth = GetDepth(_children, nameof(children));
    }

    /// <summary>Gets how the children combine.</summary>
    /// <remarks>Part of the mapping of CT_EffectContainer (ECMA-376 Part 1).</remarks>
    public EffectContainerType Type { get; init; }

    /// <summary>Gets the optional name, or <see langword="null"/> when the file declares none.</summary>
    /// <remarks>Part of the mapping of CT_EffectContainer (ECMA-376 Part 1).</remarks>
    public string? Name { get; init; }

    /// <summary>Gets the children in document order.</summary>
    /// <exception cref="ArgumentNullException">The value assigned in an object initializer or <see langword="with"/> expression is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The value assigned has a <see langword="null"/> element, or containers that nest deeper than 32 with this one.</exception>
    /// <remarks>Part of the mapping of CT_EffectContainer (ECMA-376 Part 1).</remarks>
    public IReadOnlyList<DagEffect> Children
    {
        get => _children;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            _children = ValueLists.Copy(value, nameof(value));
            Depth = GetDepth(_children, nameof(value));
        }
    }

    // The containers that nest in this one, itself included: 1 for a container that holds no other.
    internal int Depth { get; private init; }

    /// <summary>Deconstructs the container into its members.</summary>
    /// <param name="type">How the children combine.</param>
    /// <param name="name">The name.</param>
    /// <param name="children">The children.</param>
    /// <remarks>Part of the mapping of CT_EffectContainer (ECMA-376 Part 1).</remarks>
    public void Deconstruct(out EffectContainerType type, out string? name, out IReadOnlyList<DagEffect> children)
    {
        type = Type;
        name = Name;
        children = _children;
    }

    /// <summary>Tells whether another container has equal members; the children are compared element by element.</summary>
    /// <param name="other">The container to compare with.</param>
    /// <returns><see langword="true"/> when all members are equal.</returns>
    /// <remarks>Part of the mapping of CT_EffectContainer (ECMA-376 Part 1).</remarks>
    public bool Equals(EffectContainer? other)
    {
        return other is not null
            && Type == other.Type
            && string.Equals(Name, other.Name, StringComparison.Ordinal)
            && ValueLists.SequenceEqual(_children, other._children);
    }

    /// <summary>Gets a hash code over the members that <see cref="Equals(EffectContainer)"/> compares.</summary>
    /// <returns>The hash code.</returns>
    /// <remarks>Part of the mapping of CT_EffectContainer (ECMA-376 Part 1).</remarks>
    public override int GetHashCode()
    {
        return HashCode.Combine(Type, Name, ValueLists.GetHashCode(_children));
    }

    private static int GetDepth(IReadOnlyList<DagEffect> children, string paramName)
    {
        int inner = 0;
        foreach (DagEffect child in children)
        {
            inner = Math.Max(inner, child.ContainerDepth);
        }

        return inner < MaxDepth ? inner + 1 : throw new ArgumentException("Effect containers nest at most 32 deep.", paramName);
    }

    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("Type = ").Append(Type)
            .Append(", Name = ").Append(Name ?? "null")
            .Append(", Children = ").Append(_children.Count);
        return true;
    }
}
