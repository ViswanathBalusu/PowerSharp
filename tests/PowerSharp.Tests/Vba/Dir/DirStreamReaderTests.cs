// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Text;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using PowerSharp.Vba;
using PowerSharp.Vba.Compression;
using PowerSharp.Vba.Dir;
using static PowerSharp.Tests.Vba.Compression.VbaChunkBuilder;

namespace PowerSharp.Tests.Vba.Dir;

/// <summary>
/// Tests of <see cref="DirStreamReader"/> (T33.01.02, FR-VBA-020, FR-VBA-021, FR-VBA-025, FR-VBA-026, SR-VBA-002). The streams are
/// laid out here byte by byte from the record grammar of [MS-OVBA] 2.3.4.2: a 16-bit id, a 32-bit size and the data.
/// </summary>
[TestClass]
public sealed class DirStreamReaderTests
{
    private const ushort ReferenceNameId = 0x0016;

    private static readonly string[] s_expectedConstants = ["Mode|\"a : b\"", "Debug|1", "Last|-1"];

    // ---- Every record of the project information (FR-VBA-020) ----

    [TestMethod]
    [Requirement("FR-VBA-020")]
    public void ReadProjectInformation_ParsesEveryRecordAndStopsAtTheReferences()
    {
        byte[] stream = Cat(FullInformation(), Rec(ReferenceNameId, Ascii("stdole")));
        (OperationScope scope, RecordingDiagnosticsSink sink) = NewScope();
        using (scope)
        {
            using var reader = new DirStreamReader(stream, scope);

            DirProjectInformation info = reader.ReadProjectInformation();

            Assert.AreEqual(3u, info.SysKind);
            Assert.AreEqual(2u, info.CompatVersion);
            Assert.AreEqual(0x409u, info.Lcid);
            Assert.AreEqual(0x409u, info.LcidInvoke);
            Assert.AreEqual(1252, info.CodePage);
            Assert.IsFalse(info.CodePageFellBack);
            Assert.AreEqual(1252, info.EffectiveCodePage);
            Assert.AreEqual("VBAProject", info.Name);
            Assert.AreEqual("Slide tools", info.DocString);
            Assert.AreEqual("Slide tools", info.DocStringUnicode);
            Assert.AreEqual("Slide tools", info.Description);
            Assert.AreEqual("C:\\help\\tools.chm", info.HelpFile1);
            Assert.AreEqual("C:\\help\\tools.chm", info.HelpFile2);
            Assert.AreEqual(0x11, info.HelpContext);
            Assert.AreEqual(0u, info.LibFlags);
            Assert.AreEqual(1_234_567u, info.Version!.Major);
            Assert.AreEqual((ushort)8, info.Version.Minor);
            Assert.AreEqual("Win64 = 1 : Mac = 0", info.Constants);
            Assert.AreEqual("Win64 = 1 : Mac = 0", info.ConstantsUnicode);
            Assert.HasCount(2, info.ConstantList);
            Assert.AreEqual("Win64", info.ConstantList[0].Name);
            Assert.AreEqual("1", info.ConstantList[0].Value);
            Assert.AreEqual("Mac", info.ConstantList[1].Name);
            Assert.AreEqual("0", info.ConstantList[1].Value);
            Assert.IsEmpty(info.UnknownRecords);

            // The cursor stands in front of REFERENCENAME for the reader of T33.01.03.
            Assert.AreEqual(FullInformation().Length, reader.Position);
            Assert.IsTrue(reader.TryPeekId(out ushort next));
            Assert.AreEqual(ReferenceNameId, next);
            Assert.AreEqual(1252, reader.Encoding.CodePage);
            sink.AssertNone();
        }
    }

    [TestMethod]
    [Requirement("FR-VBA-020")]
    public void ReadProjectInformation_AcceptsTheRecordsInAnyOrderAndDecodesWithACodePageThatComesLast()
    {
        // PROJECTNAME is written before PROJECTCODEPAGE; the name still reads with the 1251 page. 0xCF 0xF0 0xEE is "Про" in 1251.
        byte[] stream = Cat(Rec(0x0004, B(0xCF, 0xF0, 0xEE)), Rec(0x0003, U16(1251)));
        (OperationScope scope, _) = NewScope();
        using (scope)
        {
            using var reader = new DirStreamReader(stream, scope);

            DirProjectInformation info = reader.ReadProjectInformation();

            Assert.AreEqual("\u041F\u0440\u043E", info.Name);
            Assert.AreEqual(1251, info.CodePage);
        }
    }

    [TestMethod]
    [Requirement("FR-VBA-020")]
    public void ReadProjectInformation_ReadsTheVersionRecordWhoseSizeFieldDoesNotCoverMinor()
    {
        // PROJECTVERSION: id 0x0009, the fixed size 4, VersionMajor (4 bytes) and VersionMinor (2 bytes), then the next record.
        byte[] stream = Cat(Rec(0x0003, U16(1252)), Version(0xFFFF_FFFE, 0xABCD), Rec(0x0004, Ascii("P")));
        (OperationScope scope, _) = NewScope();
        using (scope)
        {
            using var reader = new DirStreamReader(stream, scope);

            DirProjectInformation info = reader.ReadProjectInformation();

            Assert.AreEqual(0xFFFF_FFFEu, info.Version!.Major);
            Assert.AreEqual((ushort)0xABCD, info.Version.Minor);
            Assert.AreEqual("P", info.Name, "The record after the version is read from the right place.");
            Assert.IsTrue(reader.AtEnd);
        }
    }

    [TestMethod]
    [Requirement("FR-VBA-020")]
    public void ReadProjectInformation_ReadsTheNegativeHelpContextAndNonAsciiUnicodeText()
    {
        byte[] stream = Cat(
            Rec(0x0003, U16(1252)),
            Rec(0x0007, U32(0xFFFF_FFFF)),
            Rec(0x0040, Utf16("Dokumentation \u00E4\u20AC\u4E2D")));
        (OperationScope scope, _) = NewScope();
        using (scope)
        {
            using var reader = new DirStreamReader(stream, scope);

            DirProjectInformation info = reader.ReadProjectInformation();

            Assert.AreEqual(-1, info.HelpContext);
            Assert.IsNull(info.DocString);
            Assert.AreEqual("Dokumentation \u00E4\u20AC\u4E2D", info.DocStringUnicode);
            Assert.AreEqual("Dokumentation \u00E4\u20AC\u4E2D", info.Description, "Without the MBCS record the Unicode text is the description.");
        }
    }

    // ---- The two PROJECTCOMPATVERSION variants and omitted records (FR-VBA-026) ----

    [TestMethod]
    [Requirement("FR-VBA-026")]
    public void ReadProjectInformation_ToleratesAStreamWithoutPROJECTCOMPATVERSION()
    {
        byte[] stream = Cat(Rec(0x0001, U32(1)), Rec(0x0002, U32(0x409)), Rec(0x0014, U32(0x409)), Rec(0x0003, U16(1252)), Rec(0x0004, Ascii("Old")));
        (OperationScope scope, RecordingDiagnosticsSink sink) = NewScope();
        using (scope)
        {
            using var reader = new DirStreamReader(stream, scope);

            DirProjectInformation info = reader.ReadProjectInformation();

            Assert.IsNull(info.CompatVersion);
            Assert.AreEqual(1u, info.SysKind);
            Assert.AreEqual("Old", info.Name);
            sink.AssertNone();
        }
    }

    [TestMethod]
    [Requirement("FR-VBA-026")]
    public void ReadProjectInformation_ToleratesOmittedOptionalRecords()
    {
        // Only the code page and the name: no docstring, help file, constants, Unicode companions or version.
        byte[] stream = Cat(Rec(0x0003, U16(1252)), Rec(0x0004, Ascii("Bare")));
        (OperationScope scope, RecordingDiagnosticsSink sink) = NewScope();
        using (scope)
        {
            using var reader = new DirStreamReader(stream, scope);

            DirProjectInformation info = reader.ReadProjectInformation();

            Assert.AreEqual("Bare", info.Name);
            Assert.IsNull(info.SysKind);
            Assert.IsNull(info.Lcid);
            Assert.IsNull(info.DocString);
            Assert.IsNull(info.DocStringUnicode);
            Assert.IsNull(info.Description);
            Assert.IsNull(info.HelpFile1);
            Assert.IsNull(info.HelpFile2);
            Assert.IsNull(info.HelpContext);
            Assert.IsNull(info.LibFlags);
            Assert.IsNull(info.Version);
            Assert.IsNull(info.Constants);
            Assert.IsNull(info.ConstantsText);
            Assert.IsEmpty(info.ConstantList);
            sink.AssertNone();
        }
    }

    [TestMethod]
    [Requirement("FR-VBA-026")]
    public void ReadProjectInformation_OfAnEmptyStreamIsEmptyInformationWithTheFallbackCodePage()
    {
        (OperationScope scope, RecordingDiagnosticsSink sink) = NewScope();
        using (scope)
        {
            using var reader = new DirStreamReader(ReadOnlyMemory<byte>.Empty, scope);

            DirProjectInformation info = reader.ReadProjectInformation();

            Assert.IsNull(info.Name);
            Assert.IsNull(info.CodePage);
            Assert.IsTrue(info.CodePageFellBack);
            sink.AssertCodes("PS3302");
            Assert.IsTrue(reader.AtEnd);
        }
    }

    // ---- Where the project information ends ----

    [TestMethod]
    [Requirement("FR-VBA-020")]
    public void ReadProjectInformation_StopsInFrontOfEachRecordOfALaterSection()
    {
        ushort[] laterIds = [0x0016, 0x000D, 0x000E, 0x002F, 0x0033, 0x000F, 0x0010];
        foreach (ushort id in laterIds)
        {
            byte[] stream = Cat(Rec(0x0003, U16(1252)), Rec(0x0004, Ascii("P")), Rec(id, B(1, 2, 3)));
            (OperationScope scope, _) = NewScope();
            using (scope)
            {
                using var reader = new DirStreamReader(stream, scope);

                DirProjectInformation info = reader.ReadProjectInformation();

                Assert.AreEqual("P", info.Name, $"id 0x{id:X4}");
                Assert.AreEqual(stream.Length - 9, reader.Position, $"id 0x{id:X4}");
                Assert.IsTrue(reader.TryPeekId(out ushort next));
                Assert.AreEqual(id, next);
                DirRecord record = reader.ReadRecord();
                Assert.AreEqual(id, record.Id);
                CollectionAssert.AreEqual(B(1, 2, 3), record.Data.ToArray());
                Assert.AreEqual((ushort)0x0004, record.PrecededBy);
                Assert.IsFalse(reader.TryPeekId(out _));
            }
        }
    }

    // ---- The code page (FR-VBA-021, SR-VBA-002) ----

    [TestMethod]
    [Requirement("FR-VBA-021")]
    [Requirement("SR-VBA-002")]
    public void ReadProjectInformation_DecodesEveryMbcsStringWithTheDeclaredCodePage()
    {
        // Shift-JIS: 0x82 0xA0 is U+3042 and 0x83 0x41 is U+30A2.
        byte[] stream = Cat(
            Rec(0x0003, U16(932)),
            Rec(0x0004, B(0x82, 0xA0)),
            Rec(0x0005, B(0x83, 0x41)),
            Rec(0x0006, B(0x82, 0xA0, 0x2E, 0x63, 0x68, 0x6D)),
            Rec(0x003D, B(0x82, 0xA0, 0x2E, 0x63, 0x68, 0x6D)),
            Rec(0x000C, B(0x82, 0xA0, 0x3D, 0x31)));
        (OperationScope scope, RecordingDiagnosticsSink sink) = NewScope();
        using (scope)
        {
            using var reader = new DirStreamReader(stream, scope);

            DirProjectInformation info = reader.ReadProjectInformation();

            Assert.AreEqual("\u3042", info.Name);
            Assert.AreEqual("\u30A2", info.DocString);
            Assert.AreEqual("\u3042.chm", info.HelpFile1);
            Assert.AreEqual("\u3042.chm", info.HelpFile2);
            Assert.AreEqual("\u3042=1", info.Constants);
            Assert.AreEqual("\u3042", info.ConstantList[0].Name);
            Assert.AreEqual(932, info.EffectiveCodePage);
            Assert.AreEqual(932, reader.Encoding.CodePage);
            sink.AssertNone();
        }
    }

    [TestMethod]
    [Requirement("FR-VBA-021")]
    public void ReadProjectInformation_FallsBackToWindows1252ForAnUnavailableCodePageAndReportsPS3302Once()
    {
        // No encoding exists for page 54321. In Windows-1252 byte 0x80 is U+20AC; in Latin-1 it would be a control character.
        byte[] stream = Cat(Rec(0x0003, U16(54321)), Rec(0x0004, B(0x80, 0x41)), Rec(0x0005, B(0x80)));
        (OperationScope scope, RecordingDiagnosticsSink sink) = NewScope();
        using (scope)
        {
            using var reader = new DirStreamReader(stream, scope);

            DirProjectInformation info = reader.ReadProjectInformation();

            Assert.AreEqual(54321, info.CodePage);
            Assert.IsTrue(info.CodePageFellBack);
            Assert.AreEqual(1252, info.EffectiveCodePage);
            Assert.AreEqual("\u20ACA", info.Name);
            Assert.AreEqual("\u20AC", info.DocString);
            Assert.AreEqual(1252, reader.Encoding.CodePage);
            Diagnostic warning = sink.Only("PS3302");
            Assert.AreEqual(DiagnosticSeverity.Warning, warning.Severity);
            Assert.AreEqual("VBA/dir", warning.Location!.PartName);
            Assert.AreEqual(0L, warning.Location.ByteOffset, "The warning points at the PROJECTCODEPAGE record.");
            sink.AssertCount(1);
        }
    }

    [TestMethod]
    [Requirement("FR-VBA-021")]
    public void ReadProjectInformation_TreatsAWideEncodingAndPageZeroAsUnavailable()
    {
        foreach (ushort page in new ushort[] { 0, 1200, 1201 })
        {
            byte[] stream = Cat(Rec(0x0003, U16(page)), Rec(0x0004, B(0x80)));
            (OperationScope scope, RecordingDiagnosticsSink sink) = NewScope();
            using (scope)
            {
                using var reader = new DirStreamReader(stream, scope);

                DirProjectInformation info = reader.ReadProjectInformation();

                Assert.IsTrue(info.CodePageFellBack, $"page {page}");
                Assert.AreEqual("\u20AC", info.Name, $"page {page}");
                sink.AssertCodes("PS3302");
            }
        }
    }

    [TestMethod]
    [Requirement("FR-VBA-021")]
    public void ReadProjectInformation_ReportsPS3302WhenTheCodePageRecordIsAbsent()
    {
        byte[] stream = Rec(0x0004, B(0x80));
        (OperationScope scope, RecordingDiagnosticsSink sink) = NewScope();
        using (scope)
        {
            using var reader = new DirStreamReader(stream, scope);

            DirProjectInformation info = reader.ReadProjectInformation();

            Assert.IsNull(info.CodePage);
            Assert.AreEqual("\u20AC", info.Name);
            sink.AssertCodes("PS3302");
        }
    }

    // ---- Unknown records (FR-VBA-025) ----

    [TestMethod]
    [Requirement("FR-VBA-025")]
    public void ReadProjectInformation_SkipsAnUnknownRecordBySizeAndPreservesItWithItsPlace()
    {
        byte[] unknown = Rec(0x1234, B(0xDE, 0xAD, 0xBE, 0xEF, 0x01));
        byte[] stream = Cat(Rec(0x0002, U32(0x409)), unknown, Rec(0x0003, U16(1252)), Rec(0x0004, Ascii("After")));
        (OperationScope scope, RecordingDiagnosticsSink sink) = NewScope();
        DirProjectInformation info;
        using (scope)
        {
            using (var reader = new DirStreamReader(stream, scope))
            {
                info = reader.ReadProjectInformation();
            }

            Assert.AreEqual("After", info.Name, "Reading goes on after the unknown record.");
            Assert.AreEqual(0x409u, info.Lcid);
            sink.AssertNone();
        }

        // The record was copied, so it outlives the reader.
        DirRecord kept = SingleOf(info.UnknownRecords);
        Assert.AreEqual((ushort)0x1234, kept.Id);
        Assert.AreEqual((ushort)0x0002, kept.PrecededBy);
        Assert.AreEqual(Rec(0x0002, U32(0x409)).Length, kept.Offset);
        Assert.AreEqual(unknown.Length, kept.TotalLength);
        CollectionAssert.AreEqual(B(0xDE, 0xAD, 0xBE, 0xEF, 0x01), kept.Data.ToArray());
    }

    [TestMethod]
    [Requirement("FR-VBA-025")]
    public void ReadProjectInformation_PreservesUnknownRecordsOfSizeZeroAtTheStartAndTheEnd()
    {
        byte[] stream = Cat(Rec(0x7001, []), Rec(0x0003, U16(1252)), Rec(0x7002, B(9)));
        (OperationScope scope, _) = NewScope();
        using (scope)
        {
            using var reader = new DirStreamReader(stream, scope);

            DirProjectInformation info = reader.ReadProjectInformation();

            Assert.HasCount(2, info.UnknownRecords);
            Assert.AreEqual((ushort)0x7001, info.UnknownRecords[0].Id);
            Assert.AreEqual((ushort)0, info.UnknownRecords[0].PrecededBy);
            Assert.AreEqual(0, info.UnknownRecords[0].Data.Length);
            Assert.AreEqual((ushort)0x7002, info.UnknownRecords[1].Id);
            Assert.AreEqual((ushort)0x0003, info.UnknownRecords[1].PrecededBy);
        }
    }

    [TestMethod]
    [Requirement("FR-VBA-025")]
    public void ReadProjectInformation_KeepsARepeatedRecordAndOneWithTheWrongSizeAsUnknown()
    {
        byte[] stream = Cat(
            Rec(0x0003, U16(1252)),
            Rec(0x0004, Ascii("First")),
            Rec(0x0004, Ascii("Second")),
            Rec(0x0001, B(1, 0)),
            Rec(0x0002, U32(0x409)),
            Rec(0x0002, U32(0x407)),
            Rec(0x0009, B(1, 2, 3)),
            Rec(0x0007, B(1, 2, 3, 4, 5)));
        (OperationScope scope, RecordingDiagnosticsSink sink) = NewScope();
        using (scope)
        {
            using var reader = new DirStreamReader(stream, scope);

            DirProjectInformation info = reader.ReadProjectInformation();

            Assert.AreEqual("First", info.Name, "The first record wins.");
            Assert.AreEqual(0x409u, info.Lcid);
            Assert.IsNull(info.SysKind, "A PROJECTSYSKIND of two bytes is not a PROJECTSYSKIND.");
            Assert.IsNull(info.HelpContext);
            Assert.IsNull(info.Version, "A PROJECTVERSION of three bytes is not a PROJECTVERSION.");
            CollectionAssert.AreEqual(
                new ushort[] { 0x0004, 0x0001, 0x0002, 0x0009, 0x0007 },
                info.UnknownRecords.Select(static r => r.Id).ToArray());
            sink.AssertNone();
        }
    }

    // ---- Overruns (FR-VBA-025, FR-VBA-181) ----

    [TestMethod]
    [Requirement("FR-VBA-025")]
    public void ReadProjectInformation_ReportsAnOverrunningSizeAsPS3303AtTheRecord()
    {
        byte[] first = Rec(0x0003, U16(1252));
        byte[] stream = Cat(first, Rec(0x0004, Ascii("Name12")));
        // Claim 7 bytes where 6 remain.
        BinaryPrimitives.WriteUInt32LittleEndian(stream.AsSpan(first.Length + 2), 7);
        (OperationScope scope, RecordingDiagnosticsSink sink) = NewScope();
        using (scope)
        {
            using var reader = new DirStreamReader(stream, scope);

            CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => reader.ReadProjectInformation());

            Assert.AreEqual(first.Length, (int)exception.Offset!.Value);
            Assert.AreEqual("VBA/dir", exception.PartName);
            Assert.AreEqual("PS3303", exception.Code.ToString());
            Diagnostic reported = sink.Only("PS3303");
            Assert.AreEqual(DiagnosticSeverity.Error, reported.Severity);
            Assert.AreEqual((long)first.Length, reported.Location!.ByteOffset);
        }
    }

    [TestMethod]
    [Requirement("FR-VBA-025")]
    public void ReadProjectInformation_ReportsAHugeSizeAsPS3303WithoutAllocating()
    {
        byte[] stream = Cat(Rec(0x0003, U16(1252)), U16(0x5555), U32(0xFFFF_FFFF), B(1, 2, 3));
        (OperationScope scope, RecordingDiagnosticsSink sink) = NewScope();
        using (scope)
        {
            using var reader = new DirStreamReader(stream, scope);

            Assert.ThrowsExactly<CorruptDocumentException>(() => reader.ReadProjectInformation());

            sink.Only("PS3303");
        }
    }

    [TestMethod]
    [Requirement("FR-VBA-025")]
    public void ReadProjectInformation_ReportsATruncatedHeaderAsPS3303()
    {
        byte[] whole = Rec(0x0003, U16(1252));
        // One byte, then four bytes, after a good record: neither holds a six-byte header.
        foreach (int extra in new[] { 1, 2, 5 })
        {
            byte[] stream = Cat(whole, new byte[extra]);
            stream[whole.Length] = 0x55;
            (OperationScope scope, RecordingDiagnosticsSink sink) = NewScope();
            using (scope)
            {
                using var reader = new DirStreamReader(stream, scope);

                CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => reader.ReadProjectInformation(), $"{extra} extra bytes");

                Assert.AreEqual(whole.Length, (int)exception.Offset!.Value);
                sink.Only("PS3303");
            }
        }
    }

    [TestMethod]
    [Requirement("FR-VBA-025")]
    public void ReadProjectInformation_ReportsAVersionRecordCutBeforeVersionMinorAsPS3303()
    {
        // The record claims 4 bytes of data (the major), then only one byte of the two of VersionMinor is present.
        byte[] stream = Cat(U16(0x0009), U32(4), U32(7), B(1));
        (OperationScope scope, RecordingDiagnosticsSink sink) = NewScope();
        using (scope)
        {
            using var reader = new DirStreamReader(stream, scope);

            CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => reader.ReadProjectInformation());

            Assert.AreEqual(0L, exception.Offset);
            sink.Only("PS3303");
        }
    }

    [TestMethod]
    [Requirement("FR-VBA-184")]
    public void ReadProjectInformation_OnEveryPrefixOfAStreamEitherSucceedsOrFailsWithPS3303()
    {
        byte[] whole = Cat(FullInformation(), Rec(ReferenceNameId, Ascii("stdole")), Rec(0x1234, B(1, 2)));
        int failures = 0;
        for (int length = 0; length <= whole.Length; length++)
        {
            (OperationScope scope, RecordingDiagnosticsSink sink) = NewScope();
            using (scope)
            {
                using var reader = new DirStreamReader(whole.AsMemory(0, length), scope);
                try
                {
                    reader.ReadProjectInformation();
                }
                catch (CorruptDocumentException exception)
                {
                    failures++;
                    Assert.AreEqual("PS3303", exception.Code.ToString(), $"prefix {length}");
                    Assert.IsTrue(exception.Offset <= length, $"prefix {length}: the offset lies inside the input");
                }
            }
        }

        Assert.IsTrue(failures > 0, "Some prefixes cut a record.");
    }

    [TestMethod]
    [Requirement("FR-VBA-180")]
    public void ReadRecord_RejectsAStreamWithMoreThanOneMillionRecords()
    {
        byte[] record = Rec(0x7777, []);
        byte[] stream = new byte[record.Length * (DirStreamReader.MaxRecords + 1)];
        for (int i = 0; i <= DirStreamReader.MaxRecords; i++)
        {
            record.CopyTo(stream, i * record.Length);
        }

        (OperationScope scope, RecordingDiagnosticsSink sink) = NewScope();
        using (scope)
        {
            using var reader = new DirStreamReader(stream, scope);
            for (int i = 0; i < DirStreamReader.MaxRecords; i++)
            {
                reader.ReadRecord();
            }

            Assert.ThrowsExactly<CorruptDocumentException>(() => reader.ReadRecord());

            sink.Only("PS3303");
        }
    }

    // ---- Conditional compilation constants ----

    [TestMethod]
    [Requirement("FR-VBA-020")]
    public void ReadProjectInformation_ParsesConstantsWithQuotedValuesAndSkipsMalformedItems()
    {
        byte[] stream = Cat(
            Rec(0x0003, U16(1252)),
            Rec(0x000C, Ascii("Mode = \"a : b\" :  Debug=1 : junk : =5 : Last = -1 :")));
        (OperationScope scope, _) = NewScope();
        using (scope)
        {
            using var reader = new DirStreamReader(stream, scope);

            DirProjectInformation info = reader.ReadProjectInformation();

            string[] actual = [.. info.ConstantList.Select(static c => c.Name + "|" + c.Value)];
            CollectionAssert.AreEqual(s_expectedConstants, actual);
        }
    }

    [TestMethod]
    [Requirement("FR-VBA-020")]
    public void ReadProjectInformation_PrefersTheUnicodeConstantsAndDropsTheOddByteOfATruncatedUnicodeString()
    {
        byte[] oddUnicode = Cat(Utf16("A=\u20AC"), B(0x7F));
        byte[] stream = Cat(Rec(0x0003, U16(1252)), Rec(0x000C, Ascii("A=?")), Rec(0x003C, oddUnicode));
        (OperationScope scope, _) = NewScope();
        using (scope)
        {
            using var reader = new DirStreamReader(stream, scope);

            DirProjectInformation info = reader.ReadProjectInformation();

            Assert.AreEqual("A=?", info.Constants);
            Assert.AreEqual("A=\u20AC", info.ConstantsUnicode);
            Assert.AreEqual("A=\u20AC", info.ConstantsText);
            Assert.AreEqual("\u20AC", SingleOf(info.ConstantList).Value);
        }
    }

    // ---- Opening the stream (FR-VBA-010, FR-VBA-012) ----

    [TestMethod]
    [Requirement("FR-VBA-020")]
    public void Open_DecompressesAStoredDirStreamAndParsesIt()
    {
        byte[] raw = Cat(FullInformation(), Rec(ReferenceNameId, Ascii("stdole")));
        byte[] container = Container(StoredChunk(raw));
        (OperationScope scope, _) = NewScope();
        using (scope)
        using (var opened = OpenedProject.Create(container, scope))
        {
            using var reader = DirStreamReader.Open(opened.DirStream, scope);

            Assert.AreEqual(raw.Length, reader.Length);
            DirProjectInformation info = reader.ReadProjectInformation();

            Assert.AreEqual("VBAProject", info.Name);
            Assert.AreEqual(FullInformation().Length, reader.Position);
        }
    }

    [TestMethod]
    [Requirement("FR-VBA-020")]
    public void Open_ReadsACompressedStreamOfSeveralChunksAndKeepsALargeUnknownRecord()
    {
        // 6000 bytes in a record of an unknown id makes the stream longer than one 4096-byte chunk.
        byte[] big = new byte[6000];
        for (int i = 0; i < big.Length; i++)
        {
            big[i] = (byte)(i % 7);
        }

        byte[] raw = Cat(Rec(0x0003, U16(1252)), Rec(0x4242, big), Rec(0x0004, Ascii("Big")), Rec(ReferenceNameId, Ascii("x")));
        byte[] container = VbaCompressor.Compress(raw);
        (OperationScope scope, _) = NewScope();
        using (scope)
        using (var opened = OpenedProject.Create(container, scope))
        {
            DirProjectInformation info;
            using (var reader = DirStreamReader.Open(opened.DirStream, scope))
            {
                info = reader.ReadProjectInformation();
            }

            Assert.AreEqual("Big", info.Name);
            DirRecord kept = SingleOf(info.UnknownRecords);
            Assert.AreEqual((ushort)0x4242, kept.Id);
            CollectionAssert.AreEqual(big, kept.Data.ToArray());
        }
    }

    [TestMethod]
    [Requirement("FR-VBA-012")]
    public void Open_ReportsACorruptCompressionStreamAsPS3301()
    {
        byte[] container = Container(StoredChunk(Rec(0x0003, U16(1252))));
        container[0] = 0x02;
        (OperationScope scope, RecordingDiagnosticsSink sink) = NewScope();
        using (scope)
        using (var opened = OpenedProject.Create(container, scope))
        {
            CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => DirStreamReader.Open(opened.DirStream, scope));

            Assert.AreEqual("PS3301", exception.Code.ToString());
            Assert.IsInstanceOfType<InvalidDataException>(exception.InnerException);
            sink.Only("PS3301");
        }
    }

    [TestMethod]
    [Requirement("FR-VBA-012")]
    public void Open_ReportsAnEmptyDirStreamAsPS3301()
    {
        (OperationScope scope, RecordingDiagnosticsSink sink) = NewScope();
        using (scope)
        using (var opened = OpenedProject.Create([], scope))
        {
            Assert.ThrowsExactly<CorruptDocumentException>(() => DirStreamReader.Open(opened.DirStream, scope));

            sink.Only("PS3301");
        }
    }

    // ---- Cursor, cancellation and arguments ----

    [TestMethod]
    public void ReadProjectInformation_HonoursCancellation()
    {
        using var cancelled = new CancellationTokenSource();
        var sink = new RecordingDiagnosticsSink();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink), cancellation: cancelled.Token);
        using var reader = new DirStreamReader(Rec(0x0003, U16(1252)), scope);
        cancelled.Cancel();

        Assert.ThrowsExactly<OperationCanceledException>(() => reader.ReadProjectInformation());
    }

    [TestMethod]
    public void Reader_RejectsMisuse()
    {
        (OperationScope scope, _) = NewScope();
        using (scope)
        {
            Assert.ThrowsExactly<ArgumentNullException>(() => new DirStreamReader(ReadOnlyMemory<byte>.Empty, null!));
            Assert.ThrowsExactly<ArgumentNullException>(() => DirStreamReader.Open(null!, scope));
            using var reader = new DirStreamReader(Rec(0x0003, U16(1252)), scope);

            Assert.ThrowsExactly<InvalidOperationException>(() => _ = reader.Encoding, "The code page is unknown before the information is read.");
            reader.ReadProjectInformation();
            Assert.ThrowsExactly<InvalidOperationException>(() => reader.ReadProjectInformation());
        }
    }

    [TestMethod]
    public void Dispose_ReturnsTheDecompressedBufferAndMayBeCalledTwice()
    {
        byte[] container = Container(StoredChunk(Rec(0x0003, U16(1252))));
        (OperationScope scope, _) = NewScope();
        using (scope)
        using (var opened = OpenedProject.Create(container, scope))
        {
            var reader = DirStreamReader.Open(opened.DirStream, scope);

            reader.Dispose();
            reader.Dispose();
        }
    }

    // ---- Helpers ----

    private static T SingleOf<T>(IReadOnlyList<T> items)
    {
        Assert.HasCount(1, items);
        return items[0];
    }

    private static byte[] B(params byte[] bytes)
    {
        return bytes;
    }

    private static byte[] U16(ushort value)
    {
        byte[] bytes = new byte[2];
        BinaryPrimitives.WriteUInt16LittleEndian(bytes, value);
        return bytes;
    }

    private static byte[] U32(uint value)
    {
        byte[] bytes = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, value);
        return bytes;
    }

    private static byte[] Ascii(string text)
    {
        return Encoding.ASCII.GetBytes(text);
    }

    private static byte[] Utf16(string text)
    {
        return Encoding.Unicode.GetBytes(text);
    }

    private static byte[] Cat(params byte[][] parts)
    {
        return [.. parts.SelectMany(static part => part)];
    }

    // One record: id, size, data.
    private static byte[] Rec(ushort id, byte[] data)
    {
        return Cat(U16(id), U32((uint)data.Length), data);
    }

    // PROJECTVERSION: id, the fixed size 4 (which is Reserved in the specification), VersionMajor and VersionMinor.
    private static byte[] Version(uint major, ushort minor)
    {
        return Cat(U16(0x0009), U32(4), U32(major), U16(minor));
    }

    // The project information of a project as PowerPoint writes it, with every record, in the order of [MS-OVBA] 2.3.4.2.1.
    private static byte[] FullInformation()
    {
        return Cat(
            Rec(0x0001, U32(3)),
            Rec(0x004A, U32(2)),
            Rec(0x0002, U32(0x409)),
            Rec(0x0014, U32(0x409)),
            Rec(0x0003, U16(1252)),
            Rec(0x0004, Ascii("VBAProject")),
            Rec(0x0005, Ascii("Slide tools")),
            Rec(0x0040, Utf16("Slide tools")),
            Rec(0x0006, Ascii("C:\\help\\tools.chm")),
            Rec(0x003D, Ascii("C:\\help\\tools.chm")),
            Rec(0x0007, U32(0x11)),
            Rec(0x0008, U32(0)),
            Version(1_234_567, 8),
            Rec(0x000C, Ascii("Win64 = 1 : Mac = 0")),
            Rec(0x003C, Utf16("Win64 = 1 : Mac = 0")));
    }

    private static (OperationScope Scope, RecordingDiagnosticsSink Sink) NewScope()
    {
        var sink = new RecordingDiagnosticsSink();
        return (new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink)), sink);
    }

    // A compound file with the given bytes as VBA/dir, opened over memory.
    private sealed class OpenedProject : IDisposable
    {
        private readonly CompoundFile _file;
        private readonly MemoryStream _source;

        private OpenedProject(CompoundFile file, MemoryStream source, CfbStreamEntry dirStream)
        {
            _file = file;
            _source = source;
            DirStream = dirStream;
        }

        internal CfbStreamEntry DirStream { get; }

        internal static OpenedProject Create(byte[] dirBytes, OperationScope scope)
        {
            var file = CompoundFile.Create();
            file.Root.AddStorage("VBA").AddStream("dir").SetContent(dirBytes);
            using var output = new MemoryStream();
            file.Save(output, new CfbWriteOptions(), scope);
            var source = new MemoryStream(output.ToArray(), writable: false);
            var opened = CompoundFile.Open(source, scope);
            return new OpenedProject(opened, source, opened.Root.GetStorage("VBA")!.GetStream("dir")!);
        }

        public void Dispose()
        {
            _file.Dispose();
            _source.Dispose();
        }
    }
}
