// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Text.Fonts.OpenType;
using PowerSharp.Text.Fonts.OpenType.Tables;

namespace PowerSharp.Text.Tests.Fonts.OpenType;

/// <summary>The <c>name</c> table and Mac OS Roman (T12.01.02, FR-LYT-008, FR-LYT-024, chapter 12 section 6.1.3).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class NameTableTests
{
    private readonly record struct Spec(int Platform, int Encoding, int Language, int NameId, byte[] Data);

    private static byte[] Utf16(string text)
    {
        return Encoding.BigEndianUnicode.GetBytes(text);
    }

    private static Spec Win(int language, int nameId, string text, int encoding = 1)
    {
        return new Spec(3, encoding, language, nameId, Utf16(text));
    }

    private static Spec Uni(int nameId, string text, int encoding = 3)
    {
        return new Spec(0, encoding, 0, nameId, Utf16(text));
    }

    private static Spec Mac(int language, int nameId, params byte[] data)
    {
        return new Spec(1, 0, language, nameId, data);
    }

    private static byte[] Name(int format, Spec[] records, string[]? languageTags = null, int storageOffsetDelta = 0, int countOverride = -1)
    {
        int tagBytes = format == 1 ? 2 + (4 * (languageTags?.Length ?? 0)) : 0;
        int storageOffset = 6 + (12 * records.Length) + tagBytes;
        FontTableWriter header = new FontTableWriter().U16(format).U16(countOverride >= 0 ? countOverride : records.Length).U16(storageOffset + storageOffsetDelta);
        var storage = new FontTableWriter();
        foreach (Spec record in records)
        {
            header.U16(record.Platform).U16(record.Encoding).U16(record.Language).U16(record.NameId).U16(record.Data.Length).U16(storage.Length);
            storage.Bytes(record.Data);
        }

        if (format == 1)
        {
            header.U16(languageTags?.Length ?? 0);
            foreach (string tag in languageTags ?? [])
            {
                byte[] bytes = Utf16(tag);
                header.U16(bytes.Length).U16(storage.Length);
                storage.Bytes(bytes);
            }
        }

        return header.Bytes(storage.ToArray()).ToArray();
    }

    private static NameTable Parse(byte[] bytes, out CollectingDiagnosticsSink sink)
    {
        (TableDiagnostics diagnostics, sink) = TableBytes.Context("name");
        return NameTable.Parse(bytes, diagnostics)!;
    }

    [TestMethod]
    [Requirement("FR-LYT-008")]
    public void Parse_DecodesPlatform3Platform0AndMacRoman()
    {
        byte[] bytes = Name(0,
        [
            Win(0x0409, NameIds.FamilyName, "Sample Sans"),
            Uni(NameIds.SubfamilyName, "Bold Italic"),
            Mac(0, NameIds.FullName, (byte)'S', (byte)'a', 0x8E, 0xDB),
            Win(0x0409, NameIds.PostScriptName, "SampleSans-BoldItalic", encoding: 10),
            Win(0x0409, 7, "Symbol encoded", encoding: 0),
        ]);

        NameTable table = Parse(bytes, out CollectingDiagnosticsSink sink);

        Assert.AreEqual(0, table.Format);
        Assert.HasCount(5, table.Records);
        Assert.AreEqual("Sample Sans", table.FamilyName);
        Assert.AreEqual("Bold Italic", table.SubfamilyName);
        Assert.AreEqual("Saé€", table.FullName, "Mac OS Roman 0x8E is e acute, 0xDB the euro sign.");
        Assert.AreEqual("SampleSans-BoldItalic", table.PostScriptName);
        Assert.IsTrue(table.TryGetName(7, out string? other));
        Assert.AreEqual("Symbol encoded", other);
        Assert.IsFalse(table.TryGetName(99, out string? missing));
        Assert.IsNull(missing);
        Assert.AreEqual(0, TableBytes.Faults(sink));
        Assert.AreEqual((ushort)3, table.Records[0].PlatformId);
        Assert.AreEqual((ushort)1, table.Records[0].EncodingId);
        Assert.AreEqual((ushort)0x0409, table.Records[0].LanguageId);
        Assert.AreEqual((ushort)NameIds.FamilyName, table.Records[0].NameId);
    }

    [TestMethod]
    [Requirement("FR-LYT-008")]
    public void Parse_ExposesEveryNameIdOfTheRequirement()
    {
        byte[] bytes = Name(0,
        [
            Win(0x0409, 1, "Family"),
            Win(0x0409, 2, "Subfamily"),
            Win(0x0409, 4, "Full"),
            Win(0x0409, 6, "PostScript"),
            Win(0x0409, 16, "Typographic family"),
            Win(0x0409, 17, "Typographic subfamily"),
            Win(0x0409, 21, "WWS family"),
            Win(0x0409, 22, "WWS subfamily"),
            Win(0x0409, 25, "VarPrefix"),
        ]);

        NameTable table = Parse(bytes, out _);

        Assert.AreEqual("Family", table.FamilyName);
        Assert.AreEqual("Subfamily", table.SubfamilyName);
        Assert.AreEqual("Full", table.FullName);
        Assert.AreEqual("PostScript", table.PostScriptName);
        Assert.AreEqual("Typographic family", table.TypographicFamilyName);
        Assert.AreEqual("Typographic subfamily", table.TypographicSubfamilyName);
        Assert.AreEqual("WWS family", table.WwsFamilyName);
        Assert.AreEqual("WWS subfamily", table.WwsSubfamilyName);
        Assert.AreEqual("VarPrefix", table.VariationsPostScriptNamePrefix);
    }

    [TestMethod]
    [Requirement("FR-LYT-008")]
    public void Parse_DecodesSeveralLanguagesAndSupplementaryCharacters()
    {
        byte[] bytes = Name(0,
        [
            Win(0x0409, 1, "Sample"),
            Win(0x0411, 1, "サンプル"),
            Win(0x0401, 1, "عينة"),
            Win(0x0409, 4, "Emoji \U0001F600 \U00020000"),
        ]);

        NameTable table = Parse(bytes, out CollectingDiagnosticsSink sink);

        Assert.IsTrue(table.TryGetName(1, 3, 0x0411, out string? japanese));
        Assert.AreEqual("サンプル", japanese);
        Assert.IsTrue(table.TryGetName(1, 3, 0x0401, out string? arabic));
        Assert.AreEqual("عينة", arabic);
        Assert.IsFalse(table.TryGetName(1, 3, 0x0407, out _));
        Assert.AreEqual("Emoji \U0001F600 \U00020000", table.FullName);
        Assert.HasCount(3, table.GetRecords(1));
        Assert.HasCount(0, table.GetRecords(77));
        Assert.AreEqual(0, TableBytes.Faults(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-008")]
    public void TryGetName_PrefersWindowsEnglishUs_ThenOtherEnglish_ThenAnyWindows_ThenUnicode_ThenMacEnglish_ThenOtherMac()
    {
        Spec[] all =
        [
            Mac(3, 1, (byte)'M', (byte)'3'),
            Mac(0, 1, (byte)'M', (byte)'0'),
            Uni(1, "Unicode"),
            Win(0x0407, 1, "German"),
            Win(0x0401, 1, "Arabic"),
            Win(0x0809, 1, "British"),
            Win(0x0409, 1, "American"),
        ];
        string[] expected = ["American", "British", "Arabic", "Unicode", "M0", "M3"];

        for (int i = 0; i < expected.Length; i++)
        {
            // Remove the winners of the earlier steps one by one.
            Spec[] remaining = i switch
            {
                0 => all,
                1 => [.. all.Where(static s => s.Language != 0x0409)],
                2 => [.. all.Where(static s => s.Language is not (0x0409 or 0x0809))],
                3 => [.. all.Where(static s => s.Platform != 3)],
                4 => [.. all.Where(static s => s.Platform == 1)],
                _ => [.. all.Where(static s => s.Platform == 1 && s.Language != 0)],
            };
            NameTable table = Parse(Name(0, remaining), out _);

            Assert.AreEqual(expected[i], table.FamilyName, "Step " + i);
        }
    }

    [TestMethod]
    [Requirement("FR-LYT-008")]
    public void TryGetName_AmongOtherWindowsLanguages_TakesTheLowerLanguageIdThenTheLowerEncoding()
    {
        byte[] bytes = Name(0,
        [
            Win(0x0411, 1, "Japanese"),
            Win(0x0407, 1, "German"),
            Win(0x0407, 1, "German ten", encoding: 10),
            Win(0x0407, 1, "German symbol", encoding: 0),
        ]);

        NameTable table = Parse(bytes, out _);

        Assert.AreEqual("German symbol", table.FamilyName);
        Assert.IsTrue(table.TryGetName(1, 3, 0x0407, out string? german));
        Assert.AreEqual("German symbol", german);
    }

    [TestMethod]
    [Requirement("FR-LYT-008")]
    public void TryGetName_EqualRecords_KeepTheFirst()
    {
        byte[] bytes = Name(0, [Win(0x0409, 1, "First"), Win(0x0409, 1, "Second")]);

        Assert.AreEqual("First", Parse(bytes, out _).FamilyName);
    }

    [TestMethod]
    [Requirement("FR-LYT-008")]
    public void Parse_Version1_ExposesLanguageTags()
    {
        byte[] bytes = Name(1,
        [
            Win(0x8000, 1, "Tagged one"),
            Win(0x8001, 1, "Tagged two"),
            Win(0x8002, 1, "No such tag"),
            Win(0x0409, 2, "Regular"),
        ],
        ["en-GB", "sr-Latn-RS"]);

        NameTable table = Parse(bytes, out CollectingDiagnosticsSink sink);

        Assert.AreEqual(1, table.Format);
        Assert.AreEqual("en-GB", table.Records[0].LanguageTag);
        Assert.AreEqual("sr-Latn-RS", table.Records[1].LanguageTag);
        Assert.IsNull(table.Records[2].LanguageTag);
        Assert.IsNull(table.Records[3].LanguageTag);
        Assert.AreEqual("Tagged one", table.Records[0].Value);
        Assert.AreEqual(0, TableBytes.Faults(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-008")]
    public void Parse_Version1WithoutLanguageTags_IsValid()
    {
        byte[] bytes = Name(1, [Win(0x0409, 1, "Plain")], []);

        NameTable table = Parse(bytes, out CollectingDiagnosticsSink sink);

        Assert.AreEqual("Plain", table.FamilyName);
        Assert.AreEqual(0, TableBytes.Faults(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-024")]
    public void Parse_Version1_CutOffLanguageTags_AreIgnored()
    {
        byte[] full = Name(1, [Win(0x8000, 1, "Tagged")], ["en"]);
        byte[] cut = full[..(6 + 12 + 2)];
        cut[4] = 0;
        cut[5] = 20;

        NameTable table = Parse(cut, out CollectingDiagnosticsSink sink);

        Assert.IsNull(table.Records.Count > 0 ? table.Records[0].LanguageTag : null);
        Assert.IsGreaterThanOrEqualTo(1, TableBytes.Faults(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-024")]
    public void Parse_SkipsRecordsThatCannotBeDecoded_WithOnePS1202()
    {
        byte[] bytes = Name(0,
        [
            new Spec(3, 2, 0x0411, 1, [0x83, 0x54]),
            new Spec(3, 3, 0x0804, 1, [0xD1, 0xE5]),
            new Spec(1, 1, 11, 1, [0x83, 0x54]),
            new Spec(2, 0, 0, 1, [65]),
            new Spec(4, 0, 0, 1, [65]),
            Win(0x0409, 1, "Kept"),
        ]);

        NameTable table = Parse(bytes, out CollectingDiagnosticsSink sink);

        Assert.HasCount(1, table.Records);
        Assert.AreEqual("Kept", table.FamilyName);
        Assert.AreEqual(1, TableBytes.Faults(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-024")]
    public void Parse_RecordOutsideTheStorage_IsSkippedWithPS1202()
    {
        byte[] bytes = Name(0, [Win(0x0409, 1, "Kept"), Win(0x0409, 2, "Lost")]);
        byte[] cut = bytes[..^4];

        NameTable table = Parse(cut, out CollectingDiagnosticsSink sink);

        Assert.HasCount(1, table.Records);
        Assert.AreEqual("Kept", table.FamilyName);
        Assert.IsNull(table.SubfamilyName);
        Assert.AreEqual(1, TableBytes.Faults(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-024")]
    public void Parse_OddUtf16Length_DropsTheLastByteWithPS1202()
    {
        byte[] bytes = Name(0, [new Spec(3, 1, 0x0409, 1, [0x00, 0x41, 0x00, 0x42, 0x00])]);

        NameTable table = Parse(bytes, out CollectingDiagnosticsSink sink);

        Assert.AreEqual("AB", table.FamilyName);
        Assert.AreEqual(1, TableBytes.Faults(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-008")]
    public void Parse_LoneSurrogate_BecomesTheReplacementCharacter()
    {
        byte[] bytes = Name(0, [new Spec(3, 1, 0x0409, 1, [0x00, 0x41, 0xD8, 0x00, 0x00, 0x42])]);

        NameTable table = Parse(bytes, out _);

        Assert.AreEqual("A�B", table.FamilyName);
    }

    [TestMethod]
    [Requirement("FR-LYT-008")]
    public void Parse_TrailingNulCharacters_AreRemoved()
    {
        byte[] bytes = Name(0, [Win(0x0409, 1, "Padded\0\0"), Mac(0, 2, (byte)'M', 0, 0)]);

        NameTable table = Parse(bytes, out _);

        Assert.AreEqual("Padded", table.FamilyName);
        Assert.AreEqual("M", table.SubfamilyName);
    }

    [TestMethod]
    [Requirement("FR-LYT-024")]
    public void Parse_RecordCountThatDoesNotFit_KeepsTheRecordsThatFit()
    {
        byte[] bytes = Name(0, [Win(0x0409, 1, "One"), Win(0x0409, 2, "Two")], countOverride: 2000);

        NameTable table = Parse(bytes, out CollectingDiagnosticsSink sink);

        Assert.IsGreaterThanOrEqualTo(1, table.Records.Count);
        Assert.IsGreaterThanOrEqualTo(1, TableBytes.Faults(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-024")]
    public void Parse_StorageOutsideTheTable_OrCutHeader_IsIgnored()
    {
        (TableDiagnostics diagnostics, CollectingDiagnosticsSink sink) = TableBytes.Context("name");
        byte[] outside = Name(0, [Win(0x0409, 1, "One")], storageOffsetDelta: 500);

        Assert.IsNull(NameTable.Parse(outside, diagnostics));
        Assert.IsNull(NameTable.Parse(new byte[5], diagnostics));

        Assert.AreEqual(2, TableBytes.Faults(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-024")]
    public void Parse_FormatAbove1_IsReadAsFormat0WithPS1202()
    {
        byte[] bytes = Name(0, [Win(0x0409, 1, "Future")]);
        bytes[1] = 2;

        NameTable table = Parse(bytes, out CollectingDiagnosticsSink sink);

        Assert.AreEqual("Future", table.FamilyName);
        Assert.AreEqual(1, TableBytes.Faults(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-008")]
    public void Parse_EmptyTable_HasNoNames()
    {
        NameTable table = Parse(Name(0, []), out CollectingDiagnosticsSink sink);

        Assert.HasCount(0, table.Records);
        Assert.IsNull(table.FamilyName);
        Assert.AreEqual(0, TableBytes.Faults(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-008")]
    public void Load_ReadsTheNameTableOfAFace()
    {
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();
        byte[] font = SfntTestFonts.Font(SfntTestFonts.TrueType, [("name", Name(0, [Win(0x0409, 1, "Loaded")]))]);
        var directory = SfntDirectory.Open(TableSource.FromMemory(font, reporter, "n.ttf"), 0, reporter);

        Assert.AreEqual("Loaded", NameTable.Load(directory, reporter)!.FamilyName);
        Assert.AreEqual(0, sink.Diagnostics.Count);
    }

    [TestMethod]
    [Requirement("FR-LYT-024")]
    public void Parse_AnyTruncationOrByteFlip_NeverThrows()
    {
        byte[] valid = Name(1,
        [
            Win(0x0409, 1, "Robust"),
            Win(0x8000, 2, "Tagged"),
            Mac(0, 4, (byte)'R', 0x8E),
            Uni(6, "Robust-Regular"),
        ],
        ["en"]);
        var random = new Random(12345);

        for (int length = 0; length <= valid.Length; length++)
        {
            (TableDiagnostics diagnostics, _) = TableBytes.Context("name");
            var table = NameTable.Parse(valid.AsSpan(0, length), diagnostics);
            _ = table?.FamilyName;
        }

        for (int round = 0; round < 2000; round++)
        {
            byte[] mutated = (byte[])valid.Clone();
            for (int flips = random.Next(1, 4); flips > 0; flips--)
            {
                mutated[random.Next(mutated.Length)] = (byte)random.Next(256);
            }

            (TableDiagnostics diagnostics, _) = TableBytes.Context("name");
            var table = NameTable.Parse(mutated, diagnostics);
            _ = table?.PostScriptName;
            _ = table?.GetRecords(1);
        }
    }

    // ---- Mac OS Roman ----

    [TestMethod]
    [Requirement("FR-LYT-008")]
    public void MacRoman_AsciiHalf_IsIdentity()
    {
        for (int b = 0; b < 0x80; b++)
        {
            Assert.AreEqual((char)b, MacRomanEncoding.ToChar((byte)b));
        }
    }

    [TestMethod]
    [Requirement("FR-LYT-008")]
    public void MacRoman_HighHalf_MatchesTheWindowsCodePage10000_ExceptTheEuroSignAndTheOmega()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var reference = Encoding.GetEncoding(10000, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
        var seen = new HashSet<char>();

        for (int b = 0x80; b <= 0xFF; b++)
        {
            char expected = b switch { 0xDB => '\u20AC', 0xBD => '\u03A9', _ => reference.GetString([(byte)b])[0] };

            Assert.AreEqual(expected, MacRomanEncoding.ToChar((byte)b), "Byte 0x" + b.ToString("X2", System.Globalization.CultureInfo.InvariantCulture));
            Assert.IsTrue(seen.Add(MacRomanEncoding.ToChar((byte)b)), "The mapping is one to one.");
        }
    }

    [TestMethod]
    [Requirement("FR-LYT-008")]
    public void MacRoman_Reverse_FindsEveryCharacterAndNothingElse()
    {
        for (int b = 0; b <= 0xFF; b++)
        {
            Assert.IsTrue(MacRomanEncoding.TryGetByte(MacRomanEncoding.ToChar((byte)b), out byte back));
            Assert.AreEqual((byte)b, back);
        }

        Assert.IsFalse(MacRomanEncoding.TryGetByte(0x0080, out _));
        Assert.IsFalse(MacRomanEncoding.TryGetByte(0x00A4, out _), "The currency sign was replaced by the euro sign at 0xDB.");
        Assert.IsFalse(MacRomanEncoding.TryGetByte(0x0100, out _));
        Assert.IsFalse(MacRomanEncoding.TryGetByte(0x1F600, out _));
        Assert.IsFalse(MacRomanEncoding.TryGetByte(-1, out _));
    }

    [TestMethod]
    [Requirement("FR-LYT-008")]
    public void MacRoman_GetString_DecodesWholeStrings()
    {
        Assert.AreEqual("Café — ", MacRomanEncoding.GetString([(byte)'C', (byte)'a', (byte)'f', 0x8E, 0x20, 0xD1, 0x20, 0xF0]));
        Assert.AreEqual(string.Empty, MacRomanEncoding.GetString([]));
    }
}
