// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Primitives.Unicode;
using PowerSharp.Text.Unicode;

namespace PowerSharp.Text.Fonts;

/// <summary>The kinds of built-in fallback chain (chapter 12 section 6.7).</summary>
internal enum FallbackChain
{
    /// <summary>Latin, Greek and Cyrillic.</summary>
    Latin = 0,

    /// <summary>Arabic.</summary>
    Arabic = 1,

    /// <summary>Hebrew.</summary>
    Hebrew = 2,

    /// <summary>Thai and Lao.</summary>
    Thai = 3,

    /// <summary>The Indic scripts (the families depend on the script).</summary>
    Indic = 4,

    /// <summary>Japanese: Han, Hiragana and Katakana of a Japanese run.</summary>
    Japanese = 5,

    /// <summary>Simplified Chinese.</summary>
    SimplifiedChinese = 6,

    /// <summary>Traditional Chinese.</summary>
    TraditionalChinese = 7,

    /// <summary>Korean.</summary>
    Korean = 8,

    /// <summary>Colour emoji.</summary>
    Emoji = 9,

    /// <summary>Symbols.</summary>
    Symbols = 10,

    /// <summary>Mathematical symbols.</summary>
    MathematicalSymbols = 11,
}

/// <summary>
/// The built-in fallback chains (chapter 12 section 6.7, FR-LYT-067): the families that are tried, in order, for a grapheme cluster that
/// the face of the run cannot render and that no caller rule served. The chains are tables of family names; whether a family is installed
/// and covers the cluster is decided by the provider.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="GetChain(ReadOnlySpan{int}, FontSlot, UnicodeScript?, string?, string, EmojiPresentation?)"/> picks the chains for a
/// cluster. An emoji sequence with emoji presentation gets the emoji chain and then the symbol chain (a symbol font has monochrome
/// emoji); one with text presentation (U+FE0E, or an emoji that is text by default) the symbol chain and then the emoji chain. Other
/// clusters follow the script of their first character that has one; a cluster of Common or Inherited characters follows the script
/// of the run, then its slot. Symbols and math take the symbol chains and then the Latin chain. The three Han scripts and the kana and
/// Hangul chains are ordered by the run language: the chain of that language first, then the others (<c>ja</c> Japanese, <c>zh-Hant</c>
/// Traditional, other <c>zh</c> Simplified, <c>ko</c> Korean); without a CJK language the order follows
/// <see cref="FontOptions.DefaultHanScript"/> and the script of the cluster, as the theme script map of section 6.4.3 does. A script
/// that has no chain (Armenian, Georgian, Ethiopic and the rest) is left to the search for any face that covers the cluster.
/// </para>
/// <para>The class is stateless and thread-safe.</para>
/// </remarks>
internal static class BuiltInFallbacks
{
    private static readonly string[] s_latin = ["Segoe UI", "Arial", "Helvetica", "Liberation Sans", "DejaVu Sans", "Noto Sans"];
    private static readonly string[] s_arabic = ["Segoe UI", "Arial", "Tahoma", "Geeza Pro", "Noto Naskh Arabic", "Noto Sans Arabic", "DejaVu Sans"];
    private static readonly string[] s_hebrew = ["Segoe UI", "Arial", "Arial Hebrew", "Noto Sans Hebrew", "DejaVu Sans"];
    private static readonly string[] s_thai = ["Leelawadee UI", "Tahoma", "Thonburi", "Noto Sans Thai", "Noto Sans Lao"];
    private static readonly string[] s_indic = ["Nirmala UI", "Kohinoor Devanagari"];
    private static readonly string[] s_japanese = ["Yu Gothic UI", "Yu Gothic", "Meiryo", "MS Gothic", "Hiragino Sans", "Hiragino Kaku Gothic ProN", "Noto Sans CJK JP", "Noto Sans JP"];
    private static readonly string[] s_simplified = ["Microsoft YaHei", "SimSun", "PingFang SC", "Noto Sans CJK SC", "Noto Sans SC"];
    private static readonly string[] s_traditional = ["Microsoft JhengHei", "PMingLiU", "PingFang TC", "Noto Sans CJK TC", "Noto Sans TC"];
    private static readonly string[] s_korean = ["Malgun Gothic", "Gulim", "Apple SD Gothic Neo", "Noto Sans CJK KR", "Noto Sans KR"];
    private static readonly string[] s_emoji = ["Segoe UI Emoji", "Apple Color Emoji", "Noto Color Emoji", "Twemoji Mozilla"];
    private static readonly string[] s_symbols = ["Segoe UI Symbol", "Apple Symbols", "Noto Sans Symbols 2", "Noto Sans Symbols", "DejaVu Sans"];
    private static readonly string[] s_math = ["Cambria Math", "STIX Two Math", "Noto Sans Math"];

    /// <summary>Gets the families of a chain, in order.</summary>
    /// <param name="chain">The chain.</param>
    /// <param name="script">The script, for the Indic chain, which ends with the Noto Sans family of the script (for example <c>Noto Sans Devanagari</c>); ignored by the others.</param>
    /// <returns>The families.</returns>
    internal static IReadOnlyList<string> GetFamilies(FallbackChain chain, UnicodeScript? script = null)
    {
        switch (chain)
        {
            case FallbackChain.Latin:
                return s_latin;
            case FallbackChain.Arabic:
                return s_arabic;
            case FallbackChain.Hebrew:
                return s_hebrew;
            case FallbackChain.Thai:
                return s_thai;
            case FallbackChain.Indic:
                return NotoSansOf(script) is { } noto ? [.. s_indic, noto] : s_indic;
            case FallbackChain.Japanese:
                return s_japanese;
            case FallbackChain.SimplifiedChinese:
                return s_simplified;
            case FallbackChain.TraditionalChinese:
                return s_traditional;
            case FallbackChain.Korean:
                return s_korean;
            case FallbackChain.Emoji:
                return s_emoji;
            case FallbackChain.Symbols:
                return s_symbols;
            default:
                return s_math;
        }
    }

    /// <summary>Gets the families to try for a grapheme cluster, in order and without repeats.</summary>
    /// <param name="codePoints">The code points of the cluster.</param>
    /// <param name="slot">The font slot of the run.</param>
    /// <param name="runScript">The script of the run (<see cref="FontRequest.Script"/>), or <see langword="null"/> when it is not known.</param>
    /// <param name="language">The run language, a BCP 47 tag, or <see langword="null"/>.</param>
    /// <param name="defaultHanScript">The ISO 15924 code that Han characters take without a CJK language (<see cref="FontOptions.DefaultHanScript"/>).</param>
    /// <param name="emoji">The presentation of the cluster when it is an emoji sequence (UTS #51), else <see langword="null"/>.</param>
    /// <returns>The families; empty when the cluster has no chain and is left to the search for any face that covers it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="defaultHanScript"/> is <see langword="null"/>.</exception>
    internal static IReadOnlyList<string> GetChain(
        ReadOnlySpan<int> codePoints,
        FontSlot slot,
        UnicodeScript? runScript,
        string? language,
        string defaultHanScript,
        EmojiPresentation? emoji)
    {
        ArgumentNullException.ThrowIfNull(defaultHanScript);
        var families = new List<string>();
        if (emoji == EmojiPresentation.Emoji)
        {
            AddAll(families, s_emoji);
            AddAll(families, s_symbols);
            return families;
        }

        if (emoji == EmojiPresentation.Text)
        {
            AddAll(families, s_symbols);
            AddAll(families, s_emoji);
            return families;
        }

        (UnicodeScript? script, int baseCodePoint) = FindScript(codePoints);
        if (script is null)
        {
            // Common and Inherited characters only: symbols have their own chains, the rest follows the run.
            if (baseCodePoint >= 0 && IsSymbol(baseCodePoint))
            {
                if (IsMath(baseCodePoint))
                {
                    AddAll(families, s_math);
                    AddAll(families, s_symbols);
                }
                else
                {
                    AddAll(families, s_symbols);
                    AddAll(families, s_math);
                }

                AddAll(families, s_latin);
                return families;
            }

            script = runScript is { } known && IsStrong(known) ? known : null;
            if (script is null)
            {
                if (slot == FontSlot.EastAsian)
                {
                    AddCjk(families, null, language, defaultHanScript);
                }
                else
                {
                    AddAll(families, s_latin);
                }

                return families;
            }
        }

        AddForScript(families, script.Value, language, defaultHanScript);
        return families;
    }

    private static void AddForScript(List<string> families, UnicodeScript script, string? language, string defaultHanScript)
    {
        switch (script)
        {
            case UnicodeScript.Latin:
            case UnicodeScript.Greek:
            case UnicodeScript.Cyrillic:
                AddAll(families, s_latin);
                break;
            case UnicodeScript.Arabic:
                AddAll(families, s_arabic);
                break;
            case UnicodeScript.Hebrew:
                AddAll(families, s_hebrew);
                break;
            case UnicodeScript.Thai:
            case UnicodeScript.Lao:
                AddAll(families, s_thai);
                break;
            case UnicodeScript.Devanagari:
            case UnicodeScript.Bengali:
            case UnicodeScript.Gurmukhi:
            case UnicodeScript.Gujarati:
            case UnicodeScript.Oriya:
            case UnicodeScript.Tamil:
            case UnicodeScript.Telugu:
            case UnicodeScript.Kannada:
            case UnicodeScript.Malayalam:
            case UnicodeScript.Sinhala:
                AddAll(families, GetFamilies(FallbackChain.Indic, script));
                break;
            case UnicodeScript.Han:
            case UnicodeScript.Hiragana:
            case UnicodeScript.Katakana:
            case UnicodeScript.Hangul:
            case UnicodeScript.Bopomofo:
                AddCjk(families, script, language, defaultHanScript);
                break;
            default:
                break;
        }
    }

    private static void AddCjk(List<string> families, UnicodeScript? script, string? language, string defaultHanScript)
    {
        // The chain of the language of the run first (section 6.7, last paragraph), then the other three in a fixed order.
        FallbackChain first = ThemeScriptMap.GetEastAsianCode(script, language, null, defaultHanScript) switch
        {
            "Jpan" => FallbackChain.Japanese,
            "Hang" => FallbackChain.Korean,
            "Hant" => FallbackChain.TraditionalChinese,
            _ => FallbackChain.SimplifiedChinese,
        };
        AddAll(families, GetFamilies(first));
        foreach (FallbackChain other in (ReadOnlySpan<FallbackChain>)[FallbackChain.Japanese, FallbackChain.SimplifiedChinese, FallbackChain.TraditionalChinese, FallbackChain.Korean])
        {
            if (other != first)
            {
                AddAll(families, GetFamilies(other));
            }
        }
    }

    private static void AddAll(List<string> families, IReadOnlyList<string> additions)
    {
        foreach (string family in additions)
        {
            if (!families.Exists(existing => string.Equals(existing, family, StringComparison.OrdinalIgnoreCase)))
            {
                families.Add(family);
            }
        }
    }

    /// <summary>Finds the first character that has a script of its own, and the first character that needs a glyph.</summary>
    private static (UnicodeScript? Script, int BaseCodePoint) FindScript(ReadOnlySpan<int> codePoints)
    {
        int baseCodePoint = -1;
        foreach (int codePoint in codePoints)
        {
            if (CoreUnicode.IsDefaultIgnorableCodePoint(codePoint))
            {
                continue;
            }

            if (baseCodePoint < 0)
            {
                baseCodePoint = codePoint;
            }

            UnicodeScript script = CoreUnicode.GetScript(codePoint);
            if (IsStrong(script))
            {
                return (script, baseCodePoint);
            }
        }

        return (null, baseCodePoint);
    }

    private static bool IsStrong(UnicodeScript script)
    {
        return script is not (UnicodeScript.Common or UnicodeScript.Inherited or UnicodeScript.Unknown);
    }

    private static bool IsSymbol(int codePoint)
    {
        return CoreUnicode.GetGeneralCategory(codePoint) is UnicodeGeneralCategory.MathSymbol or UnicodeGeneralCategory.OtherSymbol
            or UnicodeGeneralCategory.ModifierSymbol or UnicodeGeneralCategory.CurrencySymbol;
    }

    private static bool IsMath(int codePoint)
    {
        return CoreUnicode.GetGeneralCategory(codePoint) == UnicodeGeneralCategory.MathSymbol
            || codePoint is (>= 0x2200 and <= 0x22FF) or (>= 0x27C0 and <= 0x27EF) or (>= 0x2980 and <= 0x2AFF) or (>= 0x1D400 and <= 0x1D7FF);
    }

    private static string? NotoSansOf(UnicodeScript? script)
    {
        return script switch
        {
            UnicodeScript.Devanagari => "Noto Sans Devanagari",
            UnicodeScript.Bengali => "Noto Sans Bengali",
            UnicodeScript.Gurmukhi => "Noto Sans Gurmukhi",
            UnicodeScript.Gujarati => "Noto Sans Gujarati",
            UnicodeScript.Oriya => "Noto Sans Oriya",
            UnicodeScript.Tamil => "Noto Sans Tamil",
            UnicodeScript.Telugu => "Noto Sans Telugu",
            UnicodeScript.Kannada => "Noto Sans Kannada",
            UnicodeScript.Malayalam => "Noto Sans Malayalam",
            UnicodeScript.Sinhala => "Noto Sans Sinhala",
            _ => null,
        };
    }
}
