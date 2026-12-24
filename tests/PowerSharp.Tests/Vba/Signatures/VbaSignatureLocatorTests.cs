// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using PowerSharp.Formats;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Ppt.Ole;
using PowerSharp.Tests.Security.Signatures;
using PowerSharp.Vba;
using PowerSharp.Tests.Vba.Writer;

namespace PowerSharp.Tests.Vba.Signatures;

/// <summary>
/// Tests of <see cref="VbaSignatureSet"/> and of what a save does with the signatures of a VBA project (T33.07.01, T33.07.03). The signatures are bytes without
/// a meaning: nothing here verifies them.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-VBA-120")]
[Requirement("FR-VBA-121")]
[Requirement("FR-VBA-124")]
public sealed class VbaSignatureLocatorTests
{
    private const string Rels = "ppt/_rels/vbaProject.bin.rels";

    private static readonly (VbaSignatureScheme Scheme, string Stream, string Part, string Relationship, string ContentType, byte[] Bytes)[] s_schemes =
    [
        (VbaSignatureScheme.Legacy, "\u0005DigitalSignature", "vbaProjectSignature.bin",
            "http://schemas.microsoft.com/office/2006/relationships/vbaProjectSignature", "application/vnd.ms-office.vbaProjectSignature", [1, 2, 3]),
        (VbaSignatureScheme.Agile, "\u0005DigitalSignatureEx", "vbaProjectSignatureAgile.bin",
            "http://schemas.microsoft.com/office/2014/relationships/vbaProjectSignatureAgile", "application/vnd.ms-office.vbaProjectSignatureAgile", [4, 5, 6, 7]),
        (VbaSignatureScheme.V3, "\u0005DigitalSignatureExt", "vbaProjectSignatureV3.bin",
            "http://schemas.microsoft.com/office/2020/07/relationships/vbaProjectSignatureV3", "application/vnd.ms-office.vbaProjectSignatureV3", [8, 9]),
    ];

    private static byte[] Project(bool isSigned = true)
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null));
        using var file = CompoundFile.Open(new MemoryStream(VbaProjectWriterTests.StoredProject.Build()), scope);
        _ = file.Root.Remove("\u0005DigitalSignature");
        foreach ((_, string stream, _, _, _, byte[] bytes) in isSigned ? s_schemes : [])
        {
            file.Root.AddStream(stream).SetContent(bytes);
        }

        return ObjectRecords.Save(file);
    }

    private static byte[] Save(Presentation presentation, out int dropped, DocumentFormat format = DocumentFormat.Pptm)
    {
        var sink = new CollectingDiagnosticsSink();
        using var output = new MemoryStream();
        presentation.Save(output, format, new SaveOptions { Diagnostics = new DiagnosticsOptions { Sink = sink } });
        dropped = sink.Diagnostics.Count(static diagnostic => diagnostic.Code.Value == "PS3308");
        return output.ToArray();
    }

    private static byte[] Deck(byte[] project, bool withParts)
    {
        using var presentation = Presentation.Create();
        presentation.VbaProject = VbaProject.FromBinary(project);
        byte[] deck = Save(presentation, out _);
        if (!withParts)
        {
            return deck;
        }

        string relationships = "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">";
        string types = SigningTestPackage.Read(deck, "[Content_Types].xml")!;
        var stream = new MemoryStream();
        stream.Write(deck);
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true))
        {
            foreach ((VbaSignatureScheme scheme, _, string part, string relationship, string contentType, byte[] bytes) in s_schemes)
            {
                using Stream entry = zip.CreateEntry("ppt/" + part).Open();
                entry.Write(bytes);
                relationships += "<Relationship Id=\"rId" + ((int)scheme + 1) + "\" Type=\"" + relationship + "\" Target=\"" + part + "\"/>";
                types = types.Replace("</Types>", "<Override PartName=\"/ppt/" + part + "\" ContentType=\"" + contentType + "\"/></Types>", StringComparison.Ordinal);
            }
        }

        return SigningTestPackage.Replace(SigningTestPackage.Replace(stream.ToArray(), Rels, relationships + "</Relationships>"), "[Content_Types].xml", types);
    }

    private static byte[]? Bytes(byte[] package, string item)
    {
        using var zip = new ZipArchive(new MemoryStream(package), ZipArchiveMode.Read);
        if (zip.GetEntry(item) is not { } entry)
        {
            return null;
        }

        using Stream stream = entry.Open();
        return ObjectRecords.ReadAll(stream);
    }

    private static void AssertAll(VbaSignatureSet signatures, bool areParts)
    {
        Assert.HasCount(3, signatures);
        for (int i = 0; i < 3; i++)
        {
            Assert.AreEqual(s_schemes[i].Scheme, signatures[i].Scheme);
            Assert.AreEqual(areParts ? "/ppt/" + s_schemes[i].Part : s_schemes[i].Stream, signatures[i].Location);
            Assert.AreEqual(areParts, signatures[i].IsPart);
            CollectionAssert.AreEqual(s_schemes[i].Bytes, signatures[i].Data.ToArray());
            Assert.IsTrue(signatures.Contains(s_schemes[i].Scheme));
        }
    }

    [TestMethod]
    public void Streams_AreFoundByName_AndWrittenByteForByte()
    {
        byte[] project = Project();
        var read = VbaProject.FromBinary(project);
        AssertAll(read.Signatures, areParts: false);
        CollectionAssert.AreEqual(project, read.ToBinary());

        byte[] deck = Deck(project, withParts: false);
        using var presentation = Presentation.Load(deck);
        AssertAll(presentation.VbaProject!.Signatures, areParts: false);
        byte[] saved = Save(presentation, out int dropped);

        Assert.AreEqual(0, dropped);
        CollectionAssert.AreEqual(project, Bytes(saved, "ppt/vbaProject.bin"));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Parts_AreFoundByRelationshipAndContentType_AndWrittenByteForByte(bool isRead)
    {
        byte[] deck = Deck(Project(isSigned: false), withParts: true);
        using var presentation = Presentation.Load(deck);
        if (isRead)
        {
            AssertAll(presentation.VbaProject!.Signatures, areParts: true);
        }

        presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        byte[] saved = Save(presentation, out int dropped);

        Assert.AreEqual(0, dropped);
        CollectionAssert.AreEqual(Bytes(deck, "ppt/vbaProject.bin"), Bytes(saved, "ppt/vbaProject.bin"));
        CollectionAssert.AreEqual(Bytes(deck, Rels), Bytes(saved, Rels));
        foreach ((_, _, string part, _, string contentType, byte[] bytes) in s_schemes)
        {
            CollectionAssert.AreEqual(bytes, Bytes(saved, "ppt/" + part));
            Assert.Contains("ContentType=\"" + contentType + "\"", SigningTestPackage.Read(saved, "[Content_Types].xml")!);
        }
    }

    [TestMethod]
    public void StreamsAndParts_AreBothListed()
    {
        using var presentation = Presentation.Load(Deck(Project(), withParts: true));

        Assert.AreEqual("False|False|False|True|True|True", string.Join("|", presentation.VbaProject!.Signatures.Select(static signature => signature.IsPart)));
    }

    [TestMethod]
    public void APartWithAnotherContentTypeOrADanglingRelationship_IsNoSignature()
    {
        byte[] deck = Deck(Project(isSigned: false), withParts: true);
        deck = SigningTestPackage.Replace(
            deck, "[Content_Types].xml", SigningTestPackage.Read(deck, "[Content_Types].xml")!.Replace("vbaProjectSignatureAgile\"", "other\"", StringComparison.Ordinal));
        deck = SigningTestPackage.Replace(deck, Rels, SigningTestPackage.Read(deck, Rels)!.Replace("SignatureV3.bin", "SignatureV4.bin", StringComparison.Ordinal));
        using var presentation = Presentation.Load(deck);

        Assert.AreEqual(VbaSignatureScheme.Legacy, Assert.ContainsSingle(presentation.VbaProject!.Signatures).Scheme);
    }

    [TestMethod]
    public void AProjectWithoutSignatures_HasNone()
    {
        Assert.IsEmpty(new VbaProject().Signatures);
        Assert.IsEmpty(VbaProject.FromBinary(Project(isSigned: false)).Signatures);
    }

    [TestMethod]
    [Requirement("FR-VBA-125")]
    [DataRow(true, false)]
    [DataRow(false, true)]
    [DataRow(true, true)]
    public void AnEdit_DropsEverySignatureAndSaysSoOnce(bool withStreams, bool withParts)
    {
        using var presentation = Presentation.Load(Deck(Project(withStreams), withParts));
        VbaProject project = presentation.VbaProject!;
        Assert.IsNotEmpty(project.Signatures);

        project.Modules.Find("Module1")!.SourceCode = "Sub Other()\r\nEnd Sub\r\n";
        byte[] saved = Save(presentation, out int dropped);

        Assert.IsEmpty(project.Signatures);
        Assert.AreEqual(1, dropped);
        foreach ((_, _, string part, _, _, _) in s_schemes)
        {
            Assert.IsNull(Bytes(saved, "ppt/" + part));
        }

        Assert.DoesNotContain("vbaProjectSignature", SigningTestPackage.Read(saved, "[Content_Types].xml")!);
        using var again = Presentation.Load(saved);
        Assert.Contains("Other", again.VbaProject!.Modules.Find("Module1")!.SourceCode);
        Assert.IsEmpty(again.VbaProject.Signatures);
    }

    [TestMethod]
    [Requirement("FR-VBA-125")]
    public void AnotherProject_IsWrittenWithoutThePartsOfTheFirst()
    {
        byte[] other = Project();
        using var presentation = Presentation.Load(Deck(Project(isSigned: false), withParts: true));

        presentation.VbaProject = VbaProject.FromBinary(other);
        byte[] saved = Save(presentation, out int dropped);

        Assert.AreEqual(1, dropped);
        CollectionAssert.AreEqual(other, Bytes(saved, "ppt/vbaProject.bin"));
        Assert.IsNull(Bytes(saved, "ppt/vbaProjectSignature.bin"));
        Assert.IsNull(Bytes(saved, Rels));
    }

    [TestMethod]
    public void AssigningTheLoadedProjectAgain_ChangesNothing()
    {
        byte[] deck = Deck(Project(isSigned: false), withParts: true);
        using var presentation = Presentation.Load(deck);

        presentation.VbaProject = presentation.VbaProject;
        byte[] saved = Save(presentation, out int dropped);

        Assert.AreEqual(0, dropped);
        CollectionAssert.AreEqual(Bytes(deck, "ppt/vbaProject.bin"), Bytes(saved, "ppt/vbaProject.bin"));
        Assert.IsNotNull(Bytes(saved, "ppt/vbaProjectSignatureV3.bin"));
    }

    [TestMethod]
    public void AMacroFreeSave_LeavesNoSignaturePart()
    {
        using var presentation = Presentation.Load(Deck(Project(), withParts: true));

        byte[] saved = Save(presentation, out _, DocumentFormat.Pptx);

        using var zip = new ZipArchive(new MemoryStream(saved), ZipArchiveMode.Read);
        Assert.IsFalse(zip.Entries.Any(static entry => entry.FullName.Contains("vbaProject", StringComparison.OrdinalIgnoreCase)));
    }
}
