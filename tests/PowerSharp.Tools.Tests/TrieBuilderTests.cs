using System.Text;
using PowerSharp.UnicodeGen;

namespace PowerSharp.Tools.Tests;

/// <summary>
/// Tests of the table emitter of tools/UnicodeGen (T12.07.02, FR-LYT-100, NFR-LYT-011): the multi-stage tries, the
/// packing of the Unicode 17.0 properties (checked against the parsed UCD for every code point), determinism, the size
/// budget and that the committed sources in src/PowerSharp.Text/Unicode/Generated are what the generator produces.
/// </summary>
[TestClass]
public sealed class TrieBuilderTests
{
    private const int CodeSpace = TrieLayout.CodeSpaceSize;

    private static readonly string[] s_expectedFiles =
    [
        "UcdEnums.g.cs", "UnicodeTables.Bidi.g.cs", "UnicodeTables.Case.g.cs", "UnicodeTables.DecompositionType.g.cs", "UnicodeTables.General.g.cs", "UnicodeTables.Indic.g.cs", "UnicodeTables.Joining.g.cs",
        "UnicodeTables.LineBreak.g.cs", "UnicodeTables.Normalization.g.cs", "UnicodeTables.Script.g.cs", "UnicodeTables.Segmentation.g.cs", "UnicodeTables.Vertical.g.cs", "UnicodeTables.g.cs",
    ];

    private static UcdDataSet? s_data;
    private static UnicodeTableSet? s_tables;
    private static UnicodeTableSet? s_core;

    private static UcdDataSet Data => s_data ??= LoadCommittedUcd();

    private static UnicodeTableSet Tables => s_tables ??= UnicodeTableGenerator.BuildTextTables(Data);

    private static UnicodeTableSet CoreTables => s_core ??= UnicodeTableGenerator.BuildCoreTables(Data);

    [TestMethod]
    public void Build_EveryCandidateLayout_ReturnsTheValueOfEveryCodePoint()
    {
        uint[] values = SyntheticValues();

        foreach (TrieLayout layout in TrieLayout.Candidates)
        {
            CodePointTrie trie = TrieBuilder.Build(values, 2, layout);

            Assert.AreEqual(layout, trie.Layout);
            Assert.AreEqual(layout.Index1Length, trie.Index1.Count);
            AssertLookups(values, trie, layout.Describe());
        }
    }

    [TestMethod]
    public void Build_TwoStage_StoresEqualBlocksOnce()
    {
        uint[] values = new uint[CodeSpace];
        values[0x41] = 7;

        CodePointTrie trie = TrieBuilder.Build(values, 1, TrieLayout.SpecDefault);

        Assert.AreEqual(2, trie.DataBlockCount, "the block of U+0041 and one all-zero block for the rest of the code space");
        Assert.AreEqual(CodeSpace >> 7, trie.Index1.Count);
        Assert.IsEmpty(trie.Index2);
        Assert.AreEqual(7u, trie.Get(0x41));
        Assert.AreEqual(0u, trie.Get(0x10FFFF));
        Assert.AreEqual((CodeSpace >> 7) + 256, trie.SizeInBytes);
    }

    [TestMethod]
    public void Build_ThreeStage_StoresEqualIndexBlocksOnce()
    {
        uint[] values = new uint[CodeSpace];
        values[0x41] = 7;
        values[0x10FFFD] = 9;

        CodePointTrie trie = TrieBuilder.Build(values, 1, new TrieLayout(11, 5));

        Assert.AreEqual(3, trie.DataBlockCount);
        Assert.AreEqual(3 * 64, trie.Index2.Count, "three distinct index blocks: with U+0041, all zero, with U+10FFFD");
        Assert.AreEqual(7u, trie.Get(0x41));
        Assert.AreEqual(9u, trie.Get(0x10FFFD));
        Assert.AreEqual(0u, trie.Get(0x10FFFE));
    }

    [TestMethod]
    public void BuildSmallest_ReturnsNoLargerTrieThanAnyCandidate()
    {
        uint[] values = SyntheticValues();

        CodePointTrie smallest = TrieBuilder.BuildSmallest(values, 2, TrieLayout.Candidates);

        foreach (TrieLayout layout in TrieLayout.Candidates)
        {
            Assert.IsLessThanOrEqualTo(TrieBuilder.Build(values, 2, layout).SizeInBytes, smallest.SizeInBytes, layout.Describe());
        }

        AssertLookups(values, smallest, smallest.Layout.Describe());
    }

    [TestMethod]
    public void Build_OutOfRangeCodePoint_Throws()
    {
        CodePointTrie trie = TrieBuilder.Build(new uint[CodeSpace], 1, new TrieLayout(10, 4));

        Assert.ThrowsExactly<IndexOutOfRangeException>(() => trie.Get(0x110000));
        Assert.ThrowsExactly<IndexOutOfRangeException>(() => trie.Get(-1));
    }

    [TestMethod]
    public void Build_InvalidInput_Throws()
    {
        uint[] values = new uint[CodeSpace];
        values[5] = 256;

        Assert.ThrowsExactly<ArgumentException>(() => TrieBuilder.Build(values, 1, TrieLayout.SpecDefault));
        Assert.ThrowsExactly<ArgumentException>(() => TrieBuilder.Build(new uint[100], 1, TrieLayout.SpecDefault));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => TrieBuilder.Build(new uint[CodeSpace], 3, TrieLayout.SpecDefault));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => TrieBuilder.Build(new uint[CodeSpace], 1, new TrieLayout(5, 7)));
    }

    [TestMethod]
    [DataRow("Left_To_Right", "LeftToRight")]
    [DataRow("Uppercase_Letter", "UppercaseLetter")]
    [DataRow("ZWSpace", "ZWSpace")]
    public void ToIdentifier_RemovesUnderscores(string name, string expected)
    {
        Assert.AreEqual(expected, UnicodeTableGenerator.ToIdentifier(name));
    }

    [TestMethod]
    public void ToIdentifier_NameThatIsNoIdentifier_Throws()
    {
        Assert.ThrowsExactly<InvalidDataException>(() => UnicodeTableGenerator.ToIdentifier("2_Digits"));
    }

    [TestMethod]
    public void TextTables_EnumeratedAndNumericFields_MatchTheUcdForEveryCodePoint()
    {
        int checkedFields = 0;
        foreach ((PackedTrie trie, PackedField field) in TrieFields().Where(p => p.Field.Kind is PackedFieldKind.Enumerated or PackedFieldKind.Number && !p.Field.IsDerived))
        {
            List<string> mismatches = [];
            long covered = 0;
            if (field.Kind == PackedFieldKind.Number)
            {
                foreach (RangeEntry<int> entry in Data.UnicodeData.CombiningClass.Entries)
                {
                    covered += entry.Last - entry.First + 1;
                    Compare(trie, field, entry.First, entry.Last, value => value == entry.Value, entry.Value.ToString(System.Globalization.CultureInfo.InvariantCulture), mismatches);
                }
            }
            else
            {
                foreach (RangeEntry<string> entry in SourceMap(field.Property).Entries)
                {
                    covered += entry.Last - entry.First + 1;
                    Compare(trie, field, entry.First, entry.Last, value => field.ValueNames[value] == entry.Value, entry.Value, mismatches);
                }
            }

            Assert.AreEqual(CodeSpace, covered, $"{field.Property}: the source map must cover the code space");
            Assert.IsEmpty(mismatches, $"{field.Property}: {string.Join("; ", mismatches.Take(10))}");
            checkedFields++;
        }

        Assert.AreEqual(16, checkedFields);
    }

    [TestMethod]
    public void TextTables_BinaryFields_MatchTheUcdForEveryCodePoint()
    {
        int checkedFields = 0;
        foreach ((PackedTrie trie, PackedField field) in TrieFields().Where(p => p.Field.Kind == PackedFieldKind.Binary))
        {
            bool[] expected = new bool[CodeSpace];
            foreach (RangeEntry<string> entry in Data.Properties[field.Property].Entries.Where(e => e.Value == UcdParsers.Yes))
            {
                expected.AsSpan(entry.First, entry.Last - entry.First + 1).Fill(true);
            }

            List<string> mismatches = [];
            for (int codePoint = 0; codePoint < CodeSpace && mismatches.Count < 10; codePoint++)
            {
                if ((field.Decode(trie.Trie.Get(codePoint)) == 1) != expected[codePoint])
                {
                    mismatches.Add($"U+{codePoint:X4} should be {expected[codePoint]}");
                }
            }

            Assert.IsEmpty(mismatches, $"{field.Property}: {string.Join("; ", mismatches)}");
            Assert.IsTrue(expected.Any(e => e), $"{field.Property} has code points");
            checkedFields++;
        }

        Assert.AreEqual(13, checkedFields);
    }

    [TestMethod]
    public void TextTables_ScriptExtensions_MatchTheUcdForEveryCodePoint()
    {
        PackedTrie trie = Tables.Tries.Single(t => t.Fields.Any(f => f.Kind == PackedFieldKind.ScriptExtensions));
        PackedField script = Tables.Script;
        PackedField extensions = trie.Fields.Single(f => f.Kind == PackedFieldKind.ScriptExtensions);
        RangeMap<string> scripts = Data.Properties["Script"];
        List<string> mismatches = [];
        foreach (RangeEntry<string> entry in Data.Properties["Script_Extensions"].Entries)
        {
            for (int codePoint = entry.First; codePoint <= entry.Last && mismatches.Count < 10; codePoint++)
            {
                uint value = trie.Trie.Get(codePoint);
                int set = extensions.Decode(value);
                IEnumerable<string> actual = set == 0
                    ? [script.ValueNames[script.Decode(value)]]
                    : Tables.ScriptExtensionSets[set - 1].Select(s => script.ValueNames[s]);
                IEnumerable<string> wanted = entry.Value == "<script>"
                    ? [scripts.TryGetValue(codePoint, out string? own) ? own : "?"]
                    : entry.Value.Split(' ').Select(code => Data.Aliases.TryGetLongName("sc", code, out string? name) ? name : "?");
                if (!actual.SequenceEqual(wanted))
                {
                    mismatches.Add($"U+{codePoint:X4}: {string.Join(" ", actual)} instead of {string.Join(" ", wanted)}");
                }
            }
        }

        Assert.IsEmpty(mismatches, string.Join("; ", mismatches));
        Assert.IsGreaterThan(50, Tables.ScriptExtensionSets.Count);
    }

    [TestMethod]
    public void TextTables_BidiBracketType_MatchesBidiBracketsForEveryCodePoint()
    {
        PackedTrie trie = Tables.Tries.Single(t => t.Name == "Bidi");
        PackedField type = trie.Fields.Single(f => f.Property == "Bidi_Paired_Bracket_Type");
        for (int codePoint = 0; codePoint < CodeSpace; codePoint++)
        {
            string expected = Data.BidiBrackets.TryGetValue(codePoint, out BidiBracket? bracket) ? (bracket.Type == 'o' ? "Open" : "Close") : "None";
            string actual = type.ValueNames[type.Decode(trie.Trie.Get(codePoint))];
            if (actual != expected)
            {
                Assert.Fail($"U+{codePoint:X4}: {actual} instead of {expected}");
            }
        }
    }

    [TestMethod]
    public void TextTables_Mappings_MatchTheUcdForEveryCodePoint()
    {
        CodePointMapping mirroring = Tables.Mappings.Single(m => m.Property == "Bidi_Mirroring_Glyph");
        CodePointMapping brackets = Tables.Mappings.Single(m => m.Property == "Bidi_Paired_Bracket");
        for (int codePoint = 0; codePoint < CodeSpace; codePoint++)
        {
            bool hasGlyph = Data.BidiMirroringGlyphs.TryGetValue(codePoint, out int glyph);
            bool hasPair = Data.BidiBrackets.TryGetValue(codePoint, out BidiBracket? bracket);
            bool foundGlyph = mirroring.TryGet(codePoint, out int mappedGlyph);
            bool foundPair = brackets.TryGet(codePoint, out int mappedPair);
            if (foundGlyph != hasGlyph || mappedGlyph != (hasGlyph ? glyph : codePoint) || foundPair != hasPair || mappedPair != (hasPair ? bracket!.Pair : codePoint))
            {
                Assert.Fail($"U+{codePoint:X4}: mirroring {mappedGlyph:X4}, paired bracket {mappedPair:X4}");
            }
        }

        Assert.HasCount(Data.BidiMirroringGlyphs.Count, mirroring.Keys);
        Assert.HasCount(Data.BidiBrackets.Count, brackets.Keys);
    }

    [TestMethod]
    public void TextTables_StayWithinTheSizeBudget()
    {
        Assert.AreEqual(600 * 1024, Tables.BudgetBytes);
        Assert.IsLessThanOrEqualTo(Tables.BudgetBytes, Tables.SizeInBytes, string.Join("\n", Tables.SizeReport()));
        Assert.AreEqual(Tables.Tries.Sum(t => t.Trie.SizeInBytes) + Tables.Mappings.Sum(m => m.SizeInBytes) + Tables.ScriptExtensionBytes + Tables.SequenceTables.Sum(t => t.SizeInBytes) + Tables.SequenceLists.Sum(l => l.SizeInBytes), Tables.SizeInBytes);
    }

    [TestMethod]
    public void TextTables_EveryEnumerationValueIsUsedAndNamed()
    {
        foreach (PackedField field in Tables.Fields.Where(f => f.Kind == PackedFieldKind.Enumerated))
        {
            HashSet<byte> used = [.. field.Values];
            Assert.HasCount(field.ValueNames.Count, used, field.Property);
            Assert.HasCount(field.ValueNames.Count, field.ShortNames, field.Property);
            Assert.IsLessThanOrEqualTo(1 << field.Bits, field.ValueNames.Count, field.Property);
            Assert.IsGreaterThan(1 << (field.Bits - 1), field.ValueNames.Count, field.Property + " uses the fewest bits");
        }
    }

    [TestMethod]
    public void Generate_TwiceFromSeparateLoads_GivesIdenticalBytes()
    {
        List<GeneratedFile> first = UnicodeTableGenerator.Emit(UnicodeTableGenerator.BuildTextTables(LoadCommittedUcd()));
        List<GeneratedFile> second = UnicodeTableGenerator.Emit(UnicodeTableGenerator.BuildTextTables(LoadCommittedUcd()));

        Assert.HasCount(first.Count, second);
        for (int i = 0; i < first.Count; i++)
        {
            Assert.AreEqual(first[i].RelativePath, second[i].RelativePath);
            CollectionAssert.AreEqual(Encoding.UTF8.GetBytes(first[i].Content), Encoding.UTF8.GetBytes(second[i].Content), first[i].RelativePath);
        }
    }

    [TestMethod]
    public void Generate_Output_IsLfOnlyAndMarkedAsGenerated()
    {
        List<GeneratedFile> files = UnicodeTableGenerator.Emit(Tables);

        CollectionAssert.AreEqual(
            s_expectedFiles,
            files.Select(f => Path.GetFileName(f.RelativePath)).ToArray());
        foreach (GeneratedFile file in files)
        {
            Assert.StartsWith(UnicodeTableGenerator.TextOutputDirectory + "/", file.RelativePath, StringComparison.Ordinal);
            Assert.StartsWith("// <auto-generated/>\n", file.Content, StringComparison.Ordinal);
            Assert.DoesNotContain("\r", file.Content);
            Assert.EndsWith("}\n", file.Content, StringComparison.Ordinal);
        }

        Assert.Contains("public const string UnicodeVersion = \"17.0.0\";", files.Single(f => f.RelativePath.EndsWith("/UnicodeTables.g.cs", StringComparison.Ordinal)).Content);
    }

    [TestMethod]
    public void Generate_CommittedOutput_IsUpToDate()
    {
        string root = RepositoryRoot();
        List<string> problems = [];
        foreach ((UnicodeTableSet set, string outputDirectory) in new[] { (Tables, UnicodeTableGenerator.TextOutputDirectory), (CoreTables, UnicodeTableGenerator.CoreOutputDirectory) })
        {
            List<GeneratedFile> files = UnicodeTableGenerator.Emit(set);
            CheckFiles(root, files, problems);
            string directory = Path.Combine(root, outputDirectory);
            problems.AddRange(Directory.GetFiles(directory, "*.g.cs").Select(Path.GetFileName).Where(name => files.All(f => Path.GetFileName(f.RelativePath) != name)).Select(name => name + " is stale"));
        }

        CheckFiles(root, [UnicodeTableGenerator.EmitCoreSample(Data, CoreTables)], problems);
        Assert.IsEmpty(problems, "Run 'dotnet run tools/UnicodeGen/UnicodeGen.cs -- generate': " + string.Join("; ", problems));
    }

    [TestMethod]
    public void TextTables_CaseFolding_HoldsTheCommonAndFullLinesOfCaseFoldingTxt()
    {
        SequenceTable table = Tables.SequenceTables.Single(t => t.Name == "CaseFolding");
        var expected = Data.CaseFolding.Where(e => e.Status is 'C' or 'F').ToDictionary(e => e.CodePoint, e => e.Mapping);

        Assert.AreEqual(SequenceTableKind.CaseFolding, table.Kind);
        Assert.HasCount(expected.Count, table.Keys);
        for (int index = 0; index < table.Keys.Length; index++)
        {
            Assert.IsTrue(table.Get(index, 0).SequenceEqual(expected[table.Keys[index]].ToArray()), $"U+{table.Keys[index]:X4}");
        }

        Assert.IsTrue(expected.ContainsKey(0xDF), "the full folding of U+00DF");
        Assert.IsFalse(expected.ContainsKey(0x1E9E) && expected[0x1E9E].Count == 1, "the simple folding of U+1E9E (status S) is not stored");
    }

    [TestMethod]
    public void TextTables_DecompositionType_MatchesUnicodeDataForEveryCodePoint()
    {
        PackedTrie trie = Tables.Tries.Single(t => t.Name == "DecompositionType");
        PackedField field = trie.Fields.Single();
        int compatibility = 0;
        for (int codePoint = 0; codePoint < CodeSpace; codePoint++)
        {
            string expected = Data.UnicodeData.Decompositions.TryGetValue(codePoint, out UnicodeDecomposition? decomposition)
                ? Data.Aliases.TryGetLongName("dt", decomposition.Tag ?? "Canonical", out string? name) ? name : "?"
                : "None";
            string actual = field.ValueNames[field.Decode(trie.Trie.Get(codePoint))];
            if (actual != expected)
            {
                Assert.Fail($"U+{codePoint:X4} is {actual}, not {expected}");
            }

            compatibility += decomposition?.Tag is null ? 0 : 1;
        }

        Assert.IsGreaterThan(3000, compatibility);
        Assert.AreEqual("Canonical", field.ValueNames[field.Decode(trie.Trie.Get(0x00C5))]);
        Assert.AreEqual("None", field.ValueNames[field.Decode(trie.Trie.Get('A'))]);
    }

    [TestMethod]
    public void TextTables_UseCategory_IsDerivedFromTheUnicodePropertiesForEveryCodePoint()
    {
        PackedTrie indic = Tables.Tries.Single(t => t.Name == "Indic");
        PackedField use = indic.Fields.Single(f => f.Property == "USE_Category");
        PackedTrie scriptTrie = Tables.Tries.Single(t => t.Name == "Script");
        PackedField script = Tables.Script;
        PackedTrie joiningTrie = Tables.Tries.Single(t => t.Name == "Joining");
        PackedField joiningType = joiningTrie.Fields.Single(f => f.Property == "Joining_Type");
        PackedField syllabic = indic.Fields.Single(f => f.Property == "Indic_Syllabic_Category");
        PackedField positional = indic.Fields.Single(f => f.Property == "Indic_Positional_Category");
        PackedTrie generalTrie = Tables.Tries.Single(t => t.Name == "General");
        PackedField category = generalTrie.Fields.Single(f => f.Property == "General_Category");
        HashSet<string> seen = [];
        for (int codePoint = 0; codePoint < CodeSpace; codePoint++)
        {
            string expected = UnicodeTableGenerator.DeriveUseCategory(
                codePoint,
                category.ShortNames[category.Decode(generalTrie.Trie.Get(codePoint))],
                script.ShortNames[script.Decode(scriptTrie.Trie.Get(codePoint))],
                joiningType.ShortNames[joiningType.Decode(joiningTrie.Trie.Get(codePoint))],
                syllabic.ValueNames[syllabic.Decode(indic.Trie.Get(codePoint))],
                positional.ValueNames[positional.Decode(indic.Trie.Get(codePoint))]);
            string actual = use.ValueNames[use.Decode(indic.Trie.Get(codePoint))];
            if (actual != expected)
            {
                Assert.Fail($"U+{codePoint:X4} is {actual}, not {expected}");
            }

            seen.Add(actual);
        }

        Assert.IsGreaterThan(30, seen.Count);
        Assert.AreEqual("Base", use.ValueNames[use.Decode(indic.Trie.Get(0x0915))], "DEVANAGARI LETTER KA");
        Assert.AreEqual("Halant", use.ValueNames[use.Decode(indic.Trie.Get(0x094D))], "DEVANAGARI SIGN VIRAMA");
        Assert.AreEqual("Zwj", use.ValueNames[use.Decode(indic.Trie.Get(0x200D))]);
        Assert.AreEqual("Zwnj", use.ValueNames[use.Decode(indic.Trie.Get(0x200C))]);
    }

    [TestMethod]
    public void CoreTables_FieldsMatchTheUcdForEveryCodePoint()
    {
        int checkedFields = 0;
        foreach (PackedTrie trie in CoreTables.Tries)
        {
            foreach (PackedField field in trie.Fields.Where(f => !f.IsDerived))
            {
                List<string> mismatches = [];
                if (field.Kind == PackedFieldKind.Binary)
                {
                    bool[] expected = new bool[CodeSpace];
                    foreach (RangeEntry<string> entry in Data.Properties[field.Property].Entries.Where(e => e.Value == UcdParsers.Yes))
                    {
                        expected.AsSpan(entry.First, entry.Last - entry.First + 1).Fill(true);
                    }

                    for (int codePoint = 0; codePoint < CodeSpace && mismatches.Count < 10; codePoint++)
                    {
                        if ((field.Decode(trie.Trie.Get(codePoint)) == 1) != expected[codePoint])
                        {
                            mismatches.Add($"U+{codePoint:X4} should be {expected[codePoint]}");
                        }
                    }
                }
                else
                {
                    foreach (RangeEntry<string> entry in Data.Properties[field.Property].Entries)
                    {
                        Compare(trie, field, entry.First, entry.Last, value => field.ValueNames[value] == entry.Value, entry.Value, mismatches);
                    }
                }

                Assert.IsEmpty(mismatches, $"{field.Property}: {string.Join("; ", mismatches.Take(10))}");
                checkedFields++;
            }
        }

        Assert.AreEqual(4, checkedFields);
    }

    [TestMethod]
    public void CoreTables_FontSlotClass_FollowsTheRulesOfSection642ForEveryCodePoint()
    {
        PackedTrie general = CoreTables.Tries.Single(t => t.Name == "General");
        PackedField slot = general.Fields.Single(f => f.Property == "Font_Slot_Class");
        PackedTrie scriptTrie = CoreTables.Tries.Single(t => t.Name == "Script");
        PackedField script = scriptTrie.Fields.Single();
        string[] eastAsian = ["Han", "Hiragana", "Katakana", "Hangul", "Bopomofo", "Yi"];
        string[] complex =
        [
            "Arabic", "Hebrew", "Syriac", "Thaana", "Nko", "Samaritan", "Mandaic", "Devanagari", "Bengali", "Gurmukhi", "Gujarati", "Oriya",
            "Tamil", "Telugu", "Kannada", "Malayalam", "Sinhala", "Thai", "Lao", "Tibetan", "Myanmar", "Khmer",
        ];
        string[] blockCodes =
        [
            "CJK_Symbols", "Half_And_Full_Forms", "Enclosed_CJK", "CJK_Compat", "CJK_Compat_Forms", "Vertical_Forms", "Small_Forms", "Kanbun",
            "CJK_Strokes", "IDC", "Enclosed_Ideographic_Sup", "Ideographic_Symbols",
        ];
        HashSet<string> blocks = [.. blockCodes.Select(code => Data.Aliases.TryGetLongName("blk", code, out string? name) ? name : throw new InvalidDataException(code))];
        RangeMap<string> blockMap = Data.Properties["Block"];
        Dictionary<string, int> counts = [];
        for (int codePoint = 0; codePoint < CodeSpace; codePoint++)
        {
            string scriptName = script.ValueNames[script.Decode(scriptTrie.Trie.Get(codePoint))];
            string expected;
            if (eastAsian.Contains(scriptName))
            {
                expected = "East_Asian";
            }
            else if (complex.Contains(scriptName))
            {
                expected = "Complex_Script";
            }
            else if (scriptName is "Common" or "Inherited" or "Unknown")
            {
                expected = scriptName == "Common" && blockMap.TryGetValue(codePoint, out string? block) && blocks.Contains(block) ? "East_Asian" : "Neutral";
            }
            else
            {
                expected = "Latin";
            }

            string actual = slot.ValueNames[slot.Decode(general.Trie.Get(codePoint))];
            if (actual != expected)
            {
                Assert.Fail($"U+{codePoint:X4} ({scriptName}) is {actual}, not {expected}");
            }

            counts[actual] = counts.GetValueOrDefault(actual) + 1;
        }

        Assert.AreEqual(4, counts.Count);
    }

    [TestMethod]
    public void CoreTables_StayWithinTheSizeBudget()
    {
        Assert.AreEqual(80 * 1024, CoreTables.BudgetBytes);
        Assert.IsLessThanOrEqualTo(CoreTables.BudgetBytes, CoreTables.SizeInBytes, string.Join("\n", CoreTables.SizeReport()));
    }

    [TestMethod]
    public void CoreTables_Emit_WritesOneAutoGeneratedFileWithThePublicEnums()
    {
        List<GeneratedFile> files = UnicodeTableGenerator.Emit(CoreTables);

        GeneratedFile file = files.Single();
        Assert.AreEqual(UnicodeTableGenerator.CoreOutputDirectory + "/CoreUnicodeData.g.cs", file.RelativePath);
        Assert.StartsWith("// <auto-generated/>\n", file.Content, StringComparison.Ordinal);
        Assert.DoesNotContain("\r", file.Content);
        Assert.Contains("namespace PowerSharp.Primitives.Unicode;", file.Content);
        Assert.Contains("public enum UnicodeGeneralCategory : byte", file.Content);
        Assert.Contains("public enum UnicodeScript : byte", file.Content);
        Assert.Contains("public enum UnicodeEastAsianWidth : byte", file.Content);
        Assert.Contains("internal enum UcdFontSlotClass : byte", file.Content);
        Assert.Contains("public const string UnicodeVersion = \"17.0.0\";", file.Content);
    }

    [TestMethod]
    public void CoreSample_Has1000UniqueCodePointsAndIsDeterministic()
    {
        GeneratedFile first = UnicodeTableGenerator.EmitCoreSample(Data, CoreTables);
        GeneratedFile second = UnicodeTableGenerator.EmitCoreSample(LoadCommittedUcd(), UnicodeTableGenerator.BuildCoreTables(LoadCommittedUcd()));

        Assert.AreEqual(first.Content, second.Content);
        Assert.AreEqual(UnicodeTableGenerator.CoreSamplePath, first.RelativePath);
        string[] rows = [.. first.Content.Split('\n').Where(line => line.StartsWith("        new(0x", StringComparison.Ordinal))];
        Assert.HasCount(1000, rows);
        Assert.HasCount(1000, rows.Select(r => r[..r.IndexOf(',', StringComparison.Ordinal)]).Distinct());
    }

    private static void CheckFiles(string root, List<GeneratedFile> files, List<string> problems)
    {
        foreach (GeneratedFile file in files)
        {
            string path = Path.Combine(root, file.RelativePath);
            if (!File.Exists(path))
            {
                problems.Add(file.RelativePath + " is missing");
            }
            else if (File.ReadAllText(path, Encoding.UTF8).ReplaceLineEndings("\n") != file.Content)
            {
                problems.Add(file.RelativePath + " differs");
            }
        }
    }

    private static IEnumerable<(PackedTrie Trie, PackedField Field)> TrieFields()
    {
        return Tables.Tries.SelectMany(t => t.Fields.Select(f => (t, f)));
    }

    private static RangeMap<string> SourceMap(string property)
    {
        if (property != "Bidi_Paired_Bracket_Type")
        {
            return Data.Properties[property];
        }

        RangeMap<string> map = new();
        map.Assign(0, CodePointRange.MaxCodePoint, "None");
        foreach ((int codePoint, BidiBracket bracket) in Data.BidiBrackets)
        {
            map.Assign(codePoint, codePoint, bracket.Type == 'o' ? "Open" : "Close");
        }

        return map;
    }

    private static void Compare(PackedTrie trie, PackedField field, int first, int last, Func<int, bool> matches, string expected, List<string> mismatches)
    {
        for (int codePoint = first; codePoint <= last && mismatches.Count < 10; codePoint++)
        {
            int value = field.Decode(trie.Trie.Get(codePoint));
            if (!matches(value))
            {
                mismatches.Add($"U+{codePoint:X4} is {(field.ValueNames.Count > value ? field.ValueNames[value] : value.ToString(System.Globalization.CultureInfo.InvariantCulture))}, not {expected}");
            }
        }
    }

    private static void AssertLookups(uint[] values, CodePointTrie trie, string context)
    {
        for (int codePoint = 0; codePoint < CodeSpace; codePoint++)
        {
            if (trie.Get(codePoint) != values[codePoint])
            {
                Assert.Fail($"{context}: U+{codePoint:X4} gives {trie.Get(codePoint)}, not {values[codePoint]}");
            }
        }
    }

    /// <summary>Values with runs, a dense random stretch, repeated blocks and an unassigned-like tail.</summary>
    private static uint[] SyntheticValues()
    {
        uint[] values = new uint[CodeSpace];
        uint state = 12345;
        for (int codePoint = 0; codePoint < 0x30000; codePoint++)
        {
            state = (state * 1103515245) + 12345;
            values[codePoint] = codePoint < 0x3000 ? (state >> 16) & 0xFFFF : (uint)(codePoint / 300 % 7);
        }

        values.AsSpan(0xE0000, 0x80).Fill(3);
        values.AsSpan(0xF0000, 0x1FFFE).Fill(0xFFFF);
        return values;
    }

    private static UcdDataSet LoadCommittedUcd()
    {
        string directory = Path.Combine(RepositoryRoot(), "eng", "unicode");
        var manifest = UcdManifest.Parse(File.ReadAllText(Path.Combine(directory, "versions.json"), Encoding.UTF8));
        return UcdDataSet.Load(Path.Combine(directory, manifest.Current), manifest.Find(manifest.Current)!);
    }

    private static string RepositoryRoot()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "PowerSharp.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("PowerSharp.slnx was not found above " + AppContext.BaseDirectory);
    }
}
