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

    /// <summary>Gets the name of the generated enum of an enumerated field.</summary>
    public string EnumName => "Ucd" + Name;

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

    /// <summary>Gets every packed field.</summary>
    public IEnumerable<PackedField> Fields => Tries.SelectMany(t => t.Fields);

    /// <summary>Gets the Script field.</summary>
    public PackedField Script => Fields.Single(f => f.Property == "Script");

    /// <summary>Gets the size of the Script_Extensions set data in bytes (identity block, sets, offsets).</summary>
    public int ScriptExtensionBytes => Script.ValueNames.Count + ScriptExtensionSets.Sum(s => s.Count) + ((ScriptExtensionSets.Count + 1) * sizeof(ushort));

    /// <summary>Gets the size of all table data in bytes.</summary>
    public int SizeInBytes => Tries.Sum(t => t.Trie.SizeInBytes) + Mappings.Sum(m => m.SizeInBytes) + ScriptExtensionBytes;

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

        lines.Add(Invariant($"  {"ScriptExtensionSets",-20} {ScriptExtensionBytes,8:N0} bytes  {ScriptExtensionSets.Count} explicit sets"));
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
        PackedTrie[] tries =
        [
            Pack("General", "general category, width, default ignorables and emoji (slot classification, segmentation, emoji sequences)",
            [
                fields.Enumerated("General_Category", "gc", "GeneralCategory"),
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
                fields.Enumerated("Joining_Type", "jt", "JoiningType"),
                fields.Enumerated("Joining_Group", "jg", "JoiningGroup"),
            ]),
            Pack("Indic", "the Indic and Universal Shaping Engine shapers",
            [
                fields.Enumerated("Indic_Syllabic_Category", "InSC", "IndicSyllabicCategory"),
                fields.Enumerated("Indic_Positional_Category", "InPC", "IndicPositionalCategory"),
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
        };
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
    /// <returns>The files in ordinal order of their paths.</returns>
    public static List<GeneratedFile> Emit(UnicodeTableSet set)
    {
        ArgumentNullException.ThrowIfNull(set);
        List<GeneratedFile> files =
        [
            new($"{set.OutputDirectory}/UcdEnums.g.cs", EmitEnums(set)),
            new($"{set.OutputDirectory}/{set.ClassName}.g.cs", EmitMain(set)),
            .. set.Tries.Select(t => new GeneratedFile($"{set.OutputDirectory}/{set.ClassName}.{t.Name}.g.cs", EmitTrie(set, t))),
        ];
        files.Sort((a, b) => string.CompareOrdinal(a.RelativePath, b.RelativePath));
        return files;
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

    private static string EmitEnums(UnicodeTableSet set)
    {
        CSharpTableWriter w = Begin(set);
        bool first = true;
        foreach (PackedField field in set.Fields.Where(f => f.Kind == PackedFieldKind.Enumerated))
        {
            if (!first)
            {
                w.Line();
            }

            first = false;
            w.Line($"/// <summary>The values of the Unicode property {field.Property} (UCD {set.Version}) in the order of PropertyValueAliases.txt; only values that some code point has.</summary>");
            w.Line($"internal enum {field.EnumName} : byte");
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

        return w.ToString();
    }

    private static string EmitMain(UnicodeTableSet set)
    {
        CSharpTableWriter w = Begin(set, "System", "System.Runtime.InteropServices");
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

        // Script_Extensions: the identity block 0..n-1 serves "the Script value", the explicit sets follow it.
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
        foreach (CodePointMapping mapping in set.Mappings)
        {
            w.Line();
            w.SpanProperty("private static", "int", mapping.Name + "Keys", mapping.Keys);
            w.Line();
            w.SpanProperty("private static", "int", mapping.Name + "Values", mapping.Values);
        }

        w.Close();
        return w.ToString();
    }

    private static string EmitTrie(UnicodeTableSet set, PackedTrie trie)
    {
        CodePointTrie t = trie.Trie;
        TrieLayout layout = t.Layout;
        string valueType = CodePointTrie.CSharpType(t.ValueBytes);
        CSharpTableWriter w = Begin(set, "System", "System.Runtime.CompilerServices");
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
        return w.ToString();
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
        public PackedField Enumerated(string property, string key, string name, RangeMap<string>? source = null, IEnumerable<string>? extraValues = null)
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
            };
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
