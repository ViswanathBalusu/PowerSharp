// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

namespace PowerSharp.Ai;

/// <summary>
/// The name of an open deck in a <see cref="PresentationSession"/> (spec 39 section 7.3, FR-AIS-100, FR-AIS-132): <c>deck-</c> and 32 hexadecimal
/// digits, which are 128 bits of a cryptographic random generator. Whoever does not have a handle cannot guess it, and it says nothing about the deck.
/// </summary>
public readonly record struct DeckHandle
{
    private const string Prefix = "deck-";
    private const int RandomBytes = 16;

    private readonly string? _text;

    private DeckHandle(string text)
    {
        _text = text;
    }

    /// <summary>Reads a handle from its text.</summary>
    /// <param name="text">The text.</param>
    /// <param name="handle">The handle.</param>
    /// <returns>Whether the text has the form of a handle. It says nothing about whether a deck is open under it.</returns>
    public static bool TryParse([NotNullWhen(true)] string? text, out DeckHandle handle)
    {
        handle = default;
        if (text is null || text.Length != Prefix.Length + (2 * RandomBytes) || !text.StartsWith(Prefix, StringComparison.Ordinal))
        {
            return false;
        }

        foreach (char c in text.AsSpan(Prefix.Length))
        {
            if (c is not ((>= '0' and <= '9') or (>= 'a' and <= 'f')))
            {
                return false;
            }
        }

        handle = new DeckHandle(text);
        return true;
    }

    /// <summary>Returns the text of the handle, which is empty for the default value.</summary>
    /// <returns>The text.</returns>
    public override string ToString()
    {
        return _text ?? string.Empty;
    }

    internal static DeckHandle New()
    {
        return new DeckHandle(Prefix + RandomNumberGenerator.GetHexString(2 * RandomBytes, lowercase: true));
    }
}
