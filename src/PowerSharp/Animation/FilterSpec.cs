// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;

namespace PowerSharp.Animation;

/// <summary>
/// Why a filter text was rejected (spec 20 section 6.7, FR-ANI-067): where, and in words. The reader of a file reports it as PS2003 and
/// keeps the raw text of the attribute.
/// </summary>
/// <param name="Position">The zero-based UTF-16 offset in the text where the problem was detected.</param>
/// <param name="Message">What is wrong, in a sentence without the position.</param>
public readonly record struct FilterParseError(int Position, string Message);

/// <summary>
/// One item of a filter, <c>name</c> or <c>name(parameter)</c> (spec 20 section 6.7, FR-ANI-067, FR-ANI-440): a <see cref="FilterKind"/>
/// with its parameter word or its spoke count. An item with a name or a parameter that the grammar does not define keeps the text and is
/// not supported.
/// </summary>
/// <remarks>
/// The item is immutable and compares by value; a filter is read with <see cref="FilterSpec.Parse(string)"/>. The grammar does not say
/// which parameters go with which names, so a combination such as <c>wipe(in)</c> is supported here; the engine decides what it renders
/// (FR-ANI-441).
/// </remarks>
public sealed record FilterItem
{
    internal FilterItem(FilterKind kind, string? unknownName, FilterParameter? parameter, int? spokes, string? unknownParameter)
    {
        Kind = kind;
        UnknownName = unknownName;
        Parameter = parameter;
        Spokes = spokes;
        UnknownParameter = unknownParameter;
    }

    /// <summary>Gets the name of the filter; <see cref="FilterKind.Unknown"/> when the grammar does not define it.</summary>
    public FilterKind Kind { get; }

    /// <summary>Gets the name as written when <see cref="Kind"/> is <see cref="FilterKind.Unknown"/>; otherwise <see langword="null"/>.</summary>
    public string? UnknownName { get; }

    /// <summary>
    /// Gets the parameter word, <see cref="FilterParameter.Unknown"/> for a parameter that is not supported, or <see langword="null"/>
    /// when the item has no parameter or its parameter is the spoke count of a wheel.
    /// </summary>
    public FilterParameter? Parameter { get; }

    /// <summary>Gets the number of spokes of a <see cref="FilterKind.Wheel"/> (1, 2, 3, 4 or 8), or <see langword="null"/> when the item has no spoke count.</summary>
    public int? Spokes { get; }

    /// <summary>Gets the parameter as written when <see cref="Parameter"/> is <see cref="FilterParameter.Unknown"/>; otherwise <see langword="null"/>.</summary>
    public string? UnknownParameter { get; }

    /// <summary>Gets a value indicating whether the name and the parameter are defined by the grammar; an item that is not supported renders as <c>fade</c> with PS2016 (FR-ANI-440).</summary>
    public bool IsSupported => UnknownName is null && UnknownParameter is null;

    /// <summary>Returns the canonical text of the item: the lower-case name and the parameter word in the spelling of the grammar, for example <c>wipe(down)</c> or <c>wheel(4)</c>; unsupported parts keep their text.</summary>
    /// <returns>The text, independent of the current culture.</returns>
    public override string ToString()
    {
        var builder = new StringBuilder();
        AppendCanonical(builder);
        return builder.ToString();
    }

    internal void AppendCanonical(StringBuilder builder)
    {
        builder.Append(UnknownName ?? FilterTokens.NameOf(Kind));
        if (Spokes is { } spokes)
        {
            builder.Append('(').Append(spokes.ToString(CultureInfo.InvariantCulture)).Append(')');
        }
        else if (Parameter is { } parameter)
        {
            builder.Append('(').Append(UnknownParameter ?? FilterTokens.WordOf(parameter)).Append(')');
        }
    }
}

/// <summary>The token tables of the filter grammar (spec 20 section 6.7).</summary>
internal static class FilterTokens
{
    // In the order of FilterKind from Barn on and of FilterParameter, so that an index maps to a member and back.
    private static readonly string[] s_names =
    [
        "barn", "blinds", "box", "checkerboard", "circle", "diamond", "dissolve", "fade", "image", "pixelate", "plus", "randombar",
        "slide", "stretch", "strips", "wedge", "wheel", "wipe",
    ];

    private static readonly string[] s_words =
    [
        "across", "down", "downLeft", "downRight", "fromBottom", "fromLeft", "fromRight", "fromTop", "horizontal", "in", "inHorizontal",
        "inVertical", "left", "out", "outHorizontal", "outVertical", "right", "up", "upLeft", "upRight", "vertical",
    ];

    /// <summary>Gets the lower-case name of a kind other than <see cref="FilterKind.None"/> and <see cref="FilterKind.Unknown"/>.</summary>
    /// <param name="kind">The kind.</param>
    /// <returns>The name.</returns>
    internal static string NameOf(FilterKind kind)
    {
        return s_names[(int)kind - (int)FilterKind.Barn];
    }

    /// <summary>Gets the spelling of a parameter word of the grammar.</summary>
    /// <param name="parameter">A parameter other than <see cref="FilterParameter.Unknown"/>.</param>
    /// <returns>The word.</returns>
    internal static string WordOf(FilterParameter parameter)
    {
        return s_words[(int)parameter];
    }

    /// <summary>Finds a name without regard to the ASCII case of its letters.</summary>
    /// <param name="name">The name.</param>
    /// <returns>The kind, or <see cref="FilterKind.Unknown"/>.</returns>
    internal static FilterKind FindKind(ReadOnlySpan<char> name)
    {
        for (int i = 0; i < s_names.Length; i++)
        {
            if (EqualsIgnoreAsciiCase(name, s_names[i]))
            {
                return FilterKind.Barn + i;
            }
        }

        return FilterKind.Unknown;
    }

    /// <summary>Finds a parameter word without regard to the ASCII case of its letters.</summary>
    /// <param name="word">The word.</param>
    /// <returns>The parameter, or <see cref="FilterParameter.Unknown"/>.</returns>
    internal static FilterParameter FindWord(ReadOnlySpan<char> word)
    {
        for (int i = 0; i < s_words.Length; i++)
        {
            if (EqualsIgnoreAsciiCase(word, s_words[i]))
            {
                return (FilterParameter)i;
            }
        }

        return FilterParameter.Unknown;
    }

    // The grammar is ASCII; folding only A-Z keeps the comparison independent of the culture and of Unicode case mappings.
    private static bool EqualsIgnoreAsciiCase(ReadOnlySpan<char> text, string token)
    {
        if (text.Length != token.Length)
        {
            return false;
        }

        for (int i = 0; i < text.Length; i++)
        {
            if (Fold(text[i]) != Fold(token[i]))
            {
                return false;
            }
        }

        return true;
    }

    private static char Fold(char c)
    {
        return c is >= 'A' and <= 'Z' ? (char)(c | 0x20) : c;
    }
}

/// <summary>
/// The filter of an effect behavior (<c>p:animEffect@filter</c>, spec 20 sections 3.5 and 6.7, FR-ANI-066, FR-ANI-067, FR-ANI-440):
/// the text <c>name(parameter)</c>, such as <c>wipe(down)</c> or <c>wheel(4)</c>, read into its <see cref="Kind"/>, its
/// <see cref="Parameter"/> or <see cref="Spokes"/>, and the text itself.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Parse(string)"/> implements the grammar <c>filter = item *( ";" item )</c> strictly and without regard to the case of names and
/// parameter words, and does not depend on the culture. PowerPoint writes one item; further items are kept in <see cref="Items"/>, and
/// <see cref="Kind"/>, <see cref="Parameter"/> and <see cref="Spokes"/> describe the first. The empty text is the filter
/// <see cref="FilterKind.None"/>. A text that is well formed but names a filter or a parameter that the grammar does not define is read
/// as an unsupported filter, and <see cref="IsSupported"/> is <see langword="false"/>; a text that is not well formed (an unclosed
/// parenthesis, an empty item, a stray character) is rejected, and the reader of a file reports PS2003 and keeps the raw text.
/// </para>
/// <para>
/// A parsed filter formats back to the text it was parsed from with <see cref="ToString"/>, however that text spells names and
/// parameters (<see cref="RawText"/>); a filter that was built with <see cref="Create"/> formats to the canonical form, which
/// <see cref="ToCanonicalString"/> gives for any filter and which parses to an equal filter. Filters are equal when their items are
/// equal; the spelling of the text they were parsed from does not matter. The parser reads the text once from left to right without
/// backtracking, so its time and memory are linear in the length of the text.
/// </para>
/// </remarks>
public sealed class FilterSpec : IEquatable<FilterSpec>
{
    private static readonly FilterSpec s_none = new([], string.Empty);

    private readonly FilterItem[] _items;

    private FilterSpec(FilterItem[] items, string rawText)
    {
        _items = items;
        Items = new ReadOnlyCollection<FilterItem>(items);
        RawText = rawText;
        bool supported = true;
        foreach (FilterItem item in items)
        {
            supported &= item.IsSupported;
        }

        IsSupported = supported;
    }

    /// <summary>Gets the filter without items, the empty text. Its <see cref="Kind"/> is <see cref="FilterKind.None"/>.</summary>
    public static FilterSpec None => s_none;

    /// <summary>Gets the name of the first item, or <see cref="FilterKind.None"/> when the filter has no items.</summary>
    public FilterKind Kind => _items.Length == 0 ? FilterKind.None : _items[0].Kind;

    /// <summary>Gets the parameter of the first item; see <see cref="FilterItem.Parameter"/>. It is <see langword="null"/> when the filter has no items.</summary>
    public FilterParameter? Parameter => _items.Length == 0 ? null : _items[0].Parameter;

    /// <summary>Gets the spoke count of the first item; see <see cref="FilterItem.Spokes"/>. It is <see langword="null"/> when the filter has no items.</summary>
    public int? Spokes => _items.Length == 0 ? null : _items[0].Spokes;

    /// <summary>Gets the items in order. The list is empty for the empty text.</summary>
    public IReadOnlyList<FilterItem> Items { get; }

    /// <summary>Gets a value indicating whether every item has a name and a parameter that the grammar defines. An unsupported filter renders as <c>fade</c> with PS2016 (FR-ANI-440).</summary>
    public bool IsSupported { get; }

    /// <summary>Gets the exact text that the filter was parsed from, or the canonical text for a filter that was built.</summary>
    public string RawText { get; }

    /// <summary>Creates a filter of one item.</summary>
    /// <param name="kind">The name; <see cref="FilterKind.None"/> gives the empty filter.</param>
    /// <param name="parameter">The parameter word, or <see langword="null"/>.</param>
    /// <param name="spokes">The spoke count of a <see cref="FilterKind.Wheel"/>, 1, 2, 3, 4 or 8, or <see langword="null"/>.</param>
    /// <returns>The filter, whose text is the canonical form.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> or <paramref name="parameter"/> is not a member of its enumeration, or <paramref name="spokes"/> is not 1, 2, 3, 4 or 8.</exception>
    /// <exception cref="ArgumentException"><paramref name="kind"/> or <paramref name="parameter"/> is <c>Unknown</c>, which only a parsed text can have; <paramref name="spokes"/> is given for a kind other than <see cref="FilterKind.Wheel"/> or together with <paramref name="parameter"/>; or the kind is <see cref="FilterKind.None"/> and a parameter or spoke count is given.</exception>
    public static FilterSpec Create(FilterKind kind, FilterParameter? parameter = null, int? spokes = null)
    {
        ModelProperty.ThrowIfUndefined(kind, nameof(kind));
        if (parameter is { } word)
        {
            ModelProperty.ThrowIfUndefined(word, nameof(parameter));
        }

        if (kind == FilterKind.Unknown || parameter == FilterParameter.Unknown)
        {
            throw new ArgumentException("A filter built in code needs a name and parameter of the grammar; Unknown only arises from a text that is read.", nameof(kind));
        }

        if (kind == FilterKind.None)
        {
            if (parameter is not null || spokes is not null)
            {
                throw new ArgumentException("The empty filter has no parameter or spoke count.", nameof(parameter));
            }

            return s_none;
        }

        if (spokes is { } count)
        {
            if (kind != FilterKind.Wheel || parameter is not null)
            {
                throw new ArgumentException("A spoke count belongs to the wheel filter and replaces its parameter word.", nameof(spokes));
            }

            if (!IsSpokeCount(count))
            {
                throw new ArgumentOutOfRangeException(nameof(spokes), count, "A wheel has 1, 2, 3, 4 or 8 spokes.");
            }
        }

        var item = new FilterItem(kind, null, parameter, spokes, null);
        return new FilterSpec([item], item.ToString());
    }

    /// <summary>Parses the filter text of a <c>p:animEffect</c> behavior.</summary>
    /// <param name="text">The text, for example <c>wipe(down)</c>.</param>
    /// <returns>The filter, which formats back to <paramref name="text"/> with <see cref="ToString"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
    /// <exception cref="FormatException"><paramref name="text"/> is not well formed; the message names the position.</exception>
    public static FilterSpec Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (TryParse(text, out FilterSpec? spec, out FilterParseError error))
        {
            return spec;
        }

        throw new FormatException(string.Create(CultureInfo.InvariantCulture, $"The filter is not valid at position {error.Position}: {error.Message}"));
    }

    /// <summary>Tries to parse the filter text of a <c>p:animEffect</c> behavior.</summary>
    /// <param name="text">The text.</param>
    /// <param name="spec">The filter, or <see langword="null"/> when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when <paramref name="text"/> is well formed, including a filter that is not supported.</returns>
    public static bool TryParse([NotNullWhen(true)] string? text, [NotNullWhen(true)] out FilterSpec? spec)
    {
        return TryParse(text, out spec, out _);
    }

    /// <summary>Tries to parse the filter text of a <c>p:animEffect</c> behavior.</summary>
    /// <param name="text">The text.</param>
    /// <param name="spec">The filter, or <see langword="null"/> when the method returns <see langword="false"/>.</param>
    /// <param name="error">The position and the reason of the failure, or the default value when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when <paramref name="text"/> is well formed, including a filter that is not supported.</returns>
    public static bool TryParse([NotNullWhen(true)] string? text, [NotNullWhen(true)] out FilterSpec? spec, out FilterParseError error)
    {
        if (text is null)
        {
            spec = null;
            error = new FilterParseError(0, "The filter text is missing.");
            return false;
        }

        if (text.Length == 0)
        {
            spec = s_none;
            error = default;
            return true;
        }

        var items = new List<FilterItem>();
        if (!TryReadItems(text, items, out error))
        {
            spec = null;
            return false;
        }

        spec = new FilterSpec([.. items], text);
        return true;
    }

    /// <summary>Returns whether another filter has equal items, whatever the text they were parsed from.</summary>
    /// <param name="other">The other filter.</param>
    /// <returns><see langword="true"/> when the filters are equal.</returns>
    public bool Equals(FilterSpec? other)
    {
        return other is not null && _items.AsSpan().SequenceEqual(other._items);
    }

    /// <inheritdoc/>
    public override bool Equals(object? obj)
    {
        return Equals(obj as FilterSpec);
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        var hash = new HashCode();
        foreach (FilterItem item in _items)
        {
            hash.Add(item);
        }

        return hash.ToHashCode();
    }

    /// <summary>Returns the text that is written to the file: <see cref="RawText"/>.</summary>
    /// <returns>The text, independent of the current culture.</returns>
    public override string ToString()
    {
        return RawText;
    }

    /// <summary>Returns the canonical form of the filter: lower-case names, parameter words in the spelling of the grammar, items separated by <c>;</c>. It parses to an equal filter.</summary>
    /// <returns>The text, independent of the current culture.</returns>
    public string ToCanonicalString()
    {
        var builder = new StringBuilder();
        for (int i = 0; i < _items.Length; i++)
        {
            if (i > 0)
            {
                builder.Append(';');
            }

            _items[i].AppendCanonical(builder);
        }

        return builder.ToString();
    }

    private static bool IsSpokeCount(int value)
    {
        return value is 1 or 2 or 3 or 4 or 8;
    }

    // A name or parameter is a run of characters other than parentheses, semicolons, white space and control characters; whether the
    // run is a name or a word of the grammar is decided afterwards, so that an unknown one is kept instead of rejected.
    private static bool IsWordChar(char c)
    {
        return c is not ('(' or ')' or ';') && !char.IsWhiteSpace(c) && !char.IsControl(c);
    }

    private static int SkipWord(string text, int position)
    {
        while (position < text.Length && IsWordChar(text[position]))
        {
            position++;
        }

        return position;
    }

    private static bool TryReadItems(string text, List<FilterItem> items, out FilterParseError error)
    {
        int position = 0;
        while (true)
        {
            int nameStart = position;
            position = SkipWord(text, position);
            if (position == nameStart)
            {
                error = new FilterParseError(position, position < text.Length ? "A filter name is expected here." : "A filter name is expected after ';'.");
                return false;
            }

            ReadOnlySpan<char> name = text.AsSpan(nameStart, position - nameStart);
            FilterKind kind = FilterTokens.FindKind(name);
            string? unknownName = kind == FilterKind.Unknown ? name.ToString() : null;
            FilterItem item;
            if (position < text.Length && text[position] == '(')
            {
                position++;
                int wordStart = position;
                position = SkipWord(text, position);
                if (position == wordStart)
                {
                    error = new FilterParseError(position, "A parameter is expected after '('.");
                    return false;
                }

                if (position == text.Length || text[position] != ')')
                {
                    error = new FilterParseError(position, "')' is expected after the parameter.");
                    return false;
                }

                item = ReadParameter(kind, unknownName, text.AsSpan(wordStart, position - wordStart));
                position++;
            }
            else
            {
                item = new FilterItem(kind, unknownName, null, null, null);
            }

            items.Add(item);
            if (position == text.Length)
            {
                error = default;
                return true;
            }

            if (text[position] != ';')
            {
                error = new FilterParseError(position, "';' or the end of the text is expected after the filter item.");
                return false;
            }

            position++;
        }
    }

    // Digits are the spoke count of a wheel (1, 2, 3, 4 or 8); any other number, and digits for another name, are not supported.
    private static FilterItem ReadParameter(FilterKind kind, string? unknownName, ReadOnlySpan<char> word)
    {
        if (char.IsAsciiDigit(word[0]))
        {
            bool allDigits = true;
            foreach (char c in word)
            {
                allDigits &= char.IsAsciiDigit(c);
            }

            if (allDigits)
            {
                if (kind == FilterKind.Wheel
                    && int.TryParse(word, NumberStyles.None, CultureInfo.InvariantCulture, out int spokes)
                    && IsSpokeCount(spokes))
                {
                    return new FilterItem(kind, unknownName, null, spokes, null);
                }

                return new FilterItem(kind, unknownName, FilterParameter.Unknown, null, word.ToString());
            }
        }

        FilterParameter parameter = FilterTokens.FindWord(word);
        return new FilterItem(kind, unknownName, parameter, null, parameter == FilterParameter.Unknown ? word.ToString() : null);
    }
}
