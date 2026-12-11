// The Unicode table sets of tools/UnicodeGen (T12.07.02, FR-LYT-100, NFR-LYT-011): which properties of the parsed UCD
// go into which trie, how their values are numbered, and the C# sources that hold them.
//
// Properties are packed: each trie stores one 8, 16 or 32-bit value per code point that combines the fields of
// properties one algorithm reads together (bidi, line breaking, segmentation, shaping, ...), so an algorithm pays one
// lookup per character and properties that change in the same places share index and data blocks.
//
//   enumerated property   field value = index of the value in PropertyValueAliases.txt order, counting only the
//                         values that occur; a generated enum Ucd<Property> names the values
//   binary property       one bit
//   Canonical_Combining_Class   the class itself (8 bits)
//   Script_Extensions     0 = "the Script value", n = the n-th distinct explicit set (ordinal order of the UCD text)
//   Bidi_Mirroring_Glyph, Bidi_Paired_Bracket   sorted code point tables with binary search (a few hundred entries)
//
// Like TrieBuilder.cs this file is pure (no file or network access) so the test project can link it.
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace PowerSharp.UnicodeGen;

/// <summary>How a field stores a property.</summary>
internal enum PackedFieldKind
{
    /// <summary>An enumerated property; the value is an index into <see cref="PackedField.ValueNames"/>.</summary>
    Enumerated,

    /// <summary>A binary property; the value is 0 or 1.</summary>
    Binary,

    /// <summary>A small number stored as is (Canonical_Combining_Class).</summary>
    Number,

    /// <summary>Script_Extensions: 0 means the Script value, n the n-th explicit set.</summary>
    ScriptExtensions,
}

/// <summary>One property packed into a trie value.</summary>
internal sealed class PackedField
{
    /// <summary>Gets the UCD property name, for example "Bidi_Class".</summary>
    public required string Property { get; init; }

    /// <summary>Gets the C# name stem, for example "BidiClass".</summary>
    public required string Name { get; init; }

    /// <summary>Gets how the field stores the property.</summary>
    public required PackedFieldKind Kind { get; init; }

    /// <summary>Gets the value names by field value: long names (enumerated), "No"/"Yes" (binary), the UCD text of each set (Script_Extensions, empty for 0), nothing for numbers.</summary>
    public required IReadOnlyList<string> ValueNames { get; init; }

    /// <summary>Gets the short value names of an enumerated property, by field value.</summary>
    public required IReadOnlyList<string> ShortNames { get; init; }

    /// <summary>Gets the field value of every code point (0x110000 entries).</summary>
    public required byte[] Values { get; init; }

    /// <summary>Gets the number of bits of the field.</summary>
    public required int Bits { get; init; }

    /// <summary>Gets the bit offset of the field in the packed value; set when the trie is packed.</summary>
    public int Shift { get; internal set; }

    /// <summary>Gets the mask of the field after shifting.</summary>
    public uint Mask => (1u << Bits) - 1;

    /// <summary>Gets a value indicating whether the field is derived from several properties instead of read from one UCD property.</summary>
    public bool IsDerived { get; init; }

    /// <summary>Gets a value indicating whether the generated enum of an enumerated field is public API (<c>Unicode&lt;Name&gt;</c>) instead of internal (<c>Ucd&lt;Name&gt;</c>).</summary>
    public bool IsPublicEnum { get; init; }

    /// <summary>Gets the name of the generated enum of an enumerated field.</summary>
    public string EnumName => (IsPublicEnum ? "Unicode" : "Ucd") + Name;

    /// <summary>Extracts the field from a packed value, as the generated code does.</summary>
    /// <param name="packed">The packed value.</param>
    /// <returns>The field value.</returns>
    public int Decode(uint packed)
    {
        return (int)((packed >> Shift) & Mask);
    }
}

/// <summary>A trie whose values pack several fields.</summary>
internal sealed class PackedTrie
{
    /// <summary>Gets the C# name stem, for example "Bidi".</summary>
    public required string Name { get; init; }

    /// <summary>Gets what the trie is for, for the generated comments.</summary>
    public required string Purpose { get; init; }

    /// <summary>Gets the fields from the lowest bits up.</summary>
    public required IReadOnlyList<PackedField> Fields { get; init; }

    /// <summary>Gets the built trie.</summary>
    public required CodePointTrie Trie { get; init; }
}

/// <summary>A sparse code point to code point mapping stored as two sorted arrays.</summary>
internal sealed class CodePointMapping
{
    private readonly int[] _keys;
    private readonly int[] _values;

    /// <summary>Initializes a new instance of the <see cref="CodePointMapping"/> class.</summary>
    /// <param name="property">UCD property name.</param>
    /// <param name="name">C# name stem.</param>
    /// <param name="pairs">The mapping.</param>
    public CodePointMapping(string property, string name, IEnumerable<KeyValuePair<int, int>> pairs)
    {
        ArgumentNullException.ThrowIfNull(pairs);
        Property = property;
        Name = name;
        KeyValuePair<int, int>[] sorted = [.. pairs.OrderBy(p => p.Key)];
        _keys = [.. sorted.Select(p => p.Key)];
        _values = [.. sorted.Select(p => p.Value)];
    }

    /// <summary>Gets the UCD property name.</summary>
    public string Property { get; }

    /// <summary>Gets the C# name stem.</summary>
    public string Name { get; }

    /// <summary>Gets the code points that have a mapping, ascending.</summary>
    public IReadOnlyList<int> Keys => _keys;

    /// <summary>Gets the mapped code points, parallel to <see cref="Keys"/>.</summary>
    public IReadOnlyList<int> Values => _values;

    /// <summary>Gets the size of both arrays in bytes.</summary>
    public int SizeInBytes => (_keys.Length + _values.Length) * sizeof(int);

    /// <summary>Looks up a code point with a binary search, as the generated code does.</summary>
    /// <param name="codePoint">The code point.</param>
    /// <param name="value">The mapped code point, or the code point itself when there is none.</param>
    /// <returns><see langword="true"/> when the code point has a mapping.</returns>
    public bool TryGet(int codePoint, out int value)
    {
        int index = Array.BinarySearch(_keys, codePoint);
        if (index < 0)
        {
            value = codePoint;
            return false;
        }

        value = _values[index];
        return true;
    }
}

/// <summary>One member of a <see cref="GeneratedEnum"/>.</summary>
/// <param name="Name">The C# identifier.</param>
/// <param name="Summary">The text of its documentation comment.</param>
internal sealed record GeneratedEnumMember(string Name, string Summary);

/// <summary>An internal enum that is not the value set of a packed field (it names a column or an argument of a sequence table).</summary>
/// <param name="Name">The C# name.</param>
/// <param name="Summary">The text of its documentation comment.</param>
/// <param name="Members">The members, valued 0, 1, 2 ... in this order.</param>
internal sealed record GeneratedEnum(string Name, string Summary, IReadOnlyList<GeneratedEnumMember> Members);

/// <summary>A byte-valued column of a <see cref="SequenceTable"/>: one enum value per key.</summary>
/// <param name="Name">The column name (plural; the generated array is named after the table and the column).</param>
/// <param name="EnumName">The generated enum that names the values.</param>
/// <param name="Values">One value per key.</param>
internal sealed record SequenceColumn(string Name, string EnumName, byte[] Values);

/// <summary>Which accessors the emitter writes for a <see cref="SequenceTable"/>.</summary>
internal enum SequenceTableKind
{
    /// <summary>One sequence per key: <c>TryGetDecomposition</c>.</summary>
    Decomposition,

    /// <summary>Three sequences per key (lower, title, upper): <c>TryGetFullCaseMapping</c>.</summary>
    FullCaseMapping,

    /// <summary>One sequence per key, the full case folding (status C and F of CaseFolding.txt): <c>TryGetFullCaseFolding</c>.</summary>
    CaseFolding,

    /// <summary>Three sequences and two columns (language, context) per key, keys may repeat: accessors by entry index.</summary>
    ConditionalCaseMapping,
}

/// <summary>Code point sequences by sorted key: a key array, an offset array into one data array, and optional byte columns.</summary>
internal sealed class SequenceTable
{
    /// <summary>Gets the C# name stem; the arrays are named <c>&lt;Name&gt;Keys</c>, <c>&lt;Name&gt;Offsets</c>, <c>&lt;Name&gt;Data</c> and <c>&lt;Name&gt;&lt;Column&gt;</c>.</summary>
    public required string Name { get; init; }

    /// <summary>Gets what the table holds, for the generated comments and the size report.</summary>
    public required string Description { get; init; }

    /// <summary>Gets which accessors are written.</summary>
    public required SequenceTableKind Kind { get; init; }

    /// <summary>Gets the number of sequences of each key.</summary>
    public required int SequencesPerKey { get; init; }

    /// <summary>Gets the keys in ascending order (equal keys are adjacent).</summary>
    public required int[] Keys { get; init; }

    /// <summary>Gets the end offsets: sequence <c>n</c> is <c>Data[Offsets[n]..Offsets[n + 1]]</c>; the array has one entry more than there are sequences.</summary>
    public required ushort[] Offsets { get; init; }

    /// <summary>Gets all sequences one after the other.</summary>
    public required int[] Data { get; init; }

    /// <summary>Gets the byte columns, one value per key.</summary>
    public IReadOnlyList<SequenceColumn> Columns { get; init; } = [];

    /// <summary>Gets the size of all arrays in bytes.</summary>
    public int SizeInBytes => (Keys.Length * sizeof(int)) + (Offsets.Length * sizeof(ushort)) + (Data.Length * sizeof(int)) + Columns.Sum(c => c.Values.Length);

    /// <summary>Gets the sequence <paramref name="sequence"/> of the key at <paramref name="index"/>.</summary>
    /// <param name="index">Index into <see cref="Keys"/>.</param>
    /// <param name="sequence">Which of the sequences of the key (0 to <see cref="SequencesPerKey"/> - 1).</param>
    /// <returns>The code points.</returns>
    public ReadOnlySpan<int> Get(int index, int sequence)
    {
        int slot = (index * SequencesPerKey) + sequence;
        return Data.AsSpan(Offsets[slot], Offsets[slot + 1] - Offsets[slot]);
    }

    /// <summary>Builds a table from rows that are already sorted by key.</summary>
    /// <param name="name">C# name stem.</param>
    /// <param name="description">What the table holds.</param>
    /// <param name="kind">Which accessors to write.</param>
    /// <param name="sequencesPerKey">Sequences of each key.</param>
    /// <param name="rows">The rows: key and its sequences; keys ascend.</param>
    /// <param name="columns">Byte columns, one value per row.</param>
    /// <returns>The table.</returns>
    /// <exception cref="InvalidDataException">Keys do not ascend, a row has the wrong number of sequences or the data does not fit 16-bit offsets.</exception>
    public static SequenceTable Create(string name, string description, SequenceTableKind kind, int sequencesPerKey, IReadOnlyList<(int Key, IReadOnlyList<IReadOnlyList<int>> Sequences)> rows, IReadOnlyList<SequenceColumn>? columns = null)
    {
        ArgumentNullException.ThrowIfNull(rows);
        List<int> data = [];
        List<ushort> offsets = [0];
        int previous = -1;
        foreach ((int key, IReadOnlyList<IReadOnlyList<int>> sequences) in rows)
        {
            if (key < previous)
            {
                throw new InvalidDataException($"{name}: key U+{key:X4} follows U+{previous:X4}");
            }

            if (sequences.Count != sequencesPerKey)
            {
                throw new InvalidDataException($"{name}: U+{key:X4} has {sequences.Count} sequences, expected {sequencesPerKey}");
            }

            previous = key;
            foreach (IReadOnlyList<int> sequence in sequences)
            {
                data.AddRange(sequence);
                if (data.Count > ushort.MaxValue)
                {
                    throw new InvalidDataException($"{name}: the data does not fit 16-bit offsets");
                }

                offsets.Add((ushort)data.Count);
            }
        }

        return new SequenceTable
        {
            Name = name,
            Description = description,
            Kind = kind,
            SequencesPerKey = sequencesPerKey,
            Keys = [.. rows.Select(r => r.Key)],
            Offsets = [.. offsets],
            Data = [.. data],
            Columns = columns ?? [],
        };
    }
}

/// <summary>A list of code point sequences in lexicographic order of their code points.</summary>
internal sealed class SequenceList
{
    /// <summary>Gets the C# name stem; the arrays are named <c>&lt;Name&gt;Offsets</c> and <c>&lt;Name&gt;Data</c>.</summary>
    public required string Name { get; init; }

    /// <summary>Gets what the list holds.</summary>
    public required string Description { get; init; }

    /// <summary>Gets the end offsets: sequence <c>n</c> is <c>Data[Offsets[n]..Offsets[n + 1]]</c>; one entry more than sequences.</summary>
    public required ushort[] Offsets { get; init; }

    /// <summary>Gets all sequences one after the other.</summary>
    public required int[] Data { get; init; }

    /// <summary>Gets the number of sequences.</summary>
    public int Count => Offsets.Length - 1;

    /// <summary>Gets the size of both arrays in bytes.</summary>
    public int SizeInBytes => (Offsets.Length * sizeof(ushort)) + (Data.Length * sizeof(int));

    /// <summary>Gets a sequence.</summary>
    /// <param name="index">The index.</param>
    /// <returns>The code points.</returns>
    public ReadOnlySpan<int> Get(int index)
    {
        return Data.AsSpan(Offsets[index], Offsets[index + 1] - Offsets[index]);
    }

    /// <summary>Builds a list from sequences that are already sorted.</summary>
    /// <param name="name">C# name stem.</param>
    /// <param name="description">What the list holds.</param>
    /// <param name="sequences">The sequences.</param>
    /// <returns>The list.</returns>
    /// <exception cref="InvalidDataException">The data does not fit 16-bit offsets.</exception>
    public static SequenceList Create(string name, string description, IReadOnlyList<IReadOnlyList<int>> sequences)
    {
        ArgumentNullException.ThrowIfNull(sequences);
        List<int> data = [];
        List<ushort> offsets = [0];
        foreach (IReadOnlyList<int> sequence in sequences)
        {
            data.AddRange(sequence);
            if (data.Count > ushort.MaxValue)
            {
                throw new InvalidDataException($"{name}: the data does not fit 16-bit offsets");
            }

            offsets.Add((ushort)data.Count);
        }

        return new SequenceList { Name = name, Description = description, Offsets = [.. offsets], Data = [.. data] };
    }
}

/// <summary>A generated source file.</summary>
/// <param name="RelativePath">Path below the repository root with '/' separators.</param>
/// <param name="Content">The text: UTF-8, LF line ends.</param>
internal sealed record GeneratedFile(string RelativePath, string Content);

/// <summary>The tables of one assembly.</summary>
internal sealed class UnicodeTableSet
{
    /// <summary>Gets the Unicode version.</summary>
    public required string Version { get; init; }

    /// <summary>Gets the namespace of the generated code.</summary>
    public required string Namespace { get; init; }

    /// <summary>Gets the name of the generated static class.</summary>
    public required string ClassName { get; init; }

    /// <summary>Gets the folder of the generated files, relative to the repository root, with '/' separators.</summary>
    public required string OutputDirectory { get; init; }

    /// <summary>Gets the size budget of the tables in bytes (NFR-LYT-011).</summary>
    public required int BudgetBytes { get; init; }

    /// <summary>Gets the tries.</summary>
    public required IReadOnlyList<PackedTrie> Tries { get; init; }

    /// <summary>Gets the sparse mappings.</summary>
    public required IReadOnlyList<CodePointMapping> Mappings { get; init; }

    /// <summary>Gets the explicit Script_Extensions sets by field value minus one, as Script field values.</summary>
    public required IReadOnlyList<IReadOnlyList<int>> ScriptExtensionSets { get; init; }

    /// <summary>Gets a value indicating whether all generated code goes into one file named after <see cref="ClassName"/> instead of one file per trie.</summary>
    public bool SingleFile { get; init; }

    /// <summary>Gets the enums that name sequence table columns and arguments.</summary>
    public IReadOnlyList<GeneratedEnum> Enums { get; init; } = [];

    /// <summary>Gets the sequence tables.</summary>
    public IReadOnlyList<SequenceTable> SequenceTables { get; init; } = [];

    /// <summary>Gets the sequence lists.</summary>
    public IReadOnlyList<SequenceList> SequenceLists { get; init; } = [];

    /// <summary>Gets every packed field.</summary>
    public IEnumerable<PackedField> Fields => Tries.SelectMany(t => t.Fields);

    /// <summary>Gets the Script field.</summary>
    public PackedField Script => Fields.Single(f => f.Property == "Script");

    /// <summary>Gets a value indicating whether the set has a Script_Extensions field.</summary>
    public bool HasScriptExtensions => Fields.Any(f => f.Kind == PackedFieldKind.ScriptExtensions);

    /// <summary>Gets the size of the Script_Extensions set data in bytes (identity block, sets, offsets); zero when the set has no Script_Extensions.</summary>
    public int ScriptExtensionBytes => HasScriptExtensions ? Script.ValueNames.Count + ScriptExtensionSets.Sum(s => s.Count) + ((ScriptExtensionSets.Count + 1) * sizeof(ushort)) : 0;

    /// <summary>Gets the size of all table data in bytes.</summary>
    public int SizeInBytes => Tries.Sum(t => t.Trie.SizeInBytes) + Mappings.Sum(m => m.SizeInBytes) + ScriptExtensionBytes + SequenceTables.Sum(t => t.SizeInBytes) + SequenceLists.Sum(l => l.SizeInBytes);

    /// <summary>Describes the sizes, one line per table.</summary>
    /// <returns>The lines.</returns>
    public List<string> SizeReport()
    {
        List<string> lines = [];
        lines.Add(Invariant($"{Namespace}.{ClassName} (Unicode {Version}) -> {OutputDirectory}"));
        foreach (PackedTrie trie in Tries)
        {
            CodePointTrie t = trie.Trie;
            lines.Add(Invariant($"  {trie.Name,-20} {t.SizeInBytes,8:N0} bytes  {t.ValueBytes * 8,2}-bit values, {t.DataBlockCount} data blocks, {t.Layout.Describe()}: {string.Join(", ", trie.Fields.Select(f => $"{f.Property}:{f.Bits}"))}"));
        }

        foreach (CodePointMapping mapping in Mappings)
        {
            lines.Add(Invariant($"  {mapping.Name,-20} {mapping.SizeInBytes,8:N0} bytes  {mapping.Keys.Count} sorted pairs"));
        }

        foreach (SequenceTable table in SequenceTables)
        {
            lines.Add(Invariant($"  {table.Name,-20} {table.SizeInBytes,8:N0} bytes  {table.Keys.Length} keys, {table.Data.Length} code points: {table.Description}"));
        }

        foreach (SequenceList list in SequenceLists)
        {
            lines.Add(Invariant($"  {list.Name,-20} {list.SizeInBytes,8:N0} bytes  {list.Count} sequences, {list.Data.Length} code points: {list.Description}"));
        }

        if (HasScriptExtensions)
        {
            lines.Add(Invariant($"  {"ScriptExtensionSets",-20} {ScriptExtensionBytes,8:N0} bytes  {ScriptExtensionSets.Count} explicit sets"));
        }

        lines.Add(Invariant($"  total                {SizeInBytes,8:N0} bytes of {BudgetBytes:N0} allowed (NFR-LYT-011)"));
        return lines;
    }

    private static string Invariant(FormattableString text)
    {
        return FormattableString.Invariant(text);
    }
}

/// <summary>Builds the table sets from the parsed UCD and writes them as C# sources.</summary>
internal static partial class UnicodeTableGenerator
{
    /// <summary>The folder of the generated sources of PowerSharp.Text (chapter 12 section 6.3).</summary>
    public const string TextOutputDirectory = "src/PowerSharp.Text/Unicode/Generated";

    /// <summary>NFR-LYT-011: the tables of PowerSharp.Text stay under 600 KB.</summary>
    public const int TextBudgetBytes = 600 * 1024;

    /// <summary>The folder of the generated sources of PowerSharp.Primitives (chapter 12 section 6.3, T12.07.03).</summary>
    public const string CoreOutputDirectory = "src/PowerSharp.Primitives/Unicode/Generated";

    /// <summary>NFR-LYT-011: the tables of PowerSharp.Primitives stay under 80 KB.</summary>
    public const int CoreBudgetBytes = 80 * 1024;

    /// <summary>The generated sample of expected values that tests/PowerSharp.Primitives.Tests checks the core tables against (T12.07.03).</summary>
    public const string CoreSamplePath = "tests/PowerSharp.Primitives.Tests/Unicode/CoreUnicodeSample.g.cs";

    /// <summary>Number of code points in the core sample.</summary>
    public const int CoreSampleSize = 1000;

    /// <summary>Seed of the pseudo-random core sample ("PSUNICODE" in hexadecimal digits that look like it).</summary>
    public const ulong CoreSampleSeed = 0x5053_5543_0017_0000;

    /// <summary>Font slot classes of chapter 12 section 6.4.2 that the generator derives per code point.</summary>
    private static readonly string[] s_slotClassNames = ["Neutral", "Latin", "East_Asian", "Complex_Script"];

    private static readonly string[] s_slotClassShortNames = ["N", "L", "EA", "CS"];

    /// <summary>Scripts of rule 2 of section 6.4.2 (ISO 15924 codes): East Asian slot.</summary>
    private static readonly string[] s_eastAsianScripts = ["Hani", "Hira", "Kana", "Hang", "Bopo", "Yiii"];

    /// <summary>Scripts of rule 3 of section 6.4.2 (ISO 15924 codes): complex-script slot.</summary>
    private static readonly string[] s_complexScripts =
    [
        "Arab", "Hebr", "Syrc", "Thaa", "Nkoo", "Samr", "Mand", "Deva", "Beng", "Guru", "Gujr", "Orya", "Taml", "Telu", "Knda", "Mlym",
        "Sinh", "Thai", "Laoo", "Tibt", "Mymr", "Khmr",
    ];

    /// <summary>Blocks of rule 2 of section 6.4.2 (PropertyValueAliases.txt names): Common characters in them take the East Asian slot.</summary>
    private static readonly string[] s_eastAsianCommonBlocks =
    [
        "CJK_Symbols", "Half_And_Full_Forms", "Enclosed_CJK", "CJK_Compat", "CJK_Compat_Forms", "Vertical_Forms", "Small_Forms", "Kanbun",
        "CJK_Strokes", "IDC", "Enclosed_Ideographic_Sup", "Ideographic_Symbols",
    ];

    /// <summary>The Universal Shaping Engine categories this generator derives (names of the specification's classes), in enum order.</summary>
    private static readonly (string Name, string Short)[] s_useCategories =
    [
        ("Base", "B"), ("Cgj", "CGJ"), ("Cons_Mod", "CM"), ("Cons_Mod_Above", "CMAbv"), ("Cons_Mod_Below", "CMBlw"), ("Cons_With_Stacker", "CS"),
        ("Cons_Final", "F"), ("Cons_Final_Above", "FAbv"), ("Cons_Final_Below", "FBlw"), ("Cons_Final_Post", "FPst"), ("Cons_Final_Mod", "FM"),
        ("Base_Other", "GB"), ("Halant", "H"), ("Halant_Num", "HN"), ("Base_Ind", "IND"), ("Cons_Med", "M"), ("Cons_Med_Above", "MAbv"),
        ("Cons_Med_Below", "MBlw"), ("Cons_Med_Pre", "MPre"), ("Cons_Med_Post", "MPst"), ("Base_Num", "N"), ("Other", "O"), ("Repha", "R"),
        ("Reordering_Killer", "RK"), ("Reserved", "Rsv"), ("Sym", "S"), ("Cons_Sub", "SUB"), ("Vowel", "V"), ("Vowel_Above", "VAbv"),
        ("Vowel_Above_Below", "VAbvBlw"), ("Vowel_Above_Below_Post", "VAbvBlwPst"), ("Vowel_Above_Post", "VAbvPst"), ("Vowel_Below", "VBlw"),
        ("Vowel_Below_Post", "VBlwPst"), ("Vowel_Pre", "VPre"), ("Vowel_Pre_Above", "VPreAbv"), ("Vowel_Pre_Above_Post", "VPreAbvPst"),
        ("Vowel_Pre_Post", "VPrePst"), ("Vowel_Post", "VPst"), ("Vowel_Mod", "VM"), ("Vowel_Mod_Above", "VMAbv"), ("Vowel_Mod_Below", "VMBlw"),
        ("Vowel_Mod_Pre", "VMPre"), ("Vowel_Mod_Post", "VMPst"), ("Variation_Selector", "VS"), ("Word_Joiner", "WJ"), ("Zwj", "ZWJ"), ("Zwnj", "ZWNJ"),
    ];

    private const string Yes = UcdParsers.Yes;
    private const string No = "No";
    private const string SameAsScript = "<script>";

    /// <summary>Builds the full set of chapter 12 section 6.3 for PowerSharp.Text.</summary>
    /// <param name="data">The parsed UCD.</param>
    /// <returns>The table set.</returns>
    /// <exception cref="InvalidDataException">A property is missing or has a value PropertyValueAliases.txt does not know.</exception>
    public static UnicodeTableSet BuildTextTables(UcdDataSet data)
    {
        ArgumentNullException.ThrowIfNull(data);
        FieldFactory fields = new(data);

        (PackedField script, PackedField scriptExtensions, List<IReadOnlyList<int>> sets) = fields.ScriptAndExtensions();
        PackedField generalCategory = fields.Enumerated("General_Category", "gc", "GeneralCategory");
        PackedField joiningType = fields.Enumerated("Joining_Type", "jt", "JoiningType");
        PackedField syllabic = fields.Enumerated("Indic_Syllabic_Category", "InSC", "IndicSyllabicCategory");
        PackedField positional = fields.Enumerated("Indic_Positional_Category", "InPC", "IndicPositionalCategory");
        PackedField useCategory = FieldFactory.UseCategory(generalCategory, script, joiningType, syllabic, positional);
        PackedTrie[] tries =
        [
            Pack("General", "general category, width, default ignorables and emoji (slot classification, segmentation, emoji sequences)",
            [
                generalCategory,
                fields.Enumerated("East_Asian_Width", "ea", "EastAsianWidth"),
                fields.Binary("Default_Ignorable_Code_Point", "DefaultIgnorableCodePoint"),
                fields.Binary("Extended_Pictographic", "ExtendedPictographic"),
                fields.Binary("Emoji", "Emoji"),
                fields.Binary("Emoji_Presentation", "EmojiPresentation"),
                fields.Binary("Emoji_Modifier", "EmojiModifier"),
                fields.Binary("Emoji_Modifier_Base", "EmojiModifierBase"),
                fields.Binary("Emoji_Component", "EmojiComponent"),
                fields.Binary("Regional_Indicator", "RegionalIndicator"),
            ]),
            Pack("Bidi", "the bidirectional algorithm (UAX #9)",
            [
                fields.Enumerated("Bidi_Class", "bc", "BidiClass"),
                fields.BracketType(),
                fields.Binary("Bidi_Mirrored", "BidiMirrored"),
            ]),
            Pack("LineBreak", "line breaking (UAX #14)",
            [
                fields.Enumerated("Line_Break", "lb", "LineBreak"),
            ]),
            Pack("Segmentation", "grapheme clusters and words (UAX #29)",
            [
                fields.Enumerated("Grapheme_Cluster_Break", "GCB", "GraphemeClusterBreak"),
                fields.Enumerated("InCB", "InCB", "IndicConjunctBreak"),
                fields.Enumerated("Word_Break", "WB", "WordBreak"),
            ]),
            Pack("Script", "script itemization (UAX #24)", [script, scriptExtensions]),
            Pack("Joining", "the Arabic shaper (joining analysis)",
            [
                joiningType,
                fields.Enumerated("Joining_Group", "jg", "JoiningGroup"),
            ]),
            Pack("Indic", "the Indic and Universal Shaping Engine shapers (USE categories are derived, section 6.3)",
            [
                syllabic,
                positional,
                useCategory,
            ]),
            Pack("Normalization", "normalization, Hangul composition and fallback mark positioning",
            [
                fields.CombiningClass(),
                fields.Binary("Full_Composition_Exclusion", "FullCompositionExclusion"),
                fields.Enumerated("Hangul_Syllable_Type", "hst", "HangulSyllableType"),
            ]),
            Pack("Vertical", "vertical text (UAX #50)",
            [
                fields.Enumerated("Vertical_Orientation", "vo", "VerticalOrientation"),
            ]),
            Pack("DecompositionType", "the type of the decomposition mapping (normalization, text extraction)",
            [
                fields.DecompositionType(),
            ]),
            Pack("Case", "the context conditions of the special casing rules (Final_Sigma, After_Soft_Dotted)",
            [
                fields.Binary("Cased", "Cased"),
                fields.Binary("Case_Ignorable", "CaseIgnorable"),
                fields.Binary("Soft_Dotted", "SoftDotted"),
            ]),
        ];

        CodePointMapping[] mappings =
        [
            new("Bidi_Mirroring_Glyph", "BidiMirroringGlyph", data.BidiMirroringGlyphs),
            new("Bidi_Paired_Bracket", "BidiPairedBracket", data.BidiBrackets.Select(p => KeyValuePair.Create(p.Key, p.Value.Pair))),
        ];

        return new UnicodeTableSet
        {
            Version = data.Version,
            Namespace = "PowerSharp.Text.Unicode",
            ClassName = "UnicodeTables",
            OutputDirectory = TextOutputDirectory,
            BudgetBytes = TextBudgetBytes,
            Tries = tries,
            Mappings = mappings,
            ScriptExtensionSets = sets,
            Enums = CaseEnums(data),
            SequenceTables = [DecompositionTable(data), FullCaseMappingTable(data), ConditionalCaseMappingTable(data), CaseFoldingTable(data)],
            SequenceLists = [EmojiZwjSequenceList(data)],
        };
    }

    /// <summary>Builds the core subset of chapter 12 section 6.3 for PowerSharp.Primitives (T12.07.03).</summary>
    /// <param name="data">The parsed UCD.</param>
    /// <returns>The table set; its enums for General_Category, Script and East_Asian_Width are public API.</returns>
    /// <exception cref="InvalidDataException">A property is missing or has a value PropertyValueAliases.txt does not know.</exception>
    public static UnicodeTableSet BuildCoreTables(UcdDataSet data)
    {
        ArgumentNullException.ThrowIfNull(data);
        FieldFactory fields = new(data);
        PackedField script = fields.Enumerated("Script", "sc", "Script", publicEnum: true);
        PackedTrie[] tries =
        [
            Pack("General", "general category, width, default ignorables and the font slot class of section 6.4.2",
            [
                fields.Enumerated("General_Category", "gc", "GeneralCategory", publicEnum: true),
                fields.Enumerated("East_Asian_Width", "ea", "EastAsianWidth", publicEnum: true),
                fields.Binary("Default_Ignorable_Code_Point", "DefaultIgnorableCodePoint"),
                fields.FontSlotClass(script),
            ]),
            Pack("Script", "script", [script]),
        ];

        return new UnicodeTableSet
        {
            Version = data.Version,
            Namespace = "PowerSharp.Primitives.Unicode",
            ClassName = "CoreUnicodeData",
            OutputDirectory = CoreOutputDirectory,
            BudgetBytes = CoreBudgetBytes,
            Tries = tries,
            Mappings = [],
            ScriptExtensionSets = [],
            SingleFile = true,
        };
    }

    /// <summary>
    /// Writes the test data of tests/PowerSharp.Primitives.Tests for the core tables (T12.07.03): the expected General_Category, Script,
    /// East_Asian_Width, Default_Ignorable_Code_Point and font slot class of 1,000 code points that a seeded pseudo-random generator
    /// picks, read from the parsed UCD maps and not from the generated tries.
    /// </summary>
    /// <param name="data">The parsed UCD.</param>
    /// <param name="core">The core table set (for the font slot class, which is derived).</param>
    /// <returns>The file.</returns>
    public static GeneratedFile EmitCoreSample(UcdDataSet data, UnicodeTableSet core)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(core);
        RangeMap<string> generalCategory = data.Properties["General_Category"];
        RangeMap<string> script = data.Properties["Script"];
        RangeMap<string> width = data.Properties["East_Asian_Width"];
        RangeMap<string> ignorable = data.Properties["Default_Ignorable_Code_Point"];
        PackedField slot = core.Fields.Single(f => f.Property == "Font_Slot_Class");

        // The pool of "interesting" code points: assigned, and neither private use nor surrogates, which would swamp it.
        List<int> pool = [];
        foreach (RangeEntry<string> entry in generalCategory.Entries.Where(e => e.Value is not ("Unassigned" or "Private_Use" or "Surrogate")))
        {
            for (int codePoint = entry.First; codePoint <= entry.Last; codePoint++)
            {
                pool.Add(codePoint);
            }
        }

        // Anchors: ASCII, the CJK and Hangul blocks, emoji, the surrogate, private use and last code points.
        SortedSet<int> sample = [0x0000, 0x0020, 0x0041, 0x0030, 0x00A0, 0x0301, 0x05D0, 0x0627, 0x0915, 0x0E01, 0x200B, 0x2026, 0x3001, 0x30FC, 0x4E00, 0xAC00, 0xD800, 0xE000, 0xF020, 0xFF01, 0x1F600, 0xE0001, 0x10FFFD, 0x10FFFF];
        ulong state = CoreSampleSeed;
        while (sample.Count < CoreSampleSize)
        {
            // SplitMix64: deterministic and independent of the runtime's random number generators.
            state += 0x9E37_79B9_7F4A_7C15UL;
            ulong z = state;
            z = (z ^ (z >> 30)) * 0xBF58_476D_1CE4_E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D0_49BB_1331_11EBUL;
            z ^= z >> 31;
            sample.Add(sample.Count % 4 == 3 ? (int)(z % TrieLayout.CodeSpaceSize) : pool[(int)(z % (ulong)pool.Count)]);
        }

        CSharpTableWriter w = new();
        w.Line("// <auto-generated/>");
        w.Line("// Copyright (c) PowerSharp contributors. Licensed under the MIT license.");
        w.Line($"// Generated by tools/UnicodeGen from the Unicode Character Database {data.Version} in eng/unicode/{data.Version}");
        w.Line("// (Unicode License v3, see THIRD-PARTY-NOTICES.md). Do not edit: run");
        w.Line("// `dotnet run tools/UnicodeGen/UnicodeGen.cs -- generate` (chapter 12 section 6.3, T12.07.03).");
        w.Line("#nullable enable");
        w.Line();
        w.Line("using System.Collections.Generic;");
        w.Line();
        w.Line("namespace PowerSharp.Primitives.Tests.Unicode;");
        w.Line();
        w.Line("/// <summary>One sampled code point with the values of the UCD maps (value names without underscores, as the generated enums spell them).</summary>");
        w.Line("internal readonly record struct CoreUnicodeSampleRow(int CodePoint, string GeneralCategory, string Script, string EastAsianWidth, bool DefaultIgnorable, string FontSlotClass);");
        w.Line();
        w.Line(string.Create(CultureInfo.InvariantCulture, $"/// <summary>{CoreSampleSize} code points picked by SplitMix64 with seed 0x{CoreSampleSeed:X16} (anchors plus pseudo-random assigned and arbitrary code points) and their expected property values; regenerated with the tables.</summary>"));
        w.Line("internal static class CoreUnicodeSample");
        w.Open();
        w.Line($"/// <summary>The Unicode version of the sample.</summary>");
        w.Line($"public const string UnicodeVersion = \"{data.Version}\";");
        w.Line();
        w.Line("/// <summary>The sampled code points in ascending order.</summary>");
        w.Line("public static IReadOnlyList<CoreUnicodeSampleRow> Rows { get; } =");
        w.Line("[");
        foreach (int codePoint in sample)
        {
            string Name(RangeMap<string> map)
            {
                return map.TryGetValue(codePoint, out string? value) ? ToIdentifier(value) : throw new InvalidDataException($"no value for U+{codePoint:X4}");
            }

            bool isIgnorable = ignorable.TryGetValue(codePoint, out string? flag) && flag == Yes;
            w.Line(string.Create(
                CultureInfo.InvariantCulture,
                $"    new(0x{codePoint:X4}, \"{Name(generalCategory)}\", \"{Name(script)}\", \"{Name(width)}\", {(isIgnorable ? "true" : "false")}, \"{ToIdentifier(slot.ValueNames[slot.Values[codePoint]])}\"),"));
        }

        w.Line("];");
        w.Close();
        return new GeneratedFile(CoreSamplePath, w.ToString());
    }

    /// <summary>
    /// Derives the Universal Shaping Engine category of a code point from the Unicode properties, following the table "Character
    /// classification" of Microsoft's "Creating and supporting OpenType fonts for the Universal Shaping Engine" (the specification's
    /// derivation, without the hieroglyph categories that need IndicSyllabicCategory-Additional.txt, which is not a UCD file).
    /// </summary>
    /// <param name="codePoint">The code point.</param>
    /// <param name="generalCategory">General_Category, short name ("Lo").</param>
    /// <param name="script">Script, ISO 15924 code ("Zyyy").</param>
    /// <param name="joiningType">Joining_Type, short name ("D").</param>
    /// <param name="syllabic">Indic_Syllabic_Category, long name ("Vowel_Dependent").</param>
    /// <param name="positional">Indic_Positional_Category, long name ("Top").</param>
    /// <returns>The name of the category, one of the names of the USE class table (for example "Cons_Med_Above").</returns>
    /// <remarks>
    /// The rules apply first match: unassigned code points are Reserved; U+034F, U+2060, U+FE00..FE0F and the generic bases of the
    /// specification are named by code point; then each Indic_Syllabic_Category value has its row (a row that needs General_Category
    /// Lo, or not Lo, falls through to the later rules when it does not match); then Joining_Type C, D, L and R make a Base; symbols
    /// (So except U+25CC, Sc) are Sym; Po (except U+104E), Consonant_Dead, Modifying_Letter and Indic_Syllabic_Category Other are
    /// Base_Ind, except that white space (Zs) and the remaining Common characters are Other. Consonant_Initial_Postfixed, a value the
    /// specification does not list, is treated as a consonant (Base). The subclasses (Above, Below, Pre, Post and so on) come from
    /// Indic_Positional_Category exactly as the specification's second table says; positions it does not list leave the plain class.
    /// </remarks>
    public static string DeriveUseCategory(int codePoint, string generalCategory, string script, string joiningType, string syllabic, string positional)
    {
        ArgumentNullException.ThrowIfNull(generalCategory);
        ArgumentNullException.ThrowIfNull(script);
        ArgumentNullException.ThrowIfNull(joiningType);
        ArgumentNullException.ThrowIfNull(syllabic);
        ArgumentNullException.ThrowIfNull(positional);
        bool isLetter = generalCategory == "Lo";
        if (generalCategory == "Cn")
        {
            return "Reserved";
        }

        switch (codePoint)
        {
            case 0x034F:
                return "Cgj";
            case 0x2060:
                return "Word_Joiner";
            case >= 0xFE00 and <= 0xFE0F:
                return "Variation_Selector";
            case 0x2015 or 0x2022 or (>= 0x25FB and <= 0x25FE):
                return "Base_Other";
            default:
                break;
        }

        string? bySyllabic = syllabic switch
        {
            "Joiner" => "Zwj",
            "Non_Joiner" => "Zwnj",
            "Number" or "Consonant" or "Consonant_Head_Letter" or "Consonant_Initial_Postfixed" or "Tone_Letter" or "Vowel_Independent" => "Base",
            "Avagraha" => isLetter ? "Base" : null,
            "Bindu" => isLetter ? "Base" : UseVowelModifier(positional),
            "Consonant_Dead" or "Modifying_Letter" => "Base_Ind",
            "Consonant_Final" => isLetter ? "Base" : UseConsonantFinal(positional),
            "Consonant_Succeeding_Repha" => UseConsonantFinal(positional),
            "Consonant_Killer" or "Gemination_Mark" or "Nukta" or "Symbol_Modifier" => UseConsonantModifier(positional),
            "Consonant_Medial" => isLetter ? "Base" : UseConsonantMedial(positional),
            "Consonant_Placeholder" => "Base_Other",
            "Consonant_Preceding_Repha" or "Consonant_Prefixed" => "Repha",
            "Consonant_Subjoined" => isLetter ? "Base" : "Cons_Sub",
            "Consonant_With_Stacker" => "Cons_With_Stacker",
            "Invisible_Stacker" or "Virama" => "Halant",
            "Number_Joiner" => "Halant_Num",
            "Brahmi_Joining_Number" => "Base_Num",
            "Pure_Killer" => UseVowel(positional),
            "Register_Shifter" or "Tone_Mark" or "Cantillation_Mark" or "Visarga" => UseVowelModifier(positional),
            "Reordering_Killer" => "Reordering_Killer",
            "Syllable_Modifier" => "Cons_Final_Mod",
            "Vowel" or "Vowel_Dependent" => isLetter ? "Base" : UseVowel(positional),
            _ => null,
        };
        if (bySyllabic is not null)
        {
            return bySyllabic;
        }

        if (joiningType is "C" or "D" or "L" or "R")
        {
            return "Base";
        }

        if ((generalCategory == "So" && codePoint != 0x25CC) || generalCategory == "Sc")
        {
            return "Sym";
        }

        if (generalCategory == "Zs")
        {
            return "Other";
        }

        if (generalCategory == "Po" && codePoint != 0x104E)
        {
            return "Base_Ind";
        }

        if (script == "Zyyy")
        {
            return "Other";
        }

        return syllabic == "Other" ? "Base_Ind" : "Other";
    }

    private static string UseVowel(string positional)
    {
        return positional switch
        {
            "Top" => "Vowel_Above",
            "Top_And_Bottom" => "Vowel_Above_Below",
            "Top_And_Bottom_And_Right" => "Vowel_Above_Below_Post",
            "Top_And_Right" => "Vowel_Above_Post",
            "Bottom" or "Overstruck" => "Vowel_Below",
            "Bottom_And_Right" => "Vowel_Below_Post",
            "Left" => "Vowel_Pre",
            "Top_And_Left" => "Vowel_Pre_Above",
            "Top_And_Left_And_Right" => "Vowel_Pre_Above_Post",
            "Left_And_Right" => "Vowel_Pre_Post",
            "Right" => "Vowel_Post",
            _ => "Vowel",
        };
    }

    private static string UseVowelModifier(string positional)
    {
        return positional switch
        {
            "Top" => "Vowel_Mod_Above",
            "Bottom" or "Overstruck" => "Vowel_Mod_Below",
            "Left" => "Vowel_Mod_Pre",
            "Right" => "Vowel_Mod_Post",
            _ => "Vowel_Mod",
        };
    }

    private static string UseConsonantModifier(string positional)
    {
        return positional switch
        {
            "Top" => "Cons_Mod_Above",
            "Bottom" => "Cons_Mod_Below",
            _ => "Cons_Mod",
        };
    }

    private static string UseConsonantFinal(string positional)
    {
        return positional switch
        {
            "Top" => "Cons_Final_Above",
            "Bottom" => "Cons_Final_Below",
            "Right" => "Cons_Final_Post",
            _ => "Cons_Final",
        };
    }

    private static string UseConsonantMedial(string positional)
    {
        return positional switch
        {
            "Top" => "Cons_Med_Above",
            "Bottom" => "Cons_Med_Below",
            "Left" => "Cons_Med_Pre",
            "Right" => "Cons_Med_Post",
            _ => "Cons_Med",
        };
    }

    private static bool IsUseSpecialCodePoint(int codePoint)
    {
        return codePoint is 0x034F or 0x2060 or 0x2015 or 0x2022 or 0x25CC or 0x104E or (>= 0xFE00 and <= 0xFE0F) or (>= 0x25FB and <= 0x25FE);
    }

    /// <summary>The conditional entries of SpecialCasing.txt in code point order (the file order within a code point) with their language and context.</summary>
    private static List<(SpecialCasingEntry Entry, string Language, string Context)> ConditionalCasingEntries(UcdDataSet data)
    {
        List<(SpecialCasingEntry Entry, string Language, string Context)> result = [];
        foreach (SpecialCasingEntry entry in data.SpecialCasing.Where(e => e.Condition is not null))
        {
            string language = "Any";
            string context = "None";
            foreach (string token in entry.Condition!.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                if (token.Length is >= 2 and <= 3 && token.All(c => c is >= 'a' and <= 'z'))
                {
                    language = language == "Any" ? char.ToUpperInvariant(token[0]) + token[1..] : throw new InvalidDataException($"SpecialCasing.txt: U+{entry.CodePoint:X4} names two languages in '{entry.Condition}'");
                }
                else
                {
                    context = context == "None" ? token : throw new InvalidDataException($"SpecialCasing.txt: U+{entry.CodePoint:X4} names two contexts in '{entry.Condition}'");
                }
            }

            result.Add((entry, language, context));
        }

        return [.. result.OrderBy(r => r.Entry.CodePoint)];
    }

    private static GeneratedEnum[] CaseEnums(UcdDataSet data)
    {
        List<(SpecialCasingEntry Entry, string Language, string Context)> conditional = ConditionalCasingEntries(data);
        List<string> languages = ["Any", .. conditional.Select(c => c.Language).Where(l => l != "Any").Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
        List<string> contexts = ["None", .. conditional.Select(c => c.Context).Where(c => c != "None").Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
        return
        [
            new GeneratedEnum(
                "UcdCaseKind",
                "Which case mapping of SpecialCasing.txt: the three mapping fields in the order of the file.",
                [new("Lowercase", "The lowercase mapping."), new("Titlecase", "The titlecase mapping."), new("Uppercase", "The uppercase mapping.")]),
            new GeneratedEnum(
                "UcdCasingLanguage",
                "The language condition of a conditional SpecialCasing.txt entry (the language tag of the file, written with a capital).",
                [.. languages.Select(l => new GeneratedEnumMember(l, l == "Any" ? "No language condition." : $"The language tag '{l.ToLowerInvariant()}'."))]),
            new GeneratedEnum(
                "UcdCasingContext",
                "The context condition of a conditional SpecialCasing.txt entry (the condition name of the file without underscores).",
                [.. contexts.Select(c => new GeneratedEnumMember(ToIdentifier(c), c == "None" ? "No context condition." : $"The condition {c} of the Unicode Standard, section 3.13."))]),
        ];
    }

    private static SequenceTable DecompositionTable(UcdDataSet data)
    {
        var rows = data.UnicodeData.Decompositions
            .Select(d => (d.Key, (IReadOnlyList<IReadOnlyList<int>>)[d.Value.CodePoints]))
            .ToList();
        return SequenceTable.Create("Decomposition", "canonical and compatibility decomposition mappings", SequenceTableKind.Decomposition, 1, rows);
    }

    private static SequenceTable CaseFoldingTable(UcdDataSet data)
    {
        // Full case folding is C + F; S (simple, where F exists) and T (Turkic, applied by the algorithm) are not stored.
        SortedDictionary<int, IReadOnlyList<int>> folding = [];
        foreach (CaseFoldingEntry entry in data.CaseFolding.Where(e => e.Status is 'C' or 'F'))
        {
            if (!folding.TryAdd(entry.CodePoint, entry.Mapping))
            {
                throw new InvalidDataException($"CaseFolding.txt lists U+{entry.CodePoint:X4} twice with status C or F");
            }
        }

        var rows = folding.Select(f => (f.Key, (IReadOnlyList<IReadOnlyList<int>>)[f.Value])).ToList();
        return SequenceTable.Create("CaseFolding", "full case foldings: status C and F of CaseFolding.txt", SequenceTableKind.CaseFolding, 1, rows);
    }

    private static SequenceTable FullCaseMappingTable(UcdDataSet data)
    {
        Dictionary<int, SpecialCasingEntry> special = [];
        foreach (SpecialCasingEntry entry in data.SpecialCasing.Where(e => e.Condition is null))
        {
            if (!special.TryAdd(entry.CodePoint, entry))
            {
                throw new InvalidDataException($"SpecialCasing.txt lists U+{entry.CodePoint:X4} twice without a condition");
            }

            if (entry.Lower.Count == 0 || entry.Title.Count == 0 || entry.Upper.Count == 0)
            {
                throw new InvalidDataException($"SpecialCasing.txt: the unconditional entry of U+{entry.CodePoint:X4} has an empty mapping");
            }
        }

        UnicodeDataTable simple = data.UnicodeData;
        SortedSet<int> keys = [.. simple.SimpleLowercase.Keys, .. simple.SimpleTitlecase.Keys, .. simple.SimpleUppercase.Keys, .. special.Keys];
        List<(int Key, IReadOnlyList<IReadOnlyList<int>> Sequences)> rows = [];
        foreach (int key in keys)
        {
            special.TryGetValue(key, out SpecialCasingEntry? entry);
            rows.Add((key,
            [
                Mapping(key, entry?.Lower, simple.SimpleLowercase),
                Mapping(key, entry?.Title, simple.SimpleTitlecase),
                Mapping(key, entry?.Upper, simple.SimpleUppercase),
            ]));
        }

        return SequenceTable.Create("CaseMapping", "full case mappings: simple mappings of UnicodeData.txt and the unconditional lines of SpecialCasing.txt", SequenceTableKind.FullCaseMapping, 3, rows);

        // An empty sequence stands for "maps to itself".
        static int[] Mapping(int key, IReadOnlyList<int>? specialMapping, SortedDictionary<int, int> simpleMapping)
        {
            if (specialMapping is not null)
            {
                return specialMapping.Count == 1 && specialMapping[0] == key ? [] : [.. specialMapping];
            }

            return simpleMapping.TryGetValue(key, out int mapped) && mapped != key ? [mapped] : [];
        }
    }

    private static SequenceTable ConditionalCaseMappingTable(UcdDataSet data)
    {
        List<(SpecialCasingEntry Entry, string Language, string Context)> entries = ConditionalCasingEntries(data);
        GeneratedEnum[] enums = CaseEnums(data);
        List<string> languages = [.. enums[1].Members.Select(m => m.Name)];
        List<string> contexts = [.. enums[2].Members.Select(m => m.Name)];
        List<(int Key, IReadOnlyList<IReadOnlyList<int>> Sequences)> rows =
        [
            .. entries.Select(e => (e.Entry.CodePoint, (IReadOnlyList<IReadOnlyList<int>>)[e.Entry.Lower, e.Entry.Title, e.Entry.Upper])),
        ];
        return SequenceTable.Create(
            "ConditionalCasing",
            "the conditional lines of SpecialCasing.txt (language and context conditions, lower, title and upper mapping; an empty mapping removes the character)",
            SequenceTableKind.ConditionalCaseMapping,
            3,
            rows,
            [
                new SequenceColumn("Languages", "UcdCasingLanguage", [.. entries.Select(e => checked((byte)languages.IndexOf(e.Language)))]),
                new SequenceColumn("Contexts", "UcdCasingContext", [.. entries.Select(e => checked((byte)contexts.IndexOf(ToIdentifier(e.Context))))]),
            ]);
    }

    private static SequenceList EmojiZwjSequenceList(UcdDataSet data)
    {
        List<IReadOnlyList<int>> sequences = [.. data.EmojiZwjSequences.Select(s => s.CodePoints).OrderBy(s => s, CodePointSequenceComparer.Instance)];
        for (int i = 1; i < sequences.Count; i++)
        {
            if (CodePointSequenceComparer.Instance.Compare(sequences[i - 1], sequences[i]) == 0)
            {
                throw new InvalidDataException($"emoji-zwj-sequences.txt lists {string.Join(" ", sequences[i].Select(c => c.ToString("X4", CultureInfo.InvariantCulture)))} twice");
            }
        }

        return SequenceList.Create("EmojiZwjSequence", "the RGI emoji ZWJ sequences of emoji-zwj-sequences.txt, in lexicographic order of their code points", sequences);
    }

    /// <summary>Orders code point sequences lexicographically by code point, a shorter sequence before a longer one it starts.</summary>
    private sealed class CodePointSequenceComparer : IComparer<IReadOnlyList<int>>
    {
        public static CodePointSequenceComparer Instance { get; } = new();

        public int Compare(IReadOnlyList<int>? x, IReadOnlyList<int>? y)
        {
            ArgumentNullException.ThrowIfNull(x);
            ArgumentNullException.ThrowIfNull(y);
            for (int i = 0; i < x.Count && i < y.Count; i++)
            {
                if (x[i] != y[i])
                {
                    return x[i].CompareTo(y[i]);
                }
            }

            return x.Count.CompareTo(y.Count);
        }
    }

    /// <summary>Packs fields into one value per code point, lowest bits first, and builds the smallest trie.</summary>
    /// <param name="name">C# name stem of the trie.</param>
    /// <param name="purpose">What the trie is for.</param>
    /// <param name="fields">The fields.</param>
    /// <returns>The trie.</returns>
    public static PackedTrie Pack(string name, string purpose, IReadOnlyList<PackedField> fields)
    {
        ArgumentNullException.ThrowIfNull(fields);
        int shift = 0;
        foreach (PackedField field in fields)
        {
            field.Shift = shift;
            shift += field.Bits;
        }

        if (shift > 32)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture, $"The fields of trie {name} need {shift} bits; split the trie."));
        }

        int valueBytes = shift <= 8 ? 1 : shift <= 16 ? 2 : 4;
        uint[] packed = new uint[TrieLayout.CodeSpaceSize];
        foreach (PackedField field in fields)
        {
            byte[] values = field.Values;
            for (int codePoint = 0; codePoint < packed.Length; codePoint++)
            {
                packed[codePoint] |= (uint)values[codePoint] << field.Shift;
            }
        }

        return new PackedTrie { Name = name, Purpose = purpose, Fields = fields, Trie = TrieBuilder.BuildSmallest(packed, valueBytes, TrieLayout.Candidates) };
    }

    /// <summary>Converts a UCD value name into a C# identifier ("Left_To_Right" to "LeftToRight").</summary>
    /// <param name="name">The value name.</param>
    /// <returns>The identifier.</returns>
    /// <exception cref="InvalidDataException">The name does not make an identifier.</exception>
    public static string ToIdentifier(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        string identifier = name.Replace("_", string.Empty, StringComparison.Ordinal);
        if (!IdentifierPattern().IsMatch(identifier))
        {
            throw new InvalidDataException($"The value name '{name}' does not make a C# identifier.");
        }

        return identifier;
    }

    /// <summary>Writes the C# sources of a table set.</summary>
    /// <param name="set">The table set.</param>
    /// <returns>The files in ordinal order of their paths: one file per trie, one for the enums and one for the main class, or a single file for a set with <see cref="UnicodeTableSet.SingleFile"/>.</returns>
    public static List<GeneratedFile> Emit(UnicodeTableSet set)
    {
        ArgumentNullException.ThrowIfNull(set);
        List<GeneratedFile> files;
        if (set.SingleFile)
        {
            CSharpTableWriter w = Begin(set, UsingsOf(set, includeTrieUsings: true));
            WriteEnums(w, set);
            w.Line();
            WriteMain(w, set);
            foreach (PackedTrie trie in set.Tries)
            {
                w.Line();
                WriteTrie(w, set, trie);
            }

            files = [new($"{set.OutputDirectory}/{set.ClassName}.g.cs", w.ToString())];
        }
        else
        {
            CSharpTableWriter enums = Begin(set);
            WriteEnums(enums, set);
            CSharpTableWriter main = Begin(set, UsingsOf(set, includeTrieUsings: false));
            WriteMain(main, set);
            files =
            [
                new($"{set.OutputDirectory}/UcdEnums.g.cs", enums.ToString()),
                new($"{set.OutputDirectory}/{set.ClassName}.g.cs", main.ToString()),
                .. set.Tries.Select(t =>
                {
                    CSharpTableWriter w = Begin(set, "System", "System.Runtime.CompilerServices");
                    WriteTrie(w, set, t);
                    return new GeneratedFile($"{set.OutputDirectory}/{set.ClassName}.{t.Name}.g.cs", w.ToString());
                }),
            ];
        }

        files.Sort((a, b) => string.CompareOrdinal(a.RelativePath, b.RelativePath));
        return files;
    }

    private static string[] UsingsOf(UnicodeTableSet set, bool includeTrieUsings)
    {
        List<string> usings = ["System"];
        if (includeTrieUsings)
        {
            usings.Add("System.Runtime.CompilerServices");
        }

        if (set.HasScriptExtensions)
        {
            usings.Add("System.Runtime.InteropServices");
        }

        return [.. usings.Order(StringComparer.Ordinal)];
    }

    private static CSharpTableWriter Begin(UnicodeTableSet set, params string[] usings)
    {
        CSharpTableWriter w = new();
        w.Line("// <auto-generated/>");
        w.Line("// Copyright (c) PowerSharp contributors. Licensed under the MIT license.");
        w.Line($"// Generated by tools/UnicodeGen from the Unicode Character Database {set.Version} in eng/unicode/{set.Version}");
        w.Line("// (Unicode License v3, see THIRD-PARTY-NOTICES.md). Do not edit: run");
        w.Line("// `dotnet run tools/UnicodeGen/UnicodeGen.cs -- generate` (chapter 12 section 6.3, FR-LYT-100, T12.07.02).");
        w.Line("#nullable enable");
        w.Line();
        foreach (string u in usings)
        {
            w.Line($"using {u};");
        }

        if (usings.Length > 0)
        {
            w.Line();
        }

        w.Line($"namespace {set.Namespace};");
        w.Line();
        return w;
    }

    private static void WriteEnums(CSharpTableWriter w, UnicodeTableSet set)
    {
        bool first = true;
        foreach (PackedField field in set.Fields.Where(f => f.Kind == PackedFieldKind.Enumerated))
        {
            if (!first)
            {
                w.Line();
            }

            first = false;
            string visibility = field.IsPublicEnum ? "public" : "internal";
            string origin = field.IsDerived ? "derived from several properties of the UCD" : "the Unicode property " + field.Property;
            w.Line($"/// <summary>The values of {origin} (UCD {set.Version}) in the order of PropertyValueAliases.txt; only values that some code point has.</summary>");
            w.Line($"{visibility} enum {field.EnumName} : byte");
            w.Open();
            for (int i = 0; i < field.ValueNames.Count; i++)
            {
                if (i > 0)
                {
                    w.Line();
                }

                w.Line($"/// <summary>{field.ValueNames[i]} ({field.ShortNames[i]}).</summary>");
                w.Line(string.Create(CultureInfo.InvariantCulture, $"{ToIdentifier(field.ValueNames[i])} = {i},"));
            }

            w.Close();
        }

        foreach (GeneratedEnum generated in set.Enums)
        {
            if (!first)
            {
                w.Line();
            }

            first = false;
            w.Line($"/// <summary>{generated.Summary}</summary>");
            w.Line($"internal enum {generated.Name} : byte");
            w.Open();
            for (int i = 0; i < generated.Members.Count; i++)
            {
                if (i > 0)
                {
                    w.Line();
                }

                w.Line($"/// <summary>{generated.Members[i].Summary}</summary>");
                w.Line(string.Create(CultureInfo.InvariantCulture, $"{generated.Members[i].Name} = {i},"));
            }

            w.Close();
        }
    }

    private static void WriteMain(CSharpTableWriter w, UnicodeTableSet set)
    {
        w.Line($"/// <summary>Unicode property lookups generated from the UCD (chapter 12 section 6.3). Code points must be 0..10FFFF; others throw <see cref=\"IndexOutOfRangeException\"/>.</summary>");
        w.Line("/// <remarks>");
        w.Line("/// Table sizes in bytes:");
        foreach (string line in set.SizeReport().Skip(1))
        {
            w.Line("/// <c>" + line.Trim() + "</c><br/>");
        }

        w.Line("/// </remarks>");
        w.Line($"internal static partial class {set.ClassName}");
        w.Open();
        w.Line("/// <summary>The version of the Unicode Character Database the tables were generated from.</summary>");
        w.Line($"public const string UnicodeVersion = \"{set.Version}\";");
        w.Line();
        w.Line(string.Create(CultureInfo.InvariantCulture, $"/// <summary>The size of all generated table data in bytes; NFR-LYT-011 allows {set.BudgetBytes}.</summary>"));
        w.Line(string.Create(CultureInfo.InvariantCulture, $"public const int TableBytes = {set.SizeInBytes};"));

        if (set.HasScriptExtensions)
        {
            PackedField script = set.Script;
            PackedField extensions = set.Fields.Single(f => f.Kind == PackedFieldKind.ScriptExtensions);
            PackedTrie scriptTrie = set.Tries.Single(t => t.Fields.Contains(extensions));
            w.Line();
            w.Line("/// <summary>Gets the Script_Extensions of a code point: its Script value when the UCD lists no explicit set.</summary>");
            w.Line("/// <param name=\"codePoint\">A code point 0..10FFFF.</param>");
            w.Line("/// <returns>The scripts.</returns>");
            w.Line($"public static ReadOnlySpan<{script.EnumName}> GetScriptExtensions(int codePoint)");
            w.Open();
            w.Line($"int value = Get{scriptTrie.Name}Value(codePoint);");
            w.Line($"int set = (value >> {extensions.Name}Shift) & {extensions.Name}Mask;");
            w.Line("int start;");
            w.Line("int end;");
            w.Line("if (set == 0)");
            w.Open();
            w.Line($"start = (value >> {script.Name}Shift) & {script.Name}Mask;");
            w.Line("end = start + 1;");
            w.Close();
            w.Line("else");
            w.Open();
            w.Line("start = ScriptExtensionOffsets[set - 1];");
            w.Line("end = ScriptExtensionOffsets[set];");
            w.Close();
            w.Line();
            w.Line($"return MemoryMarshal.Cast<byte, {script.EnumName}>(ScriptExtensionScripts[start..end]);");
            w.Close();
        }

        foreach (CodePointMapping mapping in set.Mappings)
        {
            w.Line();
            w.Line($"/// <summary>Gets the {mapping.Property} of a code point.</summary>");
            w.Line("/// <param name=\"codePoint\">The code point.</param>");
            w.Line("/// <param name=\"mapped\">The mapped code point, or <paramref name=\"codePoint\"/> when there is none.</param>");
            w.Line($"/// <returns><see langword=\"true\"/> when the code point has a {mapping.Property}.</returns>");
            w.Line($"public static bool TryGet{mapping.Name}(int codePoint, out int mapped)");
            w.Open();
            w.Line($"int index = {mapping.Name}Keys.BinarySearch(codePoint);");
            w.Line("if (index < 0)");
            w.Open();
            w.Line("mapped = codePoint;");
            w.Line("return false;");
            w.Close();
            w.Line();
            w.Line($"mapped = {mapping.Name}Values[index];");
            w.Line("return true;");
            w.Close();
        }

        foreach (SequenceTable table in set.SequenceTables)
        {
            WriteSequenceTableAccessors(w, table);
        }

        foreach (SequenceList list in set.SequenceLists)
        {
            w.Line();
            w.Line($"/// <summary>Gets the number of sequences of the list: {list.Description}.</summary>");
            w.Line($"public static int {list.Name}Count => {list.Name}Offsets.Length - 1;");
            w.Line();
            w.Line($"/// <summary>Gets a sequence of the list ({list.Description}).</summary>");
            w.Line($"/// <param name=\"index\">The index, 0 to {list.Name}Count - 1.</param>");
            w.Line("/// <returns>The code points.</returns>");
            w.Line($"public static ReadOnlySpan<int> Get{list.Name}(int index)");
            w.Open();
            w.Line($"int start = {list.Name}Offsets[index];");
            w.Line($"int end = {list.Name}Offsets[index + 1];");
            w.Line($"return {list.Name}Data[start..end];");
            w.Close();
        }

        if (set.HasScriptExtensions)
        {
            // Script_Extensions: the identity block 0..n-1 serves "the Script value", the explicit sets follow it.
            PackedField script = set.Script;
            List<int> scripts = [.. Enumerable.Range(0, script.ValueNames.Count)];
            List<int> offsets = [scripts.Count];
            foreach (IReadOnlyList<int> s in set.ScriptExtensionSets)
            {
                scripts.AddRange(s);
                offsets.Add(scripts.Count);
            }

            w.Line();
            w.Line("// Script_Extensions: one entry per Script value (the sets of one script), then the explicit sets of ScriptExtensions.txt.");
            w.SpanProperty("private static", "byte", "ScriptExtensionScripts", scripts);
            w.Line();
            w.Line("// End of each explicit Script_Extensions set in ScriptExtensionScripts; set n spans [n - 1] to [n].");
            w.SpanProperty("private static", "ushort", "ScriptExtensionOffsets", offsets);
        }

        foreach (CodePointMapping mapping in set.Mappings)
        {
            w.Line();
            w.SpanProperty("private static", "int", mapping.Name + "Keys", mapping.Keys);
            w.Line();
            w.SpanProperty("private static", "int", mapping.Name + "Values", mapping.Values);
        }

        foreach (SequenceTable table in set.SequenceTables)
        {
            w.Line();
            w.Line($"// {table.Name}: {table.Description}. Keys ascend; sequence n of the data spans [Offsets[n]] to [Offsets[n + 1]].");
            w.SpanProperty("private static", "int", table.Name + "Keys", table.Keys);
            w.Line();
            w.SpanProperty("private static", "ushort", table.Name + "Offsets", table.Offsets);
            w.Line();
            w.SpanProperty("private static", "int", table.Name + "Data", table.Data);
            foreach (SequenceColumn column in table.Columns)
            {
                w.Line();
                w.SpanProperty("private static", "byte", table.Name + column.Name, column.Values);
            }
        }

        foreach (SequenceList list in set.SequenceLists)
        {
            w.Line();
            w.Line($"// {list.Name}: {list.Description}. Sequence n of the data spans [Offsets[n]] to [Offsets[n + 1]].");
            w.SpanProperty("private static", "ushort", list.Name + "Offsets", list.Offsets);
            w.Line();
            w.SpanProperty("private static", "int", list.Name + "Data", list.Data);
        }

        w.Close();
    }

    private static void WriteSequenceTableAccessors(CSharpTableWriter w, SequenceTable table)
    {
        w.Line();
        switch (table.Kind)
        {
            case SequenceTableKind.Decomposition:
                w.Line("/// <summary>Gets the decomposition mapping of a code point: canonical or compatibility, as <c>GetDecompositionType</c> tells. Hangul syllables have none (their decomposition is algorithmic).</summary>");
                w.Line("/// <param name=\"codePoint\">The code point.</param>");
                w.Line("/// <param name=\"mapping\">The code points of the mapping; empty when the result is <see langword=\"false\"/>.</param>");
                w.Line("/// <returns><see langword=\"true\"/> when the code point has a decomposition mapping.</returns>");
                w.Line($"public static bool TryGet{table.Name}(int codePoint, out ReadOnlySpan<int> mapping)");
                w.Open();
                w.Line($"int index = {table.Name}Keys.BinarySearch(codePoint);");
                w.Line("if (index < 0)");
                w.Open();
                w.Line("mapping = default;");
                w.Line("return false;");
                w.Close();
                w.Line();
                w.Line($"int start = {table.Name}Offsets[index];");
                w.Line($"int end = {table.Name}Offsets[index + 1];");
                w.Line($"mapping = {table.Name}Data[start..end];");
                w.Line("return true;");
                w.Close();
                w.Line();
                w.Line("/// <summary>Gets the number of code points that have a decomposition mapping (normalization builds its composition table from them).</summary>");
                w.Line($"public static int {table.Name}Count => {table.Name}Keys.Length;");
                w.Line();
                w.Line("/// <summary>Gets a code point that has a decomposition mapping, by its index in ascending order.</summary>");
                w.Line("/// <param name=\"index\">0 to Count - 1.</param>");
                w.Line("/// <param name=\"mapping\">The one-step mapping of the code point.</param>");
                w.Line("/// <returns>The code point.</returns>");
                w.Line($"public static int Get{table.Name}At(int index, out ReadOnlySpan<int> mapping)");
                w.Open();
                w.Line($"mapping = {table.Name}Data[{table.Name}Offsets[index]..{table.Name}Offsets[index + 1]];");
                w.Line($"return {table.Name}Keys[index];");
                w.Close();
                break;
            case SequenceTableKind.FullCaseMapping:
                w.Line("/// <summary>Gets a full case mapping of a code point, unconditional: the lines of SpecialCasing.txt without a condition, else the simple mapping of UnicodeData.txt. The conditional lines are in the ConditionalCasing accessors.</summary>");
                w.Line("/// <param name=\"codePoint\">The code point.</param>");
                w.Line("/// <param name=\"kind\">Which mapping.</param>");
                w.Line("/// <param name=\"mapping\">The code points of the mapping; empty when the result is <see langword=\"false\"/>.</param>");
                w.Line("/// <returns><see langword=\"true\"/> when the code point maps to something other than itself.</returns>");
                w.Line($"public static bool TryGetFullCaseMapping(int codePoint, UcdCaseKind kind, out ReadOnlySpan<int> mapping)");
                w.Open();
                w.Line($"int index = {table.Name}Keys.BinarySearch(codePoint);");
                w.Line("if (index >= 0)");
                w.Open();
                w.Line("int slot = (index * 3) + (int)kind;");
                w.Line($"int start = {table.Name}Offsets[slot];");
                w.Line($"int end = {table.Name}Offsets[slot + 1];");
                w.Line("if (end > start)");
                w.Open();
                w.Line($"mapping = {table.Name}Data[start..end];");
                w.Line("return true;");
                w.Close();
                w.Close();
                w.Line();
                w.Line("mapping = default;");
                w.Line("return false;");
                w.Close();
                break;
            case SequenceTableKind.CaseFolding:
                w.Line("/// <summary>Gets the full case folding of a code point (status C and F of CaseFolding.txt; the Turkic mappings are not included).</summary>");
                w.Line("/// <param name=\"codePoint\">The code point.</param>");
                w.Line("/// <param name=\"mapping\">The code points of the folding; empty when the result is <see langword=\"false\"/>.</param>");
                w.Line("/// <returns><see langword=\"true\"/> when the code point folds to something other than itself.</returns>");
                w.Line("public static bool TryGetFullCaseFolding(int codePoint, out ReadOnlySpan<int> mapping)");
                w.Open();
                w.Line($"int index = {table.Name}Keys.BinarySearch(codePoint);");
                w.Line("if (index < 0)");
                w.Open();
                w.Line("mapping = default;");
                w.Line("return false;");
                w.Close();
                w.Line();
                w.Line($"int start = {table.Name}Offsets[index];");
                w.Line($"int end = {table.Name}Offsets[index + 1];");
                w.Line($"mapping = {table.Name}Data[start..end];");
                w.Line("return true;");
                w.Close();
                break;
            case SequenceTableKind.ConditionalCaseMapping:
                w.Line($"/// <summary>Gets the number of conditional casing entries (lines of SpecialCasing.txt with a condition); entries of one code point are adjacent.</summary>");
                w.Line($"public static int {table.Name}Count => {table.Name}Keys.Length;");
                w.Line();
                w.Line("/// <summary>Finds the conditional casing entries of a code point.</summary>");
                w.Line("/// <param name=\"codePoint\">The code point.</param>");
                w.Line("/// <param name=\"first\">The index of the first entry.</param>");
                w.Line("/// <param name=\"count\">The number of entries.</param>");
                w.Line("/// <returns><see langword=\"true\"/> when the code point has conditional entries.</returns>");
                w.Line($"public static bool TryGet{table.Name}(int codePoint, out int first, out int count)");
                w.Open();
                w.Line($"ReadOnlySpan<int> keys = {table.Name}Keys;");
                w.Line("int index = keys.BinarySearch(codePoint);");
                w.Line("if (index < 0)");
                w.Open();
                w.Line("first = 0;");
                w.Line("count = 0;");
                w.Line("return false;");
                w.Close();
                w.Line();
                w.Line("int start = index;");
                w.Line("while (start > 0 && keys[start - 1] == codePoint)");
                w.Open();
                w.Line("start--;");
                w.Close();
                w.Line();
                w.Line("int end = index + 1;");
                w.Line("while (end < keys.Length && keys[end] == codePoint)");
                w.Open();
                w.Line("end++;");
                w.Close();
                w.Line();
                w.Line("first = start;");
                w.Line("count = end - start;");
                w.Line("return true;");
                w.Close();
                foreach (SequenceColumn column in table.Columns)
                {
                    string singular = column.Name.TrimEnd('s');
                    w.Line();
                    w.Line($"/// <summary>Gets the {singular.ToLowerInvariant()} condition of a conditional casing entry.</summary>");
                    w.Line("/// <param name=\"index\">The entry, 0 to Count - 1.</param>");
                    w.Line("/// <returns>The condition.</returns>");
                    w.Line($"public static {column.EnumName} Get{table.Name}{singular}(int index)");
                    w.Open();
                    w.Line($"return ({column.EnumName}){table.Name}{column.Name}[index];");
                    w.Close();
                }

                w.Line();
                w.Line("/// <summary>Gets a mapping of a conditional casing entry; empty means the character is removed.</summary>");
                w.Line("/// <param name=\"index\">The entry, 0 to Count - 1.</param>");
                w.Line("/// <param name=\"kind\">Which mapping.</param>");
                w.Line("/// <returns>The code points.</returns>");
                w.Line($"public static ReadOnlySpan<int> Get{table.Name}Mapping(int index, UcdCaseKind kind)");
                w.Open();
                w.Line("int slot = (index * 3) + (int)kind;");
                w.Line($"int start = {table.Name}Offsets[slot];");
                w.Line($"int end = {table.Name}Offsets[slot + 1];");
                w.Line($"return {table.Name}Data[start..end];");
                w.Close();
                break;
            default:
                throw new InvalidOperationException($"unhandled sequence table kind {table.Kind}");
        }
    }

    private static void WriteTrie(CSharpTableWriter w, UnicodeTableSet set, PackedTrie trie)
    {
        CodePointTrie t = trie.Trie;
        TrieLayout layout = t.Layout;
        string valueType = CodePointTrie.CSharpType(t.ValueBytes);
        w.Line($"// Trie {trie.Name}: {trie.Purpose}.");
        w.Line($"// {layout.Describe()}; {t.ValueBytes * 8}-bit values, {t.DataBlockCount} distinct data blocks, {t.SizeInBytes.ToString("N0", CultureInfo.InvariantCulture)} bytes.");
        w.Line($"internal static partial class {set.ClassName}");
        w.Open();
        foreach (PackedField field in trie.Fields)
        {
            w.Line($"/// <summary>The bit offset of {field.Property} in <see cref=\"Get{trie.Name}Value\"/>.</summary>");
            w.Line(string.Create(CultureInfo.InvariantCulture, $"public const int {field.Name}Shift = {field.Shift};"));
            w.Line();
            w.Line($"/// <summary>The mask of {field.Property} after shifting.</summary>");
            w.Line(string.Create(CultureInfo.InvariantCulture, $"public const int {field.Name}Mask = 0x{field.Mask:X};"));
            w.Line();
        }

        w.Line($"/// <summary>Gets the packed {string.Join(", ", trie.Fields.Select(f => f.Property))} of a code point.</summary>");
        w.Line("/// <param name=\"codePoint\">A code point 0..10FFFF; other values throw <see cref=\"IndexOutOfRangeException\"/>.</param>");
        w.Line("/// <returns>The packed value; see the Shift and Mask constants.</returns>");
        w.Line("[MethodImpl(MethodImplOptions.AggressiveInlining)]");
        w.Line($"public static {valueType} Get{trie.Name}Value(int codePoint)");
        w.Open();
        w.Line("uint cp = (uint)codePoint;");
        string dataMask = string.Create(CultureInfo.InvariantCulture, $"0x{layout.DataBlockSize - 1:X}");
        if (layout.IsTwoStage)
        {
            w.Line(string.Create(CultureInfo.InvariantCulture, $"int block = {trie.Name}Index1[(int)(cp >> {layout.DataShift})];"));
        }
        else
        {
            w.Line(string.Create(CultureInfo.InvariantCulture, $"int block = {trie.Name}Index2[({trie.Name}Index1[(int)(cp >> {layout.IndexShift})] << {layout.IndexShift - layout.DataShift}) | (int)((cp >> {layout.DataShift}) & 0x{layout.IndexBlockSize - 1:X})];"));
        }

        w.Line(string.Create(CultureInfo.InvariantCulture, $"return {trie.Name}Data[(block << {layout.DataShift}) | (int)(cp & {dataMask})];"));
        w.Close();
        foreach (PackedField field in trie.Fields)
        {
            string read = $"(Get{trie.Name}Value(codePoint) >> {field.Name}Shift) & {field.Name}Mask";
            w.Line();
            switch (field.Kind)
            {
                case PackedFieldKind.Enumerated:
                    w.Line($"/// <summary>Gets the {field.Property} of a code point.</summary>");
                    w.Line("/// <param name=\"codePoint\">A code point 0..10FFFF.</param>");
                    w.Line("/// <returns>The value.</returns>");
                    w.Line($"public static {field.EnumName} Get{field.Name}(int codePoint)");
                    w.Open();
                    w.Line($"return ({field.EnumName})({read});");
                    w.Close();
                    break;
                case PackedFieldKind.Binary:
                    w.Line($"/// <summary>Gets whether a code point has the binary property {field.Property}.</summary>");
                    w.Line("/// <param name=\"codePoint\">A code point 0..10FFFF.</param>");
                    w.Line($"/// <returns><see langword=\"true\"/> for {field.Property}=Yes.</returns>");
                    w.Line($"public static bool Is{field.Name}(int codePoint)");
                    w.Open();
                    w.Line($"return ({read}) != 0;");
                    w.Close();
                    break;
                case PackedFieldKind.Number:
                    w.Line($"/// <summary>Gets the {field.Property} of a code point.</summary>");
                    w.Line("/// <param name=\"codePoint\">A code point 0..10FFFF.</param>");
                    w.Line("/// <returns>The value.</returns>");
                    w.Line($"public static byte Get{field.Name}(int codePoint)");
                    w.Open();
                    w.Line($"return (byte)({read});");
                    w.Close();
                    break;
                case PackedFieldKind.ScriptExtensions:
                    // GetScriptExtensions lives in the main file next to the set data.
                    w.Line($"// {field.Property}: see GetScriptExtensions.");
                    break;
                default:
                    throw new InvalidOperationException($"unhandled field kind {field.Kind}");
            }
        }

        w.Line();
        w.SpanProperty("private static", CodePointTrie.CSharpType(t.Index1ElementBytes), trie.Name + "Index1", t.Index1);
        if (!layout.IsTwoStage)
        {
            w.Line();
            w.SpanProperty("private static", CodePointTrie.CSharpType(t.Index2ElementBytes), trie.Name + "Index2", t.Index2);
        }

        w.Line();
        w.SpanProperty("private static", valueType, trie.Name + "Data", t.Data);
        w.Close();
    }

    private static int BitsFor(int valueCount)
    {
        int bits = 1;
        while ((1 << bits) < valueCount)
        {
            bits++;
        }

        return bits;
    }

    [GeneratedRegex("^[A-Za-z][A-Za-z0-9]*$", RegexOptions.CultureInvariant)]
    private static partial Regex IdentifierPattern();

    /// <summary>Turns property maps into fields.</summary>
    private sealed class FieldFactory(UcdDataSet data)
    {
        public PackedField Enumerated(string property, string key, string name, RangeMap<string>? source = null, IEnumerable<string>? extraValues = null, bool publicEnum = false, bool derived = false)
        {
            RangeMap<string> map = source ?? Map(property);
            HashSet<string> occurring = new(map.Entries.Select(e => e.Value), StringComparer.Ordinal);
            occurring.UnionWith(extraValues ?? []);
            List<PropertyValueAlias> rows = [.. data.Aliases.Rows(key).Where(r => r.Names.Count > 1 && occurring.Contains(r.Names[1]))];
            List<string> unknown = [.. occurring.Where(v => rows.All(r => r.Names[1] != v)).Order(StringComparer.Ordinal)];
            if (unknown.Count > 0)
            {
                throw new InvalidDataException($"{property}: PropertyValueAliases.txt has no row '{key}' for {string.Join(", ", unknown)}");
            }

            if (rows.Count > 256)
            {
                throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture, $"{property} has {rows.Count} values; a field holds at most 256."));
            }

            List<string> names = [.. rows.Select(r => r.Names[1])];
            HashSet<string> identifiers = new(StringComparer.Ordinal);
            foreach (string value in names)
            {
                if (!identifiers.Add(ToIdentifier(value)))
                {
                    throw new InvalidDataException($"{property}: two values make the identifier {ToIdentifier(value)}");
                }
            }

            var index = names.Select((n, i) => (n, i)).ToDictionary(p => p.n, p => (byte)p.i, StringComparer.Ordinal);
            return new PackedField
            {
                Property = property,
                Name = name,
                Kind = PackedFieldKind.Enumerated,
                ValueNames = names,
                ShortNames = [.. rows.Select(r => r.Names[0])],
                Values = Fill(map, property, value => index[value]),
                Bits = BitsFor(names.Count),
                IsPublicEnum = publicEnum,
                IsDerived = derived,
            };
        }

        /// <summary>The Decomposition_Type of every code point: None, Canonical or the tag of the compatibility mapping.</summary>
        public PackedField DecompositionType()
        {
            RangeMap<string> map = new();
            map.Assign(0, CodePointRange.MaxCodePoint, LongName("dt", "None"));
            foreach ((int codePoint, UnicodeDecomposition decomposition) in data.UnicodeData.Decompositions)
            {
                map.Assign(codePoint, codePoint, LongName("dt", decomposition.Tag ?? "Canonical"));
            }

            map.Compact();
            return Enumerated("Decomposition_Type", "dt", "DecompositionType", map, derived: true);
        }

        /// <summary>The Universal Shaping Engine category of every code point (<see cref="DeriveUseCategory"/>).</summary>
        public static PackedField UseCategory(PackedField generalCategory, PackedField script, PackedField joiningType, PackedField syllabic, PackedField positional)
        {
            string[] allNames = [.. s_useCategories.Select(c => c.Name)];
            var indexOf = allNames.Select((n, i) => (n, i)).ToDictionary(p => p.n, p => (byte)p.i, StringComparer.Ordinal);
            byte[] raw = new byte[TrieLayout.CodeSpaceSize];
            Dictionary<(byte, byte, byte, byte, byte), byte> cache = [];
            for (int codePoint = 0; codePoint < raw.Length; codePoint++)
            {
                byte gc = generalCategory.Values[codePoint];
                byte sc = script.Values[codePoint];
                byte jt = joiningType.Values[codePoint];
                byte insc = syllabic.Values[codePoint];
                byte inpc = positional.Values[codePoint];
                if (IsUseSpecialCodePoint(codePoint))
                {
                    raw[codePoint] = Derive(codePoint, gc, sc, jt, insc, inpc);
                    continue;
                }

                (byte, byte, byte, byte, byte) key = (gc, sc, jt, insc, inpc);
                if (!cache.TryGetValue(key, out byte value))
                {
                    value = Derive(codePoint, gc, sc, jt, insc, inpc);
                    cache.Add(key, value);
                }

                raw[codePoint] = value;
            }

            return Compact("USE_Category", "UseCategory", allNames, [.. s_useCategories.Select(c => c.Short)], raw);

            byte Derive(int codePoint, byte gc, byte sc, byte jt, byte insc, byte inpc)
            {
                string name = DeriveUseCategory(
                    codePoint,
                    generalCategory.ShortNames[gc],
                    script.ShortNames[sc],
                    joiningType.ShortNames[jt],
                    syllabic.ValueNames[insc],
                    positional.ValueNames[inpc]);
                return indexOf.TryGetValue(name, out byte index) ? index : throw new InvalidDataException($"USE category '{name}' of U+{codePoint:X4} is not in the category list");
            }
        }

        /// <summary>The font slot class of every code point (chapter 12 section 6.4.2 rules 2 to 4): Latin, East Asian, complex script, or neutral (Common, Inherited, Unknown).</summary>
        public PackedField FontSlotClass(PackedField script)
        {
            List<string> codes = [.. script.ShortNames];
            foreach (string code in s_eastAsianScripts.Concat(s_complexScripts))
            {
                if (!codes.Contains(code))
                {
                    throw new InvalidDataException($"The font slot rules name the script {code}, which no code point has in this Unicode version");
                }
            }

            byte[] classOfScript = new byte[codes.Count];
            for (int i = 0; i < codes.Count; i++)
            {
                classOfScript[i] = codes[i] switch
                {
                    "Zyyy" or "Zinh" or "Zzzz" => 0,
                    _ when s_eastAsianScripts.Contains(codes[i]) => 2,
                    _ when s_complexScripts.Contains(codes[i]) => 3,
                    _ => 1,
                };
            }

            byte[] raw = new byte[TrieLayout.CodeSpaceSize];
            for (int codePoint = 0; codePoint < raw.Length; codePoint++)
            {
                raw[codePoint] = classOfScript[script.Values[codePoint]];
            }

            // Rule 2: Common characters of the CJK blocks are East Asian.
            int common = codes.IndexOf("Zyyy");
            HashSet<string> blocks = new(StringComparer.Ordinal);
            foreach (string name in s_eastAsianCommonBlocks)
            {
                blocks.Add(LongName("blk", name));
            }

            foreach (RangeEntry<string> entry in Map("Block").Entries.Where(e => blocks.Contains(e.Value)))
            {
                for (int codePoint = entry.First; codePoint <= entry.Last; codePoint++)
                {
                    if (script.Values[codePoint] == common)
                    {
                        raw[codePoint] = 2;
                    }
                }
            }

            return Compact("Font_Slot_Class", "FontSlotClass", s_slotClassNames, s_slotClassShortNames, raw);
        }

        public PackedField Binary(string property, string name)
        {
            RangeMap<string> map = Map(property);
            byte[] values = new byte[TrieLayout.CodeSpaceSize];
            foreach (RangeEntry<string> entry in map.Entries)
            {
                byte value = entry.Value switch
                {
                    Yes => 1,
                    No => 0,
                    _ => throw new InvalidDataException($"{property}: '{entry.Value}' is not a value of a binary property"),
                };
                values.AsSpan(entry.First, entry.Last - entry.First + 1).Fill(value);
            }

            return new PackedField { Property = property, Name = name, Kind = PackedFieldKind.Binary, ValueNames = [No, Yes], ShortNames = ["N", "Y"], Values = values, Bits = 1 };
        }

        public PackedField CombiningClass()
        {
            byte[] values = new byte[TrieLayout.CodeSpaceSize];
            foreach (RangeEntry<int> entry in data.UnicodeData.CombiningClass.Entries)
            {
                values.AsSpan(entry.First, entry.Last - entry.First + 1).Fill(checked((byte)entry.Value));
            }

            return new PackedField { Property = "Canonical_Combining_Class", Name = "CanonicalCombiningClass", Kind = PackedFieldKind.Number, ValueNames = [], ShortNames = [], Values = values, Bits = 8 };
        }

        public PackedField BracketType()
        {
            RangeMap<string> map = new();
            map.Assign(0, CodePointRange.MaxCodePoint, LongName("bpt", "n"));
            foreach ((int codePoint, BidiBracket bracket) in data.BidiBrackets)
            {
                map.Assign(codePoint, codePoint, LongName("bpt", bracket.Type.ToString()));
            }

            map.Compact();
            return Enumerated("Bidi_Paired_Bracket_Type", "bpt", "BidiPairedBracketType", map);
        }

        public (PackedField Script, PackedField Extensions, List<IReadOnlyList<int>> Sets) ScriptAndExtensions()
        {
            RangeMap<string> extensions = Map("Script_Extensions");
            SortedSet<string> setTexts = new(extensions.Entries.Select(e => e.Value).Where(v => v != SameAsScript), StringComparer.Ordinal);
            var setScripts = setTexts.ToDictionary(
                t => t,
                t => t.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(code => LongName("sc", code)).ToList(),
                StringComparer.Ordinal);

            PackedField script = Enumerated("Script", "sc", "Script", extraValues: setScripts.Values.SelectMany(s => s));
            var scriptIndex = script.ValueNames.Select((n, i) => (n, i)).ToDictionary(p => p.n, p => p.i, StringComparer.Ordinal);
            List<string> names = [string.Empty, .. setTexts];
            List<IReadOnlyList<int>> sets = [.. setTexts.Select(t => (IReadOnlyList<int>)[.. setScripts[t].Select(s => scriptIndex[s])])];
            var setIndex = names.Select((n, i) => (n, i)).ToDictionary(p => p.n, p => checked((byte)p.i), StringComparer.Ordinal);
            setIndex[SameAsScript] = 0;
            PackedField field = new()
            {
                Property = "Script_Extensions",
                Name = "ScriptExtensions",
                Kind = PackedFieldKind.ScriptExtensions,
                ValueNames = names,
                ShortNames = [],
                Values = Fill(extensions, "Script_Extensions", value => setIndex[value]),
                Bits = BitsFor(names.Count),
            };
            return (script, field, sets);
        }

        /// <summary>Makes a derived enumerated field of the values that occur, keeping the order of <paramref name="names"/>.</summary>
        private static PackedField Compact(string property, string name, string[] names, string[] shortNames, byte[] raw)
        {
            bool[] used = new bool[names.Length];
            foreach (byte value in raw)
            {
                used[value] = true;
            }

            byte[] remap = new byte[names.Length];
            List<string> keptNames = [];
            List<string> keptShortNames = [];
            HashSet<string> identifiers = new(StringComparer.Ordinal);
            for (int i = 0; i < names.Length; i++)
            {
                if (!used[i])
                {
                    continue;
                }

                if (!identifiers.Add(ToIdentifier(names[i])))
                {
                    throw new InvalidDataException($"{property}: two values make the identifier {ToIdentifier(names[i])}");
                }

                remap[i] = checked((byte)keptNames.Count);
                keptNames.Add(names[i]);
                keptShortNames.Add(shortNames[i]);
            }

            for (int codePoint = 0; codePoint < raw.Length; codePoint++)
            {
                raw[codePoint] = remap[raw[codePoint]];
            }

            return new PackedField
            {
                Property = property,
                Name = name,
                Kind = PackedFieldKind.Enumerated,
                ValueNames = keptNames,
                ShortNames = keptShortNames,
                Values = raw,
                Bits = BitsFor(keptNames.Count),
                IsDerived = true,
            };
        }

        private static byte[] Fill(RangeMap<string> map, string property, Func<string, byte> valueOf)
        {
            byte[] values = new byte[TrieLayout.CodeSpaceSize];
            long covered = 0;
            foreach (RangeEntry<string> entry in map.Entries)
            {
                values.AsSpan(entry.First, entry.Last - entry.First + 1).Fill(valueOf(entry.Value));
                covered += entry.Last - entry.First + 1;
            }

            if (covered != TrieLayout.CodeSpaceSize)
            {
                throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture, $"{property} gives a value to {covered} of {TrieLayout.CodeSpaceSize} code points; an enumerated property needs one for each."));
            }

            return values;
        }

        private RangeMap<string> Map(string property)
        {
            return data.Properties.TryGetValue(property, out RangeMap<string>? map) ? map : throw new InvalidDataException($"The UCD data has no property {property}.");
        }

        private string LongName(string key, string name)
        {
            return data.Aliases.TryGetLongName(key, name, out string? longName) ? longName : throw new InvalidDataException($"PropertyValueAliases.txt has no value '{name}' of '{key}'.");
        }
    }
}
