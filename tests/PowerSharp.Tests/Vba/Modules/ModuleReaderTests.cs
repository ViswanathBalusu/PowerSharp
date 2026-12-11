// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Text;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using PowerSharp.Vba;
using PowerSharp.Vba.Compression;
using PowerSharp.Vba.Dir;
using PowerSharp.Vba.Modules;
using static PowerSharp.Tests.Vba.Compression.VbaChunkBuilder;

namespace PowerSharp.Tests.Vba.Modules;

/// <summary>
/// Tests of <see cref="ModuleReader"/> (T33.01.04, FR-VBA-023, FR-VBA-024, FR-VBA-040 to FR-VBA-043, FR-VBA-045, IR-VBA-002). The
/// <c>dir</c> streams are laid out here byte by byte from the record grammar of [MS-OVBA] 2.3.4.2: a 16-bit id, a 32-bit size and the
/// data; the code-page bytes of the non-ASCII sources are written out by hand.
/// </summary>
[TestClass]
public sealed class ModuleReaderTests
{
    private const ushort NameId = 0x0019;
    private const ushort NameUnicodeId = 0x0047;
    private const ushort StreamNameId = 0x001A;
    private const ushort StreamNameUnicodeId = 0x0032;
    private const ushort DocStringId = 0x001C;
    private const ushort DocStringUnicodeId = 0x0048;
    private const ushort OffsetId = 0x0031;
    private const ushort HelpContextId = 0x001E;
    private const ushort CookieId = 0x002C;
    private const ushort ModuleTerminatorId = 0x002B;
    private const ushort Procedural = 0x0021;
    private const ushort ClassLike = 0x0022;

    // ---- The module records (FR-VBA-023) ----

    [TestMethod]
    [Requirement("FR-VBA-023")]
    public void ReadRecords_ParsesEveryRecordOfAModuleAndTheSectionRecords()
    {
        byte[] module = Cat(
            Rec(NameId, Ascii("Module1")),
            Rec(NameUnicodeId, Utf16("Module1")),
            Rec(StreamNameId, Ascii("Module1s")),
            Rec(StreamNameUnicodeId, Utf16("Module1s")),
            Rec(DocStringId, Ascii("Helpers")),
            Rec(DocStringUnicodeId, Utf16("Helpers")),
            Rec(OffsetId, U32(0x1234)),
            Rec(HelpContextId, U32(0xFFFF_FFFE)),
            Rec(CookieId, U16(0xB1B1)),
            Rec(Procedural, []),
            Rec(0x0025, []),
            Rec(0x0028, []),
            Rec(ModuleTerminatorId, []));
        using var project = Project.Create(DirStream(1252, null, module));

        DirModulesSection section = ModuleReader.ReadRecords(project.Dir, project.Scope);

        Assert.AreEqual(1, section.DeclaredCount);
        Assert.AreEqual((ushort)0xFFFF, section.ProjectCookie);
        Assert.IsEmpty(section.UnknownRecords);
        DirModuleRecord record = SingleOf(section.Modules);
        Assert.AreEqual("Module1", record.Name);
        Assert.AreEqual("Module1", record.NameUnicode);
        Assert.AreEqual("Module1s", record.StreamName);
        Assert.AreEqual("Module1s", record.StreamNameUnicode);
        Assert.AreEqual("Helpers", record.DocString);
        Assert.AreEqual("Helpers", record.DocStringUnicode);
        Assert.AreEqual(0x1234u, record.TextOffset);
        Assert.AreEqual(-2, record.HelpContext);
        Assert.AreEqual((ushort)0xB1B1, record.Cookie);
        Assert.AreEqual(Procedural, record.ModuleType);
        Assert.IsTrue(record.IsReadOnly);
        Assert.IsTrue(record.IsPrivate);
        Assert.IsEmpty(record.UnknownRecords);

        // The cursor stands in front of the terminator of the stream.
        Assert.IsTrue(project.Dir.TryPeekId(out ushort next));
        Assert.AreEqual(DirRecordIds.Terminator, next);
        project.Sink.AssertNone();
    }

    [TestMethod]
    [Requirement("FR-VBA-023")]
    public void ReadRecords_ReadsSeveralModulesInStreamOrderWithOptionalRecordsAbsent()
    {
        byte[] bare = Cat(Rec(NameId, Ascii("Bare")), Rec(Procedural, []), Rec(ModuleTerminatorId, []));
        byte[] full = Module("Full", "Full", 7, ClassLike);
        using var project = Project.Create(DirStream(1252, null, bare, full));

        DirModulesSection section = ModuleReader.ReadRecords(project.Dir, project.Scope);

        Assert.HasCount(2, section.Modules);
        DirModuleRecord first = section.Modules[0];
        Assert.AreEqual("Bare", first.Name);
        Assert.IsNull(first.TextOffset);
        Assert.IsNull(first.StreamName);
        Assert.IsNull(first.Cookie);
        Assert.IsFalse(first.IsPrivate);
        Assert.AreEqual("Full", section.Modules[1].Name);
        Assert.AreEqual(7u, section.Modules[1].TextOffset);
        Assert.AreEqual(ClassLike, section.Modules[1].ModuleType);
        Assert.IsTrue(section.Modules[1].Offset > first.Offset);
    }

    [TestMethod]
    [Requirement("FR-VBA-023")]
    public void ReadRecords_StepsOverTheReferencesBySizeWhenTheCursorStandsInThem()
    {
        // REFERENCENAME with its Unicode companion, REFERENCEREGISTERED, REFERENCEPROJECT and a twiddled REFERENCECONTROL with its
        // extended part: every one of them is an id, a size and that many bytes.
        byte[] references = Cat(
            Rec(0x0016, Ascii("stdole")),
            Rec(0x003E, Utf16("stdole")),
            Rec(0x000D, Ascii("registered libid payload")),
            Rec(0x000E, Ascii("project payload")),
            Rec(0x0033, Ascii("original")),
            Rec(0x002F, Ascii("twiddled")),
            Rec(0x0016, Ascii("ctl")),
            Rec(0x0030, Ascii("extended")));
        using var project = Project.Create(DirStream(1252, references, Module("A", "A", 0, Procedural)));

        DirModulesSection section = ModuleReader.ReadRecords(project.Dir, project.Scope);

        Assert.AreEqual("A", SingleOf(section.Modules).Name);
        Assert.AreEqual(1, section.DeclaredCount);
    }

    [TestMethod]
    [Requirement("FR-VBA-025")]
    public void ReadRecords_KeepsUnknownAndRepeatedRecordsOfTheModuleAndOfTheSection()
    {
        byte[] module = Cat(
            Rec(NameId, Ascii("M")),
            Rec(OffsetId, U32(5)),
            Rec(0x7777, B(1, 2, 3)),
            Rec(OffsetId, U32(99)),
            Rec(CookieId, B(1, 2, 3)),
            Rec(Procedural, []),
            Rec(ModuleTerminatorId, []));
        byte[] stream = Cat(
            Rec(0x0003, U16(1252)),
            Rec(0x000F, U16(1)),
            Rec(0x0013, U16(9)),
            Rec(0x6666, B(9, 9)),
            module,
            Rec(0x0010, []));
        using var project = Project.Create(stream);

        DirModulesSection section = ModuleReader.ReadRecords(project.Dir, project.Scope);

        DirRecord sectionUnknown = SingleOf(section.UnknownRecords);
        Assert.AreEqual((ushort)0x6666, sectionUnknown.Id);
        CollectionAssert.AreEqual(B(9, 9), sectionUnknown.Data.ToArray());
        Assert.AreEqual((ushort)9, section.ProjectCookie);
        DirModuleRecord record = SingleOf(section.Modules);
        Assert.AreEqual(5u, record.TextOffset, "The first well-formed offset wins.");
        Assert.IsNull(record.Cookie, "A cookie of the wrong size is not one.");
        Assert.HasCount(3, record.UnknownRecords);
        Assert.AreEqual((ushort)0x7777, record.UnknownRecords[0].Id);
        Assert.AreEqual(OffsetId, record.UnknownRecords[0].PrecededBy, "The unknown record keeps the record it followed.");
        Assert.AreEqual(OffsetId, record.UnknownRecords[1].Id);
        CollectionAssert.AreEqual(U32(99), record.UnknownRecords[1].Data.ToArray());
        Assert.AreEqual(CookieId, record.UnknownRecords[2].Id);
    }

    [TestMethod]
    [Requirement("FR-VBA-023")]
    public void ReadRecords_EndsAModuleAtTheNextMODULENAMEOrTheEndOfTheStreamWithoutATerminator()
    {
        byte[] stream = Cat(
            Rec(0x0003, U16(1252)),
            Rec(0x000F, U16(2)),
            Rec(NameId, Ascii("First")),
            Rec(Procedural, []),
            Rec(NameId, Ascii("Second")),
            Rec(ClassLike, []));
        using var project = Project.Create(stream);

        DirModulesSection section = ModuleReader.ReadRecords(project.Dir, project.Scope);

        Assert.HasCount(2, section.Modules);
        Assert.AreEqual("First", section.Modules[0].Name);
        Assert.AreEqual(Procedural, section.Modules[0].ModuleType);
        Assert.AreEqual("Second", section.Modules[1].Name);
        Assert.AreEqual(ClassLike, section.Modules[1].ModuleType);
        Assert.IsTrue(project.Dir.AtEnd);
    }

    [TestMethod]
    [Requirement("FR-VBA-023")]
    public void ReadRecords_DecodesTheMbcsNamesWithTheProjectCodePageAndDropsAnOddUnicodeByte()
    {
        // 0xCF 0xF0 0xEE is U+041F U+0440 U+043E in Windows-1251.
        byte[] module = Cat(
            Rec(NameId, B(0xCF, 0xF0, 0xEE)),
            Rec(NameUnicodeId, Cat(Utf16("Про"), B(0x7F))),
            Rec(ModuleTerminatorId, []));
        using var project = Project.Create(DirStream(1251, null, module));

        DirModuleRecord record = SingleOf(ModuleReader.ReadRecords(project.Dir, project.Scope).Modules);

        Assert.AreEqual("Про", record.Name);
        Assert.AreEqual("Про", record.NameUnicode);
    }

    [TestMethod]
    [Requirement("FR-VBA-025")]
    public void ReadRecords_ReportsAModuleRecordThatOverrunsTheStreamAsPS3303()
    {
        byte[] stream = Cat(Rec(0x0003, U16(1252)), Rec(0x000F, U16(1)), Rec(NameId, Ascii("M")), U16(OffsetId), U32(0x10000), B(1, 2));
        using var project = Project.Create(stream);

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(
            () => ModuleReader.ReadRecords(project.Dir, project.Scope));

        Assert.AreEqual("PS3303", exception.Code.ToString());
        Assert.AreEqual("VBA/dir", exception.PartName);
        project.Sink.Only("PS3303");
    }

    [TestMethod]
    [Requirement("FR-VBA-184")]
    public void ReadRecords_OnEveryPrefixOfAStreamEitherSucceedsOrFailsWithPS3303()
    {
        byte[] whole = Cat(
            Rec(0x0003, U16(1252)),
            Rec(0x0016, Ascii("stdole")),
            DirStreamModulesOnly(Module("A", "A", 3, Procedural), Module("B", "B", 0, ClassLike)),
            Rec(0x0010, []));
        int failures = 0;
        for (int length = 0; length <= whole.Length; length++)
        {
            (OperationScope scope, RecordingDiagnosticsSink sink) = NewScope();
            using (scope)
            {
                using var dir = new DirStreamReader(whole.AsMemory(0, length), scope);
                try
                {
                    dir.ReadProjectInformation();
                    ModuleReader.ReadRecords(dir, scope);
                }
                catch (CorruptDocumentException exception)
                {
                    failures++;
                    Assert.AreEqual("PS3303", exception.Code.ToString(), $"prefix {length}");
                    Assert.IsTrue(exception.Offset <= length, $"prefix {length}: the offset lies inside the input");
                    sink.Only("PS3303");
                }
            }
        }

        Assert.IsTrue(failures > 0, "Some prefixes cut a record.");
    }

    [TestMethod]
    [Requirement("FR-VBA-180")]
    public void ReadRecords_RejectsMoreModulesThanTheLimit()
    {
        using var project = Project.Create(DirStream(1252, null, Module("A", "A", 0, Procedural), Module("B", "B", 0, Procedural), Module("C", "C", 0, Procedural)));

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => ModuleReader.ReadRecords(project.Dir, project.Scope, maxModules: 2));

        Assert.AreEqual(ModuleReader.ModulesLimitName, exception.LimitId.Name);
        Assert.AreEqual(2L, exception.ConfiguredValue);
        Assert.AreEqual(3L, exception.ObservedValue);
        project.Sink.Only("PS0511");
        Assert.AreEqual(10_000, ModuleReader.MaxModules);
    }

    [TestMethod]
    [Requirement("FR-VBA-185")]
    public void ReadRecordsAndRead_HonourCancellation()
    {
        using var cancelled = new CancellationTokenSource();
        var sink = new RecordingDiagnosticsSink();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink), cancellation: cancelled.Token);
        using var dir = new DirStreamReader(DirStream(1252, null, Module("A", "A", 0, Procedural)), scope);
        dir.ReadProjectInformation();
        cancelled.Cancel();

        Assert.ThrowsExactly<OperationCanceledException>(() => ModuleReader.ReadRecords(dir, scope));
    }

    [TestMethod]
    public void ReadRecords_NeedsTheProjectInformationAndAValidScope()
    {
        (OperationScope scope, _) = NewScope();
        using (scope)
        {
            using var fresh = new DirStreamReader(DirStream(1252, null), scope);

            Assert.ThrowsExactly<InvalidOperationException>(() => ModuleReader.ReadRecords(fresh, scope), "The code page is unknown before the information is read.");
            Assert.ThrowsExactly<ArgumentNullException>(() => ModuleReader.ReadRecords(null!, scope));
            Assert.ThrowsExactly<ArgumentNullException>(() => ModuleReader.ReadRecords(fresh, null!));
        }
    }

    // ---- The source (FR-VBA-040, FR-VBA-041, FR-VBA-043, IR-VBA-002) ----

    [TestMethod]
    [Requirement("FR-VBA-040")]
    public void ReadSource_DecompressesFromTextOffsetAndNeverParsesThePerformanceCache()
    {
        // The cache is 5000 bytes of noise that start with the compression signature byte and look like chunk headers.
        byte[] cache = new byte[5000];
        for (int i = 0; i < cache.Length; i++)
        {
            cache[i] = (byte)((i * 31) + 0x01);
        }

        string text = "Attribute VB_Name = \"Module1\"\r\nSub Main()\r\n    MsgBox \"hi\"\r\nEnd Sub\r\n";
        byte[] stream = Cat(cache, Container(StoredChunk(Ascii(text))));

        string actual = ReadSourceOf(stream, (uint)cache.Length, 1252, out RecordingDiagnosticsSink sink);

        Assert.AreEqual(text, actual);
        sink.AssertNone();
    }

    [TestMethod]
    [Requirement("FR-VBA-040")]
    public void ReadSource_DecompressesASourceOfSeveralChunksAndKeepsEveryAttributeLine()
    {
        var builder = new StringBuilder();
        builder.Append("Attribute VB_Name = \"Big\"\r\n");
        builder.Append("Attribute VB_GlobalNameSpace = False\r\nAttribute VB_Creatable = False\r\n");
        builder.Append("Attribute VB_PredeclaredId = False\r\nAttribute VB_Exposed = False\r\n");
        builder.Append("Attribute VB_Customizable = False\r\nAttribute VB_TemplateDerived = False\r\n");
        for (int i = 0; i < 400; i++)
        {
            builder.Append("Public Sub Proc").Append(i).Append("()\r\n    Debug.Print ").Append(i * 7).Append("\r\nEnd Sub\r\n");
        }

        string text = builder.ToString();
        Assert.IsTrue(text.Length > 3 * VbaDecompressor.ChunkSize);
        byte[] cache = B(0xAA, 0xBB, 0xCC);

        string actual = ReadSourceOf(Cat(cache, VbaCompressor.Compress(Ascii(text))), 3, 1252, out _);

        Assert.AreEqual(text, actual);
    }

    [TestMethod]
    [Requirement("IR-VBA-002")]
    public void ReadSource_NormalizesEveryLineBreakToCrLf()
    {
        byte[] stream = Container(StoredChunk(Ascii("a\nb\rc\r\nd\n\re")));

        string actual = ReadSourceOf(stream, 0, 1252, out _);

        Assert.AreEqual("a\r\nb\r\nc\r\nd\r\n\r\ne", actual);
    }

    [TestMethod]
    [Requirement("FR-VBA-045")]
    public void ReadSource_DecodesNonAsciiSourceWithTheProjectCodePage()
    {
        // Windows-1252: 0xE9 is e-acute, 0x80 the euro sign and 0x99 the trade mark sign.
        AssertDecoded(1252, B(0x27, 0x20, 0x63, 0x61, 0x66, 0xE9, 0x20, 0x80, 0x20, 0x99), "' café € ™");

        // Windows-1251: the bytes of the Russian word "Proverka" (check).
        AssertDecoded(1251, B(0x27, 0xCF, 0xF0, 0xEE, 0xE2, 0xE5, 0xF0, 0xEA, 0xE0), "'Проверка");

        // Windows-932 (Shift-JIS), a double-byte page: 0x82 0xA0 is hiragana A, 0x82 0xA2 is hiragana I, 0xB1 is half-width katakana A.
        AssertDecoded(932, B(0x27, 0x82, 0xA0, 0x82, 0xA2, 0xB1), "'あいｱ");
    }

    [TestMethod]
    [Requirement("FR-VBA-045")]
    public void ReadSource_DecodesAnIdentifierAndAStringLiteralThroughTheDecompressor()
    {
        // Sub Gr<u-umlaut>sse(): the identifier and a literal with the e-acute, in Windows-1252.
        byte[] source = Cat(Ascii("Sub Gr"), B(0xFC), Ascii("sse()\r\nMsgBox \"Caf"), B(0xE9), Ascii("\"\r\nEnd Sub\r\n"));

        string actual = ReadSourceOf(Container(StoredChunk(source)), 0, 1252, out _);

        Assert.AreEqual("Sub Grüsse()\r\nMsgBox \"Café\"\r\nEnd Sub\r\n", actual);
    }

    [TestMethod]
    [Requirement("FR-VBA-043")]
    public void ReadSource_YieldsAnEmptyModuleWhenNoSourceBytesFollowTextOffset()
    {
        byte[] container = Container(StoredChunk(Ascii("x = 1")));
        byte[] cache = B(1, 2, 3, 4);
        byte[] stream = Cat(cache, container);

        Assert.AreEqual(string.Empty, ReadSourceOf(cache, (uint)cache.Length, 1252, out _), "TextOffset at the end of the stream.");
        Assert.AreEqual(string.Empty, ReadSourceOf(stream, (uint)stream.Length + 100, 1252, out _), "TextOffset past the end.");
        Assert.AreEqual(string.Empty, ReadSourceOf(stream, uint.MaxValue, 1252, out _), "TextOffset of 4 GiB.");
        Assert.AreEqual(string.Empty, ReadSourceOf([], 0, 1252, out _), "An empty stream.");

        (OperationScope scope, _) = NewScope();
        using (scope)
        {
            Assert.AreEqual(string.Empty, ModuleReader.ReadSource(null, 0, Encoding.ASCII, scope, "VBA/Missing"), "No stream at all.");
        }
    }

    [TestMethod]
    [Requirement("FR-VBA-012")]
    public void ReadSource_ReportsACorruptCompressionStreamAsPS3301AtTheModuleStream()
    {
        byte[] stream = Cat(B(9, 9), Container(StoredChunk(Ascii("x = 1"))));
        stream[2] = 0x02;

        (OperationScope scope, RecordingDiagnosticsSink sink) = NewScope();
        using (scope)
        using (var file = CompoundFile.Create())
        {
            CfbStreamEntry entry = file.Root.AddStream("Module1");
            entry.SetContent(stream);

            CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(
                () => ModuleReader.ReadSource(entry, 2, Encoding.ASCII, scope, "VBA/Module1"));

            Assert.AreEqual("PS3301", exception.Code.ToString());
            Assert.AreEqual("VBA/Module1", exception.PartName);
            Assert.AreEqual(2L, exception.Offset);
            Assert.IsInstanceOfType<InvalidDataException>(exception.InnerException);
            sink.Only("PS3301");
        }
    }

    [TestMethod]
    [Requirement("FR-VBA-180")]
    public void ReadSource_RejectsASourceThatExpandsPastTheLimitAndAStreamTooLongToBeOne()
    {
        // 200 decompressed bytes against a limit of 100: the decompressor refuses, which is PS3301.
        byte[] overLimit = Container(StoredChunk(new byte[200]));
        (OperationScope scope, RecordingDiagnosticsSink sink) = NewScope();
        using (scope)
        using (var file = CompoundFile.Create())
        {
            CfbStreamEntry expands = file.Root.AddStream("A");
            expands.SetContent(overLimit);
            Assert.ThrowsExactly<CorruptDocumentException>(() => ModuleReader.ReadSource(expands, 0, Encoding.ASCII, scope, "VBA/A", 100));
            sink.Only("PS3301");

            // A source of at most 100 bytes compresses to at most 1 + 4098 bytes; 5000 bytes after TextOffset cannot be one, and the
            // reader says so before it allocates them.
            CfbStreamEntry tooLong = file.Root.AddStream("B");
            tooLong.SetContent(new byte[5000]);
            ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(
                () => ModuleReader.ReadSource(tooLong, 0, Encoding.ASCII, scope, "VBA/B", 100));
            Assert.AreEqual(ModuleReader.SourceLimitName, exception.LimitId.Name);
            Assert.AreEqual(4099L, exception.ConfiguredValue);
            Assert.AreEqual(5000L, exception.ObservedValue);
            sink.AssertCodes("PS3301", "PS0511");
        }

        Assert.AreEqual(33_570_817L, ModuleReader.MaxCompressedBytes(32L * 1024 * 1024));
    }

    [TestMethod]
    [Requirement("FR-VBA-184")]
    public void ReadSource_OnADamagedStreamEitherDecodesOrFailsWithCorruptDocument()
    {
        byte[] good = Cat(B(0xDE, 0xAD), VbaCompressor.Compress(Ascii(string.Concat(Enumerable.Repeat("Dim x As Long: x = x + 1\r\n", 40)))));
        int failures = 0;
        (OperationScope scope, _) = NewScope();
        using (scope)
        using (var file = CompoundFile.Create())
        {
            CfbStreamEntry entry = file.Root.AddStream("M");
            for (int position = 2; position < good.Length; position++)
            {
                byte[] damaged = (byte[])good.Clone();
                damaged[position] ^= 0xFF;
                entry.SetContent(damaged);
                try
                {
                    ModuleReader.ReadSource(entry, 2, Encoding.ASCII, scope, "VBA/M");
                }
                catch (CorruptDocumentException exception)
                {
                    failures++;
                    Assert.AreEqual("PS3301", exception.Code.ToString(), $"byte {position}");
                }
            }

            for (int length = 2; length < good.Length; length++)
            {
                entry.SetContent(good.AsMemory(0, length));
                try
                {
                    ModuleReader.ReadSource(entry, 2, Encoding.ASCII, scope, "VBA/M");
                }
                catch (CorruptDocumentException)
                {
                    failures++;
                }
            }
        }

        Assert.IsTrue(failures > 0, "Some damage is detected.");
    }

    [TestMethod]
    public void ReadSource_RejectsMisuse()
    {
        (OperationScope scope, _) = NewScope();
        using (scope)
        {
            Assert.ThrowsExactly<ArgumentNullException>(() => ModuleReader.ReadSource(null, 0, null!, scope, "p"));
            Assert.ThrowsExactly<ArgumentNullException>(() => ModuleReader.ReadSource(null, 0, Encoding.ASCII, null!, "p"));
            Assert.ThrowsExactly<ArgumentNullException>(() => ModuleReader.ReadSource(null, 0, Encoding.ASCII, scope, null!));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ModuleReader.ReadSource(null, 0, Encoding.ASCII, scope, "p", 0));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ModuleReader.ReadSource(null, 0, Encoding.ASCII, scope, "p", ModuleReader.MaxSourceBytes + 1));
        }
    }

    // ---- Building the modules (FR-VBA-023, FR-VBA-024, FR-VBA-042) ----

    [TestMethod]
    [Requirement("FR-VBA-024")]
    public void Read_BuildsAStandardAClassADocumentAndADesignerModule()
    {
        string standard = "Attribute VB_Name = \"Module1\"\r\nSub Main()\r\nEnd Sub\r\n";
        string klass = "Attribute VB_Name = \"Class1\"\r\nAttribute VB_Exposed = False\r\nPublic X As Long\r\n";
        string document = "Attribute VB_Name = \"ThisPresentation\"\r\nPrivate Sub Document_Open()\r\nEnd Sub\r\n";
        string designer = "Attribute VB_Name = \"UserForm1\"\r\nPrivate Sub CommandButton1_Click()\r\nEnd Sub\r\n";
        byte[] cache = B(0x11, 0x22, 0x33, 0x44);
        byte[] dir = DirStream(
            1252,
            null,
            Module("Module1", "Module1", 4, Procedural),
            Module("Class1", "Class1", 4, ClassLike, isPrivate: true),
            Module("ThisPresentation", "ThisPresentation", 4, ClassLike),
            Module("UserForm1", "UserForm1", 4, ClassLike));
        byte[] projectText = Ascii(
            "ID=\"{00000000-0000-0000-0000-000000000000}\"\r\n"
            + "Document=ThisPresentation/&HFFFFFFFE\r\n"
            + "Module=Module1\r\nClass=Class1\r\nBaseClass=UserForm1\r\n"
            + "Name=\"VBAProject\"\r\n"
            + "[Host Extender Info]\r\n&H00000001={3832D640-CF90-11CF-8E43-00A0C911005A};VBE;&H00000000\r\n");
        using var project = Project.Create(
            dir,
            (file, vba) =>
            {
                vba.AddStream("Module1").SetContent(Cat(cache, Container(StoredChunk(Ascii(standard)))));
                vba.AddStream("Class1").SetContent(Cat(cache, Container(StoredChunk(Ascii(klass)))));
                vba.AddStream("ThisPresentation").SetContent(Cat(cache, Container(StoredChunk(Ascii(document)))));
                vba.AddStream("UserForm1").SetContent(Cat(cache, Container(StoredChunk(Ascii(designer)))));
                file.Root.AddStream("PROJECT").SetContent(projectText);
                file.Root.AddStorage("UserForm1").AddStream("f").SetContent(B(1, 2, 3));
            });
        var declarations = ProjectModuleDeclarations.Parse(projectText, Encoding.ASCII);

        IReadOnlyList<ModuleReadResult> results = ModuleReader.Read(project.Dir, project.Storage, declarations, project.Scope);

        Assert.HasCount(4, results);
        VbaStandardModule first = Assert.IsInstanceOfType<VbaStandardModule>(results[0].Module);
        Assert.AreEqual("Module1", first.Name);
        Assert.AreEqual(VbaModuleKind.Standard, first.Kind);
        Assert.AreEqual(standard, first.SourceCode);
        Assert.IsFalse(first.IsPrivate);
        VbaClassModule second = Assert.IsInstanceOfType<VbaClassModule>(results[1].Module);
        Assert.AreEqual(klass, second.SourceCode);
        Assert.IsTrue(second.IsPrivate);
        VbaDocumentModule third = Assert.IsInstanceOfType<VbaDocumentModule>(results[2].Module);
        Assert.AreEqual(document, third.SourceCode);
        Assert.AreEqual(-2, third.DocumentModuleCookie);
        VbaDesignerModule fourth = Assert.IsInstanceOfType<VbaDesignerModule>(results[3].Module);
        Assert.AreEqual(designer, fourth.SourceCode);
        Assert.IsNull(fourth.DocumentModuleCookie);
        Assert.AreEqual("Module1", results[0].StreamName);
        Assert.AreEqual("Module1", results[0].Record.Name);
        project.Sink.AssertNone();
    }

    [TestMethod]
    [Requirement("FR-VBA-024")]
    public void Read_FallsBackToTheTypeRecordWhenThereIsNoPROJECTStream()
    {
        byte[] dir = DirStream(1252, null, Module("S", "S", 0, Procedural), Module("C", "C", 0, ClassLike));
        using var project = Project.Create(
            dir,
            (_, vba) =>
            {
                vba.AddStream("S").SetContent(Container(StoredChunk(Ascii("Attribute VB_Name = \"S\"\r\n"))));
                vba.AddStream("C").SetContent(Container(StoredChunk(Ascii("Attribute VB_Name = \"C\"\r\n"))));
            });

        IReadOnlyList<ModuleReadResult> results = ModuleReader.Read(project.Dir, project.Storage, ProjectModuleDeclarations.Empty, project.Scope);

        Assert.AreEqual(VbaModuleKind.Standard, results[0].Module.Kind);
        Assert.AreEqual(VbaModuleKind.Class, results[1].Module.Kind);
    }

    [TestMethod]
    [Requirement("FR-VBA-040")]
    public void Read_FindsTheModuleStreamByItsUnicodeNameAndThenByItsMbcsNameAndThenByTheModuleName()
    {
        // The MBCS stream name is wrong on purpose; the Unicode name is the exact one. The third module has no stream name at all.
        byte[] byUnicode = Cat(
            Rec(NameId, Ascii("ByUnicode")),
            Rec(StreamNameId, Ascii("wrong")),
            Rec(StreamNameUnicodeId, Utf16("UnicodeStream")),
            Rec(OffsetId, U32(0)),
            Rec(Procedural, []),
            Rec(ModuleTerminatorId, []));
        byte[] byMbcs = Cat(
            Rec(NameId, Ascii("ByMbcs")),
            Rec(StreamNameId, Ascii("MbcsStream")),
            Rec(OffsetId, U32(0)),
            Rec(Procedural, []),
            Rec(ModuleTerminatorId, []));
        byte[] byName = Cat(Rec(NameId, Ascii("ByName")), Rec(OffsetId, U32(0)), Rec(Procedural, []), Rec(ModuleTerminatorId, []));
        using var project = Project.Create(
            DirStream(1252, null, byUnicode, byMbcs, byName),
            (_, vba) =>
            {
                vba.AddStream("UnicodeStream").SetContent(Container(StoredChunk(Ascii("'unicode"))));
                vba.AddStream("mbcsstream").SetContent(Container(StoredChunk(Ascii("'mbcs"))));
                vba.AddStream("ByName").SetContent(Container(StoredChunk(Ascii("'name"))));
            });

        IReadOnlyList<ModuleReadResult> results = ModuleReader.Read(project.Dir, project.Storage, ProjectModuleDeclarations.Empty, project.Scope);

        Assert.AreEqual("'unicode", results[0].Module.SourceCode);
        Assert.AreEqual("UnicodeStream", results[0].StreamName);
        Assert.AreEqual("'mbcs", results[1].Module.SourceCode, "Stream names compare as the compound file compares names.");
        Assert.AreEqual("'name", results[2].Module.SourceCode);
    }

    [TestMethod]
    [Requirement("FR-VBA-043")]
    public void Read_BuildsAnEmptyModuleForAMissingStreamAndForATextOffsetAtTheEnd()
    {
        byte[] cacheOnly = B(1, 2, 3, 4);
        using var project = Project.Create(
            DirStream(1252, null, Module("NoStream", "NoStream", 0, Procedural), Module("CacheOnly", "CacheOnly", 4, ClassLike)),
            (_, vba) => vba.AddStream("CacheOnly").SetContent(cacheOnly));

        IReadOnlyList<ModuleReadResult> results = ModuleReader.Read(project.Dir, project.Storage, ProjectModuleDeclarations.Empty, project.Scope);

        Assert.HasCount(2, results);
        Assert.AreEqual(string.Empty, results[0].Module.SourceCode);
        Assert.IsNull(results[0].StreamName);
        Assert.AreEqual(string.Empty, results[1].Module.SourceCode);
        Assert.AreEqual("CacheOnly", results[1].StreamName);
        project.Sink.AssertNone();
    }

    [TestMethod]
    [Requirement("FR-VBA-045")]
    public void Read_DecodesNonAsciiNamesAndSourceWithTheProjectCodePage()
    {
        // The module "Prover" (U+041F U+0440 U+043E ...) in Windows-1251; its source has a comment in the same page.
        byte[] name = B(0xCF, 0xF0, 0xEE, 0xE2);
        string expectedName = "Пров";
        byte[] source = Cat(Ascii("Attribute VB_Name = \""), name, Ascii("\"\r\n' "), B(0xE0, 0xE1), Ascii("\r\n"));
        byte[] record = Cat(
            Rec(NameId, name),
            Rec(StreamNameId, name),
            Rec(OffsetId, U32(0)),
            Rec(Procedural, []),
            Rec(ModuleTerminatorId, []));
        using var project = Project.Create(
            DirStream(1251, null, record),
            (_, vba) => vba.AddStream(expectedName).SetContent(Container(StoredChunk(source))));

        IReadOnlyList<ModuleReadResult> results = ModuleReader.Read(project.Dir, project.Storage, ProjectModuleDeclarations.Empty, project.Scope);

        ModuleReadResult result = SingleOf(results);
        Assert.AreEqual(expectedName, result.Module.Name);
        Assert.AreEqual("Attribute VB_Name = \"" + expectedName + "\"\r\n' аб\r\n", result.Module.SourceCode);
        project.Sink.AssertNone();
    }

    [TestMethod]
    [Requirement("FR-VBA-023")]
    public void Read_SkipsAModuleWithNoNameAtAllAndKeepsTheOthers()
    {
        byte[] nameless = Cat(Rec(NameId, []), Rec(OffsetId, U32(0)), Rec(Procedural, []), Rec(ModuleTerminatorId, []));
        using var project = Project.Create(
            DirStream(1252, null, nameless, Module("Kept", "Kept", 0, Procedural)),
            (_, vba) => vba.AddStream("Kept").SetContent(Container(StoredChunk(Ascii("'kept")))));

        IReadOnlyList<ModuleReadResult> results = ModuleReader.Read(project.Dir, project.Storage, ProjectModuleDeclarations.Empty, project.Scope);

        Assert.AreEqual("Kept", SingleOf(results).Module.Name);
    }

    [TestMethod]
    [Requirement("FR-VBA-042")]
    public void Read_RepairsAVbNameThatDiffersFromMODULENAMEAndReportsPS3304WithTheLine()
    {
        string source = "Attribute VB_Name = \"Renamed\"\r\nSub A()\r\nEnd Sub\r\n";
        using var project = Project.Create(
            DirStream(1252, null, Module("Module1", "Module1", 0, Procedural)),
            (_, vba) => vba.AddStream("Module1").SetContent(Container(StoredChunk(Ascii(source)))));

        IReadOnlyList<ModuleReadResult> results = ModuleReader.Read(project.Dir, project.Storage, ProjectModuleDeclarations.Empty, project.Scope);

        ModuleReadResult result = SingleOf(results);
        Assert.AreEqual("Module1", result.Module.Name, "The name comes from MODULENAME.");
        Assert.AreEqual("Attribute VB_Name = \"Module1\"\r\nSub A()\r\nEnd Sub\r\n", result.Module.SourceCode);
        Diagnostic warning = project.Sink.Only("PS3304");
        Assert.AreEqual(DiagnosticSeverity.Warning, warning.Severity);
        Assert.AreEqual("VBA/Module1", warning.Location!.PartName);
        Assert.AreEqual(1, warning.Location.Line);
        Assert.IsFalse(warning.Message.Contains("Renamed", StringComparison.Ordinal), "The diagnostic does not repeat source text (FR-VBA-183).");
    }

    [TestMethod]
    [Requirement("FR-VBA-042")]
    public void Read_RepairsTheVbNameLineWhereverItIsAndWhateverItsCaseAndSpacing()
    {
        string source = "VERSION 1.0 CLASS\r\n  attribute   vb_name=Other\r\nAttribute VB_Name = \"Module1\"\r\n";
        using var project = Project.Create(
            DirStream(1252, null, Module("Module1", "Module1", 0, Procedural)),
            (_, vba) => vba.AddStream("Module1").SetContent(Container(StoredChunk(Ascii(source)))));

        ModuleReadResult result = SingleOf(ModuleReader.Read(project.Dir, project.Storage, ProjectModuleDeclarations.Empty, project.Scope));

        Assert.AreEqual("VERSION 1.0 CLASS\r\n  attribute   vb_name= \"Module1\"\r\nAttribute VB_Name = \"Module1\"\r\n", result.Module.SourceCode);
        Assert.AreEqual(2, project.Sink.Only("PS3304").Location!.Line);
    }

    [TestMethod]
    [Requirement("FR-VBA-042")]
    public void Read_LeavesTheSourceAloneWhenTheNamesAgreeOrThereIsNoVbNameAttribute()
    {
        string agrees = "Attribute VB_Name = \"Module1\"\r\nAttribute VB_Name = \"Second\"\r\n";
        string absent = "Option Explicit\r\n' Attribute VB_Name = \"Other\"\r\nDim VB_Name As String\r\n";
        using var project = Project.Create(
            DirStream(1252, null, Module("Module1", "Module1", 0, Procedural), Module("Plain", "Plain", 0, Procedural)),
            (_, vba) =>
            {
                vba.AddStream("Module1").SetContent(Container(StoredChunk(Ascii(agrees))));
                vba.AddStream("Plain").SetContent(Container(StoredChunk(Ascii(absent))));
            });

        IReadOnlyList<ModuleReadResult> results = ModuleReader.Read(project.Dir, project.Storage, ProjectModuleDeclarations.Empty, project.Scope);

        Assert.AreEqual(agrees, results[0].Module.SourceCode, "Only the first VB_Name line counts.");
        Assert.AreEqual(absent, results[1].Module.SourceCode, "A comment or a variable is not the attribute.");
        project.Sink.AssertNone();
    }

    [TestMethod]
    [Requirement("FR-VBA-042")]
    public void Read_ReportsACaseOnlyDifferenceAndKeepsTheLineEndingOfALastLineWithoutOne()
    {
        string source = "Attribute VB_Name = \"module1\"";
        using var project = Project.Create(
            DirStream(1252, null, Module("Module1", "Module1", 0, Procedural)),
            (_, vba) => vba.AddStream("Module1").SetContent(Container(StoredChunk(Ascii(source)))));

        ModuleReadResult result = SingleOf(ModuleReader.Read(project.Dir, project.Storage, ProjectModuleDeclarations.Empty, project.Scope));

        Assert.AreEqual("Attribute VB_Name = \"Module1\"", result.Module.SourceCode);
        project.Sink.Only("PS3304");
    }

    [TestMethod]
    [Requirement("FR-VBA-023")]
    public void Read_HandsTheModulesToTheProjectWithoutMarkingItEdited()
    {
        using var project = Project.Create(
            DirStream(1252, null, Module("Module1", "Module1", 0, Procedural)),
            (_, vba) => vba.AddStream("Module1").SetContent(Container(StoredChunk(Ascii("Attribute VB_Name = \"Module1\"\r\n")))));
        IReadOnlyList<ModuleReadResult> results = ModuleReader.Read(project.Dir, project.Storage, ProjectModuleDeclarations.Empty, project.Scope);
        var vbaProject = new VbaProject();

        vbaProject.Modules.AddLoaded(SingleOf(results).Module);

        Assert.AreSame(results[0].Module, vbaProject.Modules.Find("module1"));
        Assert.IsFalse(vbaProject.IsEdited);
    }

    [TestMethod]
    public void Read_RejectsNullArguments()
    {
        using var project = Project.Create(DirStream(1252, null));

        Assert.ThrowsExactly<ArgumentNullException>(() => ModuleReader.Read(null!, project.Storage, ProjectModuleDeclarations.Empty, project.Scope));
        Assert.ThrowsExactly<ArgumentNullException>(() => ModuleReader.Read(project.Dir, null!, ProjectModuleDeclarations.Empty, project.Scope));
        Assert.ThrowsExactly<ArgumentNullException>(() => ModuleReader.Read(project.Dir, project.Storage, null!, project.Scope));
        Assert.ThrowsExactly<ArgumentNullException>(() => ModuleReader.Read(project.Dir, project.Storage, ProjectModuleDeclarations.Empty, null!));
    }

    // ---- Helpers ----

    private static void AssertDecoded(int codePage, byte[] source, string expected)
    {
        string actual = ReadSourceOf(Container(StoredChunk(source)), 0, codePage, out RecordingDiagnosticsSink sink);

        Assert.AreEqual(expected, actual, $"code page {codePage}");
        sink.AssertNone();
    }

    private static string ReadSourceOf(byte[] streamBytes, uint textOffset, int codePage, out RecordingDiagnosticsSink sink)
    {
        (OperationScope scope, RecordingDiagnosticsSink recorded) = NewScope();
        sink = recorded;
        using (scope)
        using (var file = CompoundFile.Create())
        {
            CfbStreamEntry entry = file.Root.AddStream("Module1");
            entry.SetContent(streamBytes);
            Encoding encoding = CodePagesEncodingProvider.Instance.GetEncoding(codePage)!;
            return ModuleReader.ReadSource(entry, textOffset, encoding, scope, "VBA/Module1");
        }
    }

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

    // The records of one module in the order of [MS-OVBA] 2.3.4.2.3.1, with the Unicode companions of the ASCII names.
    private static byte[] Module(string name, string streamName, uint offset, ushort type, bool isPrivate = false)
    {
        return Cat(
            Rec(NameId, Ascii(name)),
            Rec(NameUnicodeId, Utf16(name)),
            Rec(StreamNameId, Ascii(streamName)),
            Rec(StreamNameUnicodeId, Utf16(streamName)),
            Rec(DocStringId, []),
            Rec(DocStringUnicodeId, []),
            Rec(OffsetId, U32(offset)),
            Rec(HelpContextId, U32(0)),
            Rec(CookieId, U16(0xFFFF)),
            Rec(type, []),
            isPrivate ? Rec(0x0028, []) : [],
            Rec(ModuleTerminatorId, []));
    }

    // PROJECTMODULES, PROJECTCOOKIE and the modules; the caller closes the stream.
    private static byte[] DirStreamModulesOnly(params byte[][] modules)
    {
        return Cat(Rec(0x000F, U16((ushort)modules.Length)), Rec(0x0013, U16(0xFFFF)), Cat(modules));
    }

    // A minimal dir stream: the information, the optional references, the modules and the terminator.
    private static byte[] DirStream(int codePage, byte[]? references, params byte[][] modules)
    {
        return Cat(
            Rec(0x0001, U32(3)),
            Rec(0x0003, U16((ushort)codePage)),
            Rec(0x0004, Ascii("VBAProject")),
            references ?? [],
            DirStreamModulesOnly(modules),
            Rec(0x0010, []));
    }

    private static (OperationScope Scope, RecordingDiagnosticsSink Sink) NewScope()
    {
        var sink = new RecordingDiagnosticsSink();
        return (new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink)), sink);
    }

    // A project as the reader opens it: the compound file with VBA/dir (compressed), whatever the test adds, and a dir reader whose
    // project information has been read.
    private sealed class Project : IDisposable
    {
        private readonly VbaProjectReader _reader;

        private Project(OperationScope scope, RecordingDiagnosticsSink sink, VbaProjectReader reader, VbaProjectStorage storage, DirStreamReader dir)
        {
            Scope = scope;
            Sink = sink;
            _reader = reader;
            Storage = storage;
            Dir = dir;
        }

        internal OperationScope Scope { get; }

        internal RecordingDiagnosticsSink Sink { get; }

        internal VbaProjectStorage Storage { get; }

        internal DirStreamReader Dir { get; }

        internal static Project Create(byte[] dirRecords, Action<CompoundFile, CfbStorage>? populate = null)
        {
            (OperationScope scope, RecordingDiagnosticsSink sink) = NewScope();
            using var file = CompoundFile.Create();
            CfbStorage vba = file.Root.AddStorage("VBA");
            vba.AddStream("dir").SetContent(VbaCompressor.Compress(dirRecords));
            populate?.Invoke(file, vba);
            using var output = new MemoryStream();
            file.Save(output, new CfbWriteOptions(), scope);

            var reader = new VbaProjectReader(new MemorySource(output.ToArray()), scope);
            VbaProjectStorage storage = reader.GetProject()!.Storage!;
            var dir = DirStreamReader.Open(storage.DirStream, scope);
            dir.ReadProjectInformation();
            sink.Clear();
            return new Project(scope, sink, reader, storage, dir);
        }

        public void Dispose()
        {
            Dir.Dispose();
            _reader.Dispose();
            Scope.Dispose();
        }
    }

    private sealed class MemorySource(byte[] bytes) : IBlobSource
    {
        public long Length => bytes.Length;

        public Stream OpenRead()
        {
            return new MemoryStream(bytes, writable: false);
        }
    }
}
