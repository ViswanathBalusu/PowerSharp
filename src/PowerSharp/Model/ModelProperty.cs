// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp;

/// <summary>
/// Helpers shared by the area types whose properties are plain declared values (spec 01 section 6.3, FR-ARC-031): the
/// setter stores the value and reports one mutation, and assigning the value a property already holds changes nothing.
/// </summary>
internal static class ModelProperty
{
    /// <summary>Stores <paramref name="value"/> in <paramref name="field"/> and records one property mutation of <paramref name="node"/> when the value differs.</summary>
    /// <typeparam name="T">The type of the property, compared with its default equality.</typeparam>
    /// <param name="node">The node that owns the property.</param>
    /// <param name="field">The field that holds the value: an instance field of <paramref name="node"/>, so that an open transaction can write the old value back (FR-AIX-140).</param>
    /// <param name="value">The new value.</param>
    /// <returns><see langword="true"/> when the value changed and the mutation was recorded.</returns>
    internal static bool Set<T>(ModelNode node, ref T field, T value)
    {
        return Set(node, node, ref field, value);
    }

    /// <summary>Sets a value that the node keeps in another object, because few nodes have it.</summary>
    /// <typeparam name="T">The type of the property.</typeparam>
    /// <param name="node">The node, whose change is recorded.</param>
    /// <param name="owner">The object whose instance field <paramref name="field"/> is.</param>
    /// <param name="field">The field.</param>
    /// <param name="value">The new value.</param>
    /// <returns><see langword="true"/> when the value changed.</returns>
    internal static bool Set<T>(ModelNode node, object owner, ref T field, T value)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return false;
        }

        ModelJournal.FieldChanging(node, owner, ref field);
        field = value;
        node.OnChanged(ChangeKind.Property);
        return true;
    }

    /// <summary>
    /// Tells the open transaction, if any, that an instance field of <paramref name="node"/> is about to be overwritten by a setter
    /// that records the change itself through <see cref="ModelNode.OnChanged"/> right after (FR-AIX-140). Call it immediately
    /// before the assignment and after every check that can fail; a setter that assigns several fields calls it once per field.
    /// </summary>
    /// <typeparam name="T">The type of the field.</typeparam>
    /// <param name="node">The node that owns the field.</param>
    /// <param name="field">An instance field of <paramref name="node"/>, still holding the old value.</param>
    internal static void WillSet<T>(ModelNode node, ref T field)
    {
        ModelJournal.FieldChanging(node, ref field);
    }

    /// <summary>Throws when <paramref name="value"/> is not a member of the enumeration, so that a cast cannot smuggle an invalid value into the model.</summary>
    /// <typeparam name="TEnum">The enumeration type.</typeparam>
    /// <param name="value">The value to check.</param>
    /// <param name="paramName">The name of the parameter that holds it.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is not a defined member.</exception>
    internal static void ThrowIfUndefined<TEnum>(TEnum value, string paramName)
        where TEnum : struct, Enum
    {
        if (!Enum.IsDefined(value))
        {
            throw new ArgumentOutOfRangeException(paramName, value, "The value is not a member of " + typeof(TEnum).Name + ".");
        }
    }

    /// <summary>Finds a schema token in a table of tokens; the comparison is ordinal and case-sensitive.</summary>
    /// <param name="tokens">The tokens, indexed by the value they stand for.</param>
    /// <param name="token">The attribute value.</param>
    /// <returns>The index of the token, or -1 when it is not in the table.</returns>
    internal static int IndexOfToken(string[] tokens, string token)
    {
        ArgumentNullException.ThrowIfNull(token);
        for (int i = 0; i < tokens.Length; i++)
        {
            if (string.Equals(tokens[i], token, StringComparison.Ordinal))
            {
                return i;
            }
        }

        return -1;
    }
}
