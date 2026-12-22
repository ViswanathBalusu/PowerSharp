// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using PowerSharp.Export.Pdf.Tests.Writer;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Backends;
using PowerSharp.Graphics.Testing;
using PowerSharp.Testing;

namespace PowerSharp.Export.Pdf.Tests.EndToEnd;

/// <summary>
/// End-to-end tests of the minimal PDF export (T27.01.08, story S27.01): the conformance scenes of S03.12 go through
/// <see cref="BackendRunner"/> and <see cref="PdfDocumentWriter"/> into files with a classic cross-reference table and into files with object
/// streams and a cross-reference stream. Each file is checked with readers of the test project, not with the writer's types: the header, the
/// catalog and the page tree, every object reachable (classic) or listed in the cross-reference stream and found where it says (packed), the
/// <c>/ID</c> against an MD5 computed here, and the content streams line by line. Repeat exports are byte-identical and a non-seekable output
/// gets the same bytes as a <see cref="MemoryStream"/>. The <c>qpdf --check</c> cross-check runs where qpdf is installed.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed partial class MinimalExportTests
{
    /// <summary>The categories whose scenes use only paths, opaque solid paints, strokes, transforms and clips; they must export.</summary>
    private static readonly string[] s_requiredCategories = ["fill", "stroke"];

    public static IEnumerable<object[]> RequiredScenes => ConformanceScenes.All
        .Where(static s => s_requiredCategories.Contains(s.Category, StringComparer.Ordinal))
        .Select(static s => new object[] { s.Name });

    public static IEnumerable<object[]> OtherScenes => ConformanceScenes.All
        .Where(static s => !s_requiredCategories.Contains(s.Category, StringComparer.Ordinal))
        .Select(static s => new object[] { s.Name });

    private static DisplayList Scene(string name)
    {
        return ConformanceScenes.Load(name).List;
    }

    // Conformance scenes ----------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-059")]
    [Requirement("TR-PDF-001")]
    [DynamicData(nameof(RequiredScenes))]
    public void RequiredScene_ExportsWithClassicAndStreamCrossReferences(string name)
    {
        DisplayList scene = Scene(name);

        AssertClassicFile(ExportedPdf.Export([scene], ExportedPdf.CompressedClassic), pages: 1);
        AssertPackedFile(ExportedPdf.Export([scene], ExportedPdf.Packed), pages: 1);

        byte[] plain = ExportedPdf.Export([scene], ExportedPdf.PlainClassic);
        AssertClassicFile(plain, pages: 1);
        AssertContentLines(ExportedPdf.ContentStreams(plain).Single());
    }

    [TestMethod]
    [Requirement("FR-PDF-059")]
    [DynamicData(nameof(OtherScenes))]
    public void OtherScene_ExportsOrNamesTheStoryThatWritesIt(string name)
    {
        DisplayList scene = Scene(name);
        byte[] file;
        try
        {
            file = ExportedPdf.Export([scene], ExportedPdf.Packed);
        }
        catch (NotSupportedException exception)
        {
            // Gradients, patterns, images, transparency and raster islands belong to later stories of E27; the message names one.
            Assert.IsTrue(StoryReference().IsMatch(exception.Message), exception.Message);
            return;
        }

        AssertPackedFile(file, pages: 1);
    }

    [TestMethod]
    [Requirement("FR-PDF-059")]
    [Requirement("FR-PDF-035")]
    public void AllRequiredScenes_ThreeTimesOver_ExportAsOneDocument()
    {
        // More than 64 pages, so the page tree has intermediate nodes and the held pages are written when the 65th arrives.
        DisplayList[] scenes = [.. RequiredScenes.Select(static row => Scene((string)row[0]))];
        DisplayList[] pages = [.. scenes, .. scenes, .. scenes];
        Assert.IsGreaterThan(64, pages.Length);

        AssertClassicFile(ExportedPdf.Export(pages, ExportedPdf.CompressedClassic), pages.Length);
        AssertPackedFile(ExportedPdf.Export(pages, ExportedPdf.Packed), pages.Length);
    }

    // Determinism and the file identifier ------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-007")]
    [Requirement("TR-PDF-001")]
    public void RepeatExport_IsByteIdentical()
    {
        DisplayList[] pages = [Scene("fill-star-evenodd"), Scene("stroke-dash-caps"), Scene("fill-rings-circles")];
        foreach (PdfDocumentWriterSettings settings in new[] { ExportedPdf.CompressedClassic, ExportedPdf.Packed, ExportedPdf.PlainClassic })
        {
            byte[] first = ExportedPdf.Export(pages, settings);
            byte[] second = ExportedPdf.Export(pages, settings);
            CollectionAssert.AreEqual(first, second);
        }
    }

    [TestMethod]
    [Requirement("FR-PDF-029")]
    public void FileId_IsTheMd5OfTheBytesBeforeTheCrossReferenceSection()
    {
        DisplayList[] pages = [Scene("fill-shared-edges")];
        foreach (PdfDocumentWriterSettings settings in new[] { ExportedPdf.CompressedClassic, ExportedPdf.Packed })
        {
            using MemoryStream output = new();
            using PdfDocumentWriter writer = new(output, settings);
            BackendRunner.Render(writer, DocumentInfo.Default, pages);
            byte[] file = output.ToArray();

            string expected = ExportedPdf.ExpectedFileId(file);
            (string first, string second) = ExportedPdf.FileIds(file);
            Assert.AreEqual(expected, first.ToUpperInvariant());
            Assert.AreEqual(expected, second.ToUpperInvariant());
            Assert.IsNotNull(writer.FileId);
            Assert.AreEqual(expected, Convert.ToHexString(writer.FileId.Value.Span));
        }
    }

    [TestMethod]
    [Requirement("FR-PDF-038")]
    public void NonSeekableOutput_GetsTheSameBytesAsAMemoryStream()
    {
        DisplayList[] pages = [Scene("fill-rings-rects"), Scene("stroke-join-angles")];
        foreach (PdfDocumentWriterSettings settings in new[] { ExportedPdf.CompressedClassic, ExportedPdf.Packed })
        {
            byte[] seekable = ExportedPdf.Export(pages, settings);
            using MemoryStream inner = new();
            using NonSeekableStream output = new(inner);
            ExportedPdf.Export(pages, settings, output);
            CollectionAssert.AreEqual(seekable, inner.ToArray());
        }
    }

    // Versions and settings --------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-026")]
    public void Pdf14_WritesAClassicTableEvenWhenObjectStreamsAreWanted()
    {
        PdfDocumentWriterSettings settings = new() { MajorVersion = 1, MinorVersion = 4, ObjectStreams = true };
        using MemoryStream output = new();
        using PdfDocumentWriter writer = new(output, settings);
        Assert.IsFalse(writer.UsesObjectStreams);
        BackendRunner.Render(writer, DocumentInfo.Default, [Scene("fill-tiny-shapes")]);
        byte[] file = output.ToArray();

        Assert.IsTrue(ExportedPdf.Latin1(file).StartsWith("%PDF-1.4\n", StringComparison.Ordinal));
        AssertClassicFile(file, pages: 1, header: "%PDF-1.4");
    }

    [TestMethod]
    [Requirement("FR-PDF-020")]
    public void Pdf20_WritesItsHeaderAndACrossReferenceStream()
    {
        PdfDocumentWriterSettings settings = new() { MajorVersion = 2, MinorVersion = 0 };
        AssertPackedFile(ExportedPdf.Export([Scene("fill-tiny-shapes")], settings), pages: 1, header: "%PDF-2.0");
    }

    [TestMethod]
    public void Constructor_RejectsBadSettings()
    {
        using MemoryStream output = new();
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new PdfDocumentWriter(output, new PdfDocumentWriterSettings { MajorVersion = 1, MinorVersion = 3 }));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new PdfDocumentWriter(output, new PdfDocumentWriterSettings { MajorVersion = 2, MinorVersion = 1 }));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new PdfDocumentWriter(output, new PdfDocumentWriterSettings { MaxObjectsPerObjectStream = 0 }));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => new PdfDocumentWriter(null!));
        using MemoryStream readOnly = new([], writable: false);
        _ = Assert.ThrowsExactly<ArgumentException>(() => new PdfDocumentWriter(readOnly));
    }

    // Life cycle -------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-101")]
    public void Capabilities_DeclareTheProfileSetThatIsWrittenToday()
    {
        // T27.05.05: blend modes, soft masks and isolation reach the layer writer; T27.06.05: rectangle gradients reach the shading writers;
        // S27.10: glyph runs reach the text writer; T27.07.03: image paints draw tiled images.
        using PdfDocumentWriter writer = new(new MemoryStream());
        BackendCapabilities expected = BackendCapabilities.Links | BackendCapabilities.StructureTags | BackendCapabilities.PatternPaint
            | BackendCapabilities.BlendModes | BackendCapabilities.SoftMasks | BackendCapabilities.Isolation | BackendCapabilities.RectGradients
            | BackendCapabilities.TextAsGlyphs | BackendCapabilities.ImageTiling;
        Assert.AreEqual(expected, writer.Capabilities);
    }

    [TestMethod]
    public void CallsOutOfOrder_Throw()
    {
        DisplayList page = Scene("fill-tiny-shapes");
        using MemoryStream output = new();
        using PdfDocumentWriter writer = new(output);
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => writer.RenderPage(page, CancellationToken.None));
        _ = Assert.ThrowsExactly<InvalidOperationException>(writer.EndDocument);

        writer.BeginDocument(DocumentInfo.Default);
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => writer.BeginDocument(DocumentInfo.Default));
        writer.RenderPage(page, CancellationToken.None);
        writer.EndDocument();
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => writer.RenderPage(page, CancellationToken.None));
        _ = Assert.ThrowsExactly<InvalidOperationException>(writer.EndDocument);
    }

    [TestMethod]
    [Requirement("FR-PDF-019")]
    public void EndDocument_WithoutPages_Throws()
    {
        using MemoryStream output = new();
        using PdfDocumentWriter writer = new(output);
        writer.BeginDocument(DocumentInfo.Default);
        _ = Assert.ThrowsExactly<InvalidOperationException>(writer.EndDocument);
    }

    [TestMethod]
    public void CanceledPage_AbandonsTheDocument()
    {
        DisplayList page = Scene("fill-tiny-shapes");
        using MemoryStream output = new();
        using PdfDocumentWriter writer = new(output);
        writer.BeginDocument(DocumentInfo.Default);
        using CancellationTokenSource canceled = new();
        canceled.Cancel();
        _ = Assert.ThrowsExactly<OperationCanceledException>(() => writer.RenderPage(page, canceled.Token));
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => writer.RenderPage(page, CancellationToken.None));
        _ = Assert.ThrowsExactly<InvalidOperationException>(writer.EndDocument);
    }

    [TestMethod]
    public void Writer_NeverClosesTheOutput()
    {
        using MemoryStream output = new();
        using (PdfDocumentWriter writer = new(output))
        {
            BackendRunner.Render(writer, DocumentInfo.Default, [Scene("fill-tiny-shapes")]);
        }

        Assert.IsTrue(output.CanWrite);
        Assert.IsGreaterThan(0L, output.Length);
    }

    // qpdf -------------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [TestCategory(TestCategories.External)]
    [Requirement("TR-PDF-001")]
    public void Qpdf_AcceptsClassicAndPackedFiles()
    {
        string? qpdf = FindOnPath("qpdf");
        if (qpdf is null)
        {
            Assert.Inconclusive("qpdf is not installed; the CI leg with qpdf runs this check.");
            return;
        }

        DisplayList[] pages = [.. RequiredScenes.Select(static row => Scene((string)row[0]))];
        string directory = Path.Combine(Path.GetTempPath(), "powersharp-pdf-" + Guid.NewGuid().ToString("N"));
        _ = Directory.CreateDirectory(directory);
        try
        {
            foreach ((string fileName, PdfDocumentWriterSettings settings) in new[] { ("classic.pdf", ExportedPdf.CompressedClassic), ("packed.pdf", ExportedPdf.Packed), ("plain.pdf", ExportedPdf.PlainClassic) })
            {
                string path = Path.Combine(directory, fileName);
                File.WriteAllBytes(path, ExportedPdf.Export(pages, settings));
                using Process process = Process.Start(new ProcessStartInfo(qpdf, ["--check", path]) { RedirectStandardOutput = true, RedirectStandardError = true })!;
                string text = process.StandardOutput.ReadToEnd() + process.StandardError.ReadToEnd();
                process.WaitForExit();
                Assert.AreEqual(0, process.ExitCode, fileName + ": " + text);
                Assert.Contains("No syntax or stream encoding errors found", text, fileName + ": " + text);
            }
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    // Checks -----------------------------------------------------------------------------------------------------------------------------

    private static void AssertClassicFile(byte[] file, int pages, string header = "%PDF-1.7")
    {
        string text = ExportedPdf.Latin1(file);
        Assert.IsTrue(text.StartsWith(header + "\n", StringComparison.Ordinal), text[..Math.Min(text.Length, 16)]);
        Assert.IsTrue(text.TrimEnd().EndsWith("%%EOF", StringComparison.Ordinal));
        Assert.IsTrue(text.AsSpan((int)ExportedPdf.StartXref(file)).StartsWith("xref", StringComparison.Ordinal), "startxref does not point at the table.");
        Assert.DoesNotContain("/ObjStm", text);

        ReachabilityReport report = ReachabilityCheck.Analyze(file);
        Assert.IsTrue(report.IsClean, "Unreachable: " + string.Join(' ', report.Unreachable) + "; missing: " + string.Join(' ', report.Missing));

        string catalog = ExportedPdf.ObjectBody(file, 1);
        Assert.Contains("/Type/Catalog", catalog);
        Assert.Contains("/Pages 2 0 R", catalog);
        string root = ExportedPdf.ObjectBody(file, 2);
        Assert.Contains("/Type/Pages", root);
        Assert.Contains("/Count " + pages.ToString(CultureInfo.InvariantCulture), root);

        AssertFileId(file);
        Assert.HasCount(pages, ExportedPdf.ContentStreams(file));
    }

    private static void AssertPackedFile(byte[] file, int pages, string header = "%PDF-1.7")
    {
        string text = ExportedPdf.Latin1(file);
        Assert.IsTrue(text.StartsWith(header + "\n", StringComparison.Ordinal), text[..Math.Min(text.Length, 16)]);
        Assert.DoesNotContain("\nxref\n", text);
        Assert.DoesNotContain("trailer", text);

        var xref = DecodedXrefStream.Read(file);
        Assert.Contains("/Type/XRef", xref.Dictionary);
        Assert.Contains("/Root 1 0 R", xref.Dictionary);
        Assert.HasCount(xref.Size, xref.Entries);
        Assert.AreEqual(0, xref.Entries[0].Type);

        string? rootBody = null;
        for (int number = 1; number < xref.Size; number++)
        {
            XrefEntry entry = xref.Entries[number];
            if (entry.Type == 1)
            {
                Assert.IsTrue(text.AsSpan((int)entry.Field2).StartsWith(number.ToString(CultureInfo.InvariantCulture) + " 0 obj", StringComparison.Ordinal), "Object " + number.ToString(CultureInfo.InvariantCulture));
                continue;
            }

            Assert.AreEqual(2, entry.Type, "Object " + number.ToString(CultureInfo.InvariantCulture) + " is free.");
            XrefEntry container = xref.Entries[(int)entry.Field2];
            Assert.AreEqual(1, container.Type);
            var stream = DecodedObjectStream.ReadAt(file, container.Field2, (int)entry.Field2);
            Assert.AreEqual(number, stream.Pairs[(int)entry.Field3].Number);
            if (number == 1)
            {
                Assert.Contains("/Type/Catalog", stream.Body((int)entry.Field3));
            }
            else if (number == 2)
            {
                rootBody = stream.Body((int)entry.Field3);
            }
        }

        // The catalog and the page tree are packed (FR-PDF-027); content streams are top level.
        Assert.AreEqual(2, xref.Entries[1].Type);
        Assert.AreEqual(2, xref.Entries[2].Type);
        Assert.IsNotNull(rootBody);
        Assert.Contains("/Count " + pages.ToString(CultureInfo.InvariantCulture), rootBody);

        AssertFileId(file);
        Assert.HasCount(pages, ExportedPdf.ContentStreams(file));
    }

    private static void AssertFileId(byte[] file)
    {
        string expected = ExportedPdf.ExpectedFileId(file);
        (string first, string second) = ExportedPdf.FileIds(file);
        Assert.AreEqual(expected, first.ToUpperInvariant());
        Assert.AreEqual(expected, second.ToUpperInvariant());
    }

    // FR-PDF-067: uncompressed content puts each operator on its own line; q and Q pair up.
    private static void AssertContentLines(string content)
    {
        Assert.IsTrue(content.Length == 0 || content.EndsWith('\n'));
        int depth = 0;
        foreach (string line in content.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            if (line.StartsWith("/Artifact <<", StringComparison.Ordinal))
            {
                // The property list of a marked-content sequence is one operand with spaces in it.
                Assert.EndsWith(">> BDC", line);
                continue;
            }

            string[] tokens = line.Split(' ');
            Assert.IsTrue(Operator().IsMatch(tokens[^1]), "Line '" + line + "' does not end with an operator.");
            foreach (string operand in tokens[..^1])
            {
                Assert.IsTrue(Operand().IsMatch(operand), "Line '" + line + "' has a second operator or a bad operand: " + operand);
            }

            depth += line switch
            {
                "q" => 1,
                "Q" => -1,
                _ => 0,
            };
            Assert.IsGreaterThanOrEqualTo(0, depth, "Q without q.");
        }

        Assert.AreEqual(0, depth, "q without Q.");
    }

    private static string? FindOnPath(string tool)
    {
        string name = OperatingSystem.IsWindows() ? tool + ".exe" : tool;
        foreach (string directory in (Environment.GetEnvironmentVariable("PATH") ?? string.Empty).Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            string candidate = Path.Combine(directory.Trim(), name);
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        return null;
    }

    [GeneratedRegex("^(?:[A-Za-z]{1,3}\\*?|'|\")$", RegexOptions.CultureInvariant)]
    private static partial Regex Operator();

    [GeneratedRegex("^(?:\\[?-?(?:\\d+(?:\\.\\d+)?|\\.\\d+)\\]?|\\[\\]|/[^\\s/\\[\\]<>()]+)$", RegexOptions.CultureInvariant)]
    private static partial Regex Operand();

    [GeneratedRegex("\\b[ST]27\\.\\d\\d", RegexOptions.CultureInvariant)]
    private static partial Regex StoryReference();
}
