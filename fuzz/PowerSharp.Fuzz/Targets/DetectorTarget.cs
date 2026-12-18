// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.IO.Compression;
using System.Text;
using PowerSharp.Packaging.Detection;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Fuzz.Targets;

/// <summary>
/// The format detector (T06.13.05, TR-PKG-016, spec 06 sections 3.6 and 6.12): <see cref="FormatDetector.Detect(Stream, string?, OperationScope?)"/>
/// and <see cref="FormatDetector.Detect(ReadOnlySpan{byte}, string?)"/> on input that is a mixture of containers, a ZIP archive or a compound file
/// with a damaged structure. Three targets share the code: <c>detector</c> (bytes; its seeds are real presentations and documents of every
/// format the detector knows, media files, and mixtures of them: the front of one container followed by another, a compound file inside an
/// archive, junk before an archive, a byte order mark in front of binary data), <c>detector-zip</c> (the ZIP mutator mutates the central
/// directory and the local headers of the archives) and <c>detector-cfb</c> (the CFB mutator mutates the FAT, the directory and the sizes).
/// </summary>
/// <remarks>
/// <para>
/// Detection "never throws for the content of the input" (FR-PKG-403), so unlike the other targets every exception is a finding here,
/// including the exceptions of the library's own error model. Each input is detected on five paths and the paths are compared where
/// the specification says that they agree: a span and a stream that cannot seek see the same prefix and must give the same result, and
/// that stream's <see cref="DetectionResult.Replay"/> must return every byte of the input (FR-PKG-402); a stream that can seek must be left
/// at the position it had, whatever that position is (FR-PKG-401); and a file name changes the result only when it separates PPT, PPS
/// and POT (FR-PKG-409). A seekable stream may legitimately see more than the span (the directory of an archive), so those two are not
/// compared with each other beyond that.
/// </para>
/// </remarks>
internal sealed class DetectorTarget : IFuzzTarget
{
    // A file name that is derived from the input, so that the rule of the extension is exercised with every kind of content; the second
    // member is the format that the name selects when the content is a PowerPoint 97 to 2003 file (PPS and POT share the structure of PPT).
    private static readonly (string Name, DetectedFormat? PptVariant)[] s_names =
    [
        ("deck.pptx", null), ("deck.ppt", null), ("deck.pps", DetectedFormat.Pps), ("deck.pot", DetectedFormat.Pot), ("deck.odp", null),
        ("deck.fodp", null), ("deck.docx", null), ("deck.xlsx", null), ("deck.pdf", null), ("page.html", null), ("text.rtf", null),
        ("deck.key", null), ("image.png", null), ("archive.zip", null), ("noextension", null), ("DECK.PPS", DetectedFormat.Pps),
        ("dir.d/deck.pot", DetectedFormat.Pot), ("a.b.c.potm", null), ("trailing.", null), ("long.extension123", null),
    ];

    // The bytes in front of the input in the run that detects at a position other than zero.
    private static readonly byte[] s_lead = [0x50, 0x4B, 0x03];

    private readonly Lazy<IReadOnlyList<ReadOnlyMemory<byte>>> _seeds;

    private DetectorTarget(string name, FuzzInputFormat inputFormat, Func<IReadOnlyList<ReadOnlyMemory<byte>>> seeds)
    {
        Name = name;
        InputFormat = inputFormat;
        _seeds = new Lazy<IReadOnlyList<ReadOnlyMemory<byte>>>(seeds);
    }

    public string Name { get; }

    public FuzzInputFormat InputFormat { get; }

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds => _seeds.Value;

    public IReadOnlyList<string> Dictionary { get; } =
    [
        "PK\u0003\u0004", "PK\u0001\u0002", "PK\u0005\u0006", "PK\u0006\u0007", "PK\u0006\u0006", "PK\u0007\u0008", "%PDF-1.7", "{\\rtf1", "GIF89a", "RIFF", "WEBP",
        "<?xml version=\"1.0\"?>", "<pkg:package", "<office:document", "<!DOCTYPE html>", "<html", "[Content_Types].xml", "_rels/.rels", "mimetype",
        "application/vnd.oasis.opendocument.presentation", "application/vnd.oasis.opendocument.presentation-template", "META-INF/manifest.xml",
        "Index.zip", "Index/Document.iwa", "ppt/presentation.xml",
        "application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml",
        "http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument",
        CfbSeeds.Wide("PowerPoint Document"), CfbSeeds.Wide("Current User"), CfbSeeds.Wide("EncryptionInfo"), CfbSeeds.Wide("EncryptedPackage"),
        CfbSeeds.Wide("WordDocument"), CfbSeeds.Wide("Workbook"), CfbSeeds.Wide("Book"),
    ];

    public bool CheckDeterminism => true;

    /// <summary>Creates the target of mixtures: bytes, with the seeds of every kind.</summary>
    /// <returns>The target.</returns>
    public static DetectorTarget Mixtures()
    {
        return new DetectorTarget("detector", FuzzInputFormat.Bytes, DetectorSeeds.All);
    }

    /// <summary>Creates the target of ZIP archives: the ZIP mutator applies.</summary>
    /// <returns>The target.</returns>
    public static DetectorTarget Archives()
    {
        return new DetectorTarget("detector-zip", FuzzInputFormat.Zip, DetectorSeeds.Archives);
    }

    /// <summary>Creates the target of compound files: the CFB mutator applies.</summary>
    /// <returns>The target.</returns>
    public static DetectorTarget CompoundFiles()
    {
        return new DetectorTarget("detector-cfb", FuzzInputFormat.Cfb, DetectorSeeds.CompoundFiles);
    }

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        byte[] bytes = input.ToArray();
        (string name, DetectedFormat? pptVariant) = s_names[((uint)bytes.Length + (bytes.Length == 0 ? 0u : (uint)(bytes[0] + bytes[^1]))) % (uint)s_names.Length];

        DetectionResult span = Guard(() => FormatDetector.Detect(bytes));
        DetectionResult spanNamed = Guard(() => FormatDetector.Detect(bytes, name));
        CheckExtensionRule(span, spanNamed, pptVariant);

        DetectionResult seekable = DetectSeekable(bytes, 0, null, scope);
        DetectionResult seekableNamed = DetectSeekable(bytes, 0, name, scope);
        CheckExtensionRule(seekable, seekableNamed, pptVariant);

        // The same input at another position of a longer stream: what is in front of it is not part of it.
        DetectionResult shifted = DetectSeekable(bytes, s_lead.Length, null, scope);
        if (!SameResult(seekable, shifted))
        {
            throw new InvalidOperationException("A stream that starts at another position than zero gave another result than the same input at position zero.");
        }

        DetectionResult forward = DetectForward(bytes);
        if (!SameResult(span, forward))
        {
            throw new InvalidOperationException("A stream that cannot seek gave another result than the same bytes as a span.");
        }

        string digest = string.Join('|', Describe(span), Describe(seekable), Describe(forward), Describe(spanNamed), Describe(seekableNamed));
        return new FuzzRunResult(seekable.Evidence.Count, seekable.Format.ToString(), digest);
    }

    private static DetectionResult DetectSeekable(byte[] bytes, int position, string? name, OperationScope scope)
    {
        byte[] content = new byte[position + bytes.Length];
        s_lead.AsSpan(0, position).CopyTo(content);
        bytes.CopyTo(content, position);
        using var stream = new MemoryStream(content, writable: false) { Position = position };
        DetectionResult result = Guard(() => FormatDetector.Detect(stream, name, scope));
        if (stream.Position != position)
        {
            throw new InvalidOperationException("Detection did not leave a stream that can seek at the position it had.");
        }

        if (result.Replay is not null)
        {
            throw new InvalidOperationException("Detection of a stream that can seek returned a replay stream.");
        }

        return result;
    }

    private static DetectionResult DetectForward(byte[] bytes)
    {
        using var forward = new ForwardOnlyStream(new MemoryStream(bytes, writable: false));
        DetectionResult result = Guard(() => FormatDetector.Detect(forward));
        if (result.Replay is null)
        {
            throw new InvalidOperationException("Detection of a stream that cannot seek returned no replay stream.");
        }

        using (result.Replay)
        {
            using var copy = new MemoryStream();
            result.Replay.CopyTo(copy);
            if (!copy.GetBuffer().AsSpan(0, (int)copy.Length).SequenceEqual(bytes))
            {
                throw new InvalidOperationException("The replay stream of a detection did not return the bytes of the input.");
            }
        }

        return result;
    }

    // The extension names a format that the content may contradict, in which case the content wins; only PPS and POT, which share the
    // structure of PPT, are taken from the name (FR-PKG-409).
    private static void CheckExtensionRule(DetectionResult plain, DetectionResult named, DetectedFormat? pptVariant)
    {
        DetectedFormat expected = plain.Format == DetectedFormat.Ppt && pptVariant is { } variant ? variant : plain.Format;
        if (named.Format != expected
            || named.Container != plain.Container
            || named.IsEncrypted != plain.IsEncrypted
            || named.Confidence != plain.Confidence
            || named.MainPartContentType != plain.MainPartContentType
            || named.MediaType != plain.MediaType)
        {
            throw new InvalidOperationException("A file name changed more of the result of detection than the extension rule allows.");
        }
    }

    private static bool SameResult(DetectionResult left, DetectionResult right)
    {
        return left.Format == right.Format
            && left.Container == right.Container
            && left.IsEncrypted == right.IsEncrypted
            && left.Confidence == right.Confidence
            && left.MainPartContentType == right.MainPartContentType
            && left.MediaType == right.MediaType;
    }

    private static string Describe(DetectionResult result)
    {
        return string.Join(
            ',',
            result.Format,
            result.Container,
            result.IsEncrypted,
            result.Confidence,
            result.MainPartContentType,
            result.MediaType,
            result.Evidence.Count);
    }

    // Detection never throws for the content of its input, so any exception, even one of the library's own error model, is a finding.
    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Every exception of the detector for the content of its input is a finding.")]
    private static DetectionResult Guard(Func<DetectionResult> detect)
    {
        try
        {
            return detect();
        }
        catch (Exception exception) when (exception is not (OperationCanceledException or OutOfMemoryException))
        {
            throw new InvalidOperationException("FormatDetector.Detect threw for the content of its input (FR-PKG-403).", exception);
        }
    }
}

/// <summary>A read-only stream that cannot seek: the input of a pipe or a network stream.</summary>
internal sealed class ForwardOnlyStream : Stream
{
    private readonly Stream _inner;

    public ForwardOnlyStream(Stream inner)
    {
        _inner = inner;
    }

    public override bool CanRead => true;

    public override bool CanSeek => false;

    public override bool CanWrite => false;

    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        return _inner.Read(buffer, offset, count);
    }

    public override int Read(Span<byte> buffer)
    {
        return _inner.Read(buffer);
    }

    public override void Flush()
    {
    }

    public override long Seek(long offset, SeekOrigin origin)
    {
        throw new NotSupportedException();
    }

    public override void SetLength(long value)
    {
        throw new NotSupportedException();
    }

    public override void Write(byte[] buffer, int offset, int count)
    {
        throw new NotSupportedException();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _inner.Dispose();
        }

        base.Dispose(disposing);
    }
}

/// <summary>The inputs of the detector targets: a document of every format that the detector knows and mixtures of containers.</summary>
internal static class DetectorSeeds
{
    private const string MainContentType = "application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml";
    private const string OfficeDocumentRelationship = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument";
    private const string OdpMediaType = "application/vnd.oasis.opendocument.presentation";

    private static readonly DateTimeOffset s_time = new(2000, 1, 1, 0, 0, 0, TimeSpan.Zero);

    /// <summary>Every kind of seed: documents, media files and mixtures.</summary>
    /// <returns>The seeds.</returns>
    public static IReadOnlyList<ReadOnlyMemory<byte>> All()
    {
        // The engine cuts every seed to its input length (4,096 bytes), so the seeds are cut here and the tests see what the engine runs.
        return [.. Archives().Concat(CompoundFiles()).Concat(Others()).Concat(Mixtures()).Select(static seed => seed.Length > FuzzCampaignOptions.DefaultMaxInputLength ? seed[..FuzzCampaignOptions.DefaultMaxInputLength] : seed)];
    }

    /// <summary>ZIP archives: OPC packages, OpenDocument, Keynote, a plain archive and an empty one.</summary>
    /// <returns>The seeds.</returns>
    public static IReadOnlyList<ReadOnlyMemory<byte>> Archives()
    {
        return
        [
            Pptx(),
            Zip(
                ("mimetype", Encoding.ASCII.GetBytes(OdpMediaType), true),
                ("META-INF/manifest.xml", Encoding.UTF8.GetBytes("<manifest:manifest xmlns:manifest=\"urn:oasis:names:tc:opendocument:xmlns:manifest:1.0\" manifest:version=\"1.3\"><manifest:file-entry manifest:full-path=\"/\" manifest:media-type=\"" + OdpMediaType + "\"/><manifest:file-entry manifest:full-path=\"content.xml\" manifest:media-type=\"text/xml\"/></manifest:manifest>"), false),
                ("content.xml", Encoding.UTF8.GetBytes("<office:document-content xmlns:office=\"urn:oasis:names:tc:opendocument:xmlns:office:1.0\"/>"), false)),
            Zip(
                ("META-INF/manifest.xml", Encoding.UTF8.GetBytes("<manifest:manifest xmlns:manifest=\"urn:oasis:names:tc:opendocument:xmlns:manifest:1.0\"><manifest:file-entry manifest:full-path=\"/\" manifest:media-type=\"application/vnd.oasis.opendocument.presentation-template\"/></manifest:manifest>"), false)),
            Zip(("Index/Document.iwa", [0, 1, 2, 3], true), ("Metadata/Properties.plist", Encoding.ASCII.GetBytes("<plist/>"), false)),
            Zip(("readme.txt", Encoding.ASCII.GetBytes("a plain archive"), false), ("folder/", [], true)),
            Zip(),
        ];
    }

    /// <summary>Compound files: PowerPoint 97 to 2003 (plain, encrypted and without Current User), encrypted OOXML, Word, Excel and another file.</summary>
    /// <returns>The seeds.</returns>
    public static IReadOnlyList<ReadOnlyMemory<byte>> CompoundFiles()
    {
        return
        [
            CfbSeeds.Write(root =>
            {
                CfbSeeds.AddStream(root, "PowerPoint Document", CfbSeeds.Pattern(1000, 1));
                CfbSeeds.AddStream(root, "Current User", CfbSeeds.CurrentUser(0xE391C05F));
            }),
            CfbSeeds.Write(root =>
            {
                CfbSeeds.AddStream(root, "PowerPoint Document", CfbSeeds.Pattern(300, 1));
                CfbSeeds.AddStream(root, "Current User", CfbSeeds.CurrentUser(0xF3D1C4DF));
            }),
            CfbSeeds.Write(root => CfbSeeds.AddStream(root, "PowerPoint Document", CfbSeeds.Pattern(300, 1))),
            CfbSeeds.Write(root =>
            {
                CfbSeeds.AddStream(root, "EncryptionInfo", CfbSeeds.EncryptionInfo(4, 4));
                CfbSeeds.AddStream(root, "EncryptedPackage", CfbSeeds.Pattern(400, 2));
            }),
            CfbSeeds.Write(root => CfbSeeds.AddStream(root, "WordDocument", CfbSeeds.Pattern(200, 3))),
            CfbSeeds.Write(root => CfbSeeds.AddStream(root, "Workbook", CfbSeeds.Pattern(200, 4))),
            CfbSeeds.Write(root => CfbSeeds.AddStream(root, "Other", CfbSeeds.Pattern(100, 5))),
        ];
    }

    /// <summary>Other formats: media files, PDF, RTF, text with and without a byte order mark, OpenDocument flat XML and flat OPC.</summary>
    /// <returns>The seeds.</returns>
    public static IReadOnlyList<ReadOnlyMemory<byte>> Others()
    {
        const string FlatOdf = "<?xml version=\"1.0\" encoding=\"UTF-8\"?><office:document xmlns:office=\"urn:oasis:names:tc:opendocument:xmlns:office:1.0\" office:mimetype=\"" + OdpMediaType + "\" office:version=\"1.3\"/>";
        return
        [
            Png(),
            new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46, 0x49, 0x46, 0x00, 0x01, 0x01, 0x00, 0x00, 0x01, 0x00, 0x01, 0x00, 0x00 },
            Encoding.ASCII.GetBytes("GIF89a").Concat(new byte[] { 1, 0, 1, 0, 0, 0, 0, 0x3B }).ToArray(),
            Encoding.ASCII.GetBytes("%PDF-1.7\n1 0 obj\n<< /Type /Catalog >>\nendobj\ntrailer\n<< /Root 1 0 R >>\n%%EOF\n"),
            Encoding.ASCII.GetBytes("{\\rtf1\\ansi\\deff0 {\\fonttbl{\\f0 Arial;}} text}"),
            Encoding.UTF8.GetBytes("<!DOCTYPE html><html><body><p>text</p></body></html>"),
            Encoding.UTF8.GetBytes(FlatOdf),
            Join(Encoding.Unicode.GetPreamble(), Encoding.Unicode.GetBytes(FlatOdf)),
            Join(Encoding.UTF8.GetPreamble(), Encoding.UTF8.GetBytes(FlatOpcSeeds.Minimal())),
            Encoding.UTF8.GetBytes(FlatOpcSeeds.Deck()),
            Encoding.ASCII.GetBytes("plain text, no signature"),
            Array.Empty<byte>(),
        ];
    }

    /// <summary>Mixtures: the front of one container followed by another, containers inside containers, and bytes in front of a container.</summary>
    /// <returns>The seeds.</returns>
    public static IReadOnlyList<ReadOnlyMemory<byte>> Mixtures()
    {
        byte[] pptx = Pptx();
        byte[] ppt = CompoundFiles()[0].ToArray();
        byte[] encrypted = CompoundFiles()[3].ToArray();
        byte[] png = Png();
        byte[] pdf = Others()[3].ToArray();
        byte[] flat = Encoding.UTF8.GetBytes(FlatOpcSeeds.Deck());
        byte[] withOle = Zip(
            ("[Content_Types].xml", ContentTypes(), false),
            ("_rels/.rels", Rels(), false),
            ("ppt/presentation.xml", Encoding.UTF8.GetBytes("<p:presentation xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\"/>"), false),
            ("ppt/embeddings/oleObject1.bin", encrypted, true));
        return
        [
            // A compound file header followed by an archive, and an archive start followed by a compound file.
            Join(ppt.AsSpan(0, 512), pptx),
            Join(pptx.AsSpan(0, 64), ppt),

            // An image signature followed by an archive; a PDF with an archive appended; a compound file with an archive appended.
            Join(png, pptx),
            Join(pdf, pptx),
            Join(ppt, pptx),

            // Junk in front of an archive and in front of a compound file (a self-extracting archive, a mail attachment).
            Join(new byte[100], pptx),
            Join(Encoding.ASCII.GetBytes("MZ stub\r\n"), ppt),

            // A byte order mark in front of binary data, and text in front of a compound file.
            Join(Encoding.UTF8.GetPreamble(), pptx),
            Join(Encoding.Unicode.GetPreamble(), ppt),
            Join(flat.AsSpan(0, 120), ppt.AsSpan(0, 700)),

            // An archive that holds a compound file: the encrypted package of an OOXML file in an OPC package.
            withOle,

            // An archive cut off in the middle of its central directory, and one that has lost its end-of-directory record.
            pptx.AsMemory(0, pptx.Length - 30),
            pptx.AsMemory(0, pptx.Length - 22),
        ];
    }

    private static byte[] Png()
    {
        return [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0x0D, 0x49, 0x48, 0x44, 0x52, 0, 0, 0, 1, 0, 0, 0, 1, 8, 6, 0, 0, 0, 0x1F, 0x15, 0xC4, 0x89];
    }

    private static byte[] Join(ReadOnlySpan<byte> first, ReadOnlySpan<byte> second)
    {
        byte[] joined = new byte[first.Length + second.Length];
        first.CopyTo(joined);
        second.CopyTo(joined.AsSpan(first.Length));
        return joined;
    }

    private static byte[] ContentTypes()
    {
        return Encoding.UTF8.GetBytes("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/><Default Extension=\"xml\" ContentType=\"application/xml\"/><Override PartName=\"/ppt/presentation.xml\" ContentType=\"" + MainContentType + "\"/></Types>");
    }

    private static byte[] Rels()
    {
        return Encoding.UTF8.GetBytes("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"" + OfficeDocumentRelationship + "\" Target=\"ppt/presentation.xml\"/></Relationships>");
    }

    private static byte[] Pptx()
    {
        return Zip(
            ("[Content_Types].xml", ContentTypes(), false),
            ("_rels/.rels", Rels(), false),
            ("ppt/presentation.xml", Encoding.UTF8.GetBytes("<p:presentation xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\"/>"), false));
    }

    // An archive written by the framework with a fixed time stamp: the entries in the given order, stored or deflated.
    private static byte[] Zip(params (string Name, byte[] Data, bool Store)[] entries)
    {
        using var output = new MemoryStream();
        using (var archive = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach ((string name, byte[] data, bool store) in entries)
            {
                ZipArchiveEntry entry = archive.CreateEntry(name, store ? CompressionLevel.NoCompression : CompressionLevel.Optimal);
                entry.LastWriteTime = s_time;
                using Stream content = entry.Open();
                content.Write(data);
            }
        }

        return output.ToArray();
    }
}
