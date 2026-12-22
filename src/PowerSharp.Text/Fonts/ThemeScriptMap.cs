// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Primitives.Unicode;
using PowerSharp.Text.Shaping;

namespace PowerSharp.Text.Fonts;

/// <summary>
/// The script fonts of one theme font collection (<c>a:font@script</c> entries of <c>a:majorFont</c> or <c>a:minorFont</c>) and the
/// rule that picks the entry for a slot, a script and a language (chapter 12 section 6.4.3, FR-LYT-061, FR-LYT-062). It gives a
/// typeface to a theme reference (<c>+mn-ea</c>, <c>+mj-cs</c>) whose slot of the collection is empty.
/// </summary>
/// <remarks>
/// <para>
/// Keys are ISO 15924 codes compared ignoring case, and include the pseudo-scripts <c>Viet</c> (Vietnamese Latin text) and <c>Uigh</c>
/// (Uyghur text) that Office uses. An entry whose key is not four ASCII letters or whose typeface is empty can never be looked up and
/// is left out; when a code occurs twice, the first entry (file order) wins.
/// </para>
/// <para>
/// The code that a slot looks up is: for the East Asian slot the script of the run language (<c>ja</c> is <c>Jpan</c>, <c>ko</c>
/// <c>Hang</c>, <c>zh</c> with the script subtag <c>Hant</c> or without a script subtag and the region TW, HK or MO <c>Hant</c>, any
/// other <c>zh</c> <c>Hans</c>), else the same for the alternate language, else the script of the character (Hiragana and Katakana
/// <c>Jpan</c>, Hangul <c>Hang</c>, Bopomofo <c>Hant</c>, Han the default Han script, Yi <c>Yiii</c>); a character of any other script
/// (Common punctuation that the East Asian slot took) uses the default Han script as well. For the complex-script slot it is the code
/// of the script of the character, and <c>Uigh</c> for the language <c>ug</c>. For the Latin slot it is <c>Viet</c> for the language
/// <c>vi</c>, otherwise the code of the script of the character; when the map has no entry, the caller uses the typeface of the Latin
/// slot of the collection. Without an entry for the code the slot has no theme typeface, and the slot default applies (section 6.4.1
/// step 3). The map is immutable and thread-safe.
/// </para>
/// </remarks>
public sealed class ThemeScriptMap
{
    private const string VietnameseCode = "Viet";
    private const string UyghurCode = "Uigh";
    private const string JapaneseCode = "Jpan";
    private const string KoreanCode = "Hang";
    private const string TraditionalCode = "Hant";
    private const string SimplifiedCode = "Hans";
    private const string YiCode = "Yiii";
    private const int ScriptCodeLength = 4;

    private readonly Dictionary<string, string> _typefaces;
    private readonly int _hash;

    /// <summary>Initializes a map from the script fonts of a theme font collection.</summary>
    /// <param name="entries">The entries in file order: the ISO 15924 code and the typeface.</param>
    /// <exception cref="ArgumentNullException"><paramref name="entries"/> is <see langword="null"/>.</exception>
    public ThemeScriptMap(IEnumerable<KeyValuePair<string, string>> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        _typefaces = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (KeyValuePair<string, string> entry in entries)
        {
            string? code = entry.Key?.Trim();
            string? typeface = entry.Value?.Trim();
            if (code is null || typeface is null || typeface.Length == 0 || !IsScriptCode(code))
            {
                continue;
            }

            if (_typefaces.TryAdd(code, typeface))
            {
                // A sum, because the order of the entries does not matter.
                _hash += HashCode.Combine(StringComparer.OrdinalIgnoreCase.GetHashCode(code), StringComparer.Ordinal.GetHashCode(typeface));
            }
        }
    }

    /// <summary>Gets a map without entries.</summary>
    internal static ThemeScriptMap Empty { get; } = new([]);

    /// <summary>Gets the number of entries.</summary>
    internal int Count => _typefaces.Count;

    /// <summary>Tells whether another map has the same entries, so that pages with equal themes share their text layouts.</summary>
    /// <param name="obj">The other map.</param>
    /// <returns><see langword="true"/> when the codes, ignoring case, and the typefaces are the same.</returns>
    public override bool Equals(object? obj)
    {
        if (ReferenceEquals(this, obj))
        {
            return true;
        }

        if (obj is not ThemeScriptMap other || other._hash != _hash || other.Count != Count)
        {
            return false;
        }

        foreach (KeyValuePair<string, string> entry in _typefaces)
        {
            if (!other._typefaces.TryGetValue(entry.Key, out string? typeface) || typeface != entry.Value)
            {
                return false;
            }
        }

        return true;
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        return _hash;
    }

    /// <summary>Looks up the typeface of an ISO 15924 code.</summary>
    /// <param name="scriptCode">The code, in any letter case.</param>
    /// <param name="typeface">Receives the typeface; <see langword="null"/> when there is no entry.</param>
    /// <returns><see langword="true"/> when the map has an entry for the code.</returns>
    internal bool TryGetTypeface(string? scriptCode, out string? typeface)
    {
        if (scriptCode is not null && _typefaces.TryGetValue(scriptCode.Trim(), out string? found))
        {
            typeface = found;
            return true;
        }

        typeface = null;
        return false;
    }

    /// <summary>Gets the ISO 15924 code that the East Asian slot looks up (section 6.4.3, first bullet).</summary>
    /// <param name="script">The script of the character, or <see langword="null"/> when it is not known.</param>
    /// <param name="language">The run language, a BCP 47 tag, or <see langword="null"/>.</param>
    /// <param name="alternateLanguage">The alternate run language, or <see langword="null"/>.</param>
    /// <param name="defaultHanScript">The code that Han characters take without a CJK language (<c>FontOptions.DefaultHanScript</c>).</param>
    /// <returns>The code.</returns>
    internal static string GetEastAsianCode(UnicodeScript? script, string? language, string? alternateLanguage, string defaultHanScript)
    {
        ArgumentNullException.ThrowIfNull(defaultHanScript);
        return CodeOfEastAsianLanguage(language)
            ?? CodeOfEastAsianLanguage(alternateLanguage)
            ?? script switch
            {
                UnicodeScript.Hiragana or UnicodeScript.Katakana => JapaneseCode,
                UnicodeScript.Hangul => KoreanCode,
                UnicodeScript.Bopomofo => TraditionalCode,
                UnicodeScript.Yi => YiCode,
                _ => defaultHanScript,
            };
    }

    /// <summary>Gets the ISO 15924 code that the complex-script slot looks up (section 6.4.3, second bullet).</summary>
    /// <param name="script">The script of the character, or <see langword="null"/> when it is not known.</param>
    /// <param name="language">The run language, a BCP 47 tag, or <see langword="null"/>.</param>
    /// <returns><c>Uigh</c> for Uyghur text, else the code of the script; <see langword="null"/> when the script is not known or has no script of its own.</returns>
    internal static string? GetComplexScriptCode(UnicodeScript? script, string? language)
    {
        if (IsPrimaryLanguage(language, "ug"))
        {
            return UyghurCode;
        }

        return script is { } known && HasOwnScript(known) ? ScriptTag.FromScript(known).Code : null;
    }

    /// <summary>Gets the typeface that a collection's script entries give to a slot whose theme typeface is empty.</summary>
    /// <param name="slot">The slot; the symbol slot has no script fonts.</param>
    /// <param name="script">The script of the character (the cluster), or <see langword="null"/> when it is not known.</param>
    /// <param name="language">The run language, a BCP 47 tag, or <see langword="null"/>.</param>
    /// <param name="alternateLanguage">The alternate run language (<c>altLang</c>), or <see langword="null"/>.</param>
    /// <param name="defaultHanScript">The code that Han characters take without a CJK language; <c>Hans</c> unless the options say otherwise.</param>
    /// <returns>The typeface; <see langword="null"/> when the map has no entry, which leaves the typeface to the slot default (or, for the Latin slot, to the Latin typeface of the collection).</returns>
    internal string? Resolve(FontSlot slot, UnicodeScript? script, string? language, string? alternateLanguage = null, string defaultHanScript = SimplifiedCode)
    {
        string? typeface;
        switch (slot)
        {
            case FontSlot.EastAsian:
                _ = TryGetTypeface(GetEastAsianCode(script, language, alternateLanguage, defaultHanScript), out typeface);
                return typeface;
            case FontSlot.ComplexScript:
                _ = TryGetTypeface(GetComplexScriptCode(script, language), out typeface);
                return typeface;
            case FontSlot.Latin:
                if (IsPrimaryLanguage(language, "vi") && TryGetTypeface(VietnameseCode, out typeface))
                {
                    return typeface;
                }

                _ = TryGetTypeface(script is { } known && HasOwnScript(known) ? ScriptTag.FromScript(known).Code : null, out typeface);
                return typeface;
            default:
                return null;
        }
    }

    private static bool HasOwnScript(UnicodeScript script)
    {
        return script is not (UnicodeScript.Common or UnicodeScript.Inherited or UnicodeScript.Unknown);
    }

    private static bool IsScriptCode(string code)
    {
        if (code.Length != ScriptCodeLength)
        {
            return false;
        }

        foreach (char c in code)
        {
            if (!char.IsAsciiLetter(c))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Reads the next subtag of a BCP 47 tag (separated by '-' or '_') and advances past it.</summary>
    private static ReadOnlySpan<char> NextSubtag(ref ReadOnlySpan<char> rest)
    {
        int end = rest.IndexOfAny('-', '_');
        ReadOnlySpan<char> subtag = end < 0 ? rest : rest[..end];
        rest = end < 0 ? default : rest[(end + 1)..];
        return subtag;
    }

    private static bool IsPrimaryLanguage(string? tag, string language)
    {
        if (string.IsNullOrEmpty(tag))
        {
            return false;
        }

        ReadOnlySpan<char> rest = tag;
        return NextSubtag(ref rest).Equals(language, StringComparison.OrdinalIgnoreCase);
    }

    private static string? CodeOfEastAsianLanguage(string? tag)
    {
        if (string.IsNullOrEmpty(tag))
        {
            return null;
        }

        ReadOnlySpan<char> rest = tag;
        ReadOnlySpan<char> primary = NextSubtag(ref rest);
        if (primary.Equals("ja", StringComparison.OrdinalIgnoreCase))
        {
            return JapaneseCode;
        }

        if (primary.Equals("ko", StringComparison.OrdinalIgnoreCase))
        {
            return KoreanCode;
        }

        return primary.Equals("zh", StringComparison.OrdinalIgnoreCase) ? CodeOfChinese(rest) : null;
    }

    private static string CodeOfChinese(ReadOnlySpan<char> subtags)
    {
        // A script subtag (four letters) decides; without one the region does. A singleton starts an extension: nothing after it counts.
        bool traditionalRegion = false;
        while (!subtags.IsEmpty)
        {
            ReadOnlySpan<char> subtag = NextSubtag(ref subtags);
            if (subtag.Length == 1)
            {
                break;
            }

            if (subtag.Length == ScriptCodeLength && IsLetters(subtag))
            {
                if (subtag.Equals(TraditionalCode, StringComparison.OrdinalIgnoreCase))
                {
                    return TraditionalCode;
                }

                if (subtag.Equals(SimplifiedCode, StringComparison.OrdinalIgnoreCase))
                {
                    return SimplifiedCode;
                }
            }
            else if (subtag.Length == 2 && IsLetters(subtag)
                && (subtag.Equals("TW", StringComparison.OrdinalIgnoreCase) || subtag.Equals("HK", StringComparison.OrdinalIgnoreCase) || subtag.Equals("MO", StringComparison.OrdinalIgnoreCase)))
            {
                traditionalRegion = true;
            }
        }

        return traditionalRegion ? TraditionalCode : SimplifiedCode;
    }

    private static bool IsLetters(ReadOnlySpan<char> text)
    {
        foreach (char c in text)
        {
            if (!char.IsAsciiLetter(c))
            {
                return false;
            }
        }

        return true;
    }
}
