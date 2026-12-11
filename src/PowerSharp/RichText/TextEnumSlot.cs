// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.RichText;

/// <summary>
/// The declared value of a property whose type is one of the text enumerations, together with the raw token of a value that
/// is <c>Unknown</c> (SR-TXT-167). The property stores a slot, or <see langword="null"/> when it is not declared, so that the
/// member and its token change together in one mutation.
/// </summary>
/// <typeparam name="TEnum">The enumeration, with the default <see cref="int"/> underlying type.</typeparam>
/// <param name="Value">The member, which is <c>Unknown</c> exactly when <paramref name="RawToken"/> is not <see langword="null"/>.</param>
/// <param name="RawToken">The token of an unknown value, or <see langword="null"/> for a schema member.</param>
internal readonly record struct TextEnumSlot<TEnum>(TEnum Value, string? RawToken)
    where TEnum : unmanaged, Enum
{
    /// <summary>Makes the slot of a value set through a public setter: a schema member or <see langword="null"/>.</summary>
    /// <param name="tokens">The token table of the enumeration.</param>
    /// <param name="value">The value.</param>
    /// <param name="paramName">The parameter name for the exception.</param>
    /// <returns>The slot, or <see langword="null"/> when <paramref name="value"/> is <see langword="null"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is not a member of the enumeration.</exception>
    /// <exception cref="ArgumentException"><paramref name="value"/> is <c>Unknown</c>, which has no token here.</exception>
    internal static TextEnumSlot<TEnum>? FromValue(TextEnumTokens<TEnum> tokens, TEnum? value, string paramName)
    {
        if (value is not { } member)
        {
            return null;
        }

        if (tokens.IsKnown(member))
        {
            return new TextEnumSlot<TEnum>(member, null);
        }

        if (EqualityComparer<TEnum>.Default.Equals(member, tokens.Unknown))
        {
            throw new ArgumentException(
                "The Unknown member cannot be assigned: it only arises from a token that is not in the schema, which a file reader sets.",
                paramName);
        }

        throw new ArgumentOutOfRangeException(paramName, member, "The value is not a member of " + typeof(TEnum).Name + ".");
    }

    /// <summary>Makes the slot of a token read from a file: the member for a schema token, otherwise <c>Unknown</c> with the token.</summary>
    /// <param name="tokens">The token table of the enumeration.</param>
    /// <param name="token">The attribute value.</param>
    /// <param name="paramName">The parameter name for the exception.</param>
    /// <returns>The slot.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="token"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="token"/> is empty or is not valid XML text.</exception>
    internal static TextEnumSlot<TEnum> FromToken(TextEnumTokens<TEnum> tokens, string token, string paramName)
    {
        ArgumentNullException.ThrowIfNull(token, paramName);
        if (token.Length == 0)
        {
            throw new ArgumentException("A token cannot be empty.", paramName);
        }

        if (TextValueChecks.FindInvalidXmlCharacter(token) >= 0)
        {
            throw new ArgumentException("A token must be valid XML 1.0 text without unpaired surrogates.", paramName);
        }

        TEnum member = tokens.Parse(token);
        return tokens.IsKnown(member) ? new TextEnumSlot<TEnum>(member, null) : new TextEnumSlot<TEnum>(member, token);
    }
}
