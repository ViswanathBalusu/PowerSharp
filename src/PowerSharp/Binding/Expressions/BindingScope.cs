// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text.Json;

namespace PowerSharp.Binding.Expressions;

/// <summary>
/// A scope of a binding run: the data a path resolves against (FR-ENH-042, T40.06.02). The root scope holds the
/// whole data document. Every <c>#each</c> iteration pushes one item scope that knows the position of the item,
/// so <c>@index</c>, <c>@first</c> and <c>@last</c> can be answered; <c>#if</c> does not introduce a scope.
/// Scopes are immutable and cheap, so a binder creates one per iteration.
/// </summary>
internal sealed class BindingScope
{
    private BindingScope(BindingScope? parent, JsonElement item, bool isLoop, int index, int count)
    {
        Parent = parent;
        Item = item;
        IsLoop = isLoop;
        Index = index;
        Count = count;
    }

    /// <summary>Gets the enclosing scope, or <see langword="null"/> for the root scope.</summary>
    public BindingScope? Parent { get; }

    /// <summary>Gets the data of the scope: the whole document for the root, the current array item for an item scope.</summary>
    public JsonElement Item { get; }

    /// <summary>Gets a value indicating whether the scope is an <c>#each</c> item scope (the root scope is not).</summary>
    public bool IsLoop { get; }

    /// <summary>Gets the zero-based position of the item in its array, or -1 for the root scope.</summary>
    public int Index { get; }

    /// <summary>Gets the number of items in the array being iterated, or 0 for the root scope.</summary>
    public int Count { get; }

    /// <summary>Gets a value indicating whether the scope is the first iteration of an <c>#each</c>.</summary>
    public bool IsFirst => IsLoop && Index == 0;

    /// <summary>Gets a value indicating whether the scope is the last iteration of an <c>#each</c>.</summary>
    public bool IsLast => IsLoop && Index == Count - 1;

    /// <summary>Gets the number of scopes above this one (0 for the root scope).</summary>
    public int Depth => Parent is null ? 0 : Parent.Depth + 1;

    /// <summary>Creates the root scope over a data document.</summary>
    /// <param name="data">The data document. A default (undefined) element is allowed and resolves nothing.</param>
    /// <returns>The root scope.</returns>
    public static BindingScope CreateRoot(JsonElement data)
    {
        return new BindingScope(null, data, isLoop: false, index: -1, count: 0);
    }

    /// <summary>Creates the scope of one <c>#each</c> iteration, nested in this scope.</summary>
    /// <param name="item">The current array item.</param>
    /// <param name="index">The zero-based position of the item.</param>
    /// <param name="count">The number of items of the array.</param>
    /// <returns>The item scope.</returns>
    public BindingScope CreateItemScope(JsonElement item, int index, int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(count, 0);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, count);
        return new BindingScope(this, item, isLoop: true, index, count);
    }

    /// <summary>Walks up a number of scopes.</summary>
    /// <param name="steps">The number of <c>../</c> steps; 0 returns this scope.</param>
    /// <returns>The scope <paramref name="steps"/> levels up, or <see langword="null"/> when that is above the root scope.</returns>
    public BindingScope? Ancestor(int steps)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(steps);
        BindingScope? scope = this;
        for (int i = 0; i < steps && scope is not null; i++)
        {
            scope = scope.Parent;
        }

        return scope;
    }
}
