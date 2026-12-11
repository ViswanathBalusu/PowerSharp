using PowerSharp.UnicodeGen;

namespace PowerSharp.Tools.Tests;

/// <summary>
/// Tests of the UCD parsers of tools/UnicodeGen (T12.07.01, FR-LYT-100). The parsers are linked into this project
/// as source files because the tool itself is a file-based app. Every fixture is an excerpt in the format of the
/// real file.
/// </summary>
[TestClass]
public sealed class UnicodeGenParserTests
{
    [TestMethod]
    [DataRow("0041", 0x41, 0x41)]
    [DataRow("10FFFF", 0x10FFFF, 0x10FFFF)]
    [DataRow("0041..005A", 0x41, 0x5A)]
    [DataRow("E0100..E01EF", 0xE0100, 0xE01EF)]
    [DataRow("0000..10FFFF", 0, 0x10FFFF)]
    public void CodePointRange_TryParse_AcceptsCodePointsAndRanges(string text, int first, int last)
    {
        Assert.IsTrue(CodePointRange.TryParse(text, out CodePointRange range));
        Assert.AreEqual(new CodePointRange(first, last), range);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("41")]
    [DataRow("110000")]
    [DataRow("1234567")]
    [DataRow("00G1")]
    [DataRow("-041")]
    [DataRow("005A..0041")]
    [DataRow("0041..")]
    [DataRow("..005A")]
    [DataRow("0041...005A")]
    public void CodePointRange_TryParse_RejectsMalformedText(string text)
    {
        Assert.IsFalse(CodePointRange.TryParse(text, out _));
    }

    [TestMethod]
    public void RangeMap_Assign_OverwritesAndSplitsExistingRanges()
    {
        RangeMap<string> map = new();
        map.Assign(0x0000, 0x00FF, "A");
        map.Assign(0x0100, 0x01FF, "B");

        map.Assign(0x00F0, 0x0110, "C");

        CollectionAssert.AreEqual(
            new[] { new RangeEntry<string>(0x0000, 0x00EF, "A"), new RangeEntry<string>(0x00F0, 0x0110, "C"), new RangeEntry<string>(0x0111, 0x01FF, "B") },
            map.Entries.ToArray());
        Assert.IsTrue(map.TryGetValue(0x0100, out string? value));
        Assert.AreEqual("C", value);
        Assert.IsFalse(map.TryGetValue(0x0200, out _));
    }

    [TestMethod]
    public void RangeMap_Assign_InsideARange_KeepsBothSides()
    {
        RangeMap<int> map = new();
        map.Assign(10, 50, 1);

        map.Assign(20, 30, 2);

        CollectionAssert.AreEqual(
            new[] { new RangeEntry<int>(10, 19, 1), new RangeEntry<int>(20, 30, 2), new RangeEntry<int>(31, 50, 1) },
            map.Entries.ToArray());
    }

    [TestMethod]
    public void RangeMap_FillGaps_KeepsExistingValuesAndFillsTheRest()
    {
        RangeMap<string> map = new();
        map.Assign(0x41, 0x5A, "Lu");
        map.Assign(0x61, 0x7A, "Ll");

        map.FillGaps(0, 0x7F, "X");
        map.Compact();

        CollectionAssert.AreEqual(
            new[]
            {
                new RangeEntry<string>(0x00, 0x40, "X"),
                new RangeEntry<string>(0x41, 0x5A, "Lu"),
                new RangeEntry<string>(0x5B, 0x60, "X"),
                new RangeEntry<string>(0x61, 0x7A, "Ll"),
                new RangeEntry<string>(0x7B, 0x7F, "X"),
            },
            map.Entries.ToArray());
        Assert.AreEqual(0x80L, map.CodePointCount);
    }

    [TestMethod]
    public void RangeMap_FillGaps_RangeStartingInsideAnExistingRange_DoesNotTouchIt()
    {
        RangeMap<string> map = new();
        map.Assign(0x10, 0x30, "A");

        map.FillGaps(0x20, 0x40, "B");

        CollectionAssert.AreEqual(
            new[] { new RangeEntry<string>(0x10, 0x30, "A"), new RangeEntry<string>(0x31, 0x40, "B") },
            map.Entries.ToArray());
    }

    [TestMethod]
    public void RangeMap_Overlaps_AndSelect_WorkOnRanges()
    {
        RangeMap<string> map = new();
        map.Assign(10, 20, "short");
        map.Assign(21, 30, "SHORT");

        Assert.IsTrue(map.Overlaps(20, 25));
        Assert.IsTrue(map.Overlaps(0, 10));
        Assert.IsFalse(map.Overlaps(0, 9));
        Assert.IsFalse(map.Overlaps(31, 40));

        RangeMap<string> mapped = map.Select(v => v.ToUpperInvariant());
        // Neighbours that become equal merge.
        AssertSequence(mapped.Entries, new RangeEntry<string>(10, 30, "SHORT"));
    }

    [TestMethod]
    public void UcdReader_Read_SkipsCommentsAndReadsHeaderAndMissingLines()
    {
        const string Text = "﻿# Scripts-17.0.0.txt\r\n# Date: 2025-07-24, 13:28:55 GMT\r\n# © 2025 Unicode®, Inc.\r\n#\r\n# @missing: 0000..10FFFF; Unknown\r\n\r\n0041..005A    ; Latin # L&  [26] LATIN CAPITAL LETTER A..LATIN CAPITAL LETTER Z\r\n  # indented comment\r\n00AA          ; Latin # Lo       FEMININE ORDINAL INDICATOR\r\n";

        UcdDocument document = UcdReader.Read(Text);

        Assert.AreEqual(new UcdHeader("Scripts", "17.0.0", 2025), document.Header);
        Assert.HasCount(2, document.Records);
        Assert.AreEqual(7, document.Records[0].LineNumber);
        AssertSequence(document.Records[0].Fields, "0041..005A", "Latin");
        Assert.HasCount(1, document.Missing);
        Assert.AreEqual(new CodePointRange(0, 0x10FFFF), document.Missing[0].Range);
        AssertSequence(document.Missing[0].Values, "Unknown");
    }

    [TestMethod]
    public void UcdReader_Read_FileNameWithoutVersion_HasNoVersion()
    {
        UcdDocument document = UcdReader.Read("# emoji-data.txt\n# Date: 2025-07-25\n# © 2025 Unicode®, Inc.\n1F600 ; Emoji # E1.0 [1] (😀)\n");

        Assert.AreEqual(new UcdHeader("emoji-data", null, 2025), document.Header);
    }

    [TestMethod]
    public void UcdReader_Read_MissingLineWithoutRange_Fails()
    {
        UcdFormatException exception = Assert.ThrowsExactly<UcdFormatException>(() => UcdReader.Read("# header\n# @missing: nonsense; X\n"));

        Assert.AreEqual(2, exception.LineNumber);
    }

    [TestMethod]
    public void ParseValueMap_ScriptsExcerpt_MapsRangesAndSingleCodePoints()
    {
        const string Text = """
            # Scripts-17.0.0.txt
            # @missing: 0000..10FFFF; Unknown

            0000..0040    ; Common # Cc  [65] <control-0000>..COMMERCIAL AT
            0041..005A    ; Latin # L&  [26] LATIN CAPITAL LETTER A..LATIN CAPITAL LETTER Z
            005B..0060    ; Common
            00AA          ; Latin # Lo       FEMININE ORDINAL INDICATOR
            """;

        RangeMap<string> map = UcdParsers.ParseValueMap(Text);

        Assert.AreEqual("Common", Value(map, 0x20));
        Assert.AreEqual("Latin", Value(map, 0x41));
        Assert.AreEqual("Latin", Value(map, 0x5A));
        Assert.AreEqual("Common", Value(map, 0x5B));
        Assert.AreEqual("Unknown", Value(map, 0x61), "the @missing default covers code points that no line assigns");
        Assert.AreEqual("Latin", Value(map, 0xAA));
        Assert.AreEqual("Unknown", Value(map, 0x10FFFF));
        Assert.AreEqual(CodePointRange.CodeSpaceSize, map.CodePointCount);
        Assert.AreEqual(6, map.RangeCount);
    }

    [TestMethod]
    public void ParseValueMap_LaterMissingLinesWinOverEarlierOnesAndDataWinsOverAll()
    {
        const string Text = """
            # DerivedBidiClass-17.0.0.txt
            # @missing: 0000..10FFFF; Left_To_Right
            # @missing: 0590..05FF; Right_To_Left
            # @missing: 0600..07BF; Arabic_Letter

            05D0..05EA    ; R # Lo  [27] HEBREW LETTER ALEF..HEBREW LETTER TAV
            0627          ; AL
            """;

        RangeMap<string> map = UcdParsers.ParseValueMap(Text);

        Assert.AreEqual("Left_To_Right", Value(map, 0x41));
        Assert.AreEqual("Right_To_Left", Value(map, 0x0590));
        Assert.AreEqual("R", Value(map, 0x05D0), "data lines keep the spelling of the file");
        Assert.AreEqual("Right_To_Left", Value(map, 0x05EB));
        Assert.AreEqual("AL", Value(map, 0x0627));
        Assert.AreEqual("Arabic_Letter", Value(map, 0x0628));
        Assert.AreEqual("Left_To_Right", Value(map, 0x07C0));
    }

    [TestMethod]
    public void ParseValueMap_AdjacentRangesWithTheSameValue_AreMerged()
    {
        RangeMap<string> map = UcdParsers.ParseValueMap("0041..0044 ; X\n0045..0046 ; X\n0047 ; Y\n");

        AssertSequence(map.Entries, new RangeEntry<string>(0x41, 0x46, "X"), new RangeEntry<string>(0x47, 0x47, "Y"));
    }

    [TestMethod]
    public void ParseValueMap_LinesInAnyOrder_GiveTheSameMap()
    {
        RangeMap<string> sorted = UcdParsers.ParseValueMap("0041 ; A\n0061 ; B\n0100..0101 ; C\n");
        RangeMap<string> shuffled = UcdParsers.ParseValueMap("0100..0101 ; C\n0041 ; A\n0061 ; B\n");

        CollectionAssert.AreEqual(sorted.Entries.ToArray(), shuffled.Entries.ToArray());
    }

    [TestMethod]
    [DataRow("0041 Latin\n", 1, "expected 2 fields")]
    [DataRow("# c\n0041 ; Latin ; extra\n", 2, "expected 2 fields")]
    [DataRow("# c\n\n0041 ;\n", 3, "a field is empty")]
    [DataRow("XYZ1 ; Latin\n", 1, "is not a code point")]
    [DataRow("0041..0040 ; Latin\n", 1, "is not a code point")]
    [DataRow("110000 ; Latin\n", 1, "is not a code point")]
    [DataRow("0041..0050 ; Latin\n0050..0060 ; Greek\n", 2, "overlaps an earlier line")]
    public void ParseValueMap_MalformedLine_FailsWithTheLineNumber(string text, int line, string message)
    {
        UcdFormatException exception = Assert.ThrowsExactly<UcdFormatException>(() => UcdParsers.ParseValueMap(text));

        Assert.AreEqual(line, exception.LineNumber);
        Assert.Contains(message, exception.Message);
    }

    [TestMethod]
    public void ParseNamedProperties_PropListExcerpt_BuildsBinaryProperties()
    {
        const string Text = """
            # PropList-17.0.0.txt
            0009..000D    ; White_Space # Cc   [5] <control-0009>..<control-000D>
            0020          ; White_Space # Zs       SPACE
            200C..200D    ; Join_Control # Cf   [2] ZERO WIDTH NON-JOINER..ZERO WIDTH JOINER
            1F1E6..1F1FF  ; Regional_Indicator # So  [26] REGIONAL INDICATOR SYMBOL LETTER A..REGIONAL INDICATOR SYMBOL LETTER Z
            """;

        SortedDictionary<string, RangeMap<string>> maps = UcdParsers.ParseNamedProperties(Text);

        AssertSequence(maps.Keys, "Join_Control", "Regional_Indicator", "White_Space");
        Assert.AreEqual(UcdParsers.Yes, Value(maps["White_Space"], 0x20));
        Assert.AreEqual(UcdParsers.Yes, Value(maps["Regional_Indicator"], 0x1F1FF));
        Assert.AreEqual(6L, maps["White_Space"].CodePointCount);
        Assert.IsFalse(maps["Join_Control"].TryGetValue(0x20, out _));
    }

    [TestMethod]
    public void ParseNamedProperties_DerivedCoreProperties_ReadsEnumeratedPropertyAndMissingDefault()
    {
        const string Text = """
            # DerivedCoreProperties-17.0.0.txt
            # @missing: 0000..10FFFF; InCB; None

            00AD          ; Default_Ignorable_Code_Point # Cf       SOFT HYPHEN
            0300..034E    ; InCB; Extend # Mn  [79] COMBINING GRAVE ACCENT..COMBINING UPWARDS ARROW BELOW
            094D          ; InCB; Linker # Mn       DEVANAGARI SIGN VIRAMA
            0915..0939    ; InCB; Consonant # Lo  [37] DEVANAGARI LETTER KA..DEVANAGARI LETTER HA
            """;

        SortedDictionary<string, RangeMap<string>> maps = UcdParsers.ParseNamedProperties(Text);

        Assert.AreEqual("Extend", Value(maps["InCB"], 0x0301));
        Assert.AreEqual("Linker", Value(maps["InCB"], 0x094D));
        Assert.AreEqual("None", Value(maps["InCB"], 0x41));
        Assert.AreEqual(CodePointRange.CodeSpaceSize, maps["InCB"].CodePointCount);
        Assert.AreEqual(1L, maps["Default_Ignorable_Code_Point"].CodePointCount);
    }

    [TestMethod]
    public void ParseNamedProperties_EmptyValue_IsAnEmptyMapping()
    {
        SortedDictionary<string, RangeMap<string>> maps = UcdParsers.ParseNamedProperties("00AD ; NFKC_CF;   # Cf SOFT HYPHEN\n00AF ; NFKC_CF; 0020 0304 # Sk MACRON\n");

        Assert.AreEqual(string.Empty, Value(maps["NFKC_CF"], 0xAD));
        Assert.AreEqual("0020 0304", Value(maps["NFKC_CF"], 0xAF));
    }

    [TestMethod]
    public void ParseNamedProperties_SamePropertyOverlapping_Fails()
    {
        UcdFormatException exception = Assert.ThrowsExactly<UcdFormatException>(
            () => UcdParsers.ParseNamedProperties("0041..0050 ; Alphabetic\n0042 ; Math\n0050..0060 ; Alphabetic\n"));

        Assert.AreEqual(3, exception.LineNumber);
    }

    [TestMethod]
    public void ParseNamedProperties_MissingLineWithoutPropertyName_Fails()
    {
        UcdFormatException exception = Assert.ThrowsExactly<UcdFormatException>(
            () => UcdParsers.ParseNamedProperties("# @missing: 0000..10FFFF; None\n0041 ; Alphabetic\n"));

        Assert.AreEqual(1, exception.LineNumber);
    }

    [TestMethod]
    public void ParseNamedProperties_EmojiDataExcerpt_ReadsEveryEmojiProperty()
    {
        const string Text = """
            # emoji-data.txt
            0023          ; Emoji                # E0.0   [1] (#️)       NUMBER SIGN
            1F3FB..1F3FF  ; Emoji_Modifier       # E1.0   [5] (🏻..🏿)    light skin tone..dark skin tone
            1F3FB..1F3FF  ; Emoji_Presentation   # E1.0   [5] (🏻..🏿)    light skin tone..dark skin tone
            1F000         ; Extended_Pictographic# E0.0   [1] (🀀)       MAHJONG TILE EAST WIND
            """;

        SortedDictionary<string, RangeMap<string>> maps = UcdParsers.ParseNamedProperties(Text);

        AssertSequence(maps.Keys, "Emoji", "Emoji_Modifier", "Emoji_Presentation", "Extended_Pictographic");
        Assert.AreEqual(5L, maps["Emoji_Modifier"].CodePointCount);
    }

    [TestMethod]
    public void ParseUnicodeData_Excerpt_ReadsEveryColumnThatTheGeneratorUses()
    {
        const string Text = """
            0028;LEFT PARENTHESIS;Ps;0;ON;;;;;Y;OPENING PARENTHESIS;;;;
            0041;LATIN CAPITAL LETTER A;Lu;0;L;;;;;N;;;;0061;
            00A0;NO-BREAK SPACE;Zs;0;CS;<noBreak> 0020;;;;N;NON-BREAKING SPACE;;;;
            00C0;LATIN CAPITAL LETTER A WITH GRAVE;Lu;0;L;0041 0300;;;;N;LATIN CAPITAL LETTER A GRAVE;;;00E0;
            0300;COMBINING GRAVE ACCENT;Mn;230;NSM;;;;;N;NON-SPACING GRAVE;;;;
            3400;<CJK Ideograph Extension A, First>;Lo;0;L;;;;;N;;;;;
            4DBF;<CJK Ideograph Extension A, Last>;Lo;0;L;;;;;N;;;;;
            """;

        UnicodeDataTable table = UcdParsers.ParseUnicodeData(Text);

        Assert.HasCount(6, table.Entries);
        UnicodeDataEntry range = table.Entries[^1];
        Assert.AreEqual(new CodePointRange(0x3400, 0x4DBF), range.Range);
        Assert.AreEqual("<CJK Ideograph Extension A>", range.Name);
        Assert.AreEqual("Lu", Value(table.GeneralCategory, 0x41));
        Assert.AreEqual("Lo", Value(table.GeneralCategory, 0x4000), "inside the range pair");
        Assert.AreEqual("Cn", Value(table.GeneralCategory, 0x42), "code points that UnicodeData.txt omits are unassigned");
        Assert.AreEqual("Cn", Value(table.GeneralCategory, 0x10FFFF));
        Assert.AreEqual(CodePointRange.CodeSpaceSize, table.GeneralCategory.CodePointCount);
        Assert.AreEqual(230, ClassOf(table, 0x0300));
        Assert.AreEqual(0, ClassOf(table, 0x41));
        Assert.AreEqual("NSM", Value(table.BidiClass, 0x0300));
        Assert.IsFalse(table.BidiClass.TryGetValue(0x42, out _), "the Bidi_Class column covers the listed code points only");
        Assert.AreEqual(UcdParsers.Yes, Value(table.BidiMirrored, 0x28));
        Assert.IsFalse(table.BidiMirrored.TryGetValue(0x41, out _));
        Assert.IsNull(table.Decompositions[0xC0].Tag, "canonical decomposition");
        AssertSequence(table.Decompositions[0xC0].CodePoints, 0x41, 0x300);
        Assert.AreEqual("noBreak", table.Decompositions[0xA0].Tag);
        AssertSequence(table.Decompositions[0xA0].CodePoints, 0x20);
        Assert.AreEqual(0x61, table.SimpleLowercase[0x41]);
        Assert.AreEqual(0xE0, table.SimpleLowercase[0xC0]);
        Assert.IsEmpty(table.SimpleUppercase);
    }

    [TestMethod]
    public void ParseUnicodeData_CrLfAndBlankLines_AreAccepted()
    {
        UnicodeDataTable table = UcdParsers.ParseUnicodeData("0041;LATIN CAPITAL LETTER A;Lu;0;L;;;;;N;;;;0061;\r\n\r\n0042;LATIN CAPITAL LETTER B;Lu;0;L;;;;;N;;;;0062;\r\n");

        Assert.HasCount(2, table.Entries);
        Assert.AreEqual(1, table.GeneralCategory.Entries.Count(e => e.Value == "Lu"), "neighbours merge");
    }

    [TestMethod]
    [DataRow("0041;A;Lu;0;L;;;;;N;;;;0061\n", 1, "15 fields")]
    [DataRow("0041;A;Lu;x;L;;;;;N;;;;0061;\n", 1, "canonical combining class")]
    [DataRow("0041;A;Lu;0;L;;;;;Q;;;;0061;\n", 1, "malformed")]
    [DataRow("004;A;Lu;0;L;;;;;N;;;;0061;\n", 1, "is not a code point")]
    [DataRow("0042;B;Lu;0;L;;;;;N;;;;;\n0041;A;Lu;0;L;;;;;N;;;;;\n", 2, "must ascend")]
    [DataRow("0041;A;Lu;0;L;;;;;N;;;;;\n0041;A;Lu;0;L;;;;;N;;;;;\n", 2, "must ascend")]
    [DataRow("3400;<CJK Ideograph Extension A, First>;Lo;0;L;;;;;N;;;;;\n", 1, "no '<..., Last>' line")]
    [DataRow("3400;<CJK Ideograph Extension A, First>;Lo;0;L;;;;;N;;;;;\n0041;A;Lu;0;L;;;;;N;;;;;\n", 1, "must be followed by the matching")]
    [DataRow("3400;<CJK Ideograph Extension A, First>;Lo;0;L;;;;;N;;;;;\n4DBF;<CJK Ideograph Extension B, Last>;Lo;0;L;;;;;N;;;;;\n", 1, "must be followed by the matching")]
    [DataRow("4DBF;<CJK Ideograph Extension A, Last>;Lo;0;L;;;;;N;;;;;\n", 1, "without a '<..., First>'")]
    [DataRow("3400;<CJK Ideograph Extension A, First>;Lo;0;L;0041;;;;N;;;;;\n4DBF;<CJK Ideograph Extension A, Last>;Lo;0;L;;;;;N;;;;;\n", 1, "range entry cannot have")]
    [DataRow("00C0;A;Lu;0;L;0041 00;;;;N;;;;;\n", 1, "is not a code point")]
    public void ParseUnicodeData_MalformedLine_FailsWithTheLineNumber(string text, int line, string message)
    {
        UcdFormatException exception = Assert.ThrowsExactly<UcdFormatException>(() => UcdParsers.ParseUnicodeData(text));

        Assert.AreEqual(line, exception.LineNumber);
        Assert.Contains(message, exception.Message);
    }

    [TestMethod]
    public void ParseBidiMirroring_Excerpt_MapsCodePointsToTheirMirror()
    {
        SortedDictionary<int, int> glyphs = UcdParsers.ParseBidiMirroring(UcdReader.Read("# BidiMirroring-17.0.0.txt\n# @missing: 0000..10FFFF; <none>\n0028; 0029 # LEFT PARENTHESIS\n0029; 0028 # RIGHT PARENTHESIS\n# 2140; 2211 # BEST FIT\n"));

        AssertSequence(glyphs.Keys, 0x28, 0x29);
        Assert.AreEqual(0x29, glyphs[0x28]);
        Assert.AreEqual(0x28, glyphs[0x29]);
    }

    [TestMethod]
    public void ParseBidiMirroring_DuplicateAndMalformedLines_Fail()
    {
        Assert.ThrowsExactly<UcdFormatException>(() => UcdParsers.ParseBidiMirroring(UcdReader.Read("0028; 0029\n0028; 0029\n")));
        Assert.ThrowsExactly<UcdFormatException>(() => UcdParsers.ParseBidiMirroring(UcdReader.Read("0028\n")));
        Assert.ThrowsExactly<UcdFormatException>(() => UcdParsers.ParseBidiMirroring(UcdReader.Read("0028; 29\n")));
    }

    [TestMethod]
    public void ParseBidiBrackets_Excerpt_ReadsPairAndType()
    {
        SortedDictionary<int, BidiBracket> brackets = UcdParsers.ParseBidiBrackets(UcdReader.Read("0028; 0029; o # LEFT PARENTHESIS\n0029; 0028; c # RIGHT PARENTHESIS\n"));

        Assert.AreEqual(new BidiBracket(0x29, 'o'), brackets[0x28]);
        Assert.AreEqual(new BidiBracket(0x28, 'c'), brackets[0x29]);
    }

    [TestMethod]
    [DataRow("0028; 0029; x\n")]
    [DataRow("0028; 0029\n")]
    [DataRow("0028; 0029; o\n0028; 0029; o\n")]
    public void ParseBidiBrackets_MalformedLine_Fails(string text)
    {
        Assert.ThrowsExactly<UcdFormatException>(() => UcdParsers.ParseBidiBrackets(UcdReader.Read(text)));
    }

    [TestMethod]
    public void ParseSpecialCasing_Excerpt_ReadsUnconditionalAndConditionalEntries()
    {
        const string Text = """
            # SpecialCasing-17.0.0.txt
            00DF; 00DF; 0053 0073; 0053 0053; # LATIN SMALL LETTER SHARP S
            0307; 0307; ; ; lt After_Soft_Dotted; # COMBINING DOT ABOVE
            03A3; 03C2; 03A3; 03A3; Final_Sigma; # GREEK CAPITAL LETTER SIGMA
            """;

        List<SpecialCasingEntry> entries = UcdParsers.ParseSpecialCasing(UcdReader.Read(Text));

        Assert.HasCount(3, entries);
        Assert.AreEqual(0xDF, entries[0].CodePoint);
        AssertSequence(entries[0].Title, 0x53, 0x73);
        AssertSequence(entries[0].Upper, 0x53, 0x53);
        Assert.IsNull(entries[0].Condition);
        Assert.IsEmpty(entries[1].Title, "an empty field is the empty mapping");
        Assert.AreEqual("lt After_Soft_Dotted", entries[1].Condition);
        Assert.AreEqual("Final_Sigma", entries[2].Condition);
    }

    [TestMethod]
    public void ParseSpecialCasing_WrongFieldCount_Fails()
    {
        UcdFormatException exception = Assert.ThrowsExactly<UcdFormatException>(() => UcdParsers.ParseSpecialCasing(UcdReader.Read("00DF; 00DF; 0053 0073;\n")));

        Assert.AreEqual(1, exception.LineNumber);
    }

    [TestMethod]
    public void ParseCaseFolding_Excerpt_ReadsStatusAndMapping()
    {
        const string Text = """
            # CaseFolding-17.0.0.txt
            0041; C; 0061; # LATIN CAPITAL LETTER A
            00DF; F; 0073 0073; # LATIN SMALL LETTER SHARP S
            0130; T; 0069; # LATIN CAPITAL LETTER I WITH DOT ABOVE
            1E9E; S; 00DF; # LATIN CAPITAL LETTER SHARP S
            """;

        List<CaseFoldingEntry> entries = UcdParsers.ParseCaseFolding(UcdReader.Read(Text));

        Assert.HasCount(4, entries);
        Assert.AreEqual(0x41, entries[0].CodePoint);
        Assert.AreEqual('C', entries[0].Status);
        AssertSequence(entries[0].Mapping, 0x61);
        Assert.AreEqual('F', entries[1].Status);
        AssertSequence(entries[1].Mapping, 0x73, 0x73);
        Assert.AreEqual('T', entries[2].Status);
        Assert.AreEqual('S', entries[3].Status);
    }

    [TestMethod]
    [DataRow("0041; X; 0061;\n")]
    [DataRow("0041; C;\n")]
    [DataRow("0041; C; ;\n")]
    [DataRow("0041; CF; 0061;\n")]
    public void ParseCaseFolding_MalformedLine_Fails(string text)
    {
        UcdFormatException exception = Assert.ThrowsExactly<UcdFormatException>(() => UcdParsers.ParseCaseFolding(UcdReader.Read(text)));

        Assert.AreEqual(1, exception.LineNumber);
    }

    [TestMethod]
    public void ParseEmojiSequences_ZwjExcerpt_ReadsSequencesTypeAndDescription()
    {
        const string Text = """
            # emoji-zwj-sequences.txt
            1F468 200D 1F466                            ; RGI_Emoji_ZWJ_Sequence  ; family: man, boy                                               # E4.0   [1] (👨‍👦)
            1F441 FE0F 200D 1F5E8 FE0F                  ; RGI_Emoji_ZWJ_Sequence  ; eye in speech bubble                                           # E2.0   [1] (👁️‍🗨️)
            """;

        List<EmojiSequence> sequences = UcdParsers.ParseEmojiSequences(UcdReader.Read(Text));

        Assert.HasCount(2, sequences);
        AssertSequence(sequences[0].CodePoints, 0x1F468, 0x200D, 0x1F466);
        Assert.AreEqual("RGI_Emoji_ZWJ_Sequence", sequences[0].Type);
        Assert.AreEqual("family: man, boy", sequences[0].Description);
        Assert.HasCount(5, sequences[1].CodePoints);
    }

    [TestMethod]
    public void ParseEmojiSequences_RangeInTheFirstField_YieldsOneSequencePerCodePoint()
    {
        List<EmojiSequence> sequences = UcdParsers.ParseEmojiSequences(UcdReader.Read("1F3FB..1F3FD ; Basic_Emoji ; light to medium skin tone # E1.0\n"));

        Assert.HasCount(3, sequences);
        Assert.AreEqual(0x1F3FC, sequences[1].CodePoints[0]);
    }

    [TestMethod]
    [DataRow("1F468 200D ; \n")]
    [DataRow("1F468 20 ; RGI_Emoji_ZWJ_Sequence ; x\n")]
    [DataRow("1F468\n")]
    public void ParseEmojiSequences_MalformedLine_Fails(string text)
    {
        Assert.ThrowsExactly<UcdFormatException>(() => UcdParsers.ParseEmojiSequences(UcdReader.Read(text)));
    }

    [TestMethod]
    public void ParsePropertyValueAliases_Excerpt_ResolvesAnyNameToTheLongName()
    {
        const string Text = """
            # PropertyValueAliases-17.0.0.txt
            bc ; AL                               ; Arabic_Letter
            bc ; L                                ; Left_To_Right
            sc ; Latn                             ; Latin
            sc ; Copt                             ; Coptic                           ; Qaac
            blk; No_Block                         ; NB
            ccc;   0; NR                         ; Not_Reordered
            """;

        PropertyValueAliases aliases = UcdParsers.ParsePropertyValueAliases(UcdReader.Read(Text));

        Assert.AreEqual(6, aliases.Count);
        Assert.IsTrue(aliases.TryGetLongName("bc", "AL", out string? name));
        Assert.AreEqual("Arabic_Letter", name);
        Assert.IsTrue(aliases.TryGetLongName("bc", "arabic letter", out name), "loose matching ignores case, spaces and underscores");
        Assert.AreEqual("Arabic_Letter", name);
        Assert.IsTrue(aliases.TryGetLongName("sc", "Qaac", out name));
        Assert.AreEqual("Coptic", name);
        Assert.IsTrue(aliases.TryGetLongName("sc", "Latin", out name));
        Assert.AreEqual("Latin", name);
        Assert.IsFalse(aliases.TryGetLongName("sc", "Klingon", out _));
        Assert.IsFalse(aliases.TryGetLongName("lb", "AL", out _), "another property has no AL");
        Assert.IsNotNull(aliases.Find("sc", "copt"));
    }

    [TestMethod]
    public void ParsePropertyValueAliases_TooFewFields_Fails()
    {
        Assert.ThrowsExactly<UcdFormatException>(() => UcdParsers.ParsePropertyValueAliases(UcdReader.Read("sc ; Latn\n")));
    }

    private static void AssertSequence<T>(IEnumerable<T> actual, params T[] expected)
    {
        CollectionAssert.AreEqual(expected, actual.ToArray());
    }
    private static string Value(RangeMap<string> map, int codePoint)
    {
        Assert.IsTrue(map.TryGetValue(codePoint, out string? value), $"U+{codePoint:X4} has no value");
        return value;
    }

    private static int ClassOf(UnicodeDataTable table, int codePoint)
    {
        Assert.IsTrue(table.CombiningClass.TryGetValue(codePoint, out int value));
        return value;
    }
}
