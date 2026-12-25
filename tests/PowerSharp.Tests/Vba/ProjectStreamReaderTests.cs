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

namespace PowerSharp.Tests.Vba;

/// <summary>
/// Tests of <see cref="ProjectStreamReader"/> (T33.01.06, FR-VBA-060 to FR-VBA-064, FR-VBA-181, FR-VBA-184). The streams are
/// written here as the text of [MS-OVBA] 2.3.1 describes them, and every expected value is typed from that text rather than
/// computed by the reader.
/// </summary>
[TestClass]
public sealed class ProjectStreamReaderTests
{
    private const string HostExtenderInfo =
        "[Host Extender Info]\r\n"
        + "&H00000001={3832D640-CF90-11CF-8E43-00A0C911005A};VBE;&H00000000\r\n";

    private const string Workspace =
        "[Workspace]\r\n"
        + "ThisPresentation=0, 0, 0, 0, C\r\n"
        + "Module1=22, 22, 1100, 700, Z\r\n";

    // A project in the shape Office writes: the lists, the properties and protection values, then the two sections.
    private const string Typical =
        "ID=\"{5A3B6AFA-1234-4C56-8D9E-0123456789AB}\"\r\n"
        + "Document=ThisPresentation/&H00000000\r\n"
        + "Document=Slide1/&HABCDEF01\r\n"
        + "Module=Module1\r\n"
        + "Class=Class1\r\n"
        + "BaseClass=UserForm1\r\n"
        + "Package={AC9F2F90-E877-11CE-9F68-00AA00574A4F}\r\n"
        + "Name=\"VBAProject\"\r\n"
        + "HelpContextID=\"0\"\r\n"
        + "Description=\"Deck macros\"\r\n"
        + "HelpFile=\"deck.hlp\"\r\n"
        + "ExeName32=\"deck.exe\"\r\n"
        + "VersionCompatible32=\"393222000\"\r\n"
        + "CMG=\"A1A3B5B9B9BDBDBD\"\r\n"
        + "DPB=\"C3C1A7A5A7A5A7\"\r\n"
        + "GC=\"E5E7D3D3D3D3D3D3\"\r\n"
        + "\r\n"
        + HostExtenderInfo
        + "\r\n"
        + Workspace;

    // ---- Properties and lists (FR-VBA-060) ----

    [TestMethod]
    [Requirement("FR-VBA-060")]
    public void Parse_ReadsThePropertiesAndTheModuleLists()
    {
        ProjectStreamData data = ProjectStreamReader.Parse(Ascii(Typical), Encoding.ASCII);

        Assert.AreEqual(new Guid("5A3B6AFA-1234-4C56-8D9E-0123456789AB"), data.ProjectId);
        Assert.AreEqual("VBAProject", data.Name);
        Assert.AreEqual("Deck macros", data.Description);
        Assert.AreEqual("deck.hlp", data.HelpFile);
        Assert.AreEqual("deck.exe", data.ExeName32);
        Assert.AreEqual("0", data.HelpContextId);
        Assert.AreEqual("393222000", data.VersionCompatible32);
        Assert.AreEqual("{AC9F2F90-E877-11CE-9F68-00AA00574A4F}", data.Package);
        AssertNames(data.Modules, "Module1");
        AssertNames(data.Classes, "Class1");
        AssertNames(data.BaseClasses, "UserForm1");
        Assert.HasCount(2, data.Documents);

        // Every line of the property part is kept in order; the section lines are not among them.
        string[] keys = [.. data.Lines.Select(static line => line.Key!)];
        AssertNames(
            keys,
            "ID", "Document", "Document", "Module", "Class", "BaseClass", "Package", "Name", "HelpContextID", "Description",
            "HelpFile", "ExeName32", "VersionCompatible32", "CMG", "DPB", "GC");
    }

    [TestMethod]
    [Requirement("FR-VBA-060")]
    public void Parse_MatchesKeysIgnoringCaseAndTakesTheFirstOfARepeatedKey()
    {
        ProjectStreamData data = ProjectStreamReader.Parse(Ascii("name=\"First\"\r\nNAME=\"Second\"\r\ndescription=\"d\"\r\nmodule=A\r\nMODULE=B\r\n"), Encoding.ASCII);

        Assert.AreEqual("First", data.Name);
        Assert.AreEqual("d", data.Description);
        AssertNames(data.Modules, "A", "B");
    }

    [TestMethod]
    [Requirement("FR-VBA-060")]
    public void Parse_KeepsLinesThatAreNotPairsAndSeparatesTheValueFromItsQuotes()
    {
        ProjectStreamData data = ProjectStreamReader.Parse(
            Ascii("Stray text\r\n=orphan\r\nName = \"Spaced\" \r\nHelpFile=unquoted\r\nDescription=\"\"\r\nExeName32=\"a=b\"\r\nPackage=\"\r\n"),
            Encoding.ASCII);

        Assert.HasCount(7, data.Lines);
        Assert.IsNull(data.Lines[0].Key);
        Assert.AreEqual("Stray text", data.Lines[0].Text);
        Assert.IsNull(data.Lines[1].Key, "An empty key is not a pair.");
        Assert.AreEqual("=orphan", data.Lines[1].Text);
        Assert.AreEqual("Spaced", data.Name);
        Assert.AreEqual(" \"Spaced\" ", data.Lines[2].RawValue, "The raw value keeps the blanks and the quotes.");
        Assert.AreEqual("unquoted", data.HelpFile);
        Assert.AreEqual(string.Empty, data.Description);
        Assert.AreEqual("a=b", data.ExeName32, "Only the first = separates.");
        Assert.AreEqual("\"", data.Package, "A single quote is not a pair of quotes.");
    }

    [TestMethod]
    [Requirement("FR-VBA-060")]
    public void Parse_ReadsATextWithAnyLineEndingBlankLinesAndNoFinalLineBreak()
    {
        ProjectStreamData data = ProjectStreamReader.Parse(Ascii("Module=A\rModule=B\nModule=C\r\n\r\n\nModule=D\r\n\r\nName=\"P\""), Encoding.ASCII);

        AssertNames(data.Modules, "A", "B", "C", "D");
        Assert.AreEqual("P", data.Name);
        Assert.IsNull(data.ProjectId);
    }

    [TestMethod]
    [Requirement("FR-VBA-060")]
    public void Parse_IgnoresAnIdThatIsNotAGuid()
    {
        Assert.IsNull(ProjectStreamReader.Parse(Ascii("ID=\"not a guid\"\r\n"), Encoding.ASCII).ProjectId);
        Assert.IsNull(ProjectStreamReader.Parse(Ascii("Name=\"x\"\r\n"), Encoding.ASCII).ProjectId);
    }

    [TestMethod]
    [Requirement("FR-VBA-060")]
    public void Parse_DecodesWithTheProjectCodePage()
    {
        // 0xC6 is the Cyrillic capital zhe (U+0416) in Windows-1251 and the Latin capital AE (U+00C6) in Windows-1252.
        byte[] bytes = Cat(Ascii("Description=\""), B(0xC6), Ascii("\"\r\nModule="), B(0xC6), Ascii("\r\n"));

        ProjectStreamData cyrillic = ProjectStreamReader.Parse(bytes, CodePage(1251));
        ProjectStreamData western = ProjectStreamReader.Parse(bytes, CodePage(1252));

        Assert.AreEqual("Ж", cyrillic.Description);
        Assert.AreEqual("Ж", cyrillic.Modules[0]);
        Assert.AreEqual("Æ", western.Description);
        Assert.IsTrue(cyrillic.Declarations.IsStandard("Ж"));

        // In Shift-JIS 0x81 0x5B is the long vowel mark (U+30FC) and 0x82 0xA0 is hiragana A (U+3042); the trail byte 0x5B is '[' on
        // its own and must not open a section.
        byte[] doubleByte = Cat(Ascii("Name=\"x\"\r\nDescription=\""), B(0x81, 0x5B, 0x82, 0xA0), Ascii("\"\r\n"));
        ProjectStreamData japanese = ProjectStreamReader.Parse(doubleByte, CodePage(932));
        Assert.AreEqual("ーあ", japanese.Description);
        Assert.IsEmpty(japanese.Sections);
    }

    // ---- CMG, DPB and GC and the lock (FR-VBA-061) ----

    [TestMethod]
    [Requirement("FR-VBA-061")]
    public void Parse_PreservesTheProtectionValuesAndReportsAProjectWithADpbAsLocked()
    {
        ProjectStreamData data = ProjectStreamReader.Parse(Ascii(Typical), Encoding.ASCII);

        Assert.AreEqual("A1A3B5B9B9BDBDBD", data.Cmg);
        Assert.AreEqual("C3C1A7A5A7A5A7", data.Dpb);
        Assert.AreEqual("E5E7D3D3D3D3D3D3", data.Gc);
        Assert.IsTrue(data.IsLocked);

        ProjectStreamLine cmg = data.Lines.Single(static line => line.Key == "CMG");
        Assert.AreEqual("CMG=\"A1A3B5B9B9BDBDBD\"", cmg.Text);
        Assert.AreEqual("\"A1A3B5B9B9BDBDBD\"", cmg.RawValue);

        var project = new VbaProject();
        Assert.IsFalse(project.IsLocked);
        data.ApplyTo(project);
        Assert.IsTrue(project.IsLocked);
    }

    [TestMethod]
    [Requirement("FR-VBA-061")]
    public void Parse_ReportsAProjectWithoutAnyDpbValueAsNotLocked()
    {
        string[] unlocked =
        [
            "Name=\"P\"\r\n",
            "Name=\"P\"\r\nCMG=\"AA\"\r\nGC=\"BB\"\r\n",
            "Name=\"P\"\r\nDPB=\"\"\r\n",
            "Name=\"P\"\r\nDPB=\"   \"\r\n",
            "Name=\"P\"\r\nDPB=\r\n",
        ];

        foreach (string text in unlocked)
        {
            ProjectStreamData data = ProjectStreamReader.Parse(Ascii(text), Encoding.ASCII);
            Assert.IsFalse(data.IsLocked, text);

            var project = new VbaProject();
            project.IsLocked = true;
            data.ApplyTo(project);
            Assert.IsFalse(project.IsLocked, text);
        }

        Assert.IsNull(ProjectStreamReader.Parse(Ascii("Name=\"P\"\r\n"), Encoding.ASCII).Dpb);
        Assert.AreEqual(string.Empty, ProjectStreamReader.Parse(Ascii("DPB=\"\"\r\n"), Encoding.ASCII).Dpb);
    }

    [TestMethod]
    [Requirement("FR-VBA-061")]
    public void ReadingALockedProject_StillLoadsItsModulesAndSource()
    {
        // The source streams of a locked project are not encrypted: its module is read like any other.
        byte[] source = VbaCompressor.Compress(Ascii("Attribute VB_Name = \"Module1\"\r\nSub Secret()\r\nEnd Sub\r\n"));
        using var project = ProjectFile.Create(
            DirStream(Module("Module1", 0x0021, 0)),
            Ascii("ID=\"{5A3B6AFA-1234-4C56-8D9E-0123456789AB}\"\r\nModule=Module1\r\nName=\"VBAProject\"\r\nCMG=\"AA\"\r\nDPB=\"BB\"\r\nGC=\"CC\"\r\n"),
            null,
            vba => vba.AddStream("Module1").SetContent(source));

        ProjectStreamData data = ProjectStreamReader.Read(project.Storage.ProjectStream, project.Dir.Encoding, project.Scope)!;
        IReadOnlyList<ModuleReadResult> modules = ModuleReader.Read(project.Dir, project.Storage, data.Declarations, project.Scope);

        Assert.IsTrue(data.IsLocked);
        VbaModule module = modules.Single().Module;
        Assert.AreEqual(VbaModuleKind.Standard, module.Kind);
        Assert.AreEqual("Attribute VB_Name = \"Module1\"\r\nSub Secret()\r\nEnd Sub\r\n", module.SourceCode);
    }

    // ---- Host sections (FR-VBA-062) ----

    [TestMethod]
    [Requirement("FR-VBA-062")]
    public void Parse_KeepsTheHostExtenderAndWorkspaceSectionsVerbatim()
    {
        byte[] bytes = Ascii(Typical);
        ProjectStreamData data = ProjectStreamReader.Parse(bytes, Encoding.ASCII);

        Assert.HasCount(2, data.Sections);
        ProjectStreamSection host = data.HostExtenderInfo!;
        Assert.AreEqual("[Host Extender Info]", host.Header);
        AssertNames(host.Lines, "&H00000001={3832D640-CF90-11CF-8E43-00A0C911005A};VBE;&H00000000");

        // The bytes run from the header to the next header, blank line included.
        Assert.AreEqual(HostExtenderInfo + "\r\n", Encoding.ASCII.GetString(host.RawBytes.Span));
        ProjectStreamSection workspace = data.Workspace!;
        Assert.AreEqual("[Workspace]", workspace.Header);
        AssertNames(workspace.Lines, "ThisPresentation=0, 0, 0, 0, C", "Module1=22, 22, 1100, 700, Z");
        Assert.AreEqual(Workspace, Encoding.ASCII.GetString(workspace.RawBytes.Span));

        // The raw bytes of the sections and the property part cover the whole stream.
        int propertyBytes = Typical.IndexOf("[Host Extender Info]", StringComparison.Ordinal);
        Assert.AreEqual(bytes.Length, propertyBytes + host.RawBytes.Length + workspace.RawBytes.Length);

        // Keys of the sections are not properties and are not module lists.
        Assert.IsFalse(data.Lines.Any(static line => line.Text.StartsWith("&H", StringComparison.Ordinal)));
        Assert.IsFalse(data.Declarations.IsStandard("Module1x"));
    }

    [TestMethod]
    [Requirement("FR-VBA-062")]
    public void Parse_KeepsAnUnknownSectionAndBytesThatAreNotValidInTheCodePage()
    {
        // 0xFF is not a valid lead byte in Shift-JIS; the raw bytes are what is preserved, whatever the decoder makes of them.
        byte[] bytes = Cat(Ascii("Name=\"P\"\r\n[Custom]\r\nKey=\""), B(0xFF, 0xFE), Ascii("\"\r\n\r\n[Workspace]\r\nA=1"));

        ProjectStreamData data = ProjectStreamReader.Parse(bytes, CodePage(932));

        Assert.HasCount(2, data.Sections);
        Assert.AreEqual("[Custom]", data.Sections[0].Header);
        CollectionAssert.AreEqual(Cat(Ascii("[Custom]\r\nKey=\""), B(0xFF, 0xFE), Ascii("\"\r\n\r\n")), data.Sections[0].RawBytes.ToArray());
        CollectionAssert.AreEqual(Ascii("[Workspace]\r\nA=1"), data.Sections[1].RawBytes.ToArray());
        Assert.IsNull(data.HostExtenderInfo);
    }

    [TestMethod]
    [Requirement("FR-VBA-062")]
    public void Parse_FindsASectionWhateverTheCaseOfItsHeader()
    {
        ProjectStreamData data = ProjectStreamReader.Parse(Ascii("Name=\"P\"\r\n  [host extender info]  \r\nx=1\r\n"), Encoding.ASCII);

        Assert.IsNotNull(data.HostExtenderInfo);
        Assert.AreEqual("[host extender info]", data.HostExtenderInfo.Header);
        Assert.IsNull(data.Workspace);
    }

    // ---- Document modules (FR-VBA-064) ----

    [TestMethod]
    [Requirement("FR-VBA-064")]
    public void Parse_ReadsTheDocumentLinesWithTheirCookiesAndIdentifiesThePresentationModule()
    {
        ProjectStreamData data = ProjectStreamReader.Parse(
            Ascii("Document=Slide1/&HABCDEF01\r\nDocument=ThisPresentation/&H00000007\r\nDocument=Slide2\r\nDocument=Slide3/&H12\r\nDocument=/&H00000001\r\n"),
            Encoding.ASCII);

        Assert.HasCount(4, data.Documents);
        Assert.AreEqual(new ProjectDocumentDeclaration("Slide1", unchecked((int)0xABCDEF01)), data.Documents[0]);
        Assert.AreEqual(new ProjectDocumentDeclaration("ThisPresentation", 7), data.Documents[1]);
        Assert.AreEqual(new ProjectDocumentDeclaration("Slide2", null), data.Documents[2]);
        Assert.AreEqual(new ProjectDocumentDeclaration("Slide3", 0x12), data.Documents[3]);
        Assert.AreEqual(data.Documents[1], data.PresentationDocument);

        Assert.IsTrue(data.TryGetDocumentCookie("slide1", out int cookie));
        Assert.AreEqual(unchecked((int)0xABCDEF01), cookie);
        Assert.IsFalse(data.TryGetDocumentCookie("Slide2", out _));
    }

    [TestMethod]
    [Requirement("FR-VBA-064")]
    public void Parse_NamesNoPresentationModuleWhenNoDocumentIsCalledThisPresentation()
    {
        Assert.IsNull(ProjectStreamReader.Parse(Ascii("Document=Slide1/&H00000000\r\n"), Encoding.ASCII).PresentationDocument);
        Assert.IsNull(ProjectStreamReader.Parse(Ascii("Module=ThisPresentation\r\n"), Encoding.ASCII).PresentationDocument);
        Assert.AreEqual(
            "thispresentation",
            ProjectStreamReader.Parse(Ascii("Document=thispresentation/&H00000000\r\n"), Encoding.ASCII).PresentationDocument!.Value.Name);
    }

    [TestMethod]
    [Requirement("FR-VBA-064")]
    public void ModuleReader_GivesEachDocumentModuleTheCookieOfItsLine()
    {
        using var project = ProjectFile.Create(
            DirStream(Module("ThisPresentation", 0x0022, 0), Module("Slide1", 0x0022, 0), Module("Slide2", 0x0022, 0), Module("Module1", 0x0021, 0)),
            Ascii(Typical.Replace("Document=Slide1/&HABCDEF01\r\n", "Document=Slide1/&HABCDEF01\r\nDocument=Slide2\r\n", StringComparison.Ordinal)),
            null);

        ProjectStreamData data = ProjectStreamReader.Read(project.Storage.ProjectStream, project.Dir.Encoding, project.Scope)!;
        IReadOnlyList<ModuleReadResult> modules = ModuleReader.Read(project.Dir, project.Storage, data.Declarations, project.Scope);

        Assert.HasCount(4, modules);
        var presentation = (VbaDocumentModule)modules[0].Module;
        var slide = (VbaDocumentModule)modules[1].Module;
        var noCookie = (VbaDocumentModule)modules[2].Module;
        Assert.AreEqual((int?)0, presentation.DocumentModuleCookie);
        Assert.AreEqual((int?)unchecked((int)0xABCDEF01), slide.DocumentModuleCookie);
        Assert.IsNull(noCookie.DocumentModuleCookie);
        Assert.AreEqual(VbaModuleKind.Standard, modules[3].Module.Kind);
        Assert.AreEqual("ThisPresentation", data.PresentationDocument!.Value.Name);
        project.Sink.AssertNone();
    }

    // ---- Reading the stream (FR-VBA-181, FR-VBA-184) ----

    [TestMethod]
    [Requirement("FR-VBA-060")]
    public void Read_ReadsTheStreamOfAnOpenedProjectAndGivesNothingWhenThereIsNone()
    {
        using var project = ProjectFile.Create(DirStream(), Ascii(Typical), null);

        ProjectStreamData data = ProjectStreamReader.Read(project.Storage.ProjectStream, project.Dir.Encoding, project.Scope)!;

        Assert.AreEqual("VBAProject", data.Name);
        Assert.IsTrue(data.IsLocked);
        Assert.IsNull(ProjectStreamReader.Read(null, Encoding.ASCII, project.Scope));
    }

    [TestMethod]
    [Requirement("FR-VBA-060")]
    public void Read_OfAnEmptyStreamGivesAnEmptyProject()
    {
        using var project = ProjectFile.Create(DirStream(), [], null);

        ProjectStreamData data = ProjectStreamReader.Read(project.Storage.ProjectStream, project.Dir.Encoding, project.Scope)!;

        Assert.IsEmpty(data.Lines);
        Assert.IsEmpty(data.Sections);
        Assert.IsFalse(data.IsLocked);
        Assert.IsNull(data.Name);
        Assert.IsNull(data.PresentationDocument);
    }

    [TestMethod]
    [Requirement("FR-VBA-181")]
    public void Read_RefusesAStreamLongerThanTheLimitBeforeItAllocatesIt()
    {
        using var project = ProjectFile.Create(DirStream(), Ascii(Typical), null);
        int length = Typical.Length;

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => ProjectStreamReader.Read(project.Storage.ProjectStream, Encoding.ASCII, project.Scope, length - 1));

        Assert.AreEqual(VbaLimits.ProjectStreamBytesName, exception.LimitId.Name);
        Assert.AreEqual(length - 1L, exception.ConfiguredValue);
        Assert.AreEqual((long)length, exception.ObservedValue);
        project.Sink.Only("PS0511");

        // A stream of exactly the limit is read.
        Assert.IsNotNull(ProjectStreamReader.Read(project.Storage.ProjectStream, Encoding.ASCII, project.Scope, length));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ProjectStreamReader.Read(null, Encoding.ASCII, project.Scope, 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ProjectStreamReader.Read(null, Encoding.ASCII, project.Scope, VbaLimits.MaxProjectTextStreamBytes + 1));
    }

    [TestMethod]
    [Requirement("FR-VBA-185")]
    public void Read_HonoursCancellation()
    {
        using var project = ProjectFile.Create(DirStream(), Ascii(Typical), null);
        using var cancelled = new CancellationTokenSource();
        var sink = new RecordingDiagnosticsSink();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink), cancellation: cancelled.Token);
        cancelled.Cancel();

        Assert.ThrowsExactly<OperationCanceledException>(() => ProjectStreamReader.Read(project.Storage.ProjectStream, Encoding.ASCII, scope));
    }

    [TestMethod]
    [Requirement("FR-VBA-184")]
    public void Parse_OfDamagedBytesNeverThrowsAndNeverReadsPastTheBuffer()
    {
        byte[] good = Ascii(Typical);
        for (int length = 0; length <= good.Length; length++)
        {
            ProjectStreamData data = ProjectStreamReader.Parse(good.AsSpan(0, length), Encoding.ASCII);
            Assert.IsNotNull(data.Lines);
        }

        for (int position = 0; position < good.Length; position++)
        {
            byte[] damaged = (byte[])good.Clone();
            damaged[position] ^= 0xFF;
            Assert.IsNotNull(ProjectStreamReader.Parse(damaged, CodePage(932)).Sections);
            damaged[position] = 0;
            Assert.IsNotNull(ProjectStreamReader.Parse(damaged, Encoding.ASCII).Documents);
        }

        // A stream that is nothing but line breaks, header openers and equals signs.
        Assert.IsEmpty(ProjectStreamReader.Parse(Ascii("\r\n\r\r\n\n"), Encoding.ASCII).Lines);
        Assert.HasCount(3, ProjectStreamReader.Parse(Ascii("[[[\r\n[\n["), Encoding.ASCII).Sections);
        Assert.IsEmpty(ProjectStreamReader.Parse(Ascii("==\r\n=\r\n"), Encoding.ASCII).Documents);
    }

    // ---- Helpers ----

    private static void AssertNames(IEnumerable<string> actual, params string[] expected)
    {
        Assert.AreEqual(string.Join('|', expected), string.Join('|', actual));
    }

    private static Encoding CodePage(int codePage)
    {
        return CodePagesEncodingProvider.Instance.GetEncoding(codePage)!;
    }

    private static byte[] Ascii(string text)
    {
        return Encoding.ASCII.GetBytes(text);
    }

    private static byte[] B(params byte[] bytes)
    {
        return bytes;
    }

    private static byte[] Cat(params byte[][] parts)
    {
        return [.. parts.SelectMany(static part => part)];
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

    // One record of the dir stream: id, size, data.
    private static byte[] Rec(ushort id, byte[] data)
    {
        return Cat(U16(id), U32((uint)data.Length), data);
    }

    // The records of one module with no source stream.
    private static byte[] Module(string name, ushort type, uint offset)
    {
        return Cat(
            Rec(0x0019, Ascii(name)),
            Rec(0x001A, Ascii(name)),
            Rec(0x0031, U32(offset)),
            Rec(type, []),
            Rec(0x002B, []));
    }

    // A minimal dir stream: the information, the modules and the terminator.
    private static byte[] DirStream(params byte[][] modules)
    {
        return Cat(
            Rec(0x0001, U32(3)),
            Rec(0x0003, U16(1252)),
            Rec(0x0004, Ascii("VBAProject")),
            Rec(0x000F, U16((ushort)modules.Length)),
            Rec(0x0013, U16(0xFFFF)),
            Cat(modules),
            Rec(0x0010, []));
    }

    // A project as the reader opens it: the compound file with VBA/dir (compressed), PROJECT, optionally PROJECTwm, and a dir
    // reader whose project information has been read.
    private sealed class ProjectFile : IDisposable
    {
        private readonly VbaProjectReader _reader;

        private ProjectFile(OperationScope scope, RecordingDiagnosticsSink sink, VbaProjectReader reader, VbaProjectStorage storage, DirStreamReader dir)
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

        internal static ProjectFile Create(byte[] dirRecords, byte[] projectStream, byte[]? projectWmStream, Action<CfbStorage>? populateVba = null)
        {
            var sink = new RecordingDiagnosticsSink();
            var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
            using var file = CompoundFile.Create();
            CfbStorage vba = file.Root.AddStorage("VBA");
            vba.AddStream("dir").SetContent(VbaCompressor.Compress(dirRecords));
            file.Root.AddStream("PROJECT").SetContent(projectStream);
            if (projectWmStream is not null)
            {
                file.Root.AddStream("PROJECTwm").SetContent(projectWmStream);
            }

            populateVba?.Invoke(vba);
            using var output = new MemoryStream();
            file.Save(output, new CfbWriteOptions(), scope);

            var reader = new VbaProjectReader(new MemorySource(output.ToArray()), scope);
            VbaProjectStorage storage = reader.GetProject()!.Storage!;
            var dir = DirStreamReader.Open(storage.DirStream, scope);
            dir.ReadProjectInformation();
            sink.Clear();
            return new ProjectFile(scope, sink, reader, storage, dir);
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
