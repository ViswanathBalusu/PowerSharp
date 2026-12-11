// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text.Json;

namespace PowerSharp.Binding.Expressions;

/// <summary>The kinds of value a path resolves to.</summary>
internal enum BindingValueKind
{
    /// <summary>The path names nothing in the data (FR-ENH-050 decides what the binder does with it).</summary>
    Unresolved,

    /// <summary>A value of the data document, including JSON <c>null</c>.</summary>
    Json,

    /// <summary>The zero-based position <c>@index</c>.</summary>
    Index,

    /// <summary>A boolean loop variable, <c>@first</c> or <c>@last</c>.</summary>
    Boolean,
}

/// <summary>
/// The result of resolving a path: a JSON value, a loop variable, or "unresolved". Resolution never throws for
/// missing data, so an unresolved path is an ordinary value the binder maps to <c>BindOptions.Unresolved</c> and
/// <c>PSA4003</c>.
/// </summary>
internal readonly struct BindingValue
{
    private readonly JsonElement _element;
    private readonly int _index;
    private readonly bool _boolean;

    private BindingValue(BindingValueKind kind, JsonElement element, int index, bool boolean)
    {
        Kind = kind;
        _element = element;
        _index = index;
        _boolean = boolean;
    }

    /// <summary>Gets the unresolved value.</summary>
    public static BindingValue Unresolved => default;

    /// <summary>Gets the kind of the value.</summary>
    public BindingValueKind Kind { get; }

    /// <summary>Gets a value indicating whether the path resolved to something (JSON <c>null</c> counts as resolved).</summary>
    public bool IsResolved => Kind != BindingValueKind.Unresolved;

    /// <summary>Gets the JSON value when <see cref="Kind"/> is <see cref="BindingValueKind.Json"/>.</summary>
    /// <exception cref="InvalidOperationException">The value is not a JSON value.</exception>
    public JsonElement Element
    {
        get
        {
            if (Kind != BindingValueKind.Json)
            {
                throw new InvalidOperationException("The binding value is not a JSON value.");
            }

            return _element;
        }
    }

    /// <summary>Gets the loop position when <see cref="Kind"/> is <see cref="BindingValueKind.Index"/>.</summary>
    /// <exception cref="InvalidOperationException">The value is not <c>@index</c>.</exception>
    public int IndexValue
    {
        get
        {
            if (Kind != BindingValueKind.Index)
            {
                throw new InvalidOperationException("The binding value is not an index.");
            }

            return _index;
        }
    }

    /// <summary>Gets the flag when <see cref="Kind"/> is <see cref="BindingValueKind.Boolean"/>.</summary>
    /// <exception cref="InvalidOperationException">The value is not a boolean loop variable.</exception>
    public bool BooleanValue
    {
        get
        {
            if (Kind != BindingValueKind.Boolean)
            {
                throw new InvalidOperationException("The binding value is not a boolean.");
            }

            return _boolean;
        }
    }

    /// <summary>Wraps a JSON value.</summary>
    /// <param name="element">The element.</param>
    /// <returns>The value.</returns>
    public static BindingValue FromElement(JsonElement element)
    {
        return new BindingValue(BindingValueKind.Json, element, 0, false);
    }

    /// <summary>Creates the value of <c>@index</c>.</summary>
    /// <param name="index">The zero-based position.</param>
    /// <returns>The value.</returns>
    public static BindingValue FromIndex(int index)
    {
        return new BindingValue(BindingValueKind.Index, default, index, false);
    }

    /// <summary>Creates the value of <c>@first</c> or <c>@last</c>.</summary>
    /// <param name="value">The flag.</param>
    /// <returns>The value.</returns>
    public static BindingValue FromBoolean(bool value)
    {
        return new BindingValue(BindingValueKind.Boolean, default, 0, value);
    }
}

/// <summary>
/// Resolves binding paths against a <see cref="BindingScope"/> (FR-ENH-042, T40.06.02). Resolution works on
/// <see cref="JsonElement"/> only, never reflects over objects and never throws for missing data.
/// </summary>
/// <remarks>
/// <para>Rules (see docs/binding/resolution.md):</para>
/// <list type="bullet">
/// <item>A path starts in the scope reached by its <c>../</c> steps (the current scope without them). A path that
/// walks above the root is unresolved.</item>
/// <item>The first segment is looked up in that scope's item, then in each parent scope in turn. The nearest scope
/// whose item has that segment decides: the remaining segments are resolved in it only, so a nearer key shadows a
/// parent's key completely, and a failure later in the path is unresolved.</item>
/// <item><c>@index</c>, <c>@first</c> and <c>@last</c> belong to the start scope and are unresolved unless it is an
/// <c>#each</c> item scope.</item>
/// <item>A key segment applies to a JSON object, an index segment to a JSON array; anything else is unresolved.
/// JSON <c>null</c> is a resolved value.</item>
/// </list>
/// </remarks>
internal static class PathResolver
{
    /// <summary>Resolves a path.</summary>
    /// <param name="path">The parsed path.</param>
    /// <param name="scope">The scope the path occurs in.</param>
    /// <returns>The resolved value, or <see cref="BindingValue.Unresolved"/>.</returns>
    public static BindingValue Resolve(BindingPath path, BindingScope scope)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(scope);

        BindingScope? start = scope.Ancestor(path.Parents);
        if (start is null)
        {
            return BindingValue.Unresolved;
        }

        if (path.Variable != BindingLoopVariable.None)
        {
            return ResolveLoopVariable(path.Variable, start);
        }

        if (path.Segments.Count == 0)
        {
            return BindingValue.FromElement(start.Item);
        }

        BindingPathSegment first = path.Segments[0];
        for (BindingScope? current = start; current is not null; current = current.Parent)
        {
            if (!TryStep(current.Item, first, out JsonElement element))
            {
                continue;
            }

            for (int i = 1; i < path.Segments.Count; i++)
            {
                if (!TryStep(element, path.Segments[i], out element))
                {
                    return BindingValue.Unresolved;
                }
            }

            return BindingValue.FromElement(element);
        }

        return BindingValue.Unresolved;
    }

    private static BindingValue ResolveLoopVariable(BindingLoopVariable variable, BindingScope scope)
    {
        if (!scope.IsLoop)
        {
            return BindingValue.Unresolved;
        }

        return variable switch
        {
            BindingLoopVariable.Index => BindingValue.FromIndex(scope.Index),
            BindingLoopVariable.First => BindingValue.FromBoolean(scope.IsFirst),
            BindingLoopVariable.Last => BindingValue.FromBoolean(scope.IsLast),
            _ => BindingValue.Unresolved,
        };
    }

    private static bool TryStep(JsonElement element, BindingPathSegment segment, out JsonElement result)
    {
        if (segment.IsIndex)
        {
            if (element.ValueKind == JsonValueKind.Array && segment.Index < element.GetArrayLength())
            {
                result = element[segment.Index];
                return true;
            }
        }
        else if (element.ValueKind == JsonValueKind.Object && element.TryGetProperty(segment.Key!, out result))
        {
            return true;
        }

        result = default;
        return false;
    }
}
