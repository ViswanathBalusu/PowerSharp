// The character classes of the Indic shaper of tools/UnicodeGen (chapter 12 FR-LYT-173, T12.08.03): derives, for the characters of
// the nine scripts of the Indic shaper (Devanagari, Bengali, Gurmukhi, Gujarati, Oriya, Tamil, Telugu, Kannada and Malayalam) and the
// shared characters their syllables use, the character class of the syllable patterns of the Microsoft Indic specifications and the
// reordering position, and writes them as src/PowerSharp.Text/Shaping/Shapers/Indic/IndicCategories.g.cs.
//
// Inputs: Indic_Syllabic_Category, Indic_Positional_Category, General_Category and Script of the parsed UCD, the canonical
// decompositions of UnicodeData.txt, and the reordering class tables of the specifications transcribed in
// eng/opentype/indic-reordering.tsv (see its header). The rules are written out in DeriveCategory and DerivePosition.
//
// Like UnicodeTableGenerator.cs this file is pure (no file or network access): UnicodeGen.cs reads the inputs and writes the output.
using System.Globalization;
using System.Text;

namespace PowerSharp.UnicodeGen;

/// <summary>One row of the reordering class tables: the code points of a script and their class.</summary>
/// <param name="Script">The ISO 15924 code of the script, for example "Deva".</param>
/// <param name="CodePoints">The code points.</param>
/// <param name="Position">The class, a name of <see cref="IndicCategoriesGenerator.Positions"/>.</param>
internal sealed record IndicReorderingRow(string Script, IReadOnlyList<int> CodePoints, string Position);

/// <summary>Builds and writes the character classes of the Indic shaper.</summary>
internal static class IndicCategoriesGenerator
{
    /// <summary>The repository path of the transcribed reordering class tables.</summary>
    public const string ReorderingPath = "eng/opentype/indic-reordering.tsv";

    /// <summary>The repository path of the generated file.</summary>
    public const string OutputPath = "src/PowerSharp.Text/Shaping/Shapers/Indic/IndicCategories.g.cs";

    /// <summary>The first code point of the table of the nine script blocks (Devanagari).</summary>
    public const int ScriptBlocksFirst = 0x0900;

    /// <summary>The last code point of the table of the nine script blocks (the end of the Malayalam block).</summary>
    public const int ScriptBlocksLast = 0x0D7F;

    /// <summary>The character classes, in enum order, with their documentation (the symbols of the specifications' syllable patterns).</summary>
    public static readonly (string Name, string Summary)[] Categories =
    [
        ("Other", "A character that is not part of an Indic syllable."),
        ("Consonant", "A consonant (C)."),
        ("Ra", "The consonant Ra of the script (C), which forms the reph before a halant at the start of a syllable."),
        ("Vowel", "An independent vowel (V)."),
        ("Nukta", "A nukta (N)."),
        ("Halant", "A halant, or virama (H)."),
        ("Zwnj", "The zero width non-joiner (ZWNJ)."),
        ("Zwj", "The zero width joiner (ZWJ)."),
        ("Matra", "A dependent vowel sign, or matra (M)."),
        ("SyllableModifier", "A syllable modifier: candrabindu, anusvara, visarga and similar signs (SM)."),
        ("Vedic", "A Vedic sign (VD)."),
        ("Anudatta", "The anudatta U+0952 (A)."),
        ("Placeholder", "A consonant placeholder: the no-break space and the other characters Unicode classifies so (NBSP)."),
        ("DottedCircle", "The dotted circle U+25CC, which shaping puts before the marks of a broken cluster."),
        ("Repha", "A character that encodes the reph itself, U+0D4E (Malayalam dot reph)."),
        ("Symbol", "A sign that takes marks without being a consonant: the avagraha and the symbols of the script blocks."),
    ];

    /// <summary>The reordering positions, in enum (and sort) order, with their documentation.</summary>
    public static readonly (string Name, string Summary)[] Positions =
    [
        ("Start", "The Ra and halant that form the reph, at the start of the syllable until final reordering."),
        ("BeforeHalf", "A pre-base matra that initial reordering moves before the first half form (the class BeforeHalf of the specifications)."),
        ("PreBaseConsonant", "A consonant before the base (a half form), with its nukta and halant."),
        ("BeforeMain", "A pre-base matra that final reordering moves immediately before the main consonant (the class BeforeMain)."),
        ("BaseConsonant", "The base consonant, independent vowel or placeholder of the syllable."),
        ("AfterMain", "After the main consonant (the class AfterMain)."),
        ("BeforeSubscript", "Before the below-base consonants (the class BeforeSubscript)."),
        ("BelowBaseConsonant", "A below-base consonant, with its halant and nukta."),
        ("AfterSubscript", "After the below-base consonants (the class AfterSubscript)."),
        ("BeforePostscript", "Before the post-base consonants (the class BeforePostscript)."),
        ("PostBaseConsonant", "A post-base consonant, with its halant and nukta."),
        ("AfterPostscript", "After the post-base consonants (the class AfterPostscript)."),
        ("End", "At the end of the syllable: syllable modifiers and Vedic signs without a class of their own."),
    ];

    /// <summary>The blocks of the nine scripts: ISO 15924 code, first and last code point.</summary>
    private static readonly (string Script, int First, int Last)[] s_scriptBlocks =
    [
        ("Deva", 0x0900, 0x097F), ("Beng", 0x0980, 0x09FF), ("Guru", 0x0A00, 0x0A7F), ("Gujr", 0x0A80, 0x0AFF), ("Orya", 0x0B00, 0x0B7F),
        ("Taml", 0x0B80, 0x0BFF), ("Telu", 0x0C00, 0x0C7F), ("Knda", 0x0C80, 0x0CFF), ("Mlym", 0x0D00, 0x0D7F),
    ];

    /// <summary>The other ranges the table covers: Vedic Extensions and Devanagari Extended, whose marks the syllables of every Indic script take.</summary>
    private static readonly (int First, int Last)[] s_extraRanges = [(0x1CD0, 0x1CFF), (0xA8E0, 0xA8FF)];

    /// <summary>Parses the transcribed reordering class tables.</summary>
    /// <param name="text">The content of <see cref="ReorderingPath"/>.</param>
    /// <returns>The rows in file order.</returns>
    /// <exception cref="InvalidDataException">A row is malformed, names an unknown script or class, or a code point is listed twice.</exception>
    public static List<IndicReorderingRow> ParseReordering(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        List<IndicReorderingRow> rows = [];
        HashSet<int> seen = [];
        int lineNumber = 0;
        foreach (string line in text.ReplaceLineEndings("\n").Split('\n'))
        {
            lineNumber++;
            if (line.Length == 0 || line.StartsWith('#'))
            {
                continue;
            }

            string[] fields = line.Split('\t');
            if (fields.Length != 3)
            {
                throw Bad(lineNumber, "needs three tab-separated fields");
            }

            string script = fields[0];
            if (!s_scriptBlocks.Any(b => b.Script == script))
            {
                throw Bad(lineNumber, $"names the script '{script}', which is not one of the Indic shaper");
            }

            string position = fields[2];
            if (!Positions.Any(p => p.Name == position) || position is "Start" or "PreBaseConsonant" or "BaseConsonant" or "BelowBaseConsonant" or "PostBaseConsonant" or "End")
            {
                throw Bad(lineNumber, $"names the class '{position}', which is not a reordering class");
            }

            (string _, int first, int last) = s_scriptBlocks.Single(b => b.Script == script);
            List<int> codePoints = [];
            foreach (string item in fields[1].Split(','))
            {
                string[] bounds = item.Trim().Split("..");
                if (bounds.Length is < 1 or > 2 || !TryHex(bounds[0], out int from) || !TryHex(bounds[^1], out int to) || to < from)
                {
                    throw Bad(lineNumber, $"has the code point item '{item.Trim()}', which is neither a code point nor a range");
                }

                for (int codePoint = from; codePoint <= to; codePoint++)
                {
                    if (codePoint < first || codePoint > last)
                    {
                        throw Bad(lineNumber, $"lists U+{codePoint:X4}, which is outside the {script} block");
                    }

                    if (!seen.Add(codePoint))
                    {
                        throw Bad(lineNumber, $"lists U+{codePoint:X4} a second time");
                    }

                    codePoints.Add(codePoint);
                }
            }

            rows.Add(new IndicReorderingRow(script, codePoints, position));
        }

        return rows;
    }

    /// <summary>Derives the class and position of every code point the generated table covers.</summary>
    /// <param name="data">The parsed UCD.</param>
    /// <param name="rows">The reordering class tables.</param>
    /// <returns>The packed value (class in the low four bits, position in the high four bits) of every code point whose class is not Other, ascending.</returns>
    /// <exception cref="InvalidDataException">A property is missing, or a row lists a code point that is neither a matra, a syllable modifier nor the script's Ra.</exception>
    public static SortedDictionary<int, byte> Build(UcdDataSet data, IReadOnlyList<IndicReorderingRow> rows)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(rows);
        RangeMap<string> syllabic = Property(data, "Indic_Syllabic_Category");
        RangeMap<string> positional = Property(data, "Indic_Positional_Category");
        RangeMap<string> generalCategory = Property(data, "General_Category");
        RangeMap<string> script = Property(data, "Script");
        static string Value(RangeMap<string> map, int codePoint)
        {
            return map.TryGetValue(codePoint, out string? value) ? value : string.Empty;
        }

        Dictionary<int, string> listed = [];
        HashSet<int> ras = [];
        foreach (IndicReorderingRow row in rows)
        {
            foreach (int codePoint in row.CodePoints)
            {
                string category = Value(syllabic, codePoint);
                if (category == "Consonant")
                {
                    ras.Add(codePoint);
                }
                else if (category is not ("Vowel_Dependent" or "Bindu" or "Visarga" or "Gemination_Mark" or "Syllable_Modifier"))
                {
                    throw new InvalidDataException($"{ReorderingPath} lists U+{codePoint:X4} ({category}), which is neither a matra, a syllable modifier nor the letter Ra");
                }

                listed.Add(codePoint, row.Position);
            }
        }

        SortedDictionary<int, byte> result = [];
        void Add(int codePoint, bool sharedOnly)
        {
            string category = DeriveCategory(codePoint, Value(syllabic, codePoint), Value(generalCategory, codePoint), ras.Contains(codePoint), sharedOnly);
            if (category == "Other")
            {
                return;
            }

            string position = DerivePosition(data, codePoint, category, Value(positional, codePoint), positional, listed, ras);
            int categoryIndex = Array.FindIndex(Categories, c => c.Name == category);
            int positionIndex = Array.FindIndex(Positions, p => p.Name == position);
            result.Add(codePoint, (byte)(categoryIndex | (positionIndex << 4)));
        }

        for (int codePoint = ScriptBlocksFirst; codePoint <= ScriptBlocksLast; codePoint++)
        {
            Add(codePoint, false);
        }

        foreach ((int first, int last) in s_extraRanges)
        {
            for (int codePoint = first; codePoint <= last; codePoint++)
            {
                Add(codePoint, false);
            }
        }

        // Outside the blocks only the Common and Inherited characters the syllable patterns name: joiners, placeholders and the Vedic
        // and modifier signs Unicode gives an Indic_Syllabic_Category.
        foreach (RangeEntry<string> entry in syllabic.Entries.Where(e => e.Value != "Other"))
        {
            for (int codePoint = entry.First; codePoint <= entry.Last; codePoint++)
            {
                if (InTable(codePoint) || Value(script, codePoint) is not ("Common" or "Inherited"))
                {
                    continue;
                }

                Add(codePoint, true);
            }
        }

        return result;
    }

    /// <summary>
    /// Derives the class of a code point from its Indic_Syllabic_Category: consonants (including dead consonants and consonants with
    /// stacker) are C, the script's Ra is Ra; placeholders are NBSP except U+25CC; independent vowels V; dependent vowels and the medial,
    /// subjoined and final consonant signs M; nukta N; virama, pure killer and invisible stacker H; bindu, visarga, syllable modifier,
    /// gemination mark, register shifter and tone mark SM; cantillation marks VD, U+0952 A; joiner and non-joiner ZWJ and ZWNJ;
    /// Consonant_Preceding_Repha the reph; the avagraha and the symbols (So, Sc) of the blocks Symbol; everything else Other.
    /// Consonant-like letters of the Vedic Extensions block are Symbol: they stand alone.
    /// </summary>
    /// <param name="codePoint">The code point.</param>
    /// <param name="syllabic">Indic_Syllabic_Category, long name.</param>
    /// <param name="generalCategory">General_Category, long name.</param>
    /// <param name="isRa">Whether the reordering tables list the code point as the script's Ra.</param>
    /// <param name="sharedOnly">For a code point outside the blocks: only the classes of Indic_Syllabic_Category count, not the symbol rule.</param>
    /// <returns>The class name, one of <see cref="Categories"/>.</returns>
    public static string DeriveCategory(int codePoint, string syllabic, string generalCategory, bool isRa, bool sharedOnly)
    {
        ArgumentNullException.ThrowIfNull(syllabic);
        ArgumentNullException.ThrowIfNull(generalCategory);
        bool vedicBlock = codePoint is >= 0x1CD0 and <= 0x1CFF;
        string category = syllabic switch
        {
            "Consonant" or "Consonant_Dead" or "Consonant_With_Stacker" or "Consonant_Head_Letter" or "Consonant_Initial_Postfixed" or "Consonant_Prefixed"
                => vedicBlock ? "Symbol" : isRa ? "Ra" : "Consonant",
            "Consonant_Placeholder" => codePoint == 0x25CC ? "DottedCircle" : "Placeholder",
            "Consonant_Preceding_Repha" => "Repha",
            "Consonant_Medial" or "Consonant_Subjoined" or "Consonant_Final" or "Consonant_Succeeding_Repha" or "Vowel_Dependent" => "Matra",
            "Vowel_Independent" or "Vowel" => "Vowel",
            "Nukta" => "Nukta",
            "Virama" or "Pure_Killer" or "Invisible_Stacker" => "Halant",
            "Bindu" or "Visarga" or "Syllable_Modifier" or "Gemination_Mark" or "Register_Shifter" or "Tone_Mark" => "SyllableModifier",
            "Cantillation_Mark" => codePoint == 0x0952 ? "Anudatta" : "Vedic",
            "Joiner" => "Zwj",
            "Non_Joiner" => "Zwnj",
            "Avagraha" => "Symbol",
            _ => "Other",
        };

        if (category == "Other" && !sharedOnly && generalCategory is "Other_Symbol" or "Currency_Symbol")
        {
            category = "Symbol";
        }

        return category;
    }

    /// <summary>
    /// Derives the reordering position of a code point. A code point the tables list takes its class (for the letter Ra, the class of
    /// the reph). Consonant_Preceding_Repha takes the reph class of its script's Ra. A matra the tables do not list takes the class of
    /// the listed matra of its script block with the same Indic_Positional_Category and the lowest code point; a matra with a canonical
    /// decomposition (a split matra) the class of its first part; any other matra Left: BeforeHalf, Top: AfterMain, Bottom:
    /// AfterSubscript, otherwise AfterPostscript, by the first of Left, Right, Bottom, Top that its position names. Unlisted syllable
    /// modifiers, Vedic signs, nukta, halant, joiners and the anudatta are End (initial reordering gives nukta, halant, joiners and the
    /// anudatta the position of the glyph they belong to); consonants, vowels, placeholders and symbols are BaseConsonant.
    /// </summary>
    private static string DerivePosition(
        UcdDataSet data,
        int codePoint,
        string category,
        string positional,
        RangeMap<string> positionalMap,
        Dictionary<int, string> listed,
        HashSet<int> ras)
    {
        if (listed.TryGetValue(codePoint, out string? position))
        {
            return position;
        }

        (string Script, int First, int Last)? block = s_scriptBlocks.Where(b => codePoint >= b.First && codePoint <= b.Last).Cast<(string, int, int)?>().FirstOrDefault();
        switch (category)
        {
            case "Repha":
                int ra = block is { } b ? ras.Where(k => k >= b.First && k <= b.Last).DefaultIfEmpty(-1).Min() : -1;
                return ra >= 0 ? listed[ra] : "AfterMain";
            case "Matra":
                if (block is { } scriptBlock)
                {
                    int match = listed.Keys
                        .Where(k => k >= scriptBlock.First && k <= scriptBlock.Last && positionalMap.TryGetValue(k, out string? p) && p == positional
                            && Property(data, "Indic_Syllabic_Category").TryGetValue(k, out string? s) && s == "Vowel_Dependent")
                        .DefaultIfEmpty(-1)
                        .Min();
                    if (match >= 0)
                    {
                        return listed[match];
                    }
                }

                if (data.UnicodeData.Decompositions.TryGetValue(codePoint, out UnicodeDecomposition? decomposition) && decomposition.Tag is null
                    && decomposition.CodePoints.Count > 1 && listed.TryGetValue(decomposition.CodePoints[0], out string? first))
                {
                    return first;
                }

                return positional.Contains("Left", StringComparison.Ordinal) ? "BeforeHalf"
                    : positional.Contains("Right", StringComparison.Ordinal) ? "AfterPostscript"
                    : positional.Contains("Bottom", StringComparison.Ordinal) ? "AfterSubscript"
                    : positional.Contains("Top", StringComparison.Ordinal) ? "AfterMain"
                    : "AfterPostscript";
            case "Consonant" or "Ra" or "Vowel" or "Placeholder" or "DottedCircle" or "Symbol":
                return "BaseConsonant";
            default:
                return "End";
        }
    }

    /// <summary>Writes the generated source.</summary>
    /// <param name="values">The packed values of <see cref="Build"/>.</param>
    /// <param name="version">The Unicode version of the data.</param>
    /// <returns>The file.</returns>
    public static GeneratedFile Emit(SortedDictionary<int, byte> values, string version)
    {
        ArgumentNullException.ThrowIfNull(values);
        ArgumentNullException.ThrowIfNull(version);
        CSharpTableWriter w = new();
        w.Line("// <auto-generated/>");
        w.Line("// Copyright (c) PowerSharp contributors. Licensed under the MIT license.");
        w.Line($"// Generated by tools/UnicodeGen/IndicCategoriesGen.cs from the Unicode Character Database {version} in eng/unicode/{version}");
        w.Line("// (Unicode License v3, see THIRD-PARTY-NOTICES.md) and the reordering class tables of the Microsoft Indic specifications");
        w.Line("// (" + ReorderingPath + "). Do not edit: run `dotnet run tools/UnicodeGen/UnicodeGen.cs -- generate`");
        w.Line("// (chapter 12 FR-LYT-173, T12.08.03).");
        w.Line("#nullable enable");
        w.Line();
        w.Line("using System;");
        w.Line();
        w.Line("namespace PowerSharp.Text.Shaping;");
        w.Line();
        w.Line("/// <summary>The character classes of the syllable patterns of the Microsoft Indic specifications (generated).</summary>");
        w.Line("internal enum IndicCategory : byte");
        w.Open();
        for (int i = 0; i < Categories.Length; i++)
        {
            w.Line($"/// <summary>{Categories[i].Summary}</summary>");
            w.Line(Invariant($"{Categories[i].Name} = {i},"));
            if (i < Categories.Length - 1)
            {
                w.Line();
            }
        }

        w.Close();
        w.Line();
        w.Line("/// <summary>The positions of the parts of an Indic syllable, in the order initial reordering sorts them (generated).</summary>");
        w.Line("internal enum IndicPosition : byte");
        w.Open();
        for (int i = 0; i < Positions.Length; i++)
        {
            w.Line($"/// <summary>{Positions[i].Summary}</summary>");
            w.Line(Invariant($"{Positions[i].Name} = {i},"));
            if (i < Positions.Length - 1)
            {
                w.Line();
            }
        }

        w.Close();
        w.Line();
        w.Line("/// <summary>The class and reordering position of the characters of the Indic shaper (generated data).</summary>");
        w.Line("internal static partial class IndicCategories");
        w.Open();
        w.Line(Invariant($"/// <summary>The first code point of <see cref=\"ScriptBlocks\"/>.</summary>"));
        w.Line(Invariant($"private const int ScriptBlocksFirst = 0x{ScriptBlocksFirst:X4};"));
        w.Line();
        int index = 0;
        foreach ((int first, int last) in s_extraRanges)
        {
            w.Line(Invariant($"/// <summary>The first code point of <see cref=\"Extra{index}\"/>.</summary>"));
            w.Line(Invariant($"private const int Extra{index}First = 0x{first:X4};"));
            w.Line();
            index++;
        }

        w.Line("/// <summary>Gets the packed class (low four bits) and position (high four bits) of a code point; 0 (Other) for code points the table does not cover.</summary>");
        w.Line("/// <param name=\"codePoint\">The code point.</param>");
        w.Line("/// <returns>The packed value.</returns>");
        w.Line("private static byte GetPacked(int codePoint)");
        w.Open();
        w.Line(Invariant($"uint offset = (uint)(codePoint - ScriptBlocksFirst);"));
        w.Line(Invariant($"if (offset < {ScriptBlocksLast - ScriptBlocksFirst + 1})"));
        w.Open();
        w.Line("return ScriptBlocks[(int)offset];");
        w.Close();
        w.Line();
        index = 0;
        foreach ((int first, int last) in s_extraRanges)
        {
            w.Line(Invariant($"offset = (uint)(codePoint - Extra{index}First);"));
            w.Line(Invariant($"if (offset < {last - first + 1})"));
            w.Open();
            w.Line(Invariant($"return Extra{index}[(int)offset];"));
            w.Close();
            w.Line();
            index++;
        }

        w.Line("return codePoint switch");
        w.Open();
        foreach ((int codePoint, byte value) in values.Where(p => !InTable(p.Key)))
        {
            w.Line(Invariant($"0x{codePoint:X4} => 0x{value:X2}, // {Categories[value & 0xF].Name}, {Positions[value >> 4].Name}"));
        }

        w.Line("_ => 0,");
        w.Close(";");
        w.Close();
        w.Line();
        w.Line(Invariant($"/// <summary>The packed values of U+{ScriptBlocksFirst:X4} to U+{ScriptBlocksLast:X4}.</summary>"));
        w.SpanProperty("private static", "byte", "ScriptBlocks", Slice(values, ScriptBlocksFirst, ScriptBlocksLast));
        index = 0;
        foreach ((int first, int last) in s_extraRanges)
        {
            w.Line();
            w.Line(Invariant($"/// <summary>The packed values of U+{first:X4} to U+{last:X4}.</summary>"));
            w.SpanProperty("private static", "byte", Invariant($"Extra{index}"), Slice(values, first, last));
            index++;
        }

        w.Close();
        return new GeneratedFile(OutputPath, w.ToString());
    }

    private static List<byte> Slice(SortedDictionary<int, byte> values, int first, int last)
    {
        List<byte> slice = new(last - first + 1);
        for (int codePoint = first; codePoint <= last; codePoint++)
        {
            slice.Add(values.TryGetValue(codePoint, out byte value) ? value : (byte)0);
        }

        return slice;
    }

    private static bool InTable(int codePoint)
    {
        return (codePoint >= ScriptBlocksFirst && codePoint <= ScriptBlocksLast) || s_extraRanges.Any(r => codePoint >= r.First && codePoint <= r.Last);
    }

    private static RangeMap<string> Property(UcdDataSet data, string name)
    {
        return data.Properties.TryGetValue(name, out RangeMap<string>? map) ? map : throw new InvalidDataException($"the UCD data has no property {name}");
    }

    private static bool TryHex(string text, out int value)
    {
        return int.TryParse(text, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out value) && text.Length is >= 4 and <= 6;
    }

    private static InvalidDataException Bad(int lineNumber, string problem)
    {
        return new InvalidDataException(Invariant($"{ReorderingPath} line {lineNumber} {problem}"));
    }

    private static string Invariant(FormattableString text)
    {
        return FormattableString.Invariant(text);
    }
}
