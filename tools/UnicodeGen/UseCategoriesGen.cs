// The character classes of the Universal Shaping Engine of tools/UnicodeGen (chapter 12 section 6.10.2, FR-LYT-175, T12.08.06):
// applies the overrides of the Microsoft specification "Creating and supporting OpenType fonts for the Universal Shaping Engine" to
// the Unicode properties the USE classes are derived from, and writes the classes that differ from the plain UCD derivation, the
// script tags of the specification and its list of invalid clusters as
// src/PowerSharp.Text/Shaping/Shapers/Use/UseCategories.g.cs.
//
// Inputs: General_Category, Script, Joining_Type, Indic_Syllabic_Category and Indic_Positional_Category of the parsed UCD; the override
// files IndicSyllabicCategory-Additional.txt and IndicPositionalCategory-Additional.txt and the list IndicShapingInvalidCluster.txt that
// the specification names, from Microsoft's repository https://github.com/microsoft/font-tools/tree/main/USE (MIT), committed under
// eng/opentype/use/ with LF line ends and pinned by the SHA-256 of that text below; the script table of the specification transcribed
// in eng/opentype/use-scripts.tsv.
//
// The class of a code point without an override is the one UnicodeTableGenerator.DeriveUseCategory derives from the UCD (the trie
// UnicodeTables.GetUseCategory). With overrides, the overriding values replace Indic_Syllabic_Category and Indic_Positional_Category
// before the same derivation runs, and the values of the specification's Extended_Syllabic_Category (the hieroglyph classes) and
// Consonant_Final_Modifier, which Unicode does not define, give their classes directly. A class without a position gets one
// (ResolvePosition). Only the code points whose class changes are written; the shaper reads the trie for every other code point.
//
// Like UnicodeTableGenerator.cs this file is pure apart from Generate, which reads the inputs; UnicodeGen.cs writes the output.
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace PowerSharp.UnicodeGen;

/// <summary>One line of an override file: a code point range and the value it gets.</summary>
/// <param name="First">The first code point.</param>
/// <param name="Last">The last code point.</param>
/// <param name="Value">The value, as the file writes it.</param>
internal sealed record UseOverride(int First, int Last, string Value);

/// <summary>One row of the script table of the specification.</summary>
/// <param name="Name">The script name.</param>
/// <param name="Tag">The OpenType script tag, padded with spaces to four characters.</param>
internal sealed record UseScript(string Name, string Tag);

/// <summary>What the generator writes.</summary>
/// <param name="Categories">The class name of every code point whose class the overrides or <see cref="UseCategoriesGenerator.ResolvePosition"/> change, ascending.</param>
/// <param name="ScriptTags">The OpenType script tags of the specification as 32-bit values, ascending.</param>
/// <param name="InvalidClusters">The sequences of the invalid cluster list, by last code point, then in file order.</param>
/// <param name="OverriddenCodePoints">The number of code points an override names.</param>
internal sealed record UseCategoryTable(SortedDictionary<int, string> Categories, IReadOnlyList<uint> ScriptTags, IReadOnlyList<int[]> InvalidClusters, int OverriddenCodePoints);

/// <summary>Builds and writes the character classes of the Universal Shaping Engine.</summary>
internal static class UseCategoriesGenerator
{
    /// <summary>The repository path of the Indic_Syllabic_Category overrides.</summary>
    public const string SyllabicPath = "eng/opentype/use/IndicSyllabicCategory-Additional.txt";

    /// <summary>The repository path of the Indic_Positional_Category overrides.</summary>
    public const string PositionalPath = "eng/opentype/use/IndicPositionalCategory-Additional.txt";

    /// <summary>The repository path of the invalid cluster list.</summary>
    public const string InvalidClusterPath = "eng/opentype/use/IndicShapingInvalidCluster.txt";

    /// <summary>The repository path of the transcribed script table.</summary>
    public const string ScriptsPath = "eng/opentype/use-scripts.tsv";

    /// <summary>The repository path of the generated file.</summary>
    public const string OutputPath = "src/PowerSharp.Text/Shaping/Shapers/Use/UseCategories.g.cs";

    /// <summary>
    /// The SHA-256 of the committed text (LF line ends) of the three files of Microsoft's repository, at commit
    /// 9dcd14bcc9d9bb634b813fe06e1aaa2bc0209a7d (2026-09-04, "Updated for Unicode 18.0"). The upstream files use CRLF; their raw SHA-256
    /// values are 1f1d8748ebdf3e348bf7893ea0d5f3ac2544c6448a81457063c744e6faf431fa, 58153c312c6a14851101d109ce5978c4aa81d09ac8ad97842ab10bb5b899747d
    /// and ae9af46acaa14c0f6e991ab063cdf9501e09c04161b1e3857941de32a57b08db.
    /// </summary>
    private static readonly (string Path, string Sha256)[] s_pinned =
    [
        (SyllabicPath, "b9472e3e72d5fba8cb3f2e0578e73012aaae786db25779de0f1a5a5ab69b84a6"),
        (PositionalPath, "2baa1c1efe5a5f108c304b1e27d0d97864c806764eb2b0a1bd91db80ae26b5b8"),
        (InvalidClusterPath, "02024d4289864665721e14ec99eb320ce187f289514b793449b4f6a8ddaf5944"),
    ];

    /// <summary>
    /// The classes, in enum order: the name the derivation returns (the class names of the specification's tables), the sigla of the
    /// specification and the documentation. The first 48 are those of <see cref="UnicodeTableGenerator.DeriveUseCategory"/>; the last
    /// six are the hieroglyph classes of the Extended_Syllabic_Category of the specification.
    /// </summary>
    public static readonly (string Name, string Sigla, string Summary)[] Categories =
    [
        ("Base", "B", "BASE: consonants, independent vowels, numbers, tone letters and the letters of joining scripts."),
        ("Cgj", "CGJ", "The combining grapheme joiner U+034F, which may occur anywhere in a cluster."),
        ("Cons_Mod", "CM", "CONS_MOD without a position of its own: nukta, gemination mark, consonant killer, symbol modifier."),
        ("Cons_Mod_Above", "CMAbv", "CONS_MOD_ABOVE: a consonant modifier above the base."),
        ("Cons_Mod_Below", "CMBlw", "CONS_MOD_BELOW: a consonant modifier below the base."),
        ("Cons_With_Stacker", "CS", "CONS_WITH_STACKER: a consonant that stacks the following one, which may start a cluster."),
        ("Cons_Final", "F", "CONS_FINAL without a position of its own."),
        ("Cons_Final_Above", "FAbv", "CONS_FINAL_ABOVE: a final consonant above the base."),
        ("Cons_Final_Below", "FBlw", "CONS_FINAL_BELOW: a final consonant below the base."),
        ("Cons_Final_Post", "FPst", "CONS_FINAL_POST: a final consonant after the base."),
        ("Cons_Final_Mod", "FM", "CONS_FINAL_MOD: a syllable modifier, the last element of a cluster."),
        ("Base_Other", "GB", "BASE_OTHER: a generic base (consonant placeholder, U+2015, U+2022, U+25FB to U+25FE)."),
        ("Halant", "H", "HALANT: a virama or invisible stacker."),
        ("Halant_Num", "HN", "HALANT_NUM: a number joiner."),
        ("Base_Ind", "IND", "BASE_IND: a stand-alone character (dead consonant, modifying letter, punctuation and other letters)."),
        ("Cons_Med", "M", "CONS_MED without a position of its own."),
        ("Cons_Med_Above", "MAbv", "CONS_MED_ABOVE: a medial consonant above the base."),
        ("Cons_Med_Below", "MBlw", "CONS_MED_BELOW: a medial consonant below the base."),
        ("Cons_Med_Pre", "MPre", "CONS_MED_PRE: a medial consonant before the base."),
        ("Cons_Med_Post", "MPst", "CONS_MED_POST: a medial consonant after the base."),
        ("Base_Num", "N", "BASE_NUM: a Brahmi joining number."),
        ("Other", "O", "OTHER: white space and the other Common characters."),
        ("Repha", "R", "REPHA: a consonant written before the base that reorders after it, as a reph does."),
        ("Reordering_Killer", "RK", "Reordering killer."),
        ("Reserved", "Rsv", "Reserved: a code point not assigned in the Unicode version of the data."),
        ("Sym", "S", "SYM: a symbol (So except U+25CC, Sc)."),
        ("Cons_Sub", "SUB", "CONS_SUB: a subjoined consonant, equivalent to a halant and a base."),
        ("Vowel", "V", "VOWEL without a position of its own."),
        ("Vowel_Above", "VAbv", "VOWEL_ABOVE: a dependent vowel above the base."),
        ("Vowel_Above_Below", "VAbv", "VOWEL_ABOVE_BELOW: a split vowel with parts above and below."),
        ("Vowel_Above_Below_Post", "VAbv", "VOWEL_ABOVE_BELOW_POST: a split vowel with parts above, below and after."),
        ("Vowel_Above_Post", "VAbv", "VOWEL_ABOVE_POST: a split vowel with parts above and after."),
        ("Vowel_Below", "VBlw", "VOWEL_BELOW: a dependent vowel below the base (also overstruck)."),
        ("Vowel_Below_Post", "VBlw", "VOWEL_BELOW_POST: a split vowel with parts below and after."),
        ("Vowel_Pre", "VPre", "VOWEL_PRE: a dependent vowel written before the base."),
        ("Vowel_Pre_Above", "VPre", "VOWEL_PRE_ABOVE: a split vowel with parts before and above."),
        ("Vowel_Pre_Above_Post", "VPre", "VOWEL_PRE_ABOVE_POST: a split vowel with parts before, above and after."),
        ("Vowel_Pre_Post", "VPre", "VOWEL_PRE_POST: a split vowel with parts before and after."),
        ("Vowel_Post", "VPst", "VOWEL_POST: a dependent vowel after the base."),
        ("Vowel_Mod", "VM", "VOWEL_MOD without a position of its own."),
        ("Vowel_Mod_Above", "VMAbv", "VOWEL_MOD_ABOVE: a vowel modifier (bindu, tone mark, visarga and the like) above."),
        ("Vowel_Mod_Below", "VMBlw", "VOWEL_MOD_BELOW: a vowel modifier below (also overstruck)."),
        ("Vowel_Mod_Pre", "VMPre", "VOWEL_MOD_PRE: a vowel modifier written before the base."),
        ("Vowel_Mod_Post", "VMPst", "VOWEL_MOD_POST: a vowel modifier after the base."),
        ("Variation_Selector", "VS", "VARIATION_SELECTOR: U+FE00 to U+FE0F."),
        ("Word_Joiner", "WJ", "The word joiner U+2060."),
        ("Zwj", "ZWJ", "The zero width joiner."),
        ("Zwnj", "ZWNJ", "The zero width non-joiner."),
        ("Hieroglyph", "G", "HIEROGLYPH."),
        ("Hieroglyph_Joiner", "J", "HIEROGLYPH_JOINER: a hieroglyph format control that joins two hieroglyphs."),
        ("Hieroglyph_Mirror", "HR", "HIEROGLYPH_MIRROR: selects the mirrored form of the hieroglyph before it."),
        ("Hieroglyph_Modifier", "HM", "HIEROGLYPH_MODIFIER: a graphic variation (damage) of the hieroglyph before it."),
        ("Hieroglyph_Segment_Begin", "SB", "HIEROGLYPH_SEGMENT_BEGIN: the start of a segment or of an editorial mark (Hieroglyph_Mark_Begin)."),
        ("Hieroglyph_Segment_End", "SE", "HIEROGLYPH_SEGMENT_END: the end of a segment or of an editorial mark (Hieroglyph_Mark_End)."),
    ];

    /// <summary>
    /// A value of the override file and of the specification's class table (a row of CONS_MOD) that Unicode's Indic_Syllabic_Category
    /// does not have; <see cref="UnicodeTableGenerator.DeriveUseCategory"/> knows it, so it is passed on as it is.
    /// </summary>
    private const string SymbolModifier = "Symbol_Modifier";

    /// <summary>The values of the override file that Unicode's Indic_Syllabic_Category does not have, with the class each gives.</summary>
    private static readonly Dictionary<string, string> s_extendedSyllabic = new(StringComparer.Ordinal)
    {
        ["Hieroglyph"] = "Hieroglyph",
        ["Hieroglyph_Joiner"] = "Hieroglyph_Joiner",
        ["Hieroglyph_Mirror"] = "Hieroglyph_Mirror",
        ["Hieroglyph_Modifier"] = "Hieroglyph_Modifier",
        ["Hieroglyph_Mark_Begin"] = "Hieroglyph_Segment_Begin",
        ["Hieroglyph_Segment_Begin"] = "Hieroglyph_Segment_Begin",
        ["Hieroglyph_Mark_End"] = "Hieroglyph_Segment_End",
        ["Hieroglyph_Segment_End"] = "Hieroglyph_Segment_End",

        // Not an Indic_Syllabic_Category value; the class table names Syllable_Modifier for CONS_FINAL_MOD, which this value means.
        ["Consonant_Final_Modifier"] = "Cons_Final_Mod",
    };

    /// <summary>Reads the inputs under a repository root, checks the pinned hashes, builds the table and writes the source.</summary>
    /// <param name="data">The parsed UCD.</param>
    /// <param name="root">The repository root.</param>
    /// <returns>The generated file.</returns>
    /// <exception cref="InvalidDataException">An input is missing, does not have its pinned SHA-256 or is malformed.</exception>
    public static GeneratedFile Generate(UcdDataSet data, string root)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(root);
        string Read(string relativePath)
        {
            string path = Path.Combine(root, relativePath.Replace('/', Path.DirectorySeparatorChar));
            return File.Exists(path) ? File.ReadAllText(path, Encoding.UTF8) : throw new InvalidDataException(relativePath + " does not exist");
        }

        string syllabic = Read(SyllabicPath);
        string positional = Read(PositionalPath);
        string invalid = Read(InvalidClusterPath);
        foreach ((string path, string text) in new[] { (SyllabicPath, syllabic), (PositionalPath, positional), (InvalidClusterPath, invalid) })
        {
            CheckPinned(path, text);
        }

        UseCategoryTable table = Build(
            data,
            ParseOverrides(syllabic, SyllabicPath),
            ParseOverrides(positional, PositionalPath),
            ParseScripts(Read(ScriptsPath)),
            ParseInvalidClusters(invalid));
        return Emit(table, data.Version);
    }

    /// <summary>Checks the SHA-256 of the text of a pinned input (UTF-8, LF line ends).</summary>
    /// <param name="relativePath">The repository path of the input.</param>
    /// <param name="text">Its text.</param>
    /// <exception cref="InvalidDataException">The hash differs from the pinned one.</exception>
    public static void CheckPinned(string relativePath, string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        string expected = s_pinned.Single(p => p.Path == relativePath).Sha256;
        string actual = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text.ReplaceLineEndings("\n"))));
        if (actual != expected)
        {
            throw new InvalidDataException($"{relativePath} has SHA-256 {actual}, not the pinned {expected}; a new release of the file is adopted by updating the pin in tools/UnicodeGen/UseCategoriesGen.cs");
        }
    }

    /// <summary>Parses an override file: lines <c>code point(s) ; value # comment</c>.</summary>
    /// <param name="text">The file text.</param>
    /// <param name="path">The path, for messages.</param>
    /// <returns>The lines in file order.</returns>
    /// <exception cref="InvalidDataException">A line is malformed, or a code point is listed twice.</exception>
    public static List<UseOverride> ParseOverrides(string text, string path)
    {
        ArgumentNullException.ThrowIfNull(text);
        List<UseOverride> result = [];
        HashSet<int> seen = [];
        int lineNumber = 0;
        foreach (string raw in text.ReplaceLineEndings("\n").Split('\n'))
        {
            lineNumber++;
            int hash = raw.IndexOf('#', StringComparison.Ordinal);
            string line = (hash >= 0 ? raw[..hash] : raw).Trim();
            if (line.Length == 0)
            {
                continue;
            }

            string[] fields = line.Split(';');
            if (fields.Length != 2 || fields[1].Trim().Length == 0)
            {
                throw Bad(path, lineNumber, "needs a code point field and a value");
            }

            (int first, int last) = ParseRange(fields[0].Trim(), path, lineNumber);
            for (int codePoint = first; codePoint <= last; codePoint++)
            {
                if (!seen.Add(codePoint))
                {
                    throw Bad(path, lineNumber, $"lists U+{codePoint:X4} a second time");
                }
            }

            result.Add(new UseOverride(first, last, fields[1].Trim()));
        }

        return result;
    }

    /// <summary>Parses the invalid cluster list: lines of space-separated code points, a semicolon and a comment.</summary>
    /// <param name="text">The file text.</param>
    /// <returns>The sequences in file order.</returns>
    /// <exception cref="InvalidDataException">A line is malformed or a sequence has fewer than two code points.</exception>
    public static List<int[]> ParseInvalidClusters(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        List<int[]> result = [];
        int lineNumber = 0;
        foreach (string raw in text.ReplaceLineEndings("\n").Split('\n'))
        {
            lineNumber++;
            int hash = raw.IndexOf('#', StringComparison.Ordinal);
            string line = (hash >= 0 ? raw[..hash] : raw).Trim();
            if (line.Length == 0)
            {
                continue;
            }

            int semicolon = line.IndexOf(';', StringComparison.Ordinal);
            if (semicolon < 0 || line[(semicolon + 1)..].Trim().Length != 0)
            {
                throw Bad(InvalidClusterPath, lineNumber, "needs code points and a semicolon");
            }

            string[] items = line[..semicolon].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            int[] sequence = new int[items.Length];
            for (int i = 0; i < items.Length; i++)
            {
                if (!TryHex(items[i], out sequence[i]))
                {
                    throw Bad(InvalidClusterPath, lineNumber, $"has '{items[i]}', which is not a code point");
                }
            }

            if (sequence.Length < 2)
            {
                throw Bad(InvalidClusterPath, lineNumber, "has a sequence of fewer than two code points");
            }

            result.Add(sequence);
        }

        return result;
    }

    /// <summary>Parses the transcribed script table: lines <c>name TAB tag</c>.</summary>
    /// <param name="text">The file text.</param>
    /// <returns>The rows in file order, tags padded to four characters.</returns>
    /// <exception cref="InvalidDataException">A row is malformed or a tag is listed twice.</exception>
    public static List<UseScript> ParseScripts(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        List<UseScript> result = [];
        HashSet<string> seen = new(StringComparer.Ordinal);
        int lineNumber = 0;
        foreach (string line in text.ReplaceLineEndings("\n").Split('\n'))
        {
            lineNumber++;
            if (line.Length == 0 || line.StartsWith('#'))
            {
                continue;
            }

            string[] fields = line.Split('\t');
            string tag = fields.Length == 2 ? fields[1] : string.Empty;
            if (fields.Length != 2 || fields[0].Length == 0 || tag.Length is < 2 or > 4 || tag.Any(c => c is not (>= 'a' and <= 'z' or >= '0' and <= '9')))
            {
                throw Bad(ScriptsPath, lineNumber, "needs a name, a tab and a lowercase script tag of two to four characters");
            }

            tag = tag.PadRight(4);
            if (!seen.Add(tag))
            {
                throw Bad(ScriptsPath, lineNumber, $"lists the tag '{tag}' a second time");
            }

            result.Add(new UseScript(fields[0], tag));
        }

        return result;
    }

    /// <summary>Applies the overrides and finds the code points whose class changes.</summary>
    /// <param name="data">The parsed UCD.</param>
    /// <param name="syllabic">The Indic_Syllabic_Category overrides.</param>
    /// <param name="positional">The Indic_Positional_Category overrides.</param>
    /// <param name="scripts">The script table.</param>
    /// <param name="invalidClusters">The invalid cluster list.</param>
    /// <returns>The table.</returns>
    /// <exception cref="InvalidDataException">An override names a value that is neither a value of its property nor an extended value, or the derivation returns a class the list does not have.</exception>
    public static UseCategoryTable Build(UcdDataSet data, IReadOnlyList<UseOverride> syllabic, IReadOnlyList<UseOverride> positional, IReadOnlyList<UseScript> scripts, IReadOnlyList<int[]> invalidClusters)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(syllabic);
        ArgumentNullException.ThrowIfNull(positional);
        ArgumentNullException.ThrowIfNull(scripts);
        ArgumentNullException.ThrowIfNull(invalidClusters);
        Dictionary<int, string> syllabicOverrides = Expand(syllabic, value =>
            s_extendedSyllabic.ContainsKey(value) || value == SymbolModifier ? value
            : data.Aliases.TryGetLongName("InSC", value, out string? longName) ? longName
            : throw new InvalidDataException($"{SyllabicPath} names the value '{value}', which is neither an Indic_Syllabic_Category value nor an extended class"));
        Dictionary<int, string> positionalOverrides = Expand(positional, value =>
            data.Aliases.TryGetLongName("InPC", value, out string? longName) ? longName
            : throw new InvalidDataException($"{PositionalPath} names the value '{value}', which is not an Indic_Positional_Category value"));

        ShortNames gc = new(data, "General_Category", "gc");
        ShortNames sc = new(data, "Script", "sc");
        ShortNames jt = new(data, "Joining_Type", "jt");
        RangeMap<string> syllabicMap = Property(data, "Indic_Syllabic_Category");
        RangeMap<string> positionalMap = Property(data, "Indic_Positional_Category");
        HashSet<string> names = new(Categories.Select(c => c.Name), StringComparer.Ordinal);
        SortedDictionary<int, string> changed = [];
        SortedSet<int> overridden = [.. syllabicOverrides.Keys, .. positionalOverrides.Keys];

        // The code points whose class may change: those an override names, and those with an Indic_Syllabic_Category, among which are
        // all whose class lacks a position.
        SortedSet<int> candidates = [.. overridden];
        foreach (RangeEntry<string> entry in syllabicMap.Entries.Where(e => e.Value != "Other"))
        {
            for (int codePoint = entry.First; codePoint <= entry.Last; codePoint++)
            {
                candidates.Add(codePoint);
            }
        }

        foreach (int codePoint in candidates)
        {
            string generalCategory = gc.Get(codePoint);
            string script = sc.Get(codePoint);
            string joiningType = jt.Get(codePoint);
            string insc = syllabicMap.TryGetValue(codePoint, out string? s) ? s : "Other";
            string inpc = positionalMap.TryGetValue(codePoint, out string? p) ? p : "NA";
            string plain = UnicodeTableGenerator.DeriveUseCategory(codePoint, generalCategory, script, joiningType, insc, inpc);
            string positionalAfter = positionalOverrides.GetValueOrDefault(codePoint, inpc);
            string category = ResolvePosition(
                DeriveCategory(codePoint, generalCategory, script, joiningType, syllabicOverrides.GetValueOrDefault(codePoint, insc), positionalAfter),
                positionalAfter,
                generalCategory);
            if (!names.Contains(plain) || !names.Contains(category))
            {
                throw new InvalidDataException($"U+{codePoint:X4} derives the class '{plain}' or '{category}', which is not in the class list");
            }

            if (category != plain)
            {
                changed.Add(codePoint, category);
            }
        }

        List<uint> tags = [.. scripts.Select(row => (uint)((row.Tag[0] << 24) | (row.Tag[1] << 16) | (row.Tag[2] << 8) | row.Tag[3])).Order()];
        List<int[]> sequences = [.. invalidClusters.Select((sequence, index) => (sequence, index)).OrderBy(p => p.sequence[^1]).ThenBy(p => p.index).Select(p => p.sequence)];
        return new UseCategoryTable(changed, tags, sequences, overridden.Count);
    }

    /// <summary>
    /// Derives the class of a code point from its properties after the overrides: an unassigned code point is Reserved; the extended
    /// values of the override file give their classes (the hieroglyph classes, Consonant_Final_Modifier); everything else follows
    /// <see cref="UnicodeTableGenerator.DeriveUseCategory"/>, which also gives the code points the class table names (U+034F, U+2060,
    /// U+FE00 to U+FE0F, the generic bases) their classes whatever their Indic_Syllabic_Category says.
    /// </summary>
    /// <param name="codePoint">The code point.</param>
    /// <param name="generalCategory">General_Category, short name.</param>
    /// <param name="script">Script, ISO 15924 code.</param>
    /// <param name="joiningType">Joining_Type, short name.</param>
    /// <param name="syllabic">Indic_Syllabic_Category after the overrides, long name or extended value.</param>
    /// <param name="positional">Indic_Positional_Category after the overrides, long name.</param>
    /// <returns>The class name, one of <see cref="Categories"/>.</returns>
    public static string DeriveCategory(int codePoint, string generalCategory, string script, string joiningType, string syllabic, string positional)
    {
        ArgumentNullException.ThrowIfNull(generalCategory);
        ArgumentNullException.ThrowIfNull(syllabic);
        if (generalCategory == "Cn")
        {
            return "Reserved";
        }

        return s_extendedSyllabic.TryGetValue(syllabic, out string? category)
            ? category
            : UnicodeTableGenerator.DeriveUseCategory(codePoint, generalCategory, script, joiningType, syllabic, positional);
    }

    /// <summary>
    /// Gives a class without a position (CONS_MOD, CONS_MED, CONS_FINAL, VOWEL, VOWEL_MOD) one, because the cluster model of the
    /// specification names only positioned subclasses; the specification does not say how (chapter 12 does not either). The rule: the
    /// first cardinal position that Indic_Positional_Category names, in the order Left, Top, Bottom (Overstruck counting as Bottom, as
    /// the specification's VOWEL_BELOW and VOWEL_MOD_BELOW rows do), Right; without a position, Post for a spacing mark (Mc) and Above
    /// for any other. A position the class has no subclass for falls to the nearest one: CONS_MOD has only Above and Below (Left and
    /// Right give Above), CONS_FINAL no Pre (Left gives Post).
    /// </summary>
    /// <param name="category">The class name of <see cref="DeriveCategory"/>.</param>
    /// <param name="positional">Indic_Positional_Category after the overrides, long name.</param>
    /// <param name="generalCategory">General_Category, short name.</param>
    /// <returns>The positioned class name; any other class unchanged.</returns>
    public static string ResolvePosition(string category, string positional, string generalCategory)
    {
        ArgumentNullException.ThrowIfNull(category);
        ArgumentNullException.ThrowIfNull(positional);
        if (category is not ("Cons_Mod" or "Cons_Med" or "Cons_Final" or "Vowel" or "Vowel_Mod"))
        {
            return category;
        }

        string position = positional.Contains("Left", StringComparison.Ordinal) ? "Pre"
            : positional.Contains("Top", StringComparison.Ordinal) ? "Above"
            : positional.Contains("Bottom", StringComparison.Ordinal) || positional == "Overstruck" ? "Below"
            : positional.Contains("Right", StringComparison.Ordinal) ? "Post"
            : generalCategory == "Mc" ? "Post" : "Above";
        return category switch
        {
            "Cons_Mod" => position == "Below" ? "Cons_Mod_Below" : "Cons_Mod_Above",
            "Cons_Final" => position == "Pre" ? "Cons_Final_Post" : "Cons_Final_" + position,
            _ => category + "_" + position,
        };
    }

    /// <summary>Writes the generated source.</summary>
    /// <param name="table">The table of <see cref="Build"/>.</param>
    /// <param name="version">The Unicode version of the data.</param>
    /// <returns>The file.</returns>
    public static GeneratedFile Emit(UseCategoryTable table, string version)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(version);
        CSharpTableWriter w = new();
        w.Line("// <auto-generated/>");
        w.Line("// Copyright (c) PowerSharp contributors. Licensed under the MIT license.");
        w.Line($"// Generated by tools/UnicodeGen/UseCategoriesGen.cs from the Unicode Character Database {version} in eng/unicode/{version}");
        w.Line("// (Unicode License v3) and the data files of the Microsoft Universal Shaping Engine specification in eng/opentype/use/ (MIT)");
        w.Line("// and " + ScriptsPath + "; see THIRD-PARTY-NOTICES.md. Do not edit: run `dotnet run tools/UnicodeGen/UnicodeGen.cs -- generate`");
        w.Line("// (chapter 12 FR-LYT-175, T12.08.06).");
        w.Line("#nullable enable");
        w.Line();
        w.Line("using System;");
        w.Line();
        w.Line("namespace PowerSharp.Text.Shaping;");
        w.Line();
        w.Line("/// <summary>The character classes of the Universal Shaping Engine specification, with their sigla (generated).</summary>");
        w.Line("internal enum UseCategory : byte");
        w.Open();
        for (int i = 0; i < Categories.Length; i++)
        {
            w.Line($"/// <summary>{Categories[i].Sigla}. {Categories[i].Summary}</summary>");
            w.Line(Invariant($"{UnicodeTableGenerator.ToIdentifier(Categories[i].Name)} = {i},"));
            if (i < Categories.Length - 1)
            {
                w.Line();
            }
        }

        w.Close();
        w.Line();
        w.Line("/// <summary>The data of the Universal Shaping Engine (generated).</summary>");
        w.Line("internal static partial class UseCategories");
        w.Open();
        List<(int First, int Last, string Category)> ranges = [];
        foreach ((int codePoint, string category) in table.Categories)
        {
            if (ranges.Count > 0 && ranges[^1].Last == codePoint - 1 && ranges[^1].Category == category)
            {
                ranges[^1] = (ranges[^1].First, codePoint, category);
            }
            else
            {
                ranges.Add((codePoint, codePoint, category));
            }
        }

        w.Line(Invariant($"/// <summary>The first and last code point of each range whose class differs from the plain derivation ({table.Categories.Count} code points; the overrides name {table.OverriddenCodePoints}), ascending.</summary>"));
        w.Line("private static ReadOnlySpan<int> OverrideRanges =>");
        w.Line("[");
        foreach ((int first, int last, string category) in ranges)
        {
            w.Line(Invariant($"    0x{first:X4}, 0x{last:X4}, // {category}"));
        }

        w.Line("];");
        w.Line();
        w.Line("/// <summary>The class of each range of <see cref=\"OverrideRanges\"/>.</summary>");
        w.SpanProperty("private static", "byte", "OverrideCategories", [.. ranges.Select(r => (byte)Array.FindIndex(Categories, c => c.Name == r.Category))]);
        w.Line();
        w.Line(Invariant($"/// <summary>The OpenType script tags of the specification's script table ({table.ScriptTags.Count} scripts), ascending.</summary>"));
        w.Line("private static ReadOnlySpan<uint> ScriptTagValues =>");
        w.Line("[");
        foreach (uint tag in table.ScriptTags)
        {
            string text = new([(char)(tag >> 24), (char)((tag >> 16) & 0xFF), (char)((tag >> 8) & 0xFF), (char)(tag & 0xFF)]);
            w.Line(Invariant($"    0x{tag:X8}, // '{text}'"));
        }

        w.Line("];");
        w.Line();
        w.Line(Invariant($"/// <summary>The last code point of each sequence of the invalid cluster list ({table.InvalidClusters.Count} sequences), ascending.</summary>"));
        w.Line("private static ReadOnlySpan<int> InvalidClusterLast =>");
        w.Line("[");
        foreach (int[][] row in table.InvalidClusters.Chunk(16))
        {
            w.Line("    " + string.Join(" ", row.Select(s => Invariant($"0x{s[^1]:X4},"))));
        }

        w.Line("];");
        w.Line();
        w.Line("/// <summary>The start of each sequence in <see cref=\"InvalidClusterCodePoints\"/>, and its end.</summary>");
        List<ushort> offsets = [0];
        foreach (int[] sequence in table.InvalidClusters)
        {
            offsets.Add((ushort)(offsets[^1] + sequence.Length));
        }

        w.SpanProperty("private static", "ushort", "InvalidClusterOffsets", offsets);
        w.Line();
        w.Line("/// <summary>The code points of the sequences, one after the other.</summary>");
        w.Line("private static ReadOnlySpan<int> InvalidClusterCodePoints =>");
        w.Line("[");
        foreach (int[] sequence in table.InvalidClusters)
        {
            w.Line("    " + string.Join(" ", sequence.Select(c => Invariant($"0x{c:X4},"))));
        }

        w.Line("];");
        w.Close();
        return new GeneratedFile(OutputPath, w.ToString());
    }

    private static Dictionary<int, string> Expand(IReadOnlyList<UseOverride> overrides, Func<string, string> resolve)
    {
        Dictionary<int, string> result = [];
        foreach (UseOverride entry in overrides)
        {
            string value = resolve(entry.Value);
            for (int codePoint = entry.First; codePoint <= entry.Last; codePoint++)
            {
                result[codePoint] = value;
            }
        }

        return result;
    }

    private static (int First, int Last) ParseRange(string text, string path, int lineNumber)
    {
        string[] bounds = text.Split("..");
        if (bounds.Length is < 1 or > 2 || !TryHex(bounds[0], out int first) || !TryHex(bounds[^1], out int last) || last < first || last > 0x10FFFF)
        {
            throw Bad(path, lineNumber, $"has the code point field '{text}', which is neither a code point nor a range");
        }

        return (first, last);
    }

    private static RangeMap<string> Property(UcdDataSet data, string name)
    {
        return data.Properties.TryGetValue(name, out RangeMap<string>? map) ? map : throw new InvalidDataException($"the UCD data has no property {name}");
    }

    private static bool TryHex(string text, out int value)
    {
        return int.TryParse(text, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out value) && text.Length is >= 4 and <= 6;
    }

    private static InvalidDataException Bad(string path, int lineNumber, string problem)
    {
        return new InvalidDataException(Invariant($"{path} line {lineNumber} {problem}"));
    }

    private static string Invariant(FormattableString text)
    {
        return FormattableString.Invariant(text);
    }

    /// <summary>Gets the short value names of a property, as <see cref="UnicodeTableGenerator.DeriveUseCategory"/> takes them.</summary>
    private sealed class ShortNames
    {
        private readonly RangeMap<string> _map;
        private readonly Dictionary<string, string> _short = new(StringComparer.Ordinal);

        public ShortNames(UcdDataSet data, string property, string alias)
        {
            _map = Property(data, property);
            foreach (PropertyValueAlias row in data.Aliases.Rows(alias))
            {
                if (row.Names.Count >= 2)
                {
                    _short.TryAdd(row.Names[1], row.Names[0]);
                }
            }
        }

        public string Get(int codePoint)
        {
            string value = _map.TryGetValue(codePoint, out string? v) ? v : string.Empty;
            return _short.GetValueOrDefault(value, value);
        }
    }
}
