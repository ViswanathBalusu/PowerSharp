// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.RichText;

namespace PowerSharp.Equations;

/// <summary>
/// Helpers shared by the property setters of the math structures and runs (spec 19 section 3.3): enumeration values that keep the
/// raw token of an unknown member, character values (<c>ST_Char</c>) and non-negative spacing values.
/// </summary>
internal static class MathProperties
{
    /// <summary>
    /// Sets an enumeration property from a public setter: a schema member or <see langword="null"/>. The change is recorded once and
    /// only when the declared value differs.
    /// </summary>
    /// <typeparam name="TEnum">The enumeration.</typeparam>
    /// <param name="node">The node that owns the property.</param>
    /// <param name="table">The token table of the enumeration.</param>
    /// <param name="field">The field that holds the slot.</param>
    /// <param name="value">The new value.</param>
    /// <param name="paramName">The parameter name for the exception.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is not a member of the enumeration.</exception>
    /// <exception cref="ArgumentException"><paramref name="value"/> is <c>Unknown</c> and the property holds no unknown token.</exception>
    internal static void SetEnum<TEnum>(ModelNode node, MathTokenTable<TEnum> table, ref MathEnumSlot<TEnum>? field, TEnum? value, string paramName)
        where TEnum : unmanaged, Enum
    {
        MathEnumSlot<TEnum>? slot = MathEnumSlot<TEnum>.FromValue(table, value, field, paramName);
        _ = ModelProperty.Set(node, ref field, slot);
    }

    /// <summary>Sets an enumeration property from the attribute value of a file; a token that the schema does not define is kept as <c>Unknown</c>.</summary>
    /// <typeparam name="TEnum">The enumeration.</typeparam>
    /// <param name="node">The node that owns the property.</param>
    /// <param name="table">The token table of the enumeration.</param>
    /// <param name="field">The field that holds the slot.</param>
    /// <param name="token">The attribute value.</param>
    /// <param name="paramName">The parameter name for the exception.</param>
    /// <exception cref="ArgumentNullException"><paramref name="token"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="token"/> is empty or not valid XML text.</exception>
    internal static void SetEnumFromToken<TEnum>(ModelNode node, MathTokenTable<TEnum> table, ref MathEnumSlot<TEnum>? field, string token, string paramName)
        where TEnum : unmanaged, Enum
    {
        MathEnumSlot<TEnum>? slot = MathEnumSlot<TEnum>.FromToken(table, token, paramName);
        _ = ModelProperty.Set(node, ref field, slot);
    }

    /// <summary>Returns the effective value of an enumeration property: the declared schema member, otherwise the default (also for <c>Unknown</c>).</summary>
    /// <typeparam name="TEnum">The enumeration.</typeparam>
    /// <param name="table">The token table of the enumeration.</param>
    /// <param name="slot">The declared slot, or <see langword="null"/>.</param>
    /// <param name="fallback">The default of the property.</param>
    /// <returns>A schema member.</returns>
    internal static TEnum Resolve<TEnum>(MathTokenTable<TEnum> table, MathEnumSlot<TEnum>? slot, TEnum fallback)
        where TEnum : unmanaged, Enum
    {
        return slot is { } declared && table.IsKnown(declared.Value) ? declared.Value : fallback;
    }

    /// <summary>Returns the attribute value that stands for a declared enumeration value: the raw token of an unknown value, otherwise the schema token.</summary>
    /// <typeparam name="TEnum">The enumeration.</typeparam>
    /// <param name="table">The token table of the enumeration.</param>
    /// <param name="slot">The declared slot, or <see langword="null"/>.</param>
    /// <returns>The token, or <see langword="null"/> when nothing is declared.</returns>
    internal static string? ToToken<TEnum>(MathTokenTable<TEnum> table, MathEnumSlot<TEnum>? slot)
        where TEnum : unmanaged, Enum
    {
        return slot?.ToToken(table);
    }

    /// <summary>
    /// Checks a character value (<c>ST_Char</c>, spec 19 SR-MTH-055): <see langword="null"/>, the empty string (no character) or exactly
    /// one Unicode code point that XML 1.0 allows.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <param name="paramName">The parameter name for the exception.</param>
    /// <exception cref="ArgumentException">The value has more than one code point, or is not valid XML 1.0 text.</exception>
    internal static void ThrowIfInvalidCharacter(string? value, string paramName)
    {
        if (string.IsNullOrEmpty(value))
        {
            return;
        }

        if (TextValueChecks.FindInvalidXmlCharacter(value) >= 0)
        {
            throw new ArgumentException("A math character must be valid XML 1.0 text without unpaired surrogates.", paramName);
        }

        // The text is valid, so a high surrogate is followed by its low surrogate: one code point is one or two code units.
        int length = char.IsHighSurrogate(value[0]) ? 2 : 1;
        if (value.Length != length)
        {
            throw new ArgumentException("A math character (ST_Char) is one Unicode code point, or empty for none.", paramName);
        }
    }

    /// <summary>Checks that a spacing value, in twips, is not negative.</summary>
    /// <param name="value">The value, or <see langword="null"/> for none.</param>
    /// <param name="paramName">The parameter name for the exception.</param>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative.</exception>
    internal static void ThrowIfNegative(int? value, string paramName)
    {
        if (value is { } number)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(number, paramName);
        }
    }
}
