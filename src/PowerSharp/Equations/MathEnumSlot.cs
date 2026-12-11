// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.RichText;

namespace PowerSharp.Equations;

/// <summary>
/// The declared value of a property whose type is one of the math enumerations, together with the raw token of a value that is
/// <c>Unknown</c> (spec 19 section 3.3, SR-MTH-011). The property stores a slot, or <see langword="null"/> when it is not declared,
/// so that the member and its token change together in one mutation.
/// </summary>
/// <typeparam name="TEnum">The enumeration, with the default <see cref="int"/> underlying type and <c>Unknown</c> as its last member.</typeparam>
/// <param name="Value">The member, which is <c>Unknown</c> exactly when <paramref name="RawToken"/> is not <see langword="null"/>.</param>
/// <param name="RawToken">The token of an unknown value, or <see langword="null"/> for a schema member.</param>
internal readonly record struct MathEnumSlot<TEnum>(TEnum Value, string? RawToken)
    where TEnum : unmanaged, Enum
{
    /// <summary>
    /// Makes the slot of a value set through a public setter: a schema member or <see langword="null"/>. Assigning <c>Unknown</c> is
    /// accepted only while the property already holds an unknown token (the setter is then a no-op, so that a copy of the value read
    /// from the property can be written back); otherwise it throws.
    /// </summary>
    /// <param name="table">The token table of the enumeration.</param>
    /// <param name="value">The value.</param>
    /// <param name="current">The slot the property holds now.</param>
    /// <param name="paramName">The parameter name for the exception.</param>
    /// <returns>The slot to store, which is <paramref name="current"/> itself for an accepted <c>Unknown</c>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is not a member of the enumeration.</exception>
    /// <exception cref="ArgumentException"><paramref name="value"/> is <c>Unknown</c> and the property holds no unknown token.</exception>
    internal static MathEnumSlot<TEnum>? FromValue(MathTokenTable<TEnum> table, TEnum? value, MathEnumSlot<TEnum>? current, string paramName)
    {
        ArgumentNullException.ThrowIfNull(table);
        if (value is not { } member)
        {
            return null;
        }

        if (table.IsKnown(member))
        {
            return new MathEnumSlot<TEnum>(member, null);
        }

        if (!table.IsUnknown(member))
        {
            throw new ArgumentOutOfRangeException(paramName, member, "The value is not a member of " + typeof(TEnum).Name + ".");
        }

        if (current is { RawToken: not null })
        {
            return current;
        }

        throw new ArgumentException(
            "The Unknown member cannot be assigned: it only arises from a token that is not in the schema, which a file reader sets.",
            paramName);
    }

    /// <summary>Makes the slot of a token read from a file: the member for a schema token, otherwise <c>Unknown</c> with the token.</summary>
    /// <param name="table">The token table of the enumeration.</param>
    /// <param name="token">The attribute value.</param>
    /// <param name="paramName">The parameter name for the exception.</param>
    /// <returns>The slot.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="token"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="token"/> is empty or is not valid XML text.</exception>
    internal static MathEnumSlot<TEnum> FromToken(MathTokenTable<TEnum> table, string token, string paramName)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(token, paramName);
        if (token.Length == 0)
        {
            throw new ArgumentException("A token cannot be empty.", paramName);
        }

        if (TextValueChecks.FindInvalidXmlCharacter(token) >= 0)
        {
            throw new ArgumentException("A token must be valid XML 1.0 text without unpaired surrogates.", paramName);
        }

        TEnum member = table.Parse(token);
        return table.IsKnown(member) ? new MathEnumSlot<TEnum>(member, null) : new MathEnumSlot<TEnum>(member, token);
    }

    /// <summary>Gets the attribute value that stands for the slot: the raw token of an unknown value, otherwise the schema token.</summary>
    /// <param name="table">The token table of the enumeration.</param>
    /// <returns>The token.</returns>
    internal string ToToken(MathTokenTable<TEnum> table)
    {
        ArgumentNullException.ThrowIfNull(table);
        return RawToken ?? table.ToToken(Value);
    }
}
