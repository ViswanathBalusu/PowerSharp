// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text.Json;

namespace PowerSharp.Binding.Expressions;

/// <summary>
/// The branch of an <c>#if</c> block that a condition selects: a range of the flat node list that the binder keeps
/// (FR-ENH-043, T40.06.04).
/// </summary>
internal readonly struct BindingBranch
{
    /// <summary>Initializes a new instance.</summary>
    /// <param name="condition">The truthiness of the condition.</param>
    /// <param name="start">The index of the first node of the selected branch.</param>
    /// <param name="end">The index after the last node of the selected branch.</param>
    /// <param name="closeIndex">The index of the <c>{{/if}}</c> node.</param>
    public BindingBranch(bool condition, int start, int end, int closeIndex)
    {
        Condition = condition;
        Start = start;
        End = end;
        CloseIndex = closeIndex;
    }

    /// <summary>Gets a value indicating whether the condition was true (the part before <c>else</c> is selected).</summary>
    public bool Condition { get; }

    /// <summary>Gets the index of the first node of the selected branch.</summary>
    public int Start { get; }

    /// <summary>Gets the index after the last node of the selected branch; <see cref="Start"/> equals it when the branch is empty.</summary>
    public int End { get; }

    /// <summary>Gets the index of the <c>{{/if}}</c> node that ends the block; continue after it.</summary>
    public int CloseIndex { get; }
}

/// <summary>
/// Truthiness of binding values and evaluation of <c>#if</c> and <c>else</c> (FR-ENH-043, T40.06.04). One rule serves
/// the conditionals of text, shapes (<c>bind:if</c>) and slides, so they cannot disagree.
/// </summary>
/// <remarks>
/// <para>A value is false when it is unresolved, JSON <c>null</c>, <c>false</c>, the number zero (<c>0</c>,
/// <c>0.0</c>, <c>-0</c>, <c>0e5</c>), the empty string or the empty array. Everything else is true: any other number,
/// a string with at least one character (so <c>" "</c>, <c>"0"</c> and <c>"false"</c> are true), a non-empty array,
/// and every object, including the empty object.</para>
/// <para>The loop variables follow the same rule: <c>@index</c> is false for the first item (it is zero), and
/// <c>@first</c> and <c>@last</c> are their boolean value.</para>
/// <para>Truthiness never throws for data and never reads anything but the value it is given.</para>
/// </remarks>
internal static class Truthiness
{
    /// <summary>Tests the truthiness of a resolved path value.</summary>
    /// <param name="value">The value.</param>
    /// <returns><see langword="true"/> when the value is true by the rule of this class.</returns>
    public static bool IsTrue(BindingValue value)
    {
        return value.Kind switch
        {
            BindingValueKind.Json => IsTrue(value.Element),
            BindingValueKind.Index => value.IndexValue != 0,
            BindingValueKind.Boolean => value.BooleanValue,
            _ => false,
        };
    }

    /// <summary>Tests the truthiness of a JSON value.</summary>
    /// <param name="element">The element. A default (undefined) element is false.</param>
    /// <returns><see langword="true"/> when the element is true by the rule of this class.</returns>
    public static bool IsTrue(JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.True:
            case JsonValueKind.Object:
                return true;
            case JsonValueKind.String:
                return !element.ValueEquals(ReadOnlySpan<char>.Empty);
            case JsonValueKind.Number:
                return IsNonZero(element);
            case JsonValueKind.Array:
                return element.GetArrayLength() > 0;
            default:
                // Undefined, null and false.
                return false;
        }
    }

    /// <summary>Evaluates the condition of an <c>#if</c> tag.</summary>
    /// <param name="condition">The path the tag tests.</param>
    /// <param name="scope">The scope the tag occurs in.</param>
    /// <returns>The truthiness of the value of the path; an unresolved path is false.</returns>
    public static bool Evaluate(BindingPath condition, BindingScope scope)
    {
        ArgumentNullException.ThrowIfNull(condition);
        ArgumentNullException.ThrowIfNull(scope);
        return IsTrue(PathResolver.Resolve(condition, scope));
    }

    /// <summary>Evaluates an <c>#if</c> open tag.</summary>
    /// <param name="open">The open tag.</param>
    /// <param name="scope">The scope the tag occurs in.</param>
    /// <returns>The truthiness of the value of the tag's path.</returns>
    /// <exception cref="ArgumentException"><paramref name="open"/> is not an <c>#if</c> tag.</exception>
    public static bool Evaluate(BindingBlockOpenNode open, BindingScope scope)
    {
        ArgumentNullException.ThrowIfNull(open);
        if (open.Block != BindingBlockKind.If)
        {
            throw new ArgumentException("The node is not an '#if' tag.", nameof(open));
        }

        return Evaluate(open.Path, scope);
    }

    /// <summary>
    /// Selects the branch of an <c>#if</c> block in a flat node list: the nodes before <c>else</c> when the condition
    /// is true, the nodes after it when it is false (none when the block has no <c>else</c>).
    /// </summary>
    /// <param name="nodes">The nodes of a template (<see cref="BindingParser.Parse"/>), in which the block is balanced.</param>
    /// <param name="ifIndex">The index of the <c>#if</c> node.</param>
    /// <param name="scope">The scope the <c>#if</c> tag occurs in.</param>
    /// <returns>The selected range, and the index of the close tag after which processing continues.</returns>
    /// <exception cref="ArgumentException">The node at <paramref name="ifIndex"/> is not an <c>#if</c> tag, or the block is not closed by a matching <c>{{/if}}</c> in the list, or has more than one <c>else</c>.</exception>
    public static BindingBranch SelectBranch(IReadOnlyList<BindingNode> nodes, int ifIndex, BindingScope scope)
    {
        ArgumentNullException.ThrowIfNull(nodes);
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentOutOfRangeException.ThrowIfNegative(ifIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(ifIndex, nodes.Count);
        if (nodes[ifIndex] is not BindingBlockOpenNode { Block: BindingBlockKind.If } open)
        {
            throw new ArgumentException("The node is not an '#if' tag.", nameof(ifIndex));
        }

        int elseIndex = -1;
        int closeIndex = -1;
        int depth = 0;
        for (int i = ifIndex + 1; i < nodes.Count && closeIndex < 0; i++)
        {
            switch (nodes[i].Kind)
            {
                case BindingNodeKind.Each:
                case BindingNodeKind.If:
                    depth++;
                    break;
                case BindingNodeKind.Else when depth == 0:
                    if (elseIndex >= 0)
                    {
                        throw new ArgumentException("The '#if' block has more than one 'else'.", nameof(nodes));
                    }

                    elseIndex = i;
                    break;
                case BindingNodeKind.Close when depth > 0:
                    depth--;
                    break;
                case BindingNodeKind.Close:
                    if (((BindingCloseNode)nodes[i]).Block != BindingBlockKind.If)
                    {
                        throw new ArgumentException("The '#if' block is closed by '{{/each}}'.", nameof(nodes));
                    }

                    closeIndex = i;
                    break;
            }
        }

        if (closeIndex < 0)
        {
            throw new ArgumentException("The '#if' block has no matching '{{/if}}' in the node list.", nameof(nodes));
        }

        bool condition = Evaluate(open, scope);
        if (condition)
        {
            return new BindingBranch(true, ifIndex + 1, elseIndex >= 0 ? elseIndex : closeIndex, closeIndex);
        }

        return elseIndex >= 0
            ? new BindingBranch(false, elseIndex + 1, closeIndex, closeIndex)
            : new BindingBranch(false, closeIndex, closeIndex, closeIndex);
    }

    /// <summary>A JSON number is zero when its mantissa has no digit other than 0, whatever its exponent or sign.</summary>
    private static bool IsNonZero(JsonElement number)
    {
        // The raw text decides, not a conversion: 1e-400 is not zero although a double cannot hold it.
        string raw = number.GetRawText();
        foreach (char c in raw)
        {
            if (c is 'e' or 'E')
            {
                break;
            }

            if (c is >= '1' and <= '9')
            {
                return true;
            }
        }

        return false;
    }
}
