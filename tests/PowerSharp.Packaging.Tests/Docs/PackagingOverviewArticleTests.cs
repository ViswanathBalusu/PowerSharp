// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using PowerSharp.Packaging.Opc;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.IO;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Packaging.Tests.Docs;

/// <summary>
/// Compiles and runs the code of <c>docs/articles/packaging/overview.md</c> (T06.15.01). The blocks of the article are one program, copied here in
/// their order; the test compares the console output with the output that the article shows. The expected text is written out by hand from the
/// behaviour that the article describes, not taken from the code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class PackagingOverviewArticleTests
{
    private const string ExpectedOutput = """
        part /ppt/presentation.xml application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml
        rel rId1 ppt/presentation.xml /ppt/presentation.xml
        zip ppt/slides/slide1.xml ext xml rels /ppt/slides/_rels/slide1.xml.rels
        same True
        valid False SegmentEndsWithDot
        type application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml
        entry [Content_Types].xml
        entry _rels/.rels
        entry ppt/presentation.xml
        file True
        copy True False
        invalid CompressionLevel
        modified False
        limit reached

        """;

    // The program writes to Console, which this test redirects; console output of tests running in parallel would land in it.
    [TestMethod]
    [DoNotParallelize]
    public void OverviewProgram_RunsInOrderAndPrintsTheOutputOfTheArticle()
    {
        using var output = new StringWriter(CultureInfo.InvariantCulture);
        TextWriter previous = Console.Out;
        Console.SetOut(output);
        try
        {
            RunOverviewProgram();
        }
        finally
        {
            Console.SetOut(previous);
        }

        Assert.AreEqual(
            ExpectedOutput.Replace("\r\n", "\n", StringComparison.Ordinal),
            output.ToString().Replace("\r\n", "\n", StringComparison.Ordinal));
    }

    // The program of the article, block by block. Keep it in step with docs/articles/packaging/overview.md.
    private static void RunOverviewProgram()
    {
        // Section 1: create a package with one part and one package relationship.
        const string OfficeDocument = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument";
        const string PresentationType = "application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml";
        const string PresentationXml = "<p:presentation xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\"/>";

        var sink = new CollectingDiagnosticsSink();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));

        // A save takes the writing phase of its scope, so each save runs in an operation of its own.
        void WriteArchive(OpcPackage target, Stream output, PackageWriteOptions options, PartName[]? partOrder)
        {
            using var saving = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
            target.Save(output, options, partOrder, saving);
        }

        using var package = OpcPackage.Create();
        package.Relationships.Add(OfficeDocument, "ppt/presentation.xml");
        OpcPart presentation = package.AddPart(PartName.Parse("/ppt/presentation.xml"), PresentationType);
        using (Stream content = presentation.OpenWrite())
        {
            content.Write(Encoding.UTF8.GetBytes(PresentationXml));
        }

        // Section 4: save to a stream, open it again, and list the parts and the relationships.
        using var archive = new MemoryStream();
        WriteArchive(package, archive, new PackageWriteOptions(), null);
        archive.Position = 0;

        using var reopened = OpcPackage.Open(archive, PackageReadOptions.Default, scope);
        foreach (OpcPart part in reopened.Parts)
        {
            Console.WriteLine($"part {part.Name.Value} {part.ContentType}");
        }

        foreach (Relationship relationship in reopened.Relationships)
        {
            Console.WriteLine($"rel {relationship.Id} {relationship.Target} {relationship.ResolvedTarget?.Value}");
        }

        // Sections 1 and 2: part names and content types.
        var slide = PartName.Parse("/ppt/slides/slide1.xml");
        Console.WriteLine($"zip {slide.ToZipItemName()} ext {slide.Extension} rels {slide.GetRelationshipsPartName().Value}");
        Console.WriteLine($"same {slide.Equals(PartName.Parse("/PPT/Slides/Slide1.XML"))}");
        bool valid = PartName.TryParse("/ppt/../slides/slide1.xml", out _, out PartNameError error);
        Console.WriteLine($"valid {valid} {error}");
        Console.WriteLine($"type {reopened.ContentTypes.GetContentType(PartName.Parse("/ppt/presentation.xml"))}");

        // Section 6: the save order, with the parts of a given order first.
        PartName[] order = [PartName.Parse("/ppt/presentation.xml")];
        using var ordered = new MemoryStream();
        WriteArchive(package, ordered, new PackageWriteOptions(), order);
        ordered.Position = 0;
        using var zip = new ZipArchive(ordered, ZipArchiveMode.Read, leaveOpen: true);
        foreach (ZipArchiveEntry entry in zip.Entries)
        {
            Console.WriteLine($"entry {entry.FullName}");
        }

        // Section 6: saving to a file through the atomic file writer.
        string path = Path.Combine(Path.GetTempPath(), "powersharp-overview.zip");
        using var writing = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        AtomicFileWriter.Write(writing, path, stream => package.Save(stream, new PackageWriteOptions(), order, writing));
        Console.WriteLine($"file {File.Exists(path)}");
        File.Delete(path);

        // Section 7: write options and validation.
        PackageWriteOptions options = new()
        {
            CompressionLevel = 9,
            Zip64 = Zip64Mode.IfNecessary,
            WriteMode = ZipWriteMode.Buffered,
            IncompressibleContent = IncompressibleContentPolicy.Store,
            EntryTimestamp = new DateTime(2020, 6, 15, 10, 30, 0),
        };
        options.Validate();
        PackageWriteOptions recompress = options with { ForceRecompress = true };
        Console.WriteLine($"copy {options.ShouldCopyUnchangedPartsVerbatim} {recompress.ShouldCopyUnchangedPartsVerbatim}");

        try
        {
            (options with { CompressionLevel = 10 }).Validate();
        }
        catch (ArgumentException exception)
        {
            Console.WriteLine($"invalid {exception.ParamName}");
        }

        // Section 8: verbatim copy of an unchanged part, and a copy that recompresses everything.
        OpcPart source = reopened.Parts[0];
        Console.WriteLine($"modified {source.IsModified}");
        using var copied = new MemoryStream();
        WriteArchive(reopened, copied, new PackageWriteOptions(), null);
        using var recompressed = new MemoryStream();
        WriteArchive(reopened, recompressed, recompress, null);

        // Section 9: a limit that the archive exceeds.
        ResourceLimits tight = ResourceLimits.Server with { MaxPackageEntries = 2 };
        using var tightScope = new OperationScope(tight, new DiagnosticsReporter(sink));
        using var small = new MemoryStream(archive.ToArray());
        try
        {
            using var rejected = OpcPackage.Open(small, PackageReadOptions.Default, tightScope);
            Console.WriteLine("limit not reached");
        }
        catch (ResourceLimitExceededException)
        {
            Console.WriteLine("limit reached");
        }
    }
}
