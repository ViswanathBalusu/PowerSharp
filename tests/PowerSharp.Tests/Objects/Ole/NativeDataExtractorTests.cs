// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Objects;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Objects.Ole;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MED-113")]
[Requirement("FR-MED-116")]
public sealed class NativeDataExtractorTests
{
    private static byte[] Compound(Guid classId, params (string Name, byte[] Content)[] streams)
    {
        using var file = CompoundFile.Create();
        file.Root.ClassId = classId;
        foreach ((string name, byte[] content) in streams)
        {
            file.Root.AddStream(name).SetContent(content);
        }

        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Callback(static _ => DiagnosticAction.Continue)));
        using var output = new MemoryStream();
        file.Save(output, new CfbWriteOptions(), scope);
        return output.ToArray();
    }

    private static OleEmbeddedData Data(Presentation presentation, byte[] bytes, OleDataKind kind, string? progId, string? name, string? contentType = null)
    {
        return new OleEmbeddedData(presentation.Blobs.Add(new MemoryStream(bytes)), kind) { ProgId = progId, ObjectName = name, ContentType = contentType, Home = presentation };
    }

    private static byte[] Native(OleEmbeddedData data)
    {
        using Stream stream = data.OpenNativeData();
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    [TestMethod]
    public void Ooxml_IsThePackageItself()
    {
        using var presentation = Presentation.Create();
        OleEmbeddedData data = Data(presentation, "PK\u0003\u0004rest"u8.ToArray(), OleDataKind.OoxmlPackage, "Excel.Sheet.12", "Book", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");

        Assert.AreEqual(("Book.xlsx", "xlsx", OleDataKind.OoxmlPackage), (data.FileName, data.FileExtension, data.Kind));
        CollectionAssert.AreEqual("PK\u0003\u0004rest"u8.ToArray(), Native(data));
    }

    [TestMethod]
    public void Package_IsTheFileNamedByTheCleanedLabel()
    {
        using var presentation = Presentation.Create();
        byte[] package = Compound(new Guid("0003000C-0000-0000-C000-000000000046"), ("\u0001Ole10Native", Ole10NativeStreamTests.Package(@"..\..\evil:name.txt", [5, 6, 7], withUnicode: false)));
        OleEmbeddedData data = Data(presentation, package, OleDataKind.CompoundFile, "Package", "Object");

        Assert.AreEqual(("evilname.txt", OleDataKind.CompoundFile, (Guid?)new Guid("0003000C-0000-0000-C000-000000000046")), (data.FileName, data.Kind, data.ClassId));
        Assert.AreEqual(3, data.Package!.DataLength);
        CollectionAssert.AreEqual(new byte[] { 5, 6, 7 }, Native(data));
    }

    [TestMethod]
    [DataRow("AcroExch.Document.DC", "Doc.pdf", true)]
    [DataRow("Excel.Sheet.8", "Doc.xls", false)]
    [DataRow("Word.Document.8", "Doc.doc", false)]
    [DataRow("PowerPoint.Show.8", "Doc.ppt", false)]
    [DataRow("Some.Thing", "Doc.bin", false)]
    public void CompoundFile_FollowsTheTable(string progId, string fileName, bool isStream)
    {
        using var presentation = Presentation.Create();
        byte[] content = Encoding.ASCII.GetBytes(new string('x', 5000));
        byte[] compound = Compound(Guid.Empty, ("CONTENTS", content));
        OleEmbeddedData data = Data(presentation, compound, OleDataKind.CompoundFile, progId, "Doc");

        Assert.AreEqual(fileName, data.FileName);
        CollectionAssert.AreEqual(isStream ? content : compound, Native(data));
    }

    [TestMethod]
    public void DamagedCompoundFile_IsUnknownAndKeptAsItIs()
    {
        using var presentation = Presentation.Create();
        byte[] damaged = [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1, 1, 2, 3];
        OleEmbeddedData data = Data(presentation, damaged, OleDataKind.CompoundFile, "Package", "a/b");

        Assert.AreEqual((OleDataKind.Unknown, "b.bin", (Guid?)null, (OlePackageInfo?)null), (data.Kind, data.FileName, data.ClassId, data.Package));
        CollectionAssert.AreEqual(damaged, Native(data));
    }

    [TestMethod]
    [DataRow(null, "object")]
    [DataRow("..", "object")]
    [DataRow("a\u202Etxt.exe\0", "atxt.exe")]
    [DataRow("/etc/passwd", "passwd")]
    public void Sanitize_DropsPathsAndHiddenCharacters(string? text, string expected)
    {
        Assert.AreEqual(expected, NativeDataExtractor.Sanitize(text));
    }
}
