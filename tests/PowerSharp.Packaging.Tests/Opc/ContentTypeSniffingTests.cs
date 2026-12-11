// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Immutable;
using System.Text;
using PowerSharp.Packaging.Opc;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;

namespace PowerSharp.Packaging.Tests.Opc;

/// <summary>
/// The use of the media sniffer for content types (T06.02.09, FR-PKG-132, FR-PKG-422, spec 06 sections 4.18 and 6.5): the inference of a missing
/// type from the signature first and the extension table second, and PS0681 for a declared type that contradicts the signature. The signatures
/// are written out byte by byte from the formats, and the expected media types from the table of section 6.5 and the registered names, not
/// computed by the code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PKG-132")]
[Requirement("FR-PKG-422")]
public sealed class ContentTypeSniffingTests
{
    private const string Ns = "http://schemas.openxmlformats.org/package/2006/content-types";
    private const string Octet = "application/octet-stream";
    private const string Ole = "application/vnd.openxmlformats-officedocument.oleObject";
    private const string Xlsx = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    private static readonly byte[] s_png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0x0D, 0x49, 0x48, 0x44, 0x52, 0, 0, 0, 1, 0, 0, 0, 1, 8, 6, 0, 0, 0];

    private static readonly byte[] s_jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46, 0x49, 0x46, 0x00];

    private static readonly byte[] s_gif = [0x47, 0x49, 0x46, 0x38, 0x39, 0x61, 1, 0, 1, 0, 0, 0, 0];

    private static readonly byte[] s_cfb = [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1, 0, 0, 0, 0, 0, 0, 0, 0];

    private static readonly byte[] s_zip = [0x50, 0x4B, 0x03, 0x04, 20, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0];

    private static readonly byte[] s_asf = [0x30, 0x26, 0xB2, 0x75, 0x8E, 0x66, 0xCF, 0x11, 0xA6, 0xD9, 0x00, 0xAA, 0x00, 0x62, 0xCE, 0x6C, 0, 0, 0, 0];

    // TrueType: version 1.0, one table, search range 16, entry selector 0, range shift 0.
    private static readonly byte[] s_ttf = [0x00, 0x01, 0x00, 0x00, 0x00, 0x01, 0x00, 0x10, 0x00, 0x00, 0x00, 0x00];

    // RIFF, a size, WAVE.
    private static readonly byte[] s_wav = [0x52, 0x49, 0x46, 0x46, 0x24, 0, 0, 0, 0x57, 0x41, 0x56, 0x45, 0x66, 0x6D, 0x74, 0x20];

    // An ID3v2.4 tag header: a match with high confidence.
    private static readonly byte[] s_id3 = [0x49, 0x44, 0x33, 0x04, 0x00, 0x00, 0, 0, 0, 0];

    // Only the tag and a version byte: the sniffer calls that a weak match.
    private static readonly byte[] s_id3Cut = [0x49, 0x44, 0x33, 0x04];

    // An ftyp box with the brand "M4A ": audio/mp4.
    private static readonly byte[] s_m4a = [0, 0, 0, 0x18, 0x66, 0x74, 0x79, 0x70, 0x4D, 0x34, 0x41, 0x20, 0, 0, 0, 0, 0x4D, 0x34, 0x41, 0x20, 0, 0, 0, 0];

    private static readonly byte[] s_svg = Encoding.UTF8.GetBytes("<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"1\" height=\"1\"/>");

    private static readonly byte[] s_unknown = [1, 2, 3, 4, 5, 6, 7, 8];

    private sealed class Run : IDisposable
    {
        public Run()
        {
            Sink = new CollectingDiagnosticsSink();
            Scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(Sink));
        }

        public CollectingDiagnosticsSink Sink { get; }

        public OperationScope Scope { get; }

        public string[] Codes => [.. Sink.Diagnostics.Select(static d => d.Code.Value)];

        public ContentTypesReadResult Read(string xml, string[] parts, Dictionary<string, byte[]> headers, List<string>? opened = null)
        {
            return Read(Encoding.UTF8.GetBytes(xml), parts, headers, opened);
        }

        public ContentTypesReadResult Read(byte[] stream, string[] parts, Dictionary<string, byte[]> headers, List<string>? opened = null)
        {
            PartName[] names = [.. parts.Select(static p => PartName.Parse(p))];
            PartHeaderReader reader = (PartName part, Span<byte> buffer) =>
            {
                opened?.Add(part.Value);
                if (!headers.TryGetValue(part.Value, out byte[]? bytes))
                {
                    return 0;
                }

                int length = Math.Min(bytes.Length, buffer.Length);
                bytes.AsSpan(0, length).CopyTo(buffer);
                return length;
            };
            return ContentTypesReader.Read(() => new MemoryStream(stream, writable: false), names, reader, allowRecovery: true, Scope);
        }

        public void Dispose()
        {
            Scope.Dispose();
        }
    }

    private static string Types(params string[] children)
    {
        return "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n<Types xmlns=\"" + Ns + "\">" + string.Concat(children) + "</Types>";
    }

    private static string Default(string extension, string contentType)
    {
        return "<Default Extension=\"" + extension + "\" ContentType=\"" + contentType + "\"/>";
    }

    private static string Override(string partName, string contentType)
    {
        return "<Override PartName=\"" + partName + "\" ContentType=\"" + contentType + "\"/>";
    }

    private static PartName Part(string name)
    {
        return PartName.Parse(name);
    }

    // ----- inference: the sniffer first, then the table, then the fallback -----

    [TestMethod]
    public void Infer_SpecificSignatureWinsOverTheExtension()
    {
        Assert.AreEqual("image/png", ContentTypeSniffing.Infer("dat", s_png));
        Assert.AreEqual("image/png", ContentTypeSniffing.Infer("jpg", s_png), "A PNG named .jpg is a PNG.");
        Assert.AreEqual("image/png", ContentTypeSniffing.Infer("xml", s_png));
        Assert.AreEqual("image/jpeg", ContentTypeSniffing.Infer("png", s_jpeg));
        Assert.AreEqual("image/gif", ContentTypeSniffing.Infer("bin", s_gif));
        Assert.AreEqual("audio/wav", ContentTypeSniffing.Infer("mp3", s_wav));
        Assert.AreEqual("audio/mp4", ContentTypeSniffing.Infer("mp4", s_m4a), "The brand tells audio from video.");
        Assert.AreEqual("audio/mpeg", ContentTypeSniffing.Infer("wav", s_id3));
    }

    [TestMethod]
    public void Infer_ContainerFamilyFollowsTheTableWhenTheExtensionIsInIt()
    {
        Assert.AreEqual(Ole, ContentTypeSniffing.Infer("bin", s_cfb), "A compound file signature says less than .bin does.");
        Assert.AreEqual(Xlsx, ContentTypeSniffing.Infer("xlsx", s_zip));
        Assert.AreEqual("video/x-ms-wmv", ContentTypeSniffing.Infer("wmv", s_asf), "ASF holds wma and wmv alike.");
        Assert.AreEqual("audio/x-ms-wma", ContentTypeSniffing.Infer("wma", s_asf));
        Assert.AreEqual("application/x-fontdata", ContentTypeSniffing.Infer("fntdata", s_ttf));
    }

    [TestMethod]
    public void Infer_ContainerFamilyWithoutATableEntryIsTheSniffedType()
    {
        Assert.AreEqual("application/x-ole-storage", ContentTypeSniffing.Infer("dat", s_cfb));
        Assert.AreEqual("application/zip", ContentTypeSniffing.Infer("pack", s_zip));
        Assert.AreEqual("video/x-ms-asf", ContentTypeSniffing.Infer("dat", s_asf));
        Assert.AreEqual("font/ttf", ContentTypeSniffing.Infer("ttf", s_ttf));
        Assert.AreEqual("application/zip", ContentTypeSniffing.Infer(string.Empty, s_zip));
    }

    [TestMethod]
    public void Infer_WeakSignatureYieldsToTheTableButBeatsTheFallback()
    {
        Assert.AreEqual("image/png", ContentTypeSniffing.Infer("png", s_id3Cut));
        Assert.AreEqual("image/gif", ContentTypeSniffing.Infer("gif", s_id3Cut));
        Assert.AreEqual("audio/mpeg", ContentTypeSniffing.Infer("zzz", s_id3Cut), "Something is better than application/octet-stream.");
    }

    [TestMethod]
    public void Infer_NoSignature_UsesTheTableThenTheFallback()
    {
        Assert.AreEqual("image/png", ContentTypeSniffing.Infer("png", []));
        Assert.AreEqual("application/xml", ContentTypeSniffing.Infer("xml", s_unknown));
        Assert.AreEqual(Octet, ContentTypeSniffing.Infer("zzz", s_unknown));
        Assert.AreEqual(Octet, ContentTypeSniffing.Infer(string.Empty, []));
    }

    [TestMethod]
    public void Read_NoTypeAndNoKnownExtension_IsInferredFromTheSignatureElseOctetStream_WithPs0623Only()
    {
        using var run = new Run();
        var headers = new Dictionary<string, byte[]> { ["/m/known.qqq"] = s_png, ["/m/unknown.qqq"] = s_unknown };

        ContentTypesReadResult result = run.Read(Types(), ["/m/known.qqq", "/m/unknown.qqq", "/m/unread.qqq"], headers);

        Assert.AreEqual("image/png", result.Map.GetContentType(Part("/m/known.qqq")));
        Assert.AreEqual(Octet, result.Map.GetContentType(Part("/m/unknown.qqq")));
        Assert.AreEqual(Octet, result.Map.GetContentType(Part("/m/unread.qqq")));
        Assert.AreEqual(3, result.InferredCount);
        Assert.AreEqual(0, result.SignatureMismatchCount, "An inferred type is not compared with the signature it came from.");
        Assert.IsTrue(run.Codes.All(static code => code == "PS0623"));
        Assert.HasCount(3, run.Codes);
    }

    // ----- PS0681: the declared type contradicts the signature -----

    [TestMethod]
    public void Read_PngDeclaredAsJpeg_ReportsPs0681_AndKeepsTheDeclaredType()
    {
        using var run = new Run();
        var headers = new Dictionary<string, byte[]> { ["/ppt/media/image1.png"] = s_png, ["/ppt/media/image2.jpeg"] = s_jpeg };
        string xml = Types(Default("jpeg", "image/jpeg"), Override("/ppt/media/image1.png", "image/jpeg"));

        ContentTypesReadResult result = run.Read(xml, ["/ppt/media/image1.png", "/ppt/media/image2.jpeg"], headers);

        Assert.AreEqual("image/jpeg", result.Map.GetContentType(Part("/ppt/media/image1.png")), "The declared type is never changed.");
        Assert.AreEqual("image/jpeg", result.Map.GetContentType(Part("/ppt/media/image2.jpeg")));
        Assert.AreEqual(0, result.InferredCount);
        Assert.AreEqual(1, result.SignatureMismatchCount);
        Assert.HasCount(1, run.Codes);
        Diagnostic diagnostic = run.Sink.Diagnostics[0];
        Assert.AreEqual("PS0681", diagnostic.Code.Value);
        Assert.AreEqual(DiagnosticSeverity.Info, diagnostic.Severity);
        Assert.AreEqual("/ppt/media/image1.png", diagnostic.Location?.PartName);
        Assert.AreEqual("image/jpeg", diagnostic.Arguments.Single(static a => a.Key == "declared").Value);
        Assert.AreEqual("image/png", diagnostic.Arguments.Single(static a => a.Key == "signature").Value);
    }

    [TestMethod]
    public void Read_DeclaredByDefaultEntry_IsCheckedToo()
    {
        using var run = new Run();
        var headers = new Dictionary<string, byte[]> { ["/m/a.gif"] = s_png, ["/m/b.gif"] = s_gif };

        ContentTypesReadResult result = run.Read(Types(Default("gif", "image/gif")), ["/m/a.gif", "/m/b.gif"], headers);

        Assert.AreEqual(1, result.SignatureMismatchCount);
        Assert.AreEqual("/m/a.gif", run.Sink.Diagnostics.Single().Location?.PartName);
        Assert.AreEqual("image/gif", result.Map.GetContentType(Part("/m/a.gif")));
    }

    [TestMethod]
    public void Read_ContradictionsAcrossFamilies_AreReportedOncePerPart()
    {
        (string Declared, byte[] Bytes, string Sniffed)[] cases =
        [
            ("image/png", s_jpeg, "image/jpeg"),
            ("image/png", s_cfb, "application/x-ole-storage"),
            ("application/zip", s_png, "image/png"),
            ("audio/wav", s_png, "image/png"),
            ("audio/mpeg", s_wav, "audio/wav"),
            ("video/mp4", s_asf, "video/x-ms-asf"),
            ("font/ttf", s_png, "image/png"),
            ("application/pdf", s_zip, "application/zip"),
            ("image/svg+xml", s_png, "image/png"),
            ("image/png", s_svg, "image/svg+xml"),
        ];

        foreach ((string declared, byte[] bytes, string sniffed) in cases)
        {
            using var run = new Run();
            ContentTypesReadResult result = run.Read(Types(Override("/m/a.dat", declared)), ["/m/a.dat"], new Dictionary<string, byte[]> { ["/m/a.dat"] = bytes });

            Assert.AreEqual(1, result.SignatureMismatchCount, declared + " against " + sniffed);
            Assert.AreEqual(1, run.Sink.Diagnostics.Count(static d => d.Code.Value == "PS0681"), declared + " against " + sniffed);
            Assert.AreEqual(sniffed, run.Sink.Diagnostics.Single().Arguments.Single(static a => a.Key == "signature").Value);
            Assert.AreEqual(declared, result.Map.GetContentType(Part("/m/a.dat")));
        }
    }

    [TestMethod]
    public void Read_BytesTheSnifferDoesNotKnow_AreNotReported()
    {
        using var run = new Run();
        var headers = new Dictionary<string, byte[]> { ["/m/a.png"] = s_unknown, ["/m/b.png"] = [], ["/m/c.png"] = [0x89, 0x50] };

        ContentTypesReadResult result = run.Read(Types(Default("png", "image/png")), ["/m/a.png", "/m/b.png", "/m/c.png", "/m/d.png"], headers);

        Assert.AreEqual(0, result.SignatureMismatchCount);
        Assert.IsEmpty(run.Codes, "Unknown bytes, empty bytes, a cut signature and a part that cannot be read are no contradiction.");
    }

    [TestMethod]
    public void Read_WeakSignature_IsNotReported()
    {
        using var run = new Run();

        ContentTypesReadResult result = run.Read(Types(Default("png", "image/png")), ["/m/a.png"], new Dictionary<string, byte[]> { ["/m/a.png"] = s_id3Cut });

        Assert.AreEqual(0, result.SignatureMismatchCount);
        Assert.IsEmpty(run.Codes);
    }

    [TestMethod]
    public void Read_DeclaredTypesThatAreNotJudged_AreNotReported()
    {
        (string Declared, byte[] Bytes)[] cases =
        [
            ("application/xml", s_png),
            ("application/vnd.openxmlformats-officedocument.presentationml.slide+xml", s_png),
            (Ole, s_cfb),
            (Ole, s_zip),
            (Ole, s_png),
            (Xlsx, s_zip),
            ("application/x-fontdata", s_ttf),
            (Octet, s_png),
            ("text/plain", s_png),
            ("x/y", s_png),
        ];

        foreach ((string declared, byte[] bytes) in cases)
        {
            using var run = new Run();
            var opened = new List<string>();

            ContentTypesReadResult result = run.Read(Types(Override("/m/a.dat", declared)), ["/m/a.dat"], new Dictionary<string, byte[]> { ["/m/a.dat"] = bytes }, opened);

            Assert.AreEqual(0, result.SignatureMismatchCount, declared);
            Assert.IsEmpty(run.Codes, declared);
            Assert.IsEmpty(opened, "The header of a part is read only when its type can be judged: " + declared);
        }
    }

    [TestMethod]
    public void Read_AliasesCaseAndParameters_AreTheSameFamily()
    {
        (string Declared, byte[] Bytes)[] cases =
        [
            ("image/jpg", s_jpeg),
            ("IMAGE/PNG", s_png),
            ("image/png; q=1", s_png),
            (" image/gif ;x=y", s_gif),
            ("audio/x-wav", s_wav),
            ("audio/mp3", s_id3),
            ("video/mp4", s_m4a),
            ("application/x-font-ttf", s_ttf),
            ("font/otf", s_ttf),
            ("audio/x-ms-wma", s_asf),
            ("video/x-ms-wmv", s_asf),
            ("image/svg+xml", s_svg),
            (Octet, s_unknown),
        ];

        foreach ((string declared, byte[] bytes) in cases)
        {
            using var run = new Run();

            ContentTypesReadResult result = run.Read(Types(Override("/m/a.dat", declared)), ["/m/a.dat"], new Dictionary<string, byte[]> { ["/m/a.dat"] = bytes });

            Assert.AreEqual(0, result.SignatureMismatchCount, declared);
            Assert.IsEmpty(run.Codes, declared);
        }
    }

    [TestMethod]
    public void Read_Contradiction_DoesNotStopTheOtherParts()
    {
        using var run = new Run();
        var headers = new Dictionary<string, byte[]> { ["/m/a.png"] = s_jpeg, ["/m/b.jpg"] = s_png, ["/m/c.dat"] = s_gif };
        string xml = Types(Default("png", "image/png"), Default("jpg", "image/jpeg"));

        ContentTypesReadResult result = run.Read(xml, ["/m/a.png", "/m/b.jpg", "/m/c.dat", "/m/d.xml"], headers);

        Assert.AreEqual(2, result.SignatureMismatchCount);
        Assert.AreEqual(2, result.InferredCount);
        Assert.AreEqual("image/gif", result.Map.GetContentType(Part("/m/c.dat")));
        Assert.AreEqual("application/xml", result.Map.GetContentType(Part("/m/d.xml")));
        string[] expectedCodes = ["PS0681", "PS0681", "PS0623", "PS0623"];
        CollectionAssert.AreEqual(expectedCodes, run.Codes);
    }

    // ----- saving writes the declared type unchanged -----

    [TestMethod]
    public void Write_AfterAReadWithAContradiction_WritesTheDeclaredTypeUnchanged()
    {
        using var run = new Run();
        var headers = new Dictionary<string, byte[]> { ["/m/a.dat"] = s_png, ["/m/b.jpeg"] = s_png };
        string[] parts = ["/m/a.dat", "/m/b.jpeg"];
        ContentTypesReadResult first = run.Read(Types(Override("/m/a.dat", "image/jpeg"), Default("jpeg", "image/jpeg")), parts, headers);
        Assert.AreEqual(2, first.SignatureMismatchCount);

        using var output = new MemoryStream();
        ContentTypesWriter.Write(first.Map, parts.Select(static p => Part(p)), output);
        string written = Encoding.UTF8.GetString(output.ToArray());

        Assert.IsFalse(written.Contains("image/png", StringComparison.Ordinal), "The signature type is not written.");
        using var again = new Run();
        ContentTypesReadResult second = again.Read(output.ToArray(), parts, headers);
        Assert.AreEqual("image/jpeg", second.Map.GetContentType(Part("/m/a.dat")));
        Assert.AreEqual("image/jpeg", second.Map.GetContentType(Part("/m/b.jpeg")));
        Assert.AreEqual(0, second.InferredCount);
        Assert.AreEqual(2, second.SignatureMismatchCount, "The next read sees the same contradiction.");
    }

    // ----- the ZIP overload -----

    [TestMethod]
    public void ReadZip_ContradictingAndMissingTypes_AreReportedInOnePass()
    {
        string xml = Types(Default("xml", "application/xml"), Default("rels", "application/vnd.openxmlformats-package.relationships+xml"), Override("/ppt/media/image1.png", "image/jpeg"), Override("/ppt/media/image2.png", "image/png"));
        ZipBuilder builder = new ZipBuilder()
            .Add(new ZipEntrySpec("[Content_Types].xml", Encoding.UTF8.GetBytes(xml)) { Method = ZipEntrySpec.MethodDeflate })
            .Add("_rels/.rels", Encoding.UTF8.GetBytes("<Relationships/>"))
            .Add("ppt/presentation.xml", Encoding.UTF8.GetBytes("<p/>"))
            .Add(new ZipEntrySpec("ppt/media/image1.png", s_png) { Method = ZipEntrySpec.MethodDeflate })
            .Add("ppt/media/image2.png", s_png)
            .Add("ppt/media/mystery.qqq", s_unknown)
            .Add(new ZipEntrySpec("ppt/media/found.qqq", s_jpeg) { Method = ZipEntrySpec.MethodDeflate });
        using var source = new MemoryStream(builder.Build());
        var sink = new CollectingDiagnosticsSink();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        var directory = ZipDirectory.Read(source, scope);
        var validity = ZipEntryValidity.Evaluate(source, scope, directory);
        using var reader = new ZipReader(source, directory, validity, scope);
        ImmutableArray<ZipItemMapping> mappings = ZipPartMapper.Map(directory.Entries, scope);

        ContentTypesReadResult result = ContentTypesReader.Read(reader, mappings, allowRecovery: true, scope);

        Assert.AreEqual("image/jpeg", result.Map.GetContentType(Part("/ppt/media/image1.png")), "The declared type of a deflated PNG is kept.");
        Assert.AreEqual("image/png", result.Map.GetContentType(Part("/ppt/media/image2.png")));
        Assert.AreEqual(Octet, result.Map.GetContentType(Part("/ppt/media/mystery.qqq")));
        Assert.AreEqual("image/jpeg", result.Map.GetContentType(Part("/ppt/media/found.qqq")));
        Assert.AreEqual(2, result.InferredCount);
        Assert.AreEqual(1, result.SignatureMismatchCount);
        string[] expectedCodes = ["PS0681", "PS0623", "PS0623"];
        CollectionAssert.AreEquivalent(expectedCodes, sink.Diagnostics.Select(static d => d.Code.Value).ToArray());
    }

    // ----- IsChecked -----

    [TestMethod]
    public void IsChecked_NamesTheFamiliesThatCanBeJudged()
    {
        Assert.IsTrue(ContentTypeSniffing.IsChecked("image/png"));
        Assert.IsTrue(ContentTypeSniffing.IsChecked("Image/JPG; a=b"));
        Assert.IsTrue(ContentTypeSniffing.IsChecked("audio/mpeg"));
        Assert.IsTrue(ContentTypeSniffing.IsChecked("application/pdf"));
        Assert.IsFalse(ContentTypeSniffing.IsChecked("application/xml"));
        Assert.IsFalse(ContentTypeSniffing.IsChecked(Octet));
        Assert.IsFalse(ContentTypeSniffing.IsChecked(Ole));
        Assert.IsFalse(ContentTypeSniffing.IsChecked(string.Empty));
        Assert.IsFalse(ContentTypeSniffing.IsChecked("image"));
        Assert.IsFalse(ContentTypeSniffing.IsChecked(";"));
        Assert.ThrowsExactly<ArgumentNullException>(() => ContentTypeSniffing.IsChecked(null!));
    }
}
