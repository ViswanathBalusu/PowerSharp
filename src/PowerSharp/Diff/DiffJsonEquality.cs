// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text.Json;

namespace PowerSharp.Diffing;

/// <summary>
/// Value equality of <see cref="JsonElement"/> for <see cref="DiffChange"/>, which has no equality of its own: two elements are equal when
/// they have the same kind and value. Object members compare by name in any order; numbers compare by value, so <c>1</c> and <c>1.0</c> are
/// equal; strings compare ordinally.
/// </summary>
/// <remarks>
/// The comparison walks the two trees with an explicit stack, so a deeply nested value that the caller allowed with
/// <see cref="JsonDocumentOptions.MaxDepth"/> cannot exhaust the call stack. The hash code is shallow (kind, scalar value, element or
/// member count); it is equal for equal elements, which is all that equality needs.
/// </remarks>
internal static class DiffJsonEquality
{
    /// <summary>Tells whether two elements have the same value. Both must be valid (not <c>default</c>).</summary>
    /// <param name="left">The left element.</param>
    /// <param name="right">The right element.</param>
    /// <returns><see langword="true"/> when the values are equal.</returns>
    internal static bool ValueEquals(JsonElement left, JsonElement right)
    {
        var pending = new Stack<(JsonElement Left, JsonElement Right)>();
        pending.Push((left, right));

        while (pending.Count > 0)
        {
            (JsonElement a, JsonElement b) = pending.Pop();
            if (a.ValueKind != b.ValueKind)
            {
                return false;
            }

            switch (a.ValueKind)
            {
                case JsonValueKind.Object:
                    if (!PushObjectMembers(a, b, pending) || !HasAllMembers(b, a))
                    {
                        return false;
                    }

                    break;

                case JsonValueKind.Array:
                    if (a.GetArrayLength() != b.GetArrayLength())
                    {
                        return false;
                    }

                    JsonElement.ArrayEnumerator leftItems = a.EnumerateArray();
                    JsonElement.ArrayEnumerator rightItems = b.EnumerateArray();
                    while (leftItems.MoveNext() && rightItems.MoveNext())
                    {
                        pending.Push((leftItems.Current, rightItems.Current));
                    }

                    break;

                case JsonValueKind.String:
                    if (!string.Equals(a.GetString(), b.GetString(), StringComparison.Ordinal))
                    {
                        return false;
                    }

                    break;

                case JsonValueKind.Number:
                    if (!NumberEquals(a, b))
                    {
                        return false;
                    }

                    break;

                default:
                    // True, false and null are equal when the kinds are.
                    break;
            }
        }

        return true;
    }

    /// <summary>Returns a hash code that is equal for elements that <see cref="ValueEquals"/> finds equal.</summary>
    /// <param name="value">The element; it must be valid.</param>
    /// <returns>The hash code.</returns>
    internal static int GetHashCode(JsonElement value)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.Object:
                int members = 0;
                foreach (JsonProperty _ in value.EnumerateObject())
                {
                    members++;
                }

                return HashCode.Combine(JsonValueKind.Object, members);

            case JsonValueKind.Array:
                return HashCode.Combine(JsonValueKind.Array, value.GetArrayLength());

            case JsonValueKind.String:
                return HashCode.Combine(JsonValueKind.String, string.GetHashCode(value.GetString(), StringComparison.Ordinal));

            case JsonValueKind.Number:
                return value.TryGetDecimal(out decimal number)
                    ? HashCode.Combine(JsonValueKind.Number, number)
                    : HashCode.Combine(JsonValueKind.Number, string.GetHashCode(value.GetRawText(), StringComparison.Ordinal));

            default:
                return (int)value.ValueKind;
        }
    }

    // Every member of "from" must exist in "to" (the last member of that name, like TryGetProperty); the value pair is queued for comparison.
    private static bool PushObjectMembers(JsonElement from, JsonElement to, Stack<(JsonElement Left, JsonElement Right)> pending)
    {
        foreach (JsonProperty member in from.EnumerateObject())
        {
            if (!to.TryGetProperty(member.Name, out JsonElement other))
            {
                return false;
            }

            pending.Push((member.Value, other));
        }

        return true;
    }

    // Every member name of "from" exists in "to"; used for the opposite direction, whose values were already queued.
    private static bool HasAllMembers(JsonElement from, JsonElement to)
    {
        foreach (JsonProperty member in from.EnumerateObject())
        {
            if (!to.TryGetProperty(member.Name, out JsonElement _))
            {
                return false;
            }
        }

        return true;
    }
    private static bool NumberEquals(JsonElement a, JsonElement b)
    {
        bool aIsDecimal = a.TryGetDecimal(out decimal left);
        bool bIsDecimal = b.TryGetDecimal(out decimal right);
        if (aIsDecimal && bIsDecimal)
        {
            return left == right;
        }

        // A number outside the decimal range (or with too many digits) is equal only to the same text.
        return !aIsDecimal && !bIsDecimal && string.Equals(a.GetRawText(), b.GetRawText(), StringComparison.Ordinal);
    }
}
