// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace PowerSharp.RichText;

/// <summary>The date and time formats of one language.</summary>
/// <param name="Patterns">The patterns of <c>datetime1</c> to <c>datetime13</c>: .NET custom format syntax, with <c>L</c> for a month name that stands alone and <c>TT</c> for the English <c>AM</c> or <c>PM</c>.</param>
/// <param name="Names">The names of the months and days, from the generated tables.</param>
/// <param name="Am">The designator of the hours before noon.</param>
/// <param name="Pm">The designator of the hours after noon.</param>
/// <param name="EnglishFormats">The numbers of the formats that PowerPoint writes with English names, or <see langword="null"/>.</param>
internal sealed record FieldDateTimeLanguage(IReadOnlyList<string> Patterns, CalendarNameSet Names, string Am, string Pm, IReadOnlySet<int>? EnglishFormats = null);

/// <summary>
/// The date and time formats by language (spec 11 sections 6.4.2 and 6.4.3, FR-TXT-164). The formats of the library are in
/// <c>Resources/Fields/DateTimePatterns.json</c>, which was recorded from PowerPoint output (docs/research/field-patterns).
/// </summary>
internal sealed class FieldDateTimePatterns
{
    /// <summary>The number of formats of a language.</summary>
    internal const int FormatCount = 13;

    private const string FallbackTag = "en-US";

    private const string ResourceName = "PowerSharp.Fields.DateTimePatterns.json";

    private static readonly Lazy<FieldDateTimePatterns> s_default = new(Load);

    private readonly Dictionary<string, FieldDateTimeLanguage> _byTag = new(StringComparer.OrdinalIgnoreCase);
    private readonly FieldDateTimeLanguage _fallback;

    /// <summary>Initializes a table.</summary>
    /// <param name="languages">
    /// The languages by full tag. The first entry of a language subtag also serves the tags of that language that have no entry (<c>de-DE</c> serves <c>de-AT</c>). <c>en-US</c> is required.
    /// </param>
    internal FieldDateTimePatterns(IReadOnlyList<KeyValuePair<string, FieldDateTimeLanguage>> languages)
    {
        foreach ((string tag, FieldDateTimeLanguage language) in languages)
        {
            if (language.Patterns.Count != FormatCount)
            {
                throw new ArgumentException("The language " + tag + " does not have 13 date and time patterns.", nameof(languages));
            }

            _byTag.Add(tag, language);
            _ = _byTag.TryAdd(SubtagOf(tag), language);
        }

        _fallback = _byTag[FallbackTag];
    }

    /// <summary>Gets the table of the library.</summary>
    internal static FieldDateTimePatterns Default => s_default.Value;

    /// <summary>Finds the formats of a language: its full tag, then its language subtag, then <c>en-US</c>.</summary>
    /// <param name="tag">The BCP 47 tag, or <see langword="null"/>.</param>
    /// <returns>The formats.</returns>
    internal FieldDateTimeLanguage Find(string? tag)
    {
        if (string.IsNullOrEmpty(tag))
        {
            return _fallback;
        }

        return _byTag.TryGetValue(tag, out FieldDateTimeLanguage? exact) || _byTag.TryGetValue(SubtagOf(tag), out exact) ? exact : _fallback;
    }

    private static string SubtagOf(string tag)
    {
        int end = tag.IndexOf('-', StringComparison.Ordinal);
        return end < 0 ? tag : tag[..end];
    }

    private static FieldDateTimePatterns Load()
    {
        var names = new Dictionary<string, CalendarNameSet>(StringComparer.Ordinal);
        foreach (CalendarNameSet set in CalendarNames.All)
        {
            names.Add(set.Tag, set);
        }

        using Stream resource = typeof(FieldDateTimePatterns).Assembly.GetManifestResourceStream(ResourceName)!;
        using var table = JsonDocument.Parse(resource);
        var languages = new List<KeyValuePair<string, FieldDateTimeLanguage>>(names.Count);
        foreach (JsonElement entry in table.RootElement.GetProperty("languages").EnumerateArray())
        {
            string tag = entry.GetProperty("tag").GetString()!;
            CalendarNameSet set = names[tag];
            var patterns = new List<string>(FormatCount);
            foreach (JsonElement pattern in entry.GetProperty("patterns").EnumerateArray())
            {
                patterns.Add(pattern.GetString()!);
            }

            HashSet<int>? english = null;
            if (entry.TryGetProperty("englishNames", out JsonElement formats))
            {
                english = [];
                foreach (JsonElement format in formats.EnumerateArray())
                {
                    _ = english.Add(format.GetInt32());
                }
            }

            string am = entry.TryGetProperty("am", out JsonElement morning) ? morning.GetString()! : set.Am;
            string pm = entry.TryGetProperty("pm", out JsonElement evening) ? evening.GetString()! : set.Pm;
            languages.Add(new(tag, new FieldDateTimeLanguage(patterns, set, am, pm, english)));
        }

        return new FieldDateTimePatterns(languages);
    }
}
