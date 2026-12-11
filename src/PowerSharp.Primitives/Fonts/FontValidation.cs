// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace PowerSharp.Primitives.Fonts;

/// <summary>
/// The checks and the immutable copies that the font option records of spec 12 section 3.3 share. Every check throws an
/// <see cref="ArgumentException"/> whose <see cref="ArgumentException.ParamName"/> is the name of the invalid property.
/// </summary>
internal static class FontValidation
{
    /// <summary>The largest Unicode code point.</summary>
    internal const int MaxCodePoint = 0x10FFFF;

    /// <summary>An empty, immutable list of strings.</summary>
    internal static readonly IReadOnlyList<string> EmptyStrings = Array.AsReadOnly(Array.Empty<string>());

    /// <summary>An empty, immutable list of memory fonts.</summary>
    internal static readonly IReadOnlyList<ReadOnlyMemory<byte>> EmptyMemoryFonts = Array.AsReadOnly(Array.Empty<ReadOnlyMemory<byte>>());

    /// <summary>Returns <paramref name="value"/> when it is a usable font family name.</summary>
    /// <param name="value">The family name.</param>
    /// <param name="propertyName">The name of the property that holds it.</param>
    /// <returns>The unchanged name; leading and trailing spaces are kept, because matching ignores them (spec 12 FR-LYT-063).</returns>
    internal static string RequireFamily(string? value, string propertyName)
    {
        if (value is null)
        {
            throw new ArgumentNullException(propertyName, "The family name must not be null.");
        }

        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ArgumentException("The family name must not be empty or white space.", propertyName);
        }

        foreach (char c in value)
        {
            if (char.IsControl(c))
            {
                throw new ArgumentException("The family name must not contain a control character.", propertyName);
            }
        }

        return value;
    }

    /// <summary>Returns <paramref name="value"/> when it is a usable folder, file or directory path (not empty, no NUL).</summary>
    /// <param name="value">The path.</param>
    /// <param name="propertyName">The name of the property that holds it.</param>
    /// <returns>The unchanged path.</returns>
    internal static string RequirePath(string? value, string propertyName)
    {
        if (value is null)
        {
            throw new ArgumentNullException(propertyName, "The path must not be null.");
        }

        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ArgumentException("The path must not be empty or white space.", propertyName);
        }

        if (value.Contains('\0', StringComparison.Ordinal))
        {
            throw new ArgumentException("The path must not contain a NUL character.", propertyName);
        }

        return value;
    }

    /// <summary>Returns <paramref name="value"/> when it is a Unicode code point.</summary>
    /// <param name="value">The code point.</param>
    /// <param name="propertyName">The name of the property that holds it.</param>
    /// <returns>The unchanged code point.</returns>
    internal static int RequireCodePoint(int value, string propertyName)
    {
        if (value is < 0 or > MaxCodePoint)
        {
            throw new ArgumentOutOfRangeException(
                propertyName,
                value,
                FormattableString.Invariant($"The code point must be between 0 and U+{MaxCodePoint:X}, but is {value}."));
        }

        return value;
    }

    /// <summary>Returns <paramref name="value"/> when it is an ISO 15924 script code: four ASCII letters.</summary>
    /// <param name="value">The script code.</param>
    /// <param name="propertyName">The name of the property that holds it.</param>
    /// <returns>The unchanged code.</returns>
    internal static string RequireScriptCode(string? value, string propertyName)
    {
        if (value is null)
        {
            throw new ArgumentNullException(propertyName, "The script code must not be null.");
        }

        if (value.Length != 4 || !char.IsAsciiLetter(value[0]) || !char.IsAsciiLetter(value[1]) || !char.IsAsciiLetter(value[2]) || !char.IsAsciiLetter(value[3]))
        {
            throw new ArgumentException("The script code must be an ISO 15924 code of four ASCII letters, such as Hans or Hant.", propertyName);
        }

        return value;
    }

    /// <summary>Copies a list of family names into an immutable list after checking every entry.</summary>
    /// <param name="value">The names; must not be null and must not contain a null, empty or white-space entry.</param>
    /// <param name="propertyName">The name of the property that holds the list.</param>
    /// <returns>An immutable copy that later changes of <paramref name="value"/> do not reach.</returns>
    internal static IReadOnlyList<string> CopyFamilies(IReadOnlyList<string>? value, string propertyName)
    {
        string[] copy = ToArray(value, propertyName);
        foreach (string family in copy)
        {
            RequireFamily(family, propertyName);
        }

        return copy.Length == 0 ? EmptyStrings : Array.AsReadOnly(copy);
    }

    /// <summary>Copies a list of paths into an immutable list after checking every entry.</summary>
    /// <param name="value">The paths; must not be null and must not contain an invalid entry.</param>
    /// <param name="propertyName">The name of the property that holds the list.</param>
    /// <returns>An immutable copy that later changes of <paramref name="value"/> do not reach.</returns>
    internal static IReadOnlyList<string> CopyPaths(IReadOnlyList<string>? value, string propertyName)
    {
        string[] copy = ToArray(value, propertyName);
        foreach (string path in copy)
        {
            RequirePath(path, propertyName);
        }

        return copy.Length == 0 ? EmptyStrings : Array.AsReadOnly(copy);
    }

    /// <summary>Copies a list of memory fonts into an immutable list after checking that none is empty. The font bytes are not copied.</summary>
    /// <param name="value">The fonts; must not be null.</param>
    /// <param name="propertyName">The name of the property that holds the list.</param>
    /// <returns>An immutable list over the same font bytes.</returns>
    internal static IReadOnlyList<ReadOnlyMemory<byte>> CopyMemoryFonts(IReadOnlyList<ReadOnlyMemory<byte>>? value, string propertyName)
    {
        ReadOnlyMemory<byte>[] copy = ToArray(value, propertyName);
        foreach (ReadOnlyMemory<byte> font in copy)
        {
            if (font.IsEmpty)
            {
                throw new ArgumentException("A memory font must not be empty.", propertyName);
            }
        }

        return copy.Length == 0 ? EmptyMemoryFonts : Array.AsReadOnly(copy);
    }

    /// <summary>Copies a list of rule records into an immutable list after checking that no entry is null.</summary>
    /// <typeparam name="T">The rule type.</typeparam>
    /// <param name="value">The rules; must not be null.</param>
    /// <param name="propertyName">The name of the property that holds the list.</param>
    /// <returns>An immutable copy that later changes of <paramref name="value"/> do not reach.</returns>
    internal static IReadOnlyList<T> CopyRules<T>(IReadOnlyList<T>? value, string propertyName)
        where T : class
    {
        T[] copy = ToArray(value, propertyName);
        foreach (T rule in copy)
        {
            if (rule is null)
            {
                throw new ArgumentException("A rule must not be null.", propertyName);
            }
        }

        return copy.Length == 0 ? Array.AsReadOnly(Array.Empty<T>()) : Array.AsReadOnly(copy);
    }

    /// <summary>Compares two lists element by element with the default equality of the element type.</summary>
    /// <typeparam name="T">The element type.</typeparam>
    /// <param name="left">The first list.</param>
    /// <param name="right">The second list.</param>
    /// <returns><see langword="true"/> when both have the same elements in the same order.</returns>
    internal static bool ListEquals<T>(IReadOnlyList<T> left, IReadOnlyList<T> right)
    {
        if (ReferenceEquals(left, right))
        {
            return true;
        }

        if (left.Count != right.Count)
        {
            return false;
        }

        EqualityComparer<T> comparer = EqualityComparer<T>.Default;
        for (int i = 0; i < left.Count; i++)
        {
            if (!comparer.Equals(left[i], right[i]))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Compares two lists of memory fonts by the bytes of their elements.</summary>
    /// <param name="left">The first list.</param>
    /// <param name="right">The second list.</param>
    /// <returns><see langword="true"/> when both hold equal font bytes in the same order.</returns>
    internal static bool MemoryFontsEqual(IReadOnlyList<ReadOnlyMemory<byte>> left, IReadOnlyList<ReadOnlyMemory<byte>> right)
    {
        if (ReferenceEquals(left, right))
        {
            return true;
        }

        if (left.Count != right.Count)
        {
            return false;
        }

        for (int i = 0; i < left.Count; i++)
        {
            if (!left[i].Span.SequenceEqual(right[i].Span))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Adds the elements of a list to a hash code.</summary>
    /// <typeparam name="T">The element type.</typeparam>
    /// <param name="hash">The hash code to extend.</param>
    /// <param name="list">The list.</param>
    internal static void AddList<T>(ref HashCode hash, IReadOnlyList<T> list)
    {
        hash.Add(list.Count);
        for (int i = 0; i < list.Count; i++)
        {
            hash.Add(list[i]);
        }
    }

    /// <summary>Adds the length and the first bytes of every memory font to a hash code.</summary>
    /// <param name="hash">The hash code to extend.</param>
    /// <param name="fonts">The fonts.</param>
    internal static void AddMemoryFonts(ref HashCode hash, IReadOnlyList<ReadOnlyMemory<byte>> fonts)
    {
        hash.Add(fonts.Count);
        for (int i = 0; i < fonts.Count; i++)
        {
            ReadOnlySpan<byte> span = fonts[i].Span;
            hash.Add(span.Length);
            hash.AddBytes(span.Length > 32 ? span[..32] : span);
        }
    }

    private static T[] ToArray<T>(IReadOnlyList<T>? value, string propertyName)
    {
        if (value is null)
        {
            throw new ArgumentNullException(propertyName, "The list must not be null.");
        }

        return value.ToArray();
    }
}
