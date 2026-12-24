// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text;
using PowerSharp.Objects;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security;
using PowerSharp.Security.Risk;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Ppt.Ole;
using PowerSharp.Tests.Pictures;

namespace PowerSharp.Tests.Security.Risk;

/// <summary>
/// Tests of <see cref="OleRiskClassifier"/> (T32.12.02, FR-SEC-210, FR-SEC-211). The programs and scripts are a signature or a name with harmless bytes behind it.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SEC-210")]
[Requirement("FR-SEC-211")]
public sealed class OleRiskClassifierTests
{
    private const OleRiskFlags UnknownArchive = OleRiskFlags.Archive | OleRiskFlags.NotFullyChecked;

    private static readonly Guid s_package = new("0003000C-0000-0000-C000-000000000046");
    private static readonly Guid s_excel = new("00020820-0000-0000-C000-000000000046");

    private static OleRiskFlags Classify(byte[] content)
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null));
        OleRiskFlags flags = OleRiskClassifier.Classify(new MemoryStream(content, writable: false), scope, out int read);
        Assert.IsLessThanOrEqualTo(OleRiskClassifier.MaxPayloadBytes, read);
        return flags;
    }

    private static byte[] Package(string name, byte[] data)
    {
        return ObjectRecords.Cfb(s_package, (Ole10NativeStream.Name, Ole10NativeStream.Write(name, data)));
    }

    private static byte[] Zip(params (string Name, string Text)[] entries)
    {
        var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach ((string name, string text) in entries)
            {
                using var writer = new StreamWriter(zip.CreateEntry(name).Open());
                writer.Write(text);
            }
        }

        return stream.ToArray();
    }

    private static string Types(string? extra = null)
    {
        return "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Default Extension=\"xml\" ContentType=\"application/xml\"/>"
            + (extra is null ? string.Empty : "<Override PartName=\"/word/data.xyz\" ContentType=\"" + extra + "\"/>") + "</Types>";
    }

    private static byte[] Document(string? extraType = null, params (string Name, string Text)[] more)
    {
        return Zip([("[Content_Types].xml", Types(extraType)), ("_rels/.rels", "<Relationships/>"), ("word/document.xml", "<w/>"), .. more]);
    }

    private static byte[] Storage(params string[] path)
    {
        using var file = CompoundFile.Create();
        file.Root.ClassId = s_excel;
        file.Root.AddStream("Workbook").SetContent(new byte[5000]);
        CfbStorage storage = file.Root;
        foreach (string name in path)
        {
            storage = storage.AddStorage(name);
        }

        return ObjectRecords.Save(file);
    }

    [TestMethod]
    [DataRow("4D5A900003000000")]
    [DataRow("7F454C4602010100")]
    [DataRow("FEEDFACE00000007")]
    [DataRow("CFFAEDFE07000001")]
    [DataRow("CAFEBABE00000034")]
    public void AProgram_IsExecutable_WhateverItsName(string signature)
    {
        byte[] program = [.. Convert.FromHexString(signature), .. new byte[100]];

        Assert.AreEqual(OleRiskFlags.Executable, Classify(program));
        Assert.AreEqual(OleRiskFlags.Executable, Classify(Package("notes.txt", program)));
    }

    [TestMethod]
    [DataRow("a.js")]
    [DataRow("a.JSE")]
    [DataRow("a.vbs")]
    [DataRow("a.vbe")]
    [DataRow("a.wsf")]
    [DataRow("a.wsh")]
    [DataRow("a.ps1")]
    [DataRow("a.psm1")]
    [DataRow("a.bat")]
    [DataRow("a.cmd")]
    [DataRow("a.hta")]
    [DataRow("a.scr")]
    [DataRow("a.com")]
    [DataRow("a.cpl")]
    [DataRow("a.msi")]
    [DataRow("a.msp")]
    [DataRow("a.jar")]
    [DataRow("a.reg")]
    [DataRow("report.pdf.js")]
    [DataRow("a.js. .")]
    [DataRow("a.js:zone")]
    [DataRow("a.j\u200Es\u202E")]
    public void AScriptName_IsScript(string name)
    {
        Assert.AreEqual(OleRiskFlags.Script, Classify(Package(name, "text"u8.ToArray())), name);
    }

    [TestMethod]
    [DataRow("a.lnk")]
    [DataRow("a.url")]
    [DataRow("a.scf")]
    public void AShortcutName_IsShortcut(string name)
    {
        Assert.AreEqual(OleRiskFlags.Shortcut, Classify(Package(name, "text"u8.ToArray())));
    }

    [TestMethod]
    public void AShellLink_IsShortcut_WhateverItsName()
    {
        byte[] link = [.. Convert.FromHexString("4C0000000114020000000000C000000000000046"), .. new byte[60]];

        Assert.AreEqual(OleRiskFlags.Shortcut, Classify(Package("notes.txt", link)));
    }

    [TestMethod]
    public void EveryNameOfAPackageCounts()
    {
        // The ANSI names and the Unicode names are written with the same length, so one of them can be exchanged in place.
        byte[] stream = Ole10NativeStream.Write("a.txt", "text"u8.ToArray());
        foreach (byte[] name in (byte[][])["a.txt"u8.ToArray(), Encoding.Unicode.GetBytes("a.txt")])
        {
            int found = 0;
            for (int at = stream.AsSpan().IndexOf(name); at >= 0;)
            {
                byte[] changed = [.. stream];
                (name.Length == 5 ? "a.vbs"u8.ToArray() : Encoding.Unicode.GetBytes("a.vbs")).CopyTo(changed, at);
                Assert.AreEqual(OleRiskFlags.Script, Classify(ObjectRecords.Cfb(s_package, (Ole10NativeStream.Name, changed))), "name at " + at);
                found++;
                int next = stream.AsSpan(at + 1).IndexOf(name);
                at = next < 0 ? -1 : at + 1 + next;
            }

            Assert.AreEqual(3, found);
        }
    }

    [TestMethod]
    [DataRow("526172211A0700CF")]
    [DataRow("377ABCAF271C0004")]
    [DataRow("4D53434600000000")]
    public void AnArchiveSignature_IsArchive(string signature)
    {
        Assert.AreEqual(OleRiskFlags.Archive, Classify(Package("data.bin", [.. Convert.FromHexString(signature), .. new byte[40]])));
    }

    [TestMethod]
    public void AZipFile_IsArchive_AndADocumentIsNot()
    {
        Assert.AreEqual(OleRiskFlags.Archive, Classify(Package("data.zip", Zip(("a.txt", "text")))));
        Assert.AreEqual(OleRiskFlags.Archive, Classify(Zip()), "An empty archive.");
        Assert.AreEqual(OleRiskFlags.None, Classify(Document()));
        Assert.AreEqual(OleRiskFlags.None, Classify(Package("letter.docx", Document())));
        Assert.AreEqual(OleRiskFlags.None, Classify(Zip(("mimetype", "x"), ("content.xml", "<x/>"), ("META-INF/manifest.xml", "<x/>"))));
        Assert.AreEqual(OleRiskFlags.Archive, Classify(Document(null, ("word/run.js", "text"))), "A script between the parts of a document.");
        Assert.AreEqual(OleRiskFlags.Archive, Classify(Zip(("[Content_Types].xml", Types()), ("a.txt", "text"))), "A name alone makes no document.");
    }

    [TestMethod]
    public void ADocumentWithMacros_IsMacroEnabled()
    {
        Assert.AreEqual(OleRiskFlags.MacroEnabledDocument, Classify(Document(null, ("word/vbaProject.bin", "x"))));
        Assert.AreEqual(OleRiskFlags.MacroEnabledDocument, Classify(Document("application/vnd.ms-office.vbaProject", ("word/data.xyz", "x"))), "The part has another name.");
        Assert.AreEqual(OleRiskFlags.None, Classify(Document("application/vnd.ms-excel.sheet.binary.macroEnabled.main")), "A binary workbook without a project.");
        Assert.AreEqual(OleRiskFlags.MacroEnabledDocument, Classify(ObjectRecords.Cfb(s_excel, ("Package", Document(null, ("word/vbaProject.bin", "x"))))));
        Assert.AreEqual(
            OleRiskFlags.MacroEnabledDocument, Classify(Zip(("mimetype", "x"), ("content.xml", "<x/>"), ("META-INF/manifest.xml", "<x/>"), ("Basic/script-lc.xml", "<x/>"))));
    }

    [TestMethod]
    public void ACompoundDocumentWithAVbaStorage_IsMacroEnabled()
    {
        Assert.AreEqual(OleRiskFlags.None, Classify(Storage()));
        Assert.AreEqual(OleRiskFlags.None, Classify(Storage("ObjectPool")));
        Assert.AreEqual(OleRiskFlags.MacroEnabledDocument, Classify(Storage("Macros", "VBA")));
        Assert.AreEqual(OleRiskFlags.MacroEnabledDocument, Classify(Storage("_VBA_PROJECT_CUR", "VBA")));
        Assert.AreEqual(OleRiskFlags.MacroEnabledDocument, Classify(Package("old.xls", Storage("Macros", "VBA"))));
    }

    [TestMethod]
    [DataRow("file:///C:/data/book.xlsx", OleRiskFlags.None)]
    [DataRow("file:///C:/data/book.xlsx!Sheet1!R1C1", OleRiskFlags.None)]
    [DataRow("\\\\server\\share\\book.xlsx", OleRiskFlags.None)]
    [DataRow("book.xlsx", OleRiskFlags.None)]
    [DataRow("https://example.com", OleRiskFlags.None)]
    [DataRow("https://example.com/a.docx?x=b.js", OleRiskFlags.None)]
    [DataRow("https://example.com/a%2Ejs", OleRiskFlags.Script)]
    [DataRow("\\\\server\\share\\run.hta", OleRiskFlags.Script)]
    [DataRow("file:///C:/a.lnk!x", OleRiskFlags.Shortcut)]
    public void ALink_IsLinkedToExternalPath(string target, OleRiskFlags name)
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null));

        Assert.AreEqual(OleRiskFlags.LinkedToExternalPath | name, OleRiskClassifier.Classify(new LinkedOle(new Uri(target, UriKind.RelativeOrAbsolute), false), scope));
    }

    [TestMethod]
    public void ALinkIntoTheDocument_IsNone()
    {
        Assert.AreEqual(OleRiskFlags.None, OleRiskClassifier.ClassifyLink("#Slide1"));
        Assert.AreEqual(OleRiskFlags.None, OleRiskClassifier.ClassifyLink(string.Empty));
    }

    [TestMethod]
    public void HarmlessContent_IsNone()
    {
        Assert.AreEqual(OleRiskFlags.None, Classify([]));
        Assert.AreEqual(OleRiskFlags.None, Classify("M"u8.ToArray()));
        Assert.AreEqual(OleRiskFlags.None, Classify("%PDF-1.7"u8.ToArray()));
        Assert.AreEqual(OleRiskFlags.None, Classify(Package("readme.txt", "text"u8.ToArray())));
        Assert.AreEqual(OleRiskFlags.None, Classify(Package("js", "text"u8.ToArray())), "A name without an extension.");
        Assert.AreEqual(OleRiskFlags.None, Classify(ObjectRecords.Cfb(s_excel, ("CONTENTS", "%PDF-1.7"u8.ToArray()))));
    }

    [TestMethod]
    [Requirement("FR-SEC-212")]
    public void WhatCannotBeExamined_IsNeverNone()
    {
        byte[] storage = Storage();
        Assert.AreEqual(OleRiskFlags.NotFullyChecked, Classify(storage[..600]), "A cut compound file.");
        Assert.AreEqual(OleRiskFlags.NotFullyChecked, Classify(ObjectRecords.Cfb(s_excel, ("EncryptedPackage", new byte[10]))));
        Assert.AreEqual(OleRiskFlags.NotFullyChecked, Classify(ObjectRecords.Cfb(s_excel, ("PowerPoint Document", new byte[10]))));
        Assert.AreEqual(OleRiskFlags.NotFullyChecked, Classify(ObjectRecords.Cfb(s_package, (Ole10NativeStream.Name, new byte[10]))), "A package that cannot be read.");
        Assert.AreEqual(UnknownArchive, Classify("PK\u0003\u0004 and no more"u8.ToArray()));

        byte[] bomb = Document(null, ("word/x.xml", new string('x', 100)));
        bomb[bomb.AsSpan().LastIndexOf("PK\u0005\u0006"u8) + 10]--;
        Assert.AreEqual(UnknownArchive, Classify(bomb), "The numbers of entries differ.");
        Assert.AreEqual(OleRiskFlags.NotFullyChecked, Classify(Zip(("[Content_Types].xml", "no xml"), ("_rels/.rels", "x"))));
    }

    [TestMethod]
    [Requirement("FR-SEC-212")]
    public void ALargePayload_IsReadWithinTheBudget()
    {
        // The file allocation table of 20 MB alone has 160 KB.
        byte[] large = ObjectRecords.Cfb(s_package, (Ole10NativeStream.Name, Ole10NativeStream.Write("a.txt", new byte[20_000_000])));
        Assert.AreEqual(OleRiskFlags.NotFullyChecked, Classify(large));

        // One of a megabyte fits, and a large archive needs only its directory.
        Assert.AreEqual(OleRiskFlags.Script, Classify(Package("a.js", new byte[1_000_000])));
        byte[] noise = new byte[3_000_000];
        new Random(7).NextBytes(noise);
        Assert.AreEqual(OleRiskFlags.None, Classify(Document(null, ("word/media.xml", Convert.ToBase64String(noise)))));

        (string, string)[] many = [.. Enumerable.Range(0, 2000).Select(static i => ("folder/file" + i + ".txt", "x"))];
        Assert.AreEqual(UnknownArchive, Classify(Zip(many)));
    }

    [TestMethod]
    public void ContentTypesThatInflateWithoutEnd_AreNotRead()
    {
        Assert.AreEqual(OleRiskFlags.NotFullyChecked, Classify(Zip(("[Content_Types].xml", "<Types>" + new string(' ', 3_000_000) + "</Types>"), ("_rels/.rels", "x"))));
    }

    [TestMethod]
    public void Cancelled_StopsWithOperationCanceled()
    {
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null), cancellation: cancelled.Token);

        Assert.ThrowsExactly<OperationCanceledException>(() => OleRiskClassifier.Classify(new MemoryStream([1]), scope, out _));
    }

    [TestMethod]
    public void DataOfAPresentation_IsClassified()
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[6]);
        OleObjectFrame frame = slide.Shapes.Shapes.AddOleObject(new OleEmbeddingRequest("text"u8.ToArray(), "run.vbs"), PictureDeck.Box(0, 0, 914_400, 914_400));
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null));

        Assert.AreEqual(OleRiskFlags.Script, OleRiskClassifier.Classify(frame.Source, scope));
    }
}
