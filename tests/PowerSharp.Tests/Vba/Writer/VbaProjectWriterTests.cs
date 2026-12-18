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
using PowerSharp.Vba.Writer;

namespace PowerSharp.Tests.Vba.Writer;

/// <summary>
/// Tests of the project writer and <see cref="VbaProject.ToBinary()"/> / <see cref="VbaProject.FromBinary"/> (T33.04.02; FR-VBA-084,
/// FR-VBA-085, FR-VBA-087 to FR-VBA-089, SR-VBA-001, SR-VBA-003 to SR-VBA-006, SR-VBA-009).
/// </summary>
/// <remarks>
/// The expected record sequences, <c>PROJECT</c> text, <c>PROJECTwm</c> bytes and the seven-byte <c>_VBA_PROJECT</c> stub are typed here from
/// the text of [MS-OVBA] 2.3.1, 2.3.3, 2.3.4.1 and 2.3.4.2. The written files are taken apart with the compound file reader and a record
/// walker of this class, and the stored projects that are read are built here from literal records, not by the writer under test.
/// </remarks>
[TestClass]
public sealed class VbaProjectWriterTests
{
    private const string Module1Source = "Attribute VB_Name = \"Module1\"\r\nSub Hello()\r\n    MsgBox \"Hi\"\r\nEnd Sub\r\n";
    private const string HostExtender = "[Host Extender Info]\r\n&H00000001={3832D640-CF90-11CF-8E43-00A0C911005A};VBE;&H00000000\r\n";
    private const string StdOle = "*\\G{00020430-0000-0000-C000-000000000046}#2.0#0#C:\\Windows\\System32\\stdole2.tlb#OLE Automation";

    private static readonly Encoding s_cp1252 = CodePagesEncodingProvider.Instance.GetEncoding(1252)!;
    private static readonly Encoding s_cp1251 = CodePagesEncodingProvider.Instance.GetEncoding(1251)!;
    private static readonly string[] s_rootNames = ["VBA", "PROJECT", "PROJECTwm"];
    private static readonly string[] s_vbaNames = ["_VBA_PROJECT", "dir", "Module1", "Class1"];
    private static readonly string[] s_ps3308 = ["PS3308"];
    private static readonly string[] s_ps3305 = ["PS3305"];
    private static readonly byte[] s_stub = [0xCC, 0x61, 0xFF, 0xFF, 0x00, 0x00, 0x00];
    private static readonly VbaModuleKind[] s_storedKinds = [VbaModuleKind.Document, VbaModuleKind.Standard, VbaModuleKind.Class, VbaModuleKind.Designer];

    // ---- Layout (FR-VBA-084, FR-VBA-085, SR-VBA-006) ----

    [TestMethod]
    [Requirement("FR-VBA-084")]
    [Requirement("SR-VBA-006")]
    public void ToBinary_OfANewProject_HasTheStorageAndStreamLayoutOfMsOvba()
    {
        VbaProject project = NewProject();

        using var file = OpenedFile.Open(project.ToBinary());

        CollectionAssert.AreEquivalent(s_rootNames, file.Root.Entries.Select(static e => e.Name).ToArray());
        Assert.IsInstanceOfType<CfbStorage>(file.Root.Entries.Single(static e => e.Name == "VBA"));
        CollectionAssert.AreEquivalent(
            s_vbaNames,
            file.Vba.Entries.Select(static e => e.Name).ToArray());
        Assert.IsTrue(file.Vba.Entries.All(static e => e is CfbStreamEntry));

        // Reserved1 0x61CC, Version 0xFFFF, Reserved2 0x00, Reserved3 0x0000 and no PerformanceCache.
        CollectionAssert.AreEqual(s_stub, file.Read("VBA/_VBA_PROJECT"));
    }

    [TestMethod]
    [Requirement("FR-VBA-085")]
    [Requirement("SR-VBA-004")]
    public void ModuleStreams_HoldTheCompressedSourceAtOffsetZero_AndModuleOffsetIsZero()
    {
        VbaProject project = NewProject();

        using var file = OpenedFile.Open(project.ToBinary());

        CollectionAssert.AreEqual(s_cp1252.GetBytes(Module1Source), Decompress(file.Read("VBA/Module1")));
        CollectionAssert.AreEqual(s_cp1252.GetBytes(project.Modules[1].SourceCode), Decompress(file.Read("VBA/Class1")));
        var offsets = Records(file).Where(static r => r.Id == 0x0031).ToList();
        Assert.HasCount(2, offsets);
        Assert.IsTrue(offsets.All(static r => r.Data.Length == 4 && BinaryPrimitives.ReadUInt32LittleEndian(r.Data) == 0));
    }

    // ---- dir stream (SR-VBA-001, SR-VBA-003, FR-VBA-087) ----

    [TestMethod]
    [Requirement("SR-VBA-001")]
    [Requirement("SR-VBA-003")]
    public void DirStream_OfANewProject_HasTheRecordsInMsOvbaOrder()
    {
        VbaProject project = NewProject();
        project.References.AddRegistered("stdole", StdOle);

        using var file = OpenedFile.Open(project.ToBinary());
        List<Rec> records = Records(file);

        ushort[] expected =
        [
            0x0001, 0x0002, 0x0014, 0x0003, 0x0004, 0x0005, 0x0040, 0x0006, 0x003D, 0x0007, 0x0008, 0x0009, 0x000C, 0x003C,
            0x0016, 0x003E, 0x000D,
            0x000F, 0x0013,
            0x0019, 0x0047, 0x001A, 0x0032, 0x001C, 0x0048, 0x0031, 0x001E, 0x002C, 0x0021, 0x002B,
            0x0019, 0x0047, 0x001A, 0x0032, 0x001C, 0x0048, 0x0031, 0x001E, 0x002C, 0x0022, 0x002B,
            0x0010,
        ];
        CollectionAssert.AreEqual(expected, records.Select(static r => r.Id).ToArray());

        Assert.AreEqual(1u, U32(records[0]), "PROJECTSYSKIND of a new project: 32-bit Windows.");
        Assert.AreEqual(0x409u, U32(records[1]));
        Assert.AreEqual(0x409u, U32(records[2]));
        Assert.AreEqual((ushort)1252, BinaryPrimitives.ReadUInt16LittleEndian(records[3].Data), "A new project uses code page 1252 (FR-VBA-087).");
        Assert.AreEqual("VBAProject", Encoding.ASCII.GetString(records[4].Data));
        Assert.AreEqual(2, BinaryPrimitives.ReadUInt16LittleEndian(records.Single(static r => r.Id == 0x000F).Data));

        // REFERENCEREGISTERED: SizeOfLibid, Libid, six reserved zero bytes.
        byte[] registered = records.Single(static r => r.Id == 0x000D).Data;
        byte[] libId = Encoding.ASCII.GetBytes(StdOle);
        Assert.AreEqual(4 + libId.Length + 6, registered.Length);
        Assert.AreEqual((uint)libId.Length, BinaryPrimitives.ReadUInt32LittleEndian(registered));
        CollectionAssert.AreEqual(libId, registered[4..(4 + libId.Length)]);
        CollectionAssert.AreEqual(new byte[6], registered[(4 + libId.Length)..]);
        Assert.AreEqual("stdole", Encoding.Unicode.GetString(records.Single(static r => r.Id == 0x003E).Data));

        // The module names, stream names and UTF-16 companions.
        Rec[] names = records.Where(static r => r.Id == 0x0019).ToArray();
        Assert.AreEqual("Module1", Encoding.ASCII.GetString(names[0].Data));
        Assert.AreEqual("Class1", Encoding.ASCII.GetString(names[1].Data));
        Assert.AreEqual("Class1", Encoding.Unicode.GetString(records.Where(static r => r.Id == 0x0032).ElementAt(1).Data));
        Assert.IsTrue(records.Where(static r => r.Id == 0x002C).All(static r => BinaryPrimitives.ReadUInt16LittleEndian(r.Data) == 0xFFFF));
    }

    [TestMethod]
    [Requirement("SR-VBA-003")]
    public void ModuleType_Is0x21ForStandardAnd0x22ForClassDocumentAndDesigner()
    {
        byte[] stored = StoredProject.Build();

        using var file = OpenedFile.Open(Rebuild(VbaProject.FromBinary(stored)));
        List<Rec> records = Records(file);

        var types = new Dictionary<string, ushort>();
        string? current = null;
        foreach (Rec record in records)
        {
            if (record.Id == 0x0019)
            {
                current = Encoding.ASCII.GetString(record.Data);
            }
            else if (record.Id is 0x0021 or 0x0022)
            {
                types[current!] = record.Id;
            }
        }

        Assert.AreEqual((ushort)0x0022, types["ThisPresentation"]);
        Assert.AreEqual((ushort)0x0021, types["Module1"]);
        Assert.AreEqual((ushort)0x0022, types["Class1"]);
        Assert.AreEqual((ushort)0x0022, types["UserForm1"]);
    }

    // ---- PROJECT and PROJECTwm (SR-VBA-005, FR-VBA-063) ----

    [TestMethod]
    [Requirement("SR-VBA-005")]
    public void ProjectStream_OfANewProject_IsTheTextOfMsOvbaWithoutProtectionValues()
    {
        VbaProject project = NewProject();

        using var file = OpenedFile.Open(project.ToBinary());

        string expected =
            "ID=\"{00000000-0000-0000-0000-000000000000}\"\r\n"
            + "Module=Module1\r\n"
            + "Class=Class1\r\n"
            + "Name=\"VBAProject\"\r\n"
            + "HelpContextID=\"0\"\r\n"
            + "VersionCompatible32=\"393222000\"\r\n"
            + "\r\n"
            + HostExtender;
        Assert.AreEqual(expected, Encoding.ASCII.GetString(file.Read("PROJECT")));
    }

    [TestMethod]
    [Requirement("FR-VBA-063")]
    public void ProjectWm_IsRegeneratedFromTheModuleNames()
    {
        VbaProject project = NewProject();

        using var file = OpenedFile.Open(project.ToBinary());

        byte[] expected = Cat(
            Encoding.ASCII.GetBytes("Module1\0"), Encoding.Unicode.GetBytes("Module1\0"),
            Encoding.ASCII.GetBytes("Class1\0"), Encoding.Unicode.GetBytes("Class1\0"),
            [0, 0]);
        CollectionAssert.AreEqual(expected, file.Read("PROJECTwm"));
    }

    // ---- Round trip and determinism (FR-VBA-088, FR-VBA-089) ----

    [TestMethod]
    [Requirement("FR-VBA-088")]
    public void FromBinaryOfToBinary_GivesAnEqualProject_AndWritingItAgainGivesTheSameBytes()
    {
        VbaProject project = NewProject();
        project.Name = "Deck1";
        project.Description = "Macros \"quoted\" for the deck";
        project.HelpFile1 = "C:\\Help\\deck.chm";
        project.HelpFile2 = "C:\\Help\\deck.chm";
        project.HelpContextId = 42;
        project.References.AddRegistered("stdole", StdOle);
        project.References.AddProject("Other", "*\\CC:\\Docs\\Other.pptm", "*\\COther.pptm");

        byte[] first = project.ToBinary();
        var read = VbaProject.FromBinary(first);

        Assert.AreEqual("Deck1", read.Name);
        Assert.AreEqual(1252, read.CodePage);
        Assert.AreEqual("Macros \"quoted\" for the deck", read.Description);
        Assert.AreEqual("C:\\Help\\deck.chm", read.HelpFile1);
        Assert.AreEqual("C:\\Help\\deck.chm", read.HelpFile2);
        Assert.AreEqual(42, read.HelpContextId);
        Assert.AreEqual(1u, read.Version.Major);
        Assert.AreEqual((ushort)0, read.Version.Minor);
        AssertSameModules(project, read);
        Assert.HasCount(2, read.References);
        var registered = (VbaRegisteredReference)read.References[0];
        Assert.AreEqual("stdole", registered.Name);
        Assert.AreEqual(StdOle, registered.LibId);
        var other = (VbaProjectReference)read.References[1];
        Assert.AreEqual("Other", other.Name);
        Assert.AreEqual("*\\CC:\\Docs\\Other.pptm", other.LibIdAbsolute);
        Assert.AreEqual("*\\COther.pptm", other.LibIdRelative);

        CollectionAssert.AreEqual(first, Rebuild(read), "Read, write, read is stable.");
        CollectionAssert.AreEqual(first, read.ToBinary(), "An unchanged project is written back as it was read (FR-VBA-086).");
    }

    [TestMethod]
    [Requirement("FR-VBA-089")]
    public void ToBinary_IsDeterministic()
    {
        byte[] first = NewProject().ToBinary();
        byte[] second = NewProject().ToBinary();

        CollectionAssert.AreEqual(first, second);

        // No time in any directory entry of a new project.
        using var file = OpenedFile.Open(first);
        foreach (CfbEntry entry in file.All())
        {
            Assert.IsNull(entry.CreationTimeUtc, entry.Name);
            Assert.IsNull(entry.ModifiedTimeUtc, entry.Name);
        }
    }

    // ---- A stored project: preservation, edits and removal (FR-VBA-005, FR-VBA-044, FR-VBA-061, FR-VBA-062, SR-VBA-009) ----

    [TestMethod]
    [Requirement("FR-VBA-088")]
    [Requirement("FR-VBA-061")]
    public void FromBinary_ReadsEveryKindOfModuleReferenceAndProperty()
    {
        var project = VbaProject.FromBinary(StoredProject.Build());

        Assert.AreEqual("Stored", project.Name);
        Assert.IsTrue(project.IsLocked);
        Assert.AreEqual("A project", project.Description);
        Assert.AreEqual(0x1234_5678u, project.Version.Major);
        Assert.AreEqual((ushort)7, project.Version.Minor);
        Assert.HasCount(1, project.Constants);
        Assert.AreEqual("DEBUG", project.Constants[0].Name);
        CollectionAssert.AreEqual(
            s_storedKinds,
            project.Modules.Select(static m => m.Kind).ToArray());
        Assert.AreEqual(5, project.Modules[0].DocumentModuleCookie);
        Assert.AreEqual(StoredProject.Module1Text, project.Modules[1].SourceCode);
        Assert.IsTrue(project.Modules[2].IsPrivate);
        Assert.IsInstanceOfType<VbaControlReference>(project.References[1]);
        Assert.AreEqual(0xABCDu, ((VbaControlReference)project.References[1]).Cookie);
    }

    [TestMethod]
    [Requirement("FR-VBA-005")]
    [Requirement("SR-VBA-009")]
    [Requirement("FR-VBA-044")]
    public void ToBinary_OfAStoredProject_KeepsPreservedEntriesByteIdentical_AndDropsCachesAndSignatures()
    {
        var project = VbaProject.FromBinary(StoredProject.Build());
        project.Modules.AddStandardModule("Added");

        var sink = new RecordingDiagnosticsSink();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        using var file = OpenedFile.Open(project.ToBinary(scope));

        CollectionAssert.AreEqual(StoredProject.Lock, file.Read("PROJECTlk"));
        CollectionAssert.AreEqual(StoredProject.Host, file.Read("HostData"));
        CollectionAssert.AreEqual(StoredProject.VbaExtra, file.Read("VBA/Extra"));
        CollectionAssert.AreEqual(StoredProject.FormF, file.Read("UserForm1/f"));
        CollectionAssert.AreEqual(StoredProject.FormFrame, file.Read("UserForm1/\u0003VBFrame"));
        Assert.AreEqual(StoredProject.FormClassId, file.Root.GetStorage("UserForm1")!.ClassId);
        Assert.AreEqual(StoredProject.HostTime, file.Root.GetStream("HostData")!.ModifiedTimeUtc);

        Assert.IsNull(file.Root.GetStream("\u0005DigitalSignature"), "The signature no longer matches a rebuilt project.");
        Assert.IsNull(file.Vba.GetStream("__SRP_0"), "The host's compiled cache is not written.");
        CollectionAssert.AreEqual(s_ps3308, sink.Codes.ToArray());

        CollectionAssert.AreEqual(s_cp1252.GetBytes(StoredProject.Module1Text), Decompress(file.Read("VBA/Module1")));
        Assert.IsNotNull(file.Vba.GetStream("Added"));
    }

    [TestMethod]
    [Requirement("FR-VBA-061")]
    [Requirement("FR-VBA-062")]
    [Requirement("SR-VBA-005")]
    public void ProjectStream_OfAStoredProject_KeepsProtectionAndSectionsAndFollowsTheModules()
    {
        var project = VbaProject.FromBinary(StoredProject.Build());
        project.Modules.Remove("Class1");
        project.Modules.AddClassModule("Shape2");

        using var file = OpenedFile.Open(project.ToBinary());

        string expected =
            "ID=\"{5A3B6AFA-1234-4C56-8D9E-0123456789AB}\"\r\n"
            + "Document=ThisPresentation/&H00000005\r\n"
            + "Module=Module1\r\n"
            + "BaseClass=UserForm1\r\n"
            + "Class=Shape2\r\n"
            + "Package={AC9F2F90-E877-11CE-9F68-00AA00574A4F}\r\n"
            + "Name=\"Stored\"\r\n"
            + "HelpContextID=\"0\"\r\n"
            + "Description=\"A project\"\r\n"
            + "VersionCompatible32=\"393222000\"\r\n"
            + "CMG=\"0705D8E3D8EDDCEDDCEDDCED\"\r\n"
            + "DPB=\"94963888C84FE54FE5B01B50E59251526FE67A1CC76C84ED0DAD653FD058F324BFD9D38DED37\"\r\n"
            + "GC=\"5E5CF2C27646414741474\"\r\n"
            + "Custom=kept\r\n"
            + "\r\n"
            + HostExtender
            + "\r\n"
            + "[Workspace]\r\n"
            + "ThisPresentation=0, 0, 0, 0, C\r\n"
            + "Module1=22, 22, 1100, 700, Z\r\n";
        Assert.AreEqual(expected, Encoding.ASCII.GetString(file.Read("PROJECT")));
        Assert.IsNull(file.Vba.GetStream("Class1"), "The stream of a removed module goes with it (FR-VBA-082).");
    }

    // ---- Code pages (FR-VBA-045, FR-VBA-087) ----

    [TestMethod]
    [Requirement("FR-VBA-087")]
    [Requirement("FR-VBA-045")]
    public void ALoadedCodePage_IsKept_AndNonAsciiNamesAndSourceRoundTrip()
    {
        const string Source = "Attribute VB_Name = \"Модуль\"\r\nSub Привет()\r\n    MsgBox \"Мир\"\r\nEnd Sub\r\n";
        byte[] stored = StoredProject.BuildCyrillic(Source);

        var project = VbaProject.FromBinary(stored);
        Assert.AreEqual(1251, project.CodePage);
        Assert.AreEqual("Модуль", project.Modules.Single().Name);
        project.Modules.Single().SourceCode = Source + "' edited\r\n";

        byte[] written = project.ToBinary();
        using var file = OpenedFile.Open(written);
        List<Rec> records = Records(file);
        Assert.AreEqual((ushort)1251, BinaryPrimitives.ReadUInt16LittleEndian(records.Single(static r => r.Id == 0x0003).Data));
        CollectionAssert.AreEqual(s_cp1251.GetBytes("Модуль"), records.Single(static r => r.Id == 0x0019).Data);
        CollectionAssert.AreEqual(s_cp1251.GetBytes(Source + "' edited\r\n"), Decompress(file.Read("VBA/Модуль")));

        var reread = VbaProject.FromBinary(written);
        Assert.AreEqual("Модуль", reread.Modules.Single().Name);
        Assert.AreEqual(Source + "' edited\r\n", reread.Modules.Single().SourceCode);
    }

    [TestMethod]
    [Requirement("FR-VBA-045")]
    public void SourceWithACharacterTheCodePageCannotEncode_FailsWithPS3305NamingTheModule()
    {
        VbaProject project = NewProject();

        // U+0100 has a best-fit mapping to 'A' in Windows-1252; the writer must not use it.
        project.Modules[0].SourceCode = Module1Source + "' \u0100\r\n";

        var sink = new RecordingDiagnosticsSink();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        FeatureNotSupportedException exception = Assert.ThrowsExactly<FeatureNotSupportedException>(() => project.ToBinary(scope));

        Assert.AreEqual("PS3305", exception.Code.ToString());
        Assert.Contains("Module1", exception.Message, StringComparison.Ordinal);
        Assert.Contains("U+0100", exception.Message, StringComparison.Ordinal);
        CollectionAssert.AreEqual(s_ps3305, sink.Codes.ToArray());
    }

    [TestMethod]
    [Requirement("FR-VBA-045")]
    public void AModuleNameTheCodePageCannotEncode_FailsWithPS3305()
    {
        var project = new VbaProject();
        project.Modules.AddStandardModule("Ωmega");

        FeatureNotSupportedException exception = Assert.ThrowsExactly<FeatureNotSupportedException>(() => project.ToBinary());

        Assert.AreEqual("PS3305", exception.Code.ToString());
        Assert.Contains("Ωmega", exception.Message, StringComparison.Ordinal);
    }

    [TestMethod]
    [Requirement("FR-VBA-087")]
    public void ADescriptionOutsideTheCodePage_KeepsItsExactTextInTheUnicodeRecord()
    {
        VbaProject project = NewProject();
        project.Description = "Ωmega";

        byte[] written = project.ToBinary();

        using var file = OpenedFile.Open(written);
        List<Rec> records = Records(file);
        CollectionAssert.AreEqual(Encoding.ASCII.GetBytes("?mega"), records.Single(static r => r.Id == 0x0005).Data);
        Assert.AreEqual("Ωmega", Encoding.Unicode.GetString(records.Single(static r => r.Id == 0x0040).Data));
        Assert.AreEqual("Ωmega", VbaProject.FromBinary(written).Description);
    }

    // ---- Lazily opened projects and bad input ----

    [TestMethod]
    [Requirement("FR-VBA-088")]
    public void ToBinary_OfALazilyOpenedProject_ReadsItsStoredModulesFirst()
    {
        var sink = new RecordingDiagnosticsSink();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        using var reader = new VbaProjectReader(new MemorySource(StoredProject.Build()), scope);
        VbaProject project = reader.GetProject()!;
        Assert.IsNull(project.Loaded, "The lazy path maps the compound file only.");

        using var file = OpenedFile.Open(VbaProjectWriter.Write(project, scope));

        CollectionAssert.AreEqual(s_cp1252.GetBytes(StoredProject.Module1Text), Decompress(file.Read("VBA/Module1")));
        Assert.IsNotNull(project.Loaded, "Rebuilding reads the stored project in full.");
        Assert.HasCount(4, project.Modules);
    }

    [TestMethod]
    public void FromBinary_OfACompoundFileWithoutAProject_FailsAsCorrupt()
    {
        using var empty = CompoundFile.Create();
        empty.Root.AddStream("Other").SetContent(B(1, 2, 3));
        using var output = new MemoryStream();
        using (var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null)))
        {
            empty.Save(output, new CfbWriteOptions(), scope);
        }

        CorruptDocumentException noProject = Assert.ThrowsExactly<CorruptDocumentException>(() => VbaProject.FromBinary(output.ToArray()));
        Assert.AreEqual("PS3303", noProject.Code.ToString());
        Assert.ThrowsExactly<CorruptDocumentException>(() => VbaProject.FromBinary(new byte[600]));
    }

    [TestMethod]
    [Requirement("FR-VBA-184")]
    public void DamagedProjects_FailOnlyAsCorruptOrOverLimit_AndWhatReadsAlsoWrites()
    {
        byte[] good = StoredProject.Build();
        var random = new Random(3304);
        int read = 0;
        for (int iteration = 0; iteration < 400; iteration++)
        {
            byte[] damaged = (byte[])good.Clone();
            for (int flips = 0; flips < 4; flips++)
            {
                damaged[random.Next(damaged.Length)] = (byte)random.Next(256);
            }

            VbaProject project;
            try
            {
                project = VbaProject.FromBinary(damaged);
            }
            catch (Exception exception) when (exception is CorruptDocumentException or ResourceLimitExceededException)
            {
                continue;
            }

            read++;
            try
            {
                byte[] written = Rebuild(project);
                CollectionAssert.AreEqual(written, Rebuild(VbaProject.FromBinary(written)), "iteration " + iteration);
            }
            catch (FeatureNotSupportedException exception)
            {
                // A damaged name or source can decode to a character the code page has no byte for.
                Assert.AreEqual("PS3305", exception.Code.ToString());
            }
            catch (InvalidOperationException exception)
            {
                // A damaged entry name that the compound file reader tolerates and its writer refuses (FR-PKG-364).
                Assert.IsInstanceOfType<ArgumentException>(exception.InnerException);
            }
        }

        Assert.IsGreaterThan(0, read);
    }

    // ---- Helpers ----

    // Always rebuilds the project source-only, as ToBinary does for an edited one; ToBinary copies an unchanged project verbatim.
    private static byte[] Rebuild(VbaProject project)
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null));
        return VbaProjectWriter.Write(project, scope);
    }

    private static VbaProject NewProject()
    {
        var project = new VbaProject();
        project.Modules.AddStandardModule("Module1").SourceCode = Module1Source;
        project.Modules.AddClassModule("Class1");
        return project;
    }

    private static void AssertSameModules(VbaProject expected, VbaProject actual)
    {
        Assert.HasCount(expected.Modules.Count, actual.Modules);
        for (int i = 0; i < expected.Modules.Count; i++)
        {
            Assert.AreEqual(expected.Modules[i].Name, actual.Modules[i].Name);
            Assert.AreEqual(expected.Modules[i].Kind, actual.Modules[i].Kind);
            Assert.AreEqual(expected.Modules[i].SourceCode, actual.Modules[i].SourceCode);
            Assert.AreEqual(expected.Modules[i].IsPrivate, actual.Modules[i].IsPrivate);
        }
    }

    private static byte[] Decompress(byte[] compressed)
    {
        using VbaDecompressedBuffer buffer = VbaDecompressor.Decompress(compressed);
        return buffer.Span.ToArray();
    }

    private static uint U32(Rec record)
    {
        return BinaryPrimitives.ReadUInt32LittleEndian(record.Data);
    }

    // Walks the decompressed dir stream: id, size, data; PROJECTVERSION carries six bytes after its size of 4.
    private static List<Rec> Records(OpenedFile file)
    {
        byte[] dir = Decompress(file.Read("VBA/dir"));
        var records = new List<Rec>();
        int position = 0;
        while (position < dir.Length)
        {
            ushort id = BinaryPrimitives.ReadUInt16LittleEndian(dir.AsSpan(position));
            int size = (int)BinaryPrimitives.ReadUInt32LittleEndian(dir.AsSpan(position + 2));
            if (id == 0x0009)
            {
                size = 6;
            }

            records.Add(new Rec(id, dir[(position + 6)..(position + 6 + size)]));
            position += 6 + size;
        }

        Assert.AreEqual(dir.Length, position);
        return records;
    }

    private static byte[] Cat(params byte[][] parts)
    {
        return [.. parts.SelectMany(static part => part)];
    }

    private static byte[] B(params byte[] bytes)
    {
        return bytes;
    }

    private sealed record Rec(ushort Id, byte[] Data);

    // A written project opened with the compound file reader.
    private sealed class OpenedFile : IDisposable
    {
        private readonly OperationScope _scope;
        private readonly MemoryStream _stream;
        private readonly CompoundFile _file;

        private OpenedFile(byte[] bytes)
        {
            _scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null));
            _stream = new MemoryStream(bytes, writable: false);
            _file = CompoundFile.Open(_stream, _scope);
        }

        internal CfbStorage Root => _file.Root;

        internal CfbStorage Vba => _file.Root.GetStorage("VBA")!;

        internal static OpenedFile Open(byte[] bytes)
        {
            return new OpenedFile(bytes);
        }

        internal byte[] Read(string path)
        {
            string[] parts = path.Split('/');
            CfbStorage storage = Root;
            for (int i = 0; i < parts.Length - 1; i++)
            {
                storage = storage.GetStorage(parts[i]) ?? throw new AssertFailedException("No storage " + parts[i]);
            }

            CfbStreamEntry stream = storage.GetStream(parts[^1]) ?? throw new AssertFailedException("No stream " + path);
            using Stream content = stream.OpenRead();
            var copy = new MemoryStream();
            content.CopyTo(copy);
            return copy.ToArray();
        }

        internal IEnumerable<CfbEntry> All()
        {
            var pending = new Stack<CfbStorage>();
            pending.Push(Root);
            while (pending.Count > 0)
            {
                foreach (CfbEntry entry in pending.Pop().Entries)
                {
                    yield return entry;
                    if (entry is CfbStorage storage)
                    {
                        pending.Push(storage);
                    }
                }
            }
        }

        public void Dispose()
        {
            _file.Dispose();
            _stream.Dispose();
            _scope.Dispose();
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

    // Stored projects built from literal records ([MS-OVBA] 2.3.4.2), streams and storages, as a host would have saved them.
    internal static class StoredProject
    {
        internal const string Module1Text = "Attribute VB_Name = \"Module1\"\r\nSub Main()\r\nEnd Sub\r\n";
        internal const string DocumentText = "Attribute VB_Name = \"ThisPresentation\"\r\n";
        internal const string ClassText = "Attribute VB_Name = \"Class1\"\r\nAttribute VB_Exposed = False\r\n";
        internal const string FormText = "Attribute VB_Name = \"UserForm1\"\r\n";

        internal static readonly byte[] Lock = [1, 2, 3, 4];
        internal static readonly byte[] Host = [9, 8, 7];
        internal static readonly byte[] VbaExtra = [0x55, 0x66];
        internal static readonly byte[] FormF = [0x10, 0x20, 0x30];
        internal static readonly byte[] FormFrame = Encoding.ASCII.GetBytes("VERSION 5.00\r\nBegin {C62A69F0-16DC-11CE-9E98-00AA00574A4F} UserForm1\r\nEnd\r\n");
        internal static readonly Guid FormClassId = new("C62A69F0-16DC-11CE-9E98-00AA00574A4F");
        internal static readonly DateTime HostTime = new(2024, 5, 6, 7, 8, 9, DateTimeKind.Utc);

        private const string ProjectText =
            "ID=\"{5A3B6AFA-1234-4C56-8D9E-0123456789AB}\"\r\n"
            + "Document=ThisPresentation/&H00000005\r\n"
            + "Module=Module1\r\n"
            + "Class=Class1\r\n"
            + "BaseClass=UserForm1\r\n"
            + "Package={AC9F2F90-E877-11CE-9F68-00AA00574A4F}\r\n"
            + "Name=\"Stored\"\r\n"
            + "HelpContextID=\"0\"\r\n"
            + "Description=\"A project\"\r\n"
            + "VersionCompatible32=\"393222000\"\r\n"
            + "CMG=\"0705D8E3D8EDDCEDDCEDDCED\"\r\n"
            + "DPB=\"94963888C84FE54FE5B01B50E59251526FE67A1CC76C84ED0DAD653FD058F324BFD9D38DED37\"\r\n"
            + "GC=\"5E5CF2C27646414741474\"\r\n"
            + "Custom=kept\r\n"
            + "\r\n"
            + HostExtender
            + "\r\n"
            + "[Workspace]\r\n"
            + "ThisPresentation=0, 0, 0, 0, C\r\n"
            + "Module1=22, 22, 1100, 700, Z\r\n"
            + "Class1=44, 44, 1100, 700, Z\r\n";

        private static readonly string[] s_streams = ["ThisPresentation", "Module1", "Class1", "UserForm1"];

        internal static byte[] Build()
        {
            byte[] dir = Cat(
                Rec(0x0001, U32(3)),
                Rec(0x0002, U32(0x409)),
                Rec(0x0014, U32(0x409)),
                Rec(0x0003, U16(1252)),
                Rec(0x0004, A("Stored")),
                Rec(0x0005, A("A project")),
                Rec(0x0040, W("A project")),
                Rec(0x0006, []),
                Rec(0x003D, []),
                Rec(0x0007, U32(0)),
                Rec(0x0008, U32(0)),
                Cat(U16(0x0009), U32(4), U32(0x1234_5678), U16(7)),
                Rec(0x000C, A("DEBUG = 1")),
                Rec(0x003C, W("DEBUG = 1")),
                Rec(0x0016, A("stdole")),
                Rec(0x003E, W("stdole")),
                Rec(0x000D, Cat(U32((uint)StdOle.Length), A(StdOle), U32(0), U16(0))),
                Rec(0x0016, A("MSForms")),
                Rec(0x003E, W("MSForms")),
                Rec(0x002F, Cat(U32(5), A("*\\G{}"), U32(0), U16(0))),
                Rec(0x0030, Cat(U32(5), A("*\\G{}"), U32(0), U16(0), new Guid("0D452EE1-E08F-101A-852E-02608C4D0BB4").ToByteArray(), U32(0xABCD))),
                Rec(0x000F, U16(4)),
                Rec(0x0013, U16(0xB2C1)),
                Module("ThisPresentation", 0x0022, false),
                Module("Module1", 0x0021, false),
                Module("Class1", 0x0022, true),
                Module("UserForm1", 0x0022, false),
                Rec(0x0010, []));

            using var file = CompoundFile.Create();
            CfbStorage vba = file.Root.AddStorage("VBA");
            vba.AddStream("dir").SetContent(VbaCompressor.Compress(dir));
            vba.AddStream("_VBA_PROJECT").SetContent(B(0xCC, 0x61, 0xB2, 0x00, 0x00, 0x03, 0x00, 0x77, 0x77));
            vba.AddStream("__SRP_0").SetContent(B(0xEE, 0xEE));
            vba.AddStream("Extra").SetContent(VbaExtra);
            string[] sources = [DocumentText, Module1Text, ClassText, FormText];
            for (int i = 0; i < s_streams.Length; i++)
            {
                // A PerformanceCache of three bytes in front of the source, as MODULEOFFSET 3 says.
                vba.AddStream(s_streams[i]).SetContent(Cat([0xAA, 0xBB, 0xCC], VbaCompressor.Compress(A(sources[i]))));
            }

            file.Root.AddStream("PROJECT").SetContent(A(ProjectText));
            file.Root.AddStream("PROJECTwm").SetContent(B(0, 0));
            file.Root.AddStream("PROJECTlk").SetContent(Lock);
            CfbStreamEntry host = file.Root.AddStream("HostData");
            host.SetContent(Host);
            host.ModifiedTimeUtc = HostTime;
            file.Root.AddStream("\u0005DigitalSignature").SetContent(B(0x30, 0x82));
            CfbStorage form = file.Root.AddStorage("UserForm1");
            form.ClassId = FormClassId;
            form.AddStream("\u0003VBFrame").SetContent(FormFrame);
            form.AddStream("f").SetContent(FormF);
            form.AddStream("o").SetContent(B());
            return Save(file);
        }

        internal static byte[] BuildCyrillic(string source)
        {
            Encoding cp = s_cp1251;
            byte[] name = cp.GetBytes("Модуль");
            byte[] dir = Cat(
                Rec(0x0001, U32(1)),
                Rec(0x0003, U16(1251)),
                Rec(0x0004, A("VBAProject")),
                Rec(0x000F, U16(1)),
                Rec(0x0013, U16(0xFFFF)),
                Rec(0x0019, name),
                Rec(0x001A, name),
                Rec(0x0032, W("Модуль")),
                Rec(0x0031, U32(0)),
                Rec(0x0021, []),
                Rec(0x002B, []),
                Rec(0x0010, []));

            using var file = CompoundFile.Create();
            CfbStorage vba = file.Root.AddStorage("VBA");
            vba.AddStream("dir").SetContent(VbaCompressor.Compress(dir));
            vba.AddStream("Модуль").SetContent(VbaCompressor.Compress(cp.GetBytes(source)));
            file.Root.AddStream("PROJECT").SetContent(Cat(A("ID=\"{00000000-0000-0000-0000-000000000000}\"\r\nModule="), name, A("\r\nName=\"VBAProject\"\r\n")));
            return Save(file);
        }

        private static byte[] Module(string name, ushort type, bool isPrivate)
        {
            return Cat(
                Rec(0x0019, A(name)),
                Rec(0x0047, W(name)),
                Rec(0x001A, A(name)),
                Rec(0x0032, W(name)),
                Rec(0x001C, []),
                Rec(0x0048, []),
                Rec(0x0031, U32(3)),
                Rec(0x001E, U32(0)),
                Rec(0x002C, U16(0xFFFF)),
                Rec(type, []),
                isPrivate ? Rec(0x0028, []) : [],
                Rec(0x002B, []));
        }

        private static byte[] Save(CompoundFile file)
        {
            using var output = new MemoryStream();
            using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null));
            file.Save(output, new CfbWriteOptions(), scope);
            return output.ToArray();
        }

        private static byte[] Rec(ushort id, byte[] data)
        {
            return Cat(U16(id), U32((uint)data.Length), data);
        }

        private static byte[] A(string text)
        {
            return Encoding.ASCII.GetBytes(text);
        }

        private static byte[] W(string text)
        {
            return Encoding.Unicode.GetBytes(text);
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
    }
}
