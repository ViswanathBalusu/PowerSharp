// The OpenType language system tag table of tools/UnicodeGen (chapter 12 FR-LYT-144, T12.04.02): maps BCP 47 primary language
// subtags to the OpenType language system tags that the OpenType language tag registry registers for them, and writes the map as
// src/PowerSharp.Text/Shaping/LanguageSystemTags.g.cs.
//
// Inputs (committed, see the header of each file for its source and hashes):
//   eng/opentype/language-tags.tsv   the registry: tag, ISO 639 codes, status, name
//   eng/opentype/iso-639.tsv         ISO 639-1 to ISO 639-3 identifiers, and macrolanguage members
//
// A three-letter code maps to the registry tags that list it, in this order: tags that are not deprecated first, then tags that
// list only this code (the language itself) before tags that list several (a group such as 'ATH '), then registry order. A code
// that no tag lists falls back to its macrolanguage when that has tags (arb -> 'ARA '), and a macrolanguage that no tag lists to
// the tags of its individual languages in ordinal order of their codes (hbs -> 'BOS ', 'HRV ', 'SRB '). A two-letter code maps as
// its ISO 639-3 identifier.
//
// Like UnicodeTableGenerator.cs this file is pure (no file or network access): UnicodeGen.cs reads the inputs and writes the output.
using System.Globalization;
using System.Text;

namespace PowerSharp.UnicodeGen;

/// <summary>One row of the OpenType language system tag registry.</summary>
/// <param name="Tag">The tag, four characters with trailing spaces.</param>
/// <param name="Codes">The ISO 639 codes the registry gives, possibly none.</param>
/// <param name="Deprecated">Whether the registry marks the tag deprecated.</param>
/// <param name="Name">The name of the language system.</param>
/// <param name="Order">The row number in registry order, from 0.</param>
internal sealed record LanguageSystemRow(string Tag, IReadOnlyList<string> Codes, bool Deprecated, string Name, int Order);

/// <summary>The relations between ISO 639 codes that the mapping needs.</summary>
/// <param name="Part1">ISO 639-1 code to ISO 639-3 identifier.</param>
/// <param name="Members">Macrolanguage to its active individual languages, in ordinal order.</param>
internal sealed record Iso639Relations(IReadOnlyDictionary<string, string> Part1, IReadOnlyDictionary<string, IReadOnlyList<string>> Members);

/// <summary>Builds and writes the language system tag table.</summary>
internal static class OpenTypeTagsGenerator
{
    /// <summary>The repository path of the registry extract.</summary>
    public const string RegistryPath = "eng/opentype/language-tags.tsv";

    /// <summary>The repository path of the ISO 639 relations.</summary>
    public const string Iso639Path = "eng/opentype/iso-639.tsv";

    /// <summary>The repository path of the generated file.</summary>
    public const string OutputPath = "src/PowerSharp.Text/Shaping/LanguageSystemTags.g.cs";

    private const int KeysPerLine = 8;

    /// <summary>Parses the registry extract.</summary>
    /// <param name="text">The content of <see cref="RegistryPath"/>.</param>
    /// <returns>The rows in registry order.</returns>
    /// <exception cref="InvalidDataException">A row is malformed or a tag is registered twice.</exception>
    public static List<LanguageSystemRow> ParseRegistry(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        List<LanguageSystemRow> rows = [];
        HashSet<string> seen = new(StringComparer.Ordinal);
        int lineNumber = 0;
        foreach (string line in text.ReplaceLineEndings("\n").Split('\n'))
        {
            lineNumber++;
            if (line.Length == 0 || line[0] == '#')
            {
                continue;
            }

            string[] fields = line.Split('\t');
            if (fields.Length != 4 || fields[0].Length is < 2 or > 4 || !fields[0].All(c => c is (>= 'A' and <= 'Z') or (>= '0' and <= '9')))
            {
                throw new InvalidDataException(Invariant($"{RegistryPath} line {lineNumber}: expected 'tag, ISO 639 codes, status, name' with a tag of two to four capital letters or digits"));
            }

            string[] codes = fields[1].Length == 0 ? [] : fields[1].Split(',');
            if (codes.Any(code => !IsCode(code, 3)))
            {
                throw new InvalidDataException(Invariant($"{RegistryPath} line {lineNumber}: an ISO 639 code is not three lowercase letters"));
            }

            if (fields[2] is not ("" or "deprecated"))
            {
                throw new InvalidDataException(Invariant($"{RegistryPath} line {lineNumber}: the status must be empty or 'deprecated'"));
            }

            string tag = fields[0].PadRight(4);
            if (!seen.Add(tag))
            {
                throw new InvalidDataException(Invariant($"{RegistryPath} line {lineNumber}: the tag '{tag}' is registered twice"));
            }

            rows.Add(new LanguageSystemRow(tag, codes, fields[2] == "deprecated", fields[3], rows.Count));
        }

        if (rows.Count == 0)
        {
            throw new InvalidDataException(RegistryPath + " has no rows");
        }

        return rows;
    }

    /// <summary>Parses the ISO 639 relations.</summary>
    /// <param name="text">The content of <see cref="Iso639Path"/>.</param>
    /// <returns>The relations.</returns>
    /// <exception cref="InvalidDataException">A row is malformed or an ISO 639-1 code is listed twice.</exception>
    public static Iso639Relations ParseIso639(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        SortedDictionary<string, string> part1 = new(StringComparer.Ordinal);
        SortedDictionary<string, SortedSet<string>> members = new(StringComparer.Ordinal);
        int lineNumber = 0;
        foreach (string line in text.ReplaceLineEndings("\n").Split('\n'))
        {
            lineNumber++;
            if (line.Length == 0 || line[0] == '#')
            {
                continue;
            }

            string[] fields = line.Split('\t');
            bool valid = fields.Length == 3 && fields[0] switch
            {
                "part1" => IsCode(fields[1], 2) && IsCode(fields[2], 3) && part1.TryAdd(fields[1], fields[2]),
                "macro" => IsCode(fields[1], 3) && IsCode(fields[2], 3),
                _ => false,
            };
            if (!valid)
            {
                throw new InvalidDataException(Invariant($"{Iso639Path} line {lineNumber}: expected 'part1, xx, xxx' (each ISO 639-1 code once) or 'macro, xxx, xxx'"));
            }

            if (fields[0] == "macro")
            {
                if (!members.TryGetValue(fields[1], out SortedSet<string>? set))
                {
                    set = new SortedSet<string>(StringComparer.Ordinal);
                    members.Add(fields[1], set);
                }

                set.Add(fields[2]);
            }
        }

        return new Iso639Relations(part1, members.ToDictionary(p => p.Key, p => (IReadOnlyList<string>)[.. p.Value], StringComparer.Ordinal));
    }

    /// <summary>Builds the map from language subtags to tags (see the header of this file).</summary>
    /// <param name="registry">The registry rows.</param>
    /// <param name="iso">The ISO 639 relations.</param>
    /// <returns>Two- and three-letter subtags to tags in order of preference, sorted ordinally by subtag; subtags without a tag are left out.</returns>
    public static SortedDictionary<string, IReadOnlyList<string>> BuildMap(IReadOnlyList<LanguageSystemRow> registry, Iso639Relations iso)
    {
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(iso);
        Dictionary<string, List<LanguageSystemRow>> byCode = new(StringComparer.Ordinal);
        foreach (LanguageSystemRow row in registry)
        {
            foreach (string code in row.Codes)
            {
                if (!byCode.TryGetValue(code, out List<LanguageSystemRow>? rows))
                {
                    rows = [];
                    byCode.Add(code, rows);
                }

                rows.Add(row);
            }
        }

        SortedDictionary<string, IReadOnlyList<string>> direct = new(StringComparer.Ordinal);
        foreach ((string code, List<LanguageSystemRow> rows) in byCode)
        {
            direct.Add(code, [.. rows.OrderBy(r => r.Deprecated).ThenBy(r => r.Codes.Count == 1 ? 0 : 1).ThenBy(r => r.Order).Select(r => r.Tag)]);
        }

        SortedDictionary<string, IReadOnlyList<string>> map = new(direct, StringComparer.Ordinal);

        // Individual languages without a tag of their own take the tags of their macrolanguage.
        foreach ((string macro, IReadOnlyList<string> individuals) in iso.Members.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            if (!direct.TryGetValue(macro, out IReadOnlyList<string>? macroTags))
            {
                continue;
            }

            foreach (string individual in individuals)
            {
                if (!map.TryGetValue(individual, out IReadOnlyList<string>? existing))
                {
                    map.Add(individual, macroTags);
                }
                else if (!direct.ContainsKey(individual))
                {
                    // A member of two macrolanguages: both lists, the earlier macrolanguage first.
                    map[individual] = [.. existing.Concat(macroTags).Distinct(StringComparer.Ordinal)];
                }
            }
        }

        // Macrolanguages without a tag take the tags of their individual languages.
        foreach ((string macro, IReadOnlyList<string> individuals) in iso.Members.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            if (map.ContainsKey(macro))
            {
                continue;
            }

            List<string> tags = [.. individuals.Where(direct.ContainsKey).SelectMany(i => direct[i]).Distinct(StringComparer.Ordinal)];
            if (tags.Count > 0)
            {
                map.Add(macro, tags);
            }
        }

        foreach ((string twoLetters, string threeLetters) in iso.Part1)
        {
            if (map.TryGetValue(threeLetters, out IReadOnlyList<string>? tags))
            {
                map.Add(twoLetters, tags);
            }
        }

        return map;
    }

    /// <summary>Writes the generated file.</summary>
    /// <param name="map">The map of <see cref="BuildMap"/>.</param>
    /// <param name="registry">The registry rows, for the list of registered tags.</param>
    /// <returns>The file.</returns>
    public static GeneratedFile Emit(SortedDictionary<string, IReadOnlyList<string>> map, IReadOnlyList<LanguageSystemRow> registry)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(registry);

        // The tag lists are pooled: keys with the same list share it.
        List<string> pool = [];
        Dictionary<string, int> listStarts = new(StringComparer.Ordinal);
        List<int> starts = [];
        List<int> lengths = [];
        // The keys are written in the order of their packed values, which the binary search of the runtime needs.
        string[] keys = [.. map.Keys.OrderBy(Pack)];
        foreach (string key in keys)
        {
            IReadOnlyList<string> tags = map[key];
            string joined = string.Join("|", tags);
            if (!listStarts.TryGetValue(joined, out int start))
            {
                start = pool.Count;
                listStarts.Add(joined, start);
                pool.AddRange(tags);
            }

            if (start > ushort.MaxValue || tags.Count > byte.MaxValue)
            {
                throw new InvalidDataException("the language system tag pool does not fit the generated index types");
            }

            starts.Add(start);
            lengths.Add(tags.Count);
        }

        CSharpTableWriter w = new();
        w.Line("// <auto-generated/>");
        w.Line("// Copyright (c) PowerSharp contributors. Licensed under the MIT license.");
        w.Line("// Generated by tools/UnicodeGen/OpenTypeTagsGen.cs from the OpenType language system tag registry (" + RegistryPath + ")");
        w.Line("// and the ISO 639-3 code tables (" + Iso639Path + "). Do not edit: run");
        w.Line("// `dotnet run tools/UnicodeGen/UnicodeGen.cs -- generate` (chapter 12 FR-LYT-144, T12.04.02).");
        w.Line("#nullable enable");
        w.Line();
        w.Line("using System;");
        w.Line();
        w.Line("namespace PowerSharp.Text.Shaping;");
        w.Line();
        w.Line("/// <summary>The language system tags of the OpenType registry for each BCP 47 primary language subtag (generated data).</summary>");
        w.Line("internal static partial class LanguageSystemTags");
        w.Open();
        w.Line(Invariant($"/// <summary>The number of tags of the registry.</summary>"));
        w.Line(Invariant($"internal const int RegisteredTagCount = {registry.Count};"));
        w.Line();
        w.Line("/// <summary>The language subtags with tags, packed as three lowercase ASCII letters (the third 0 for a two-letter subtag), ascending.</summary>");
        w.Line("private static ReadOnlySpan<uint> SubtagKeys =>");
        w.Line("[");
        for (int i = 0; i < keys.Length; i += KeysPerLine)
        {
            StringBuilder line = new("    ");
            StringBuilder comment = new(" // ");
            for (int k = i; k < Math.Min(i + KeysPerLine, keys.Length); k++)
            {
                line.Append(Invariant($"0x{Pack(keys[k]):X6}, "));
                comment.Append(keys[k]).Append(' ');
            }

            w.Line(line.ToString().TrimEnd() + comment.ToString().TrimEnd());
        }

        w.Line("];");
        w.Line();
        w.Line("/// <summary>For each entry of <see cref=\"SubtagKeys\"/>, the index of its first tag in <see cref=\"TagPool\"/>.</summary>");
        w.SpanProperty("private static", "ushort", "ListStarts", starts.Select(s => (ushort)s).ToList());
        w.Line();
        w.Line("/// <summary>For each entry of <see cref=\"SubtagKeys\"/>, the number of its tags.</summary>");
        w.SpanProperty("private static", "byte", "ListLengths", lengths.Select(l => (byte)l).ToList());
        w.Line();
        w.Line("/// <summary>The tag lists, each in order of preference.</summary>");
        w.Line("private static ReadOnlySpan<uint> TagPool =>");
        w.Line("[");
        foreach (string tag in pool)
        {
            w.Line(Invariant($"    0x{TagValue(tag):X8}, // '{tag}'"));
        }

        w.Line("];");
        w.Close();
        return new GeneratedFile(OutputPath, w.ToString());
    }

    /// <summary>Packs a two- or three-letter subtag as the generated keys do.</summary>
    /// <param name="code">The subtag in lowercase ASCII.</param>
    /// <returns>The key.</returns>
    public static uint Pack(string code)
    {
        ArgumentNullException.ThrowIfNull(code);
        return ((uint)code[0] << 16) | ((uint)code[1] << 8) | (code.Length > 2 ? code[2] : 0u);
    }

    private static uint TagValue(string tag)
    {
        return ((uint)tag[0] << 24) | ((uint)tag[1] << 16) | ((uint)tag[2] << 8) | tag[3];
    }

    private static bool IsCode(string code, int length)
    {
        return code.Length == length && code.All(c => c is >= 'a' and <= 'z');
    }

    private static string Invariant(FormattableString text)
    {
        return FormattableString.Invariant(text);
    }
}
