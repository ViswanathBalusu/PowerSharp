// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Collections.ObjectModel;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Unicode;
using PowerSharp.Primitives.Values;

namespace PowerSharp.RichText;

/// <summary>How text without a language gets one from its script (spec 11 section 6.11, FR-TXT-215).</summary>
public sealed record LanguageTaggingOptions : OptionsBase
{
    /// <summary>Gets the default options: the languages of <see cref="DefaultMap"/>.</summary>
    public static LanguageTaggingOptions Default { get; } = new();

    /// <summary>
    /// Gets the language that each script stands for by default, by ISO 15924 code. Latin (<c>Latn</c>) and Han (<c>Hani</c>) are not in it, because many languages are written with them.
    /// </summary>
    public static IReadOnlyDictionary<string, string> DefaultMap { get; } = new ReadOnlyDictionary<string, string>(new Dictionary<string, string>(System.StringComparer.OrdinalIgnoreCase)
    {
        ["Cyrl"] = "ru-RU",
        ["Grek"] = "el-GR",
        ["Hebr"] = "he-IL",
        ["Arab"] = "ar-SA",
        ["Thai"] = "th-TH",
        ["Hang"] = "ko-KR",
        ["Hira"] = "ja-JP",
        ["Kana"] = "ja-JP",
        ["Deva"] = "hi-IN",
        ["Beng"] = "bn-IN",
        ["Taml"] = "ta-IN",
        ["Telu"] = "te-IN",
        ["Knda"] = "kn-IN",
        ["Mlym"] = "ml-IN",
        ["Gujr"] = "gu-IN",
        ["Guru"] = "pa-IN",
        ["Geor"] = "ka-GE",
        ["Armn"] = "hy-AM",
        ["Ethi"] = "am-ET",
        ["Khmr"] = "km-KH",
        ["Laoo"] = "lo-LA",
        ["Mymr"] = "my-MM",
        ["Sinh"] = "si-LK",
        ["Tibt"] = "bo-CN",
    });

    /// <summary>
    /// Gets languages by the ISO 15924 code of a script that go before those of <see cref="DefaultMap"/>, for example <c>Cyrl</c> with <c>uk-UA</c> or <c>Latn</c> with <c>de-DE</c>; empty by default.
    /// </summary>
    public IReadOnlyDictionary<string, string> Map { get; init; } = ReadOnlyDictionary<string, string>.Empty;

    /// <inheritdoc/>
    public override void Validate()
    {
        if (Map is null)
        {
            ThrowInvalid(nameof(Map), "The map must not be null.");
        }

        var seen = new HashSet<UnicodeScript>();
        foreach ((string code, string tag) in Map)
        {
            if (!ScriptCodes.TryGet(code, out UnicodeScript script) || !seen.Add(script))
            {
                ThrowInvalid(nameof(Map), "Each key must be the ISO 15924 code of a Unicode script, such as \"Cyrl\", and occur once.");
            }

            if (tag is null || !LanguageTag.IsWellFormed(tag))
            {
                ThrowInvalid(nameof(Map), "Each value must be a well-formed BCP 47 language tag such as \"uk-UA\".");
            }
        }
    }

    /// <summary>Gets the language of each script: the default map with the entries of the caller over it.</summary>
    internal Dictionary<UnicodeScript, string> Resolve()
    {
        var languages = new Dictionary<UnicodeScript, string>();
        foreach (IReadOnlyDictionary<string, string> map in new[] { DefaultMap, Map })
        {
            foreach ((string code, string tag) in map)
            {
                if (ScriptCodes.TryGet(code, out UnicodeScript script))
                {
                    languages[script] = tag;
                }
            }
        }

        return languages;
    }
}

/// <summary>What giving languages to text did (FR-TXT-215).</summary>
/// <param name="Tagged">The number of runs that got a language.</param>
/// <param name="Undecided">The number of runs without a language whose script does not tell one, such as Latin text.</param>
public sealed record LanguageTaggingResult(int Tagged, int Undecided);
