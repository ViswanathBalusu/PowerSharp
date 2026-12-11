// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Text.Unicode;

/// <summary>
/// The kinsoku characters of one language: those that must not start a line and those that must not end one (<c>p:kinsoku</c>,
/// chapter 12 section 6.9.2, FR-LYT-107).
/// </summary>
/// <remarks>
/// <para>
/// A <see cref="LineBreakEnumerator"/> with a tailoring that holds a set gives each character of <see cref="NotAtLineStart"/> the
/// line breaking class CL (no break before it) and each character of <see cref="NotAtLineEnd"/> the class OP (no break after it); a
/// character in both lists permits no break on either side. Characters outside the Basic Multilingual Plane are read as code
/// points; an unpaired surrogate in a list is ignored. The set is immutable.
/// </para>
/// <para>
/// A set applies to text in its language: <see cref="AppliesTo"/> compares the primary language subtags.
/// </para>
/// </remarks>
public sealed class KinsokuSet : IEquatable<KinsokuSet>
{
    private readonly int[] _notAtLineStart;
    private readonly int[] _notAtLineEnd;

    /// <summary>Initializes a set.</summary>
    /// <param name="language">The language tag of the text that the set applies to, for example <c>ja-JP</c>.</param>
    /// <param name="notAtLineStart">The characters that must not start a line (<c>invalStChars</c>).</param>
    /// <param name="notAtLineEnd">The characters that must not end a line (<c>invalEndChars</c>).</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public KinsokuSet(string language, string notAtLineStart, string notAtLineEnd)
    {
        ArgumentNullException.ThrowIfNull(language);
        ArgumentNullException.ThrowIfNull(notAtLineStart);
        ArgumentNullException.ThrowIfNull(notAtLineEnd);
        Language = language;
        NotAtLineStart = notAtLineStart;
        NotAtLineEnd = notAtLineEnd;
        _notAtLineStart = ToCodePoints(notAtLineStart);
        _notAtLineEnd = ToCodePoints(notAtLineEnd);
    }

    /// <summary>Gets the language tag of the text that the set applies to.</summary>
    public string Language { get; }

    /// <summary>Gets the characters that must not start a line.</summary>
    public string NotAtLineStart { get; }

    /// <summary>Gets the characters that must not end a line.</summary>
    public string NotAtLineEnd { get; }

    /// <summary>Gets whether the set applies to text in a language: the primary language subtags are equal, ignoring case.</summary>
    /// <param name="language">The language tag of the text, for example <c>ja-JP</c>, <c>ja</c> or <c>zh_Hans</c>; <see langword="null"/> or empty applies to no set.</param>
    /// <returns><see langword="true"/> when the primary language subtag of <paramref name="language"/> is that of <see cref="Language"/>.</returns>
    public bool AppliesTo(string? language)
    {
        ReadOnlySpan<char> own = PrimarySubtag(Language);
        ReadOnlySpan<char> other = PrimarySubtag(language);
        return !own.IsEmpty && own.Equals(other, StringComparison.OrdinalIgnoreCase);
    }

    /// <inheritdoc/>
    public bool Equals(KinsokuSet? other)
    {
        return other is not null
            && string.Equals(Language, other.Language, StringComparison.OrdinalIgnoreCase)
            && _notAtLineStart.AsSpan().SequenceEqual(other._notAtLineStart)
            && _notAtLineEnd.AsSpan().SequenceEqual(other._notAtLineEnd);
    }

    /// <inheritdoc/>
    public override bool Equals(object? obj)
    {
        return Equals(obj as KinsokuSet);
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Language, StringComparer.OrdinalIgnoreCase);
        foreach (int codePoint in _notAtLineStart)
        {
            hash.Add(codePoint);
        }

        hash.Add(-1);
        foreach (int codePoint in _notAtLineEnd)
        {
            hash.Add(codePoint);
        }

        return hash.ToHashCode();
    }

    /// <summary>Gets whether a character is one that must not start a line.</summary>
    /// <param name="codePoint">The code point.</param>
    /// <returns><see langword="true"/> when <see cref="NotAtLineStart"/> contains it.</returns>
    internal bool IsNotAtLineStart(int codePoint)
    {
        return Array.BinarySearch(_notAtLineStart, codePoint) >= 0;
    }

    /// <summary>Gets whether a character is one that must not end a line.</summary>
    /// <param name="codePoint">The code point.</param>
    /// <returns><see langword="true"/> when <see cref="NotAtLineEnd"/> contains it.</returns>
    internal bool IsNotAtLineEnd(int codePoint)
    {
        return Array.BinarySearch(_notAtLineEnd, codePoint) >= 0;
    }

    private static ReadOnlySpan<char> PrimarySubtag(ReadOnlySpan<char> language)
    {
        language = language.Trim();
        int end = language.IndexOfAny('-', '_');
        return end < 0 ? language : language[..end];
    }

    /// <summary>Gets the sorted distinct code points of a string; unpaired surrogates are left out.</summary>
    private static int[] ToCodePoints(string characters)
    {
        var codePoints = new SortedSet<int>();
        for (int i = 0; i < characters.Length; i++)
        {
            char current = characters[i];
            if (char.IsHighSurrogate(current) && i + 1 < characters.Length && char.IsLowSurrogate(characters[i + 1]))
            {
                codePoints.Add(char.ConvertToUtf32(current, characters[i + 1]));
                i++;
            }
            else if (!char.IsSurrogate(current))
            {
                codePoints.Add(current);
            }
        }

        int[] result = new int[codePoints.Count];
        codePoints.CopyTo(result);
        return result;
    }
}
