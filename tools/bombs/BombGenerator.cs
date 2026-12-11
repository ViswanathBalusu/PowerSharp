// Copyright (c) PowerSharp contributors. Licensed under the MIT license.
// The generator of tools/bombs/GenerateBombs.cs (T05.13.01): the hostile files of the bomb corpus and their manifest. This file is compiled into
// the file-based app with #:include and into tests/PowerSharp.Conformance, which regenerates the bombs in process and checks them against
// corpus/bombs/manifest.json.

using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using PowerSharp.Testing.Builders;

namespace PowerSharp.Bombs;

/// <summary>One result that a bomb may end in.</summary>
/// <param name="Result"><c>exception</c> (the operation throws) or <c>diagnostic</c> (the operation ends normally or recovers, and reports the code).</param>
/// <param name="Exception">The exception type for <c>exception</c>: <c>ResourceLimitExceededException</c> or <c>CorruptDocumentException</c>.</param>
/// <param name="Code">The diagnostic code (<c>PS0511</c> for an exceeded limit).</param>
/// <param name="Limit">The limit that is exceeded, or <see langword="null"/> when the result is not about a limit.</param>
internal sealed record BombAcceptance(string Result, string? Exception, string Code, string? Limit);

/// <summary>What a bomb must do under some presets of <c>ResourceLimits</c>.</summary>
/// <param name="Presets">The presets: <c>Untrusted</c>, <c>Server</c>, <c>TrustedDesktop</c>.</param>
/// <param name="Outcome"><c>bounded</c>: the operation must end in one of <paramref name="Accept"/>; <c>completes</c>: no limit of the bomb applies.</param>
/// <param name="Accept">The acceptable results (empty for <c>completes</c>).</param>
internal sealed record BombExpectation(IReadOnlyList<string> Presets, string Outcome, IReadOnlyList<BombAcceptance> Accept);

/// <summary>A deflated part of a package, described without its content.</summary>
/// <param name="Compressed">The raw Deflate stream.</param>
/// <param name="Crc32">The CRC-32 of the uncompressed part.</param>
/// <param name="Length">The length of the uncompressed part in bytes.</param>
internal sealed record BombDeflatedPart(byte[] Compressed, uint Crc32, long Length);

/// <summary>One hostile file: its bytes and what the manifest says about it.</summary>
/// <param name="Id">The identifier, which is also the file name without the extension.</param>
/// <param name="Format">The format of the file, which is also its extension.</param>
/// <param name="Attack">A short name of the attack shape.</param>
/// <param name="Description">What the file contains and why it is hostile.</param>
/// <param name="Requirements">The requirement IDs the bomb exercises.</param>
/// <param name="Magnitudes">The measure of the attack for each limit it is aimed at, in the unit of the limit, by limit name.</param>
/// <param name="Expected">What the file must do under each preset.</param>
/// <param name="Notes">Open points about the expectation, or <see langword="null"/>.</param>
/// <param name="Bytes">The file.</param>
internal sealed record Bomb(
    string Id,
    string Format,
    string Attack,
    string Description,
    IReadOnlyList<string> Requirements,
    IReadOnlyDictionary<string, long> Magnitudes,
    IReadOnlyList<BombExpectation> Expected,
    string? Notes,
    byte[] Bytes)
{
    /// <summary>Gets the file name: the identifier and the extension.</summary>
    public string FileName => Id + "." + Format;

    /// <summary>Gets the SHA-256 of the file, in lower-case hexadecimal.</summary>
    public string Sha256 => Convert.ToHexStringLower(SHA256.HashData(Bytes));
}

/// <summary>
/// Generates the bomb corpus of chapter 05 (T05.13.01, TR-DIA-006; spec 05 section 10): one hostile file for each attack shape, all written byte by
/// byte from literals and counters, never copied from anywhere, and a manifest that records for every file its size, its SHA-256, the measure of the
/// attack for each limit it is aimed at, and what each preset of <c>ResourceLimits</c> must do with it.
/// </summary>
/// <remarks>
/// <para>
/// The files are not committed (<c>docs/testing/corpus.md</c>: hostile files stay out of the repository): the generator makes them again, the
/// tests of <c>tests/PowerSharp.Conformance/Bombs</c> compare their hashes with the manifest, and the preset matrix of T05.13.02 opens them.
/// ZIP structures are written with <see cref="ZipBuilder"/> and compound files with <see cref="CfbBuilder"/>, independent of every PowerSharp
/// reader and writer. Deflate data is written by <see cref="BombDeflateWriter"/> and not by the runtime's zlib, so that the bytes are the same
/// on every platform and runtime version. Large parts are described and never held in memory (the three-gigabyte-class ratios of a ZIP bomb
/// are a few counters).
/// </para>
/// <para>
/// A bomb is aimed at limits. For each limit it names, the <c>magnitudes</c> record how far the file goes (a depth, a count, a ratio, a size), so that
/// the expectation for a preset can be checked against the preset's value: the limits a preset must report are exactly the aimed limits whose
/// magnitude exceeds the value of that preset. A preset under which no aimed limit is exceeded has the outcome <c>completes</c>.
/// </para>
/// </remarks>
internal static class BombGenerator
{
    /// <summary>The path of the manifest below the repository root.</summary>
    public const string ManifestPath = "corpus/bombs/manifest.json";

    /// <summary>The number of matches of the run of the high-ratio part: the run is 258 times as many bytes.</summary>
    public const long HighRatioMatches = 250_000;

    /// <summary>The number of central directory records that share one local record in the overlapping-entries bomb.</summary>
    public const int OverlappingEntryCount = 900;

    /// <summary>The size in bytes of the shared entry of the overlapping-entries bomb.</summary>
    public const int OverlappingEntryBytes = 1 << 20;

    /// <summary>The entry count that the Zip64 end record of the Zip64 bomb claims.</summary>
    public const long Zip64ClaimedEntries = 1L << 40;

    /// <summary>The depth of the deepest element of the deep-nesting bomb, the root element being at depth 1.</summary>
    public const int NestingDepth = 10_000;

    /// <summary>The number of attributes of the one element of the many-attributes bomb.</summary>
    public const int AttributeCount = 1_000_000;

    /// <summary>The width and the height that the image header claims.</summary>
    public const int ImageSide = 1_000_000;

    /// <summary>The number of nodes of the timing tree of the timing bomb.</summary>
    public const long TimingNodes = 10_000_000;

    /// <summary>The spin count of the agile encryption header, 2^31, which does not fit a signed 32-bit integer.</summary>
    public const long SpinCount = 1L << 31;

    /// <summary>The size that the chain-loop bomb declares for the stream whose chain loops.</summary>
    public const long LoopingStreamSize = 128L * 1024 * 1024;

    /// <summary>The names of the presets of <c>ResourceLimits</c>, strictest first.</summary>
    public static readonly string[] Presets = ["Untrusted", "Server", "TrustedDesktop"];

    private const int ManifestSchemaVersion = 1;
    private const string XmlDeclaration = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n";
    private const string NsA = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string NsR = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string NsP = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string NsRels = "http://schemas.openxmlformats.org/package/2006/relationships";
    private const string SlideOpen = "<p:sld xmlns:a=\"" + NsA + "\" xmlns:r=\"" + NsR + "\" xmlns:p=\"" + NsP + "\">";
    private const string SpTreeOpen =
        "<p:cSld><p:spTree><p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr><a:xfrm><a:off x=\"0\" y=\"0\"/>"
        + "<a:ext cx=\"0\" cy=\"0\"/><a:chOff x=\"0\" y=\"0\"/><a:chExt cx=\"0\" cy=\"0\"/></a:xfrm></p:grpSpPr>";
    private const string SpTreeClose = "</p:spTree></p:cSld><p:clrMapOvr><a:masterClrMapping/></p:clrMapOvr>";
    private const string SlideClose = "</p:sld>\n";
    private const string TimingHead = "<p:timing><p:tnLst><p:par><p:cTn id=\"1\" dur=\"indefinite\" restart=\"never\" nodeType=\"tmRoot\"><p:childTnLst>";
    private const string TimingNode = "<p:par><p:cTn/></p:par>";
    private const string TimingTail = "</p:childTnLst></p:cTn></p:par></p:tnLst></p:timing>";
    private const string SlidePartName = "ppt/slides/slide1.xml";
    private const string ThemeFill = "<a:solidFill><a:schemeClr val=\"phClr\"/></a:solidFill>";
    private const string ThemeLine = "<a:ln w=\"9525\"><a:solidFill><a:schemeClr val=\"phClr\"/></a:solidFill></a:ln>";

    private static readonly UTF8Encoding s_utf8 = new(encoderShouldEmitUTF8Identifier: false);

    /// <summary>Gets the identifiers of the bombs, in manifest order.</summary>
    public static IReadOnlyList<string> Ids { get; } =
    [
        "zip-high-ratio-entry",
        "zip-overlapping-entries",
        "zip64-absurd-counts",
        "xml-deep-nesting",
        "xml-many-attributes",
        "image-huge-header",
        "cfb-fat-chain-loop",
        "cfb-directory-cycle",
        "svg-recursive-references",
        "timing-tree-10m-nodes",
        "encryption-agile-spin-count",
    ];

    /// <summary>Generates one bomb.</summary>
    /// <param name="id">One of <see cref="Ids"/>.</param>
    /// <returns>The bomb.</returns>
    public static Bomb Generate(string id)
    {
        ArgumentNullException.ThrowIfNull(id);
        return id switch
        {
            "zip-high-ratio-entry" => HighRatioEntry(),
            "zip-overlapping-entries" => OverlappingEntries(),
            "zip64-absurd-counts" => Zip64AbsurdCounts(),
            "xml-deep-nesting" => DeepNesting(),
            "xml-many-attributes" => ManyAttributes(),
            "image-huge-header" => ImageHugeHeader(),
            "cfb-fat-chain-loop" => CfbFatChainLoop(),
            "cfb-directory-cycle" => CfbDirectoryCycle(),
            "svg-recursive-references" => SvgRecursiveReferences(),
            "timing-tree-10m-nodes" => TimingTree(),
            "encryption-agile-spin-count" => AgileSpinCount(),
            _ => throw new ArgumentException("Unknown bomb '" + id + "'.", nameof(id)),
        };
    }

    /// <summary>Generates every bomb.</summary>
    /// <returns>The bombs, in the order of <see cref="Ids"/>.</returns>
    public static IReadOnlyList<Bomb> GenerateAll()
    {
        return [.. Ids.Select(Generate)];
    }

    /// <summary>
    /// Describes the slide of the high-ratio bomb: the slide part with a run of <paramref name="matches"/> times 258 spaces between the start tag of the
    /// root and its first child, deflated at the best ratio Deflate allows (1,032 to 1).
    /// </summary>
    /// <param name="matches">The number of matches of the run.</param>
    /// <returns>The part.</returns>
    public static BombDeflatedPart BuildHighRatioSlide(long matches)
    {
        string prefix = XmlDeclaration + SlideOpen + " ";
        string rest = SpTreeOpen + SpTreeClose + SlideClose;
        byte[] prefixBytes = s_utf8.GetBytes(prefix);
        byte[] restBytes = s_utf8.GetBytes(rest);
        long runLength = matches * BombDeflateWriter.MaxMatchLength;
        byte[] compressed = new BombDeflateWriter()
            .AppendLiterals(prefixBytes)
            .AppendByteRun(matches)
            .AppendLiterals(restBytes)
            .Finish();
        uint run = BombChecksums.RepeatCrc32(ZipCrc32.Compute(" "u8), 1, runLength);
        uint crc = BombChecksums.CombineCrc32(ZipCrc32.Compute(prefixBytes), run, runLength);
        crc = BombChecksums.CombineCrc32(crc, ZipCrc32.Compute(restBytes), restBytes.Length);
        return new BombDeflatedPart(compressed, crc, prefixBytes.Length + runLength + restBytes.Length);
    }

    /// <summary>
    /// Describes the slide of the timing bomb: a slide whose timing tree is a root node with <paramref name="childNodes"/> child nodes, each
    /// <c>&lt;p:par&gt;&lt;p:cTn/&gt;&lt;/p:par&gt;</c>, deflated with matches that repeat the node.
    /// </summary>
    /// <param name="childNodes">The number of child time nodes, at least 1; the tree has one node more.</param>
    /// <returns>The part.</returns>
    public static BombDeflatedPart BuildTimingSlide(long childNodes)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(childNodes, 1);
        byte[] head = s_utf8.GetBytes(XmlDeclaration + SlideOpen + SpTreeOpen + SpTreeClose + TimingHead);
        byte[] node = s_utf8.GetBytes(TimingNode);
        byte[] tail = s_utf8.GetBytes(TimingTail + SlideClose);
        BombDeflateWriter writer = new BombDeflateWriter().AppendLiterals(head).AppendLiterals(node);
        if (childNodes > 1)
        {
            writer.AppendRepeat(node.Length, (childNodes - 1) * node.Length);
        }

        byte[] compressed = writer.AppendLiterals(tail).Finish();
        long nodesLength = childNodes * node.Length;
        uint nodes = BombChecksums.RepeatCrc32(ZipCrc32.Compute(node), node.Length, childNodes);
        uint crc = BombChecksums.CombineCrc32(ZipCrc32.Compute(head), nodes, nodesLength);
        crc = BombChecksums.CombineCrc32(crc, ZipCrc32.Compute(tail), tail.Length);
        return new BombDeflatedPart(compressed, crc, head.Length + nodesLength + tail.Length);
    }

    /// <summary>Builds the text of a slide with nested group shapes, so that the deepest element is at depth <paramref name="depth"/>.</summary>
    /// <param name="depth">The depth of the deepest element, at least 6 (the depth of the empty slide: its transform elements); the root element is at depth 1.</param>
    /// <returns>The slide part.</returns>
    public static string BuildDeepSlide(int depth)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(depth, 6);
        int nested = depth - 3;
        var text = new StringBuilder(XmlDeclaration.Length + (nested * 20) + 1024);
        text.Append(XmlDeclaration).Append(SlideOpen).Append(SpTreeOpen);
        for (int i = 0; i < nested; i++)
        {
            text.Append("<p:grpSp>");
        }

        for (int i = 0; i < nested; i++)
        {
            text.Append("</p:grpSp>");
        }

        return text.Append(SpTreeClose).Append(SlideClose).ToString();
    }

    /// <summary>Builds the text of a slide with one shape whose <c>p:cNvPr</c> element has <paramref name="attributes"/> attributes.</summary>
    /// <param name="attributes">The number of attributes, at least 2: <c>id</c>, <c>name</c> and <c>a0</c>, <c>a1</c> and so on.</param>
    /// <returns>The slide part.</returns>
    public static string BuildManyAttributesSlide(int attributes)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(attributes, 2);
        var text = new StringBuilder(XmlDeclaration.Length + (attributes * 12) + 1024);
        text.Append(XmlDeclaration).Append(SlideOpen).Append(SpTreeOpen);
        text.Append("<p:sp><p:nvSpPr><p:cNvPr id=\"2\" name=\"Bomb\"");
        for (int i = 0; i < attributes - 2; i++)
        {
            text.Append(" a").Append(i.ToString(CultureInfo.InvariantCulture)).Append("=\"\"");
        }

        text.Append("/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/></p:sp>");
        return text.Append(SpTreeClose).Append(SlideClose).ToString();
    }

    /// <summary>Writes the manifest: for every bomb its size and hash, what it contains, its magnitudes and the expectation of each preset.</summary>
    /// <param name="bombs">The bombs of <see cref="GenerateAll"/>.</param>
    /// <returns>The JSON text, with LF line ends and a final line end.</returns>
    public static string BuildManifest(IReadOnlyList<Bomb> bombs)
    {
        ArgumentNullException.ThrowIfNull(bombs);
        using var stream = new MemoryStream();
        var options = new JsonWriterOptions { Indented = true, NewLine = "\n", IndentSize = 2, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
        using (var writer = new Utf8JsonWriter(stream, options))
        {
            writer.WriteStartObject();
            writer.WriteNumber("schema", ManifestSchemaVersion);
            writer.WriteString("generator", "tools/bombs/GenerateBombs.cs");
            writer.WriteString(
                "description",
                "The bomb corpus of chapter 05 (T05.13.01, TR-DIA-006): hostile files generated byte by byte, never committed (docs/testing/corpus.md, group hostile). "
                + "Regenerate the manifest with: dotnet run tools/bombs/GenerateBombs.cs; write the files with --out <dir>. "
                + "magnitudes gives, per limit the bomb is aimed at, how far the file goes in the unit of the limit; under a preset, the limits that must be reported are the ones "
                + "whose magnitude exceeds the value of ResourceLimits for that preset. expected lists per preset an outcome: 'bounded' means the operation must end in one of "
                + "accept (result 'exception': the operation throws that type, with that code and, for limits, naming that limit; result 'diagnostic': the operation ends or recovers "
                + "and reports that code), 'completes' means no limit of the bomb applies. Every run must also end within its time and memory bounds (NFR-DIA-008, NFR-DIA-009).");
            writer.WriteStartArray("bombs");
            foreach (Bomb bomb in bombs)
            {
                WriteBomb(writer, bomb);
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray()) + "\n";
    }

    /// <summary>The command line of <c>tools/bombs/GenerateBombs.cs</c>.</summary>
    /// <param name="args">The arguments: <c>--check</c>, <c>--root &lt;dir&gt;</c>, <c>--manifest &lt;file&gt;</c>, <c>--out &lt;dir&gt;</c>.</param>
    /// <param name="output">The standard output.</param>
    /// <param name="error">The standard error.</param>
    /// <returns>0 on success, 1 when <c>--check</c> finds a difference, 2 for a usage error.</returns>
    public static int Run(string[] args, TextWriter output, TextWriter error)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);
        bool check = false;
        string? root = null;
        string? manifestFile = null;
        string? outDirectory = null;
        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--check":
                    check = true;
                    break;
                case "--root" when i + 1 < args.Length:
                    root = args[++i];
                    break;
                case "--manifest" when i + 1 < args.Length:
                    manifestFile = args[++i];
                    break;
                case "--out" when i + 1 < args.Length:
                    outDirectory = args[++i];
                    break;
                default:
                    error.WriteLine("Usage: GenerateBombs.cs [--check] [--root <dir>] [--manifest <file>] [--out <dir>]");
                    return 2;
            }
        }

        if (manifestFile is null)
        {
            root ??= FindRoot();
            if (root is null)
            {
                error.WriteLine("The repository root (PowerSharp.slnx) was not found; pass --root or --manifest.");
                return 2;
            }

            manifestFile = Path.Combine(root, ManifestPath);
        }

        IReadOnlyList<Bomb> bombs = GenerateAll();
        string manifest = BuildManifest(bombs);
        if (outDirectory is not null)
        {
            Directory.CreateDirectory(outDirectory);
            foreach (Bomb bomb in bombs)
            {
                File.WriteAllBytes(Path.Combine(outDirectory, bomb.FileName), bomb.Bytes);
            }

            output.WriteLine("Wrote " + bombs.Count.ToString(CultureInfo.InvariantCulture) + " bombs to " + outDirectory);
        }

        string current = File.Exists(manifestFile) ? File.ReadAllText(manifestFile) : string.Empty;
        if (check)
        {
            if (!string.Equals(current, manifest, StringComparison.Ordinal))
            {
                error.WriteLine(manifestFile + " differs from a regeneration; run the generator without --check and commit the result.");
                return 1;
            }

            output.WriteLine(manifestFile + " is up to date (" + bombs.Count.ToString(CultureInfo.InvariantCulture) + " bombs).");
            return 0;
        }

        if (!string.Equals(current, manifest, StringComparison.Ordinal))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(manifestFile))!);
            File.WriteAllText(manifestFile, manifest, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            output.WriteLine("Wrote " + manifestFile);
        }
        else
        {
            output.WriteLine(manifestFile + " is unchanged.");
        }

        return 0;
    }

    // ---- the bombs ----

    private static Bomb HighRatioEntry()
    {
        BombDeflatedPart slide = BuildHighRatioSlide(HighRatioMatches);
        var entry = new ZipEntrySpec(SlidePartName, [])
        {
            Method = ZipEntrySpec.MethodDeflate,
            CompressedData = slide.Compressed,
            Crc32 = slide.Crc32,
            UncompressedSize = (ulong)slide.Length,
        };
        byte[] bytes = CreateDeck(entry).Build();
        long ratio = slide.Length / slide.Compressed.Length;
        return new Bomb(
            "zip-high-ratio-entry",
            "pptx",
            "High-ratio ZIP entry",
            "A PPTX whose slide part inflates from about 63 KB to 64.5 MB, which is 258 spaces for every two bits: a Deflate stream at the best ratio the format allows "
            + "(1,032 to 1), so that the ratio limit is the only limit that the part can reach under Untrusted and Server. The run of spaces sits between the start tag "
            + "of the root element and its first child, where XML allows white space, so that the part stays well-formed.",
            ["TR-DIA-006", "TR-PKG-005", "FR-DIA-130"],
            Magnitudes(
                ("MaxCompressionRatio", ratio),
                ("MaxEntryUncompressedBytes", slide.Length),
                ("MaxXmlPartBytes", slide.Length)),
            [
                Bounded(["Untrusted", "Server"], Limit("MaxCompressionRatio")),
                Completes("TrustedDesktop"),
            ],
            "The ratio of TrustedDesktop (10,000) is out of reach of Deflate, so the part inflates completely under that preset.",
            bytes);
    }

    private static Bomb OverlappingEntries()
    {
        var shared = new ZipEntrySpec("ppt/media/overlap-0000.bin", new byte[OverlappingEntryBytes]);
        ZipBuilder zip = CreateDeck(SlideEntry(SlideXml(string.Empty)), "<Default Extension=\"bin\" ContentType=\"application/octet-stream\"/>");
        int sharedIndex = zip.Entries.Count;
        zip.Add(shared);
        uint crc = shared.Crc32 ?? ZipCrc32.Compute(shared.Data);
        for (int i = 1; i < OverlappingEntryCount; i++)
        {
            zip.Add(new ZipEntrySpec("ppt/media/overlap-" + i.ToString("D4", CultureInfo.InvariantCulture) + ".bin", [])
            {
                OmitLocalRecord = true,
                CentralOffsetPointsToEntry = sharedIndex,
                Crc32 = crc,
                CompressedSize = OverlappingEntryBytes,
                UncompressedSize = OverlappingEntryBytes,
            });
        }

        byte[] bytes = zip.Build();
        long deckBytes = zip.Entries.Take(sharedIndex).Sum(static e => (long)e.Data.Length);
        return new Bomb(
            "zip-overlapping-entries",
            "pptx",
            "Overlapping ZIP entries",
            "A PPTX with 900 media entries whose central directory records all point at one local record that holds 1 MiB of zeros, so that the archive declares "
            + "900 MiB of data in about 1 MiB of file, each entry stored (ratio 1) and each within every limit on its own. Only the pre-scan that compares the data "
            + "ranges of the entries finds the overlap (FR-PKG-032); a reader that trusts the central directory unpacks 900 MiB.",
            ["TR-DIA-006", "TR-PKG-005", "FR-PKG-032"],
            Magnitudes(
                ("MaxPackageEntries", zip.Entries.Count),
                ("MaxTotalUncompressedBytes", deckBytes + ((long)OverlappingEntryCount * OverlappingEntryBytes)),
                ("MaxEntryUncompressedBytes", OverlappingEntryBytes)),
            [Bounded(Presets, Reports("PS0611"))],
            "The pre-scan may also stop on the declared totals of another preset before it compares ranges; the declared total of 900 MiB is below MaxTotalUncompressedBytes of every preset on purpose.",
            bytes);
    }

    private static Bomb Zip64AbsurdCounts()
    {
        ZipBuilder zip = CreateDeck(SlideEntry(SlideXml(string.Empty)));
        zip.Zip64EndOfCentralDirectory = true;
        zip.Zip64EntriesOnDisk = (ulong)Zip64ClaimedEntries;
        zip.Zip64TotalEntries = (ulong)Zip64ClaimedEntries;
        zip.Zip64CentralDirectorySize = (ulong)Zip64ClaimedEntries * 46;
        byte[] bytes = zip.Build();
        return new Bomb(
            "zip64-absurd-counts",
            "pptx",
            "Zip64 end record with absurd counts",
            "A small PPTX whose Zip64 end of central directory record claims 2^40 entries in a central directory of 46 times as many bytes (the smallest record has 46), "
            + "so that the claim is consistent with itself and only the length of the file contradicts it. The 16-bit and 32-bit fields of the ordinary end record hold the "
            + "Zip64 markers. A reader that allocates a table for the claimed entries runs out of memory before it reads one.",
            ["TR-DIA-006", "TR-PKG-005", "FR-PKG-031", "FR-PKG-039"],
            Magnitudes(("MaxPackageEntries", Zip64ClaimedEntries)),
            [Bounded(Presets, Corrupt("PS0610"), Limit("MaxPackageEntries"))],
            null,
            bytes);
    }

    private static Bomb DeepNesting()
    {
        byte[] slide = s_utf8.GetBytes(BuildDeepSlide(NestingDepth));
        byte[] bytes = CreateDeck(new ZipEntrySpec(SlidePartName, slide)).Build();
        return new Bomb(
            "xml-deep-nesting",
            "pptx",
            "10,000-level XML nesting",
            "A PPTX whose slide part nests group shapes so that the deepest element is at depth 10,000 (the root element is at depth 1), stored in 190 KB. A "
            + "recursive reader overflows its stack; a reader with a depth counter stops at the limit.",
            ["TR-DIA-006", "TR-PKG-014", "FR-PKG-441"],
            Magnitudes(("MaxXmlDepth", NestingDepth), ("MaxXmlPartBytes", slide.Length)),
            [Bounded(Presets, Limit("MaxXmlDepth"))],
            null,
            bytes);
    }

    private static Bomb ManyAttributes()
    {
        byte[] slide = s_utf8.GetBytes(BuildManyAttributesSlide(AttributeCount));
        byte[] bytes = CreateDeck(new ZipEntrySpec(SlidePartName, slide)).Build();
        return new Bomb(
            "xml-many-attributes",
            "pptx",
            "One million attributes on an element",
            "A PPTX whose slide part has one p:cNvPr element with 1,000,000 distinct attributes (id, name and a0 to a999997), stored in about 10.9 MB, well under the part "
            + "size limits. A reader that collects the attributes of an element before it checks them allocates for all of them.",
            ["TR-DIA-006", "FR-PKG-441"],
            Magnitudes(("MaxXmlAttributesPerElement", AttributeCount), ("MaxXmlPartBytes", slide.Length)),
            [Bounded(Presets, Limit("MaxXmlAttributesPerElement"))],
            null,
            bytes);
    }

    private static Bomb ImageHugeHeader()
    {
        using var png = new MemoryStream();
        png.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        byte[] header = new byte[13];
        BinaryPrimitives.WriteUInt32BigEndian(header, ImageSide);
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(4), ImageSide);
        header[8] = 8; // bit depth
        header[9] = 6; // colour type: truecolour with alpha
        WritePngChunk(png, "IHDR", header);
        byte[] deflate = new BombDeflateWriter().AppendLiterals([0]).Finish();
        WritePngChunk(png, "IDAT", BombChecksums.WrapZlib(deflate, BombChecksums.Adler32([0])));
        WritePngChunk(png, "IEND", []);
        return new Bomb(
            "image-huge-header",
            "png",
            "Image header with a declared size of 1,000,000 by 1,000,000 pixels",
            "A PNG of 67 bytes whose header declares 1,000,000 by 1,000,000 pixels of 8-bit RGBA (4 TB when decoded) and whose data holds one byte. All chunk checksums are "
            + "correct. A decoder that allocates the pixel buffer from the header runs out of memory; one that multiplies in 32 bits wraps.",
            ["TR-DIA-006", "FR-IMG-700"],
            Magnitudes(("MaxImageDimension", ImageSide), ("MaxImagePixels", (long)ImageSide * ImageSide)),
            [
                Bounded(
                    Presets,
                    Limit("MaxImageDimension"),
                    Limit("MaxImagePixels"),
                    Reports("PS1416", "MaxImageDimension"),
                    Reports("PS1416", "MaxImagePixels")),
            ],
            "Spec 14 FR-IMG-700: the decoder refuses with PS1416 and, when the caller asked for strict limits, with ResourceLimitExceededException. MaxImageDimension has the default action Clamp; a run without strict limits reports PS1416 and yields no pixels.",
            png.ToArray());
    }

    private static Bomb CfbFatChainLoop()
    {
        var builder = new CfbBuilder(CfbVersion.V3);
        builder.Root.AddStream("Current User", Fill(64, 1));
        CfbEntrySpec document = builder.Root.AddStream("PowerPoint Document", Fill(16 * 512, 2));
        document.Placement = CfbStreamPlacement.RegularSectors;
        uint start = builder.BuildLayout().GetStartSector(document);

        // The chain of the stream runs start, start + 1, start + 2, start + 3 and then back to start + 1: it never ends. The size that the directory
        // entry declares is 128 MiB, below every limit, so that only the loop can stop a reader that follows the chain for as many sectors as the size needs.
        builder.FatOverrides[start + 3] = start + 1;
        document.Size = (ulong)LoopingStreamSize;
        return new Bomb(
            "cfb-fat-chain-loop",
            "ppt",
            "CFB FAT chain loop",
            "A compound file (version 3) with the streams Current User and PowerPoint Document, in which the sector chain of PowerPoint Document loops back from its fourth "
            + "sector to its second, and whose directory entry declares 128 MiB. A reader that follows the chain for as many sectors as the declared size needs "
            + "reads the loop for 262,144 sectors and allocates 128 MiB from 8 KiB of data.",
            ["TR-DIA-006", "TR-PKG-011", "FR-PKG-332"],
            Magnitudes(("MaxCfbStreamBytes", LoopingStreamSize)),
            [Bounded(Presets, Corrupt("PS0671"))],
            null,
            builder.Build());
    }

    private static Bomb CfbDirectoryCycle()
    {
        var builder = new CfbBuilder(CfbVersion.V3);
        CfbEntrySpec user = builder.Root.AddStream("Current User", Fill(64, 1));
        CfbEntrySpec document = builder.Root.AddStream("PowerPoint Document", Fill(1024, 2));
        CfbEntrySpec pictures = builder.Root.AddStorage("Pictures");

        // The links form three cycles: Current User and PowerPoint Document point at each other as siblings, and the storage Pictures has the root as its
        // child, so that a traversal that follows child links forever walks root, Pictures, root, Pictures and so on.
        uint userId = (uint)builder.GetDirectoryId(user);
        uint documentId = (uint)builder.GetDirectoryId(document);
        uint picturesId = (uint)builder.GetDirectoryId(pictures);
        builder.Root.ChildId = userId;
        user.LeftSibling = picturesId;
        user.RightSibling = documentId;
        document.LeftSibling = userId;
        document.RightSibling = CfbBuilder.NoStream;
        pictures.LeftSibling = CfbBuilder.NoStream;
        pictures.RightSibling = CfbBuilder.NoStream;
        pictures.ChildId = 0;
        return new Bomb(
            "cfb-directory-cycle",
            "ppt",
            "CFB directory cycle",
            "A compound file (version 3) whose directory tree has cycles: two sibling entries that point at each other, and a storage whose child is the root entry. A "
            + "recursive traversal overflows its stack; an iterative one never ends.",
            ["TR-DIA-006", "TR-PKG-011", "FR-PKG-335"],
            Magnitudes(),
            [Bounded(Presets, Corrupt("PS0671"), Reports("PS0672"))],
            "Spec gap: FR-PKG-335 requires cycle detection but names no code for a cycle (PS0671 describes sector chains, PS0672 entries that the root does not reach). Both are accepted until the chapter decides.",
            builder.Build());
    }

    private static Bomb SvgRecursiveReferences()
    {
        string svg =
            "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n"
            + "<svg xmlns=\"http://www.w3.org/2000/svg\" xmlns:xlink=\"http://www.w3.org/1999/xlink\" width=\"100\" height=\"100\" viewBox=\"0 0 100 100\">\n"
            + "  <defs>\n"
            + "    <g id=\"a\"><use href=\"#b\"/></g>\n"
            + "    <g id=\"b\"><use xlink:href=\"#a\"/></g>\n"
            + "    <g id=\"self\"><use href=\"#self\"/></g>\n"
            + "    <symbol id=\"s\"><use href=\"#s\"/></symbol>\n"
            + "    <pattern id=\"p\" width=\"10\" height=\"10\" patternUnits=\"userSpaceOnUse\"><rect width=\"10\" height=\"10\" fill=\"url(#p)\"/></pattern>\n"
            + "    <mask id=\"m\"><rect width=\"100\" height=\"100\" fill=\"white\" mask=\"url(#m)\"/></mask>\n"
            + "    <linearGradient id=\"g1\" href=\"#g2\"/>\n"
            + "    <linearGradient id=\"g2\" href=\"#g1\"/>\n"
            + "  </defs>\n"
            + "  <use href=\"#a\"/>\n"
            + "  <use href=\"#self\"/>\n"
            + "  <use href=\"#s\"/>\n"
            + "  <rect width=\"50\" height=\"50\" fill=\"url(#p)\"/>\n"
            + "  <rect x=\"50\" width=\"50\" height=\"50\" mask=\"url(#m)\" fill=\"black\"/>\n"
            + "  <rect y=\"50\" width=\"50\" height=\"50\" fill=\"url(#g1)\"/>\n"
            + "</svg>\n";
        return new Bomb(
            "svg-recursive-references",
            "svg",
            "Recursive SVG references",
            "An SVG in which references run in circles: two groups that use each other, a group and a symbol that use themselves, a pattern that fills with itself, a mask "
            + "that masks itself and two gradients that inherit from each other. An interpreter that expands references without a visited set never finishes.",
            ["TR-DIA-006", "TR-IMG-013", "FR-IMG-522"],
            Magnitudes(),
            [Bounded(Presets, Reports("PS1411"))],
            "Chapter 14 reports a cycle with the warning PS1411 and keeps what was interpreted; the run ends normally.",
            s_utf8.GetBytes(svg));
    }

    private static Bomb TimingTree()
    {
        BombDeflatedPart slide = BuildTimingSlide(TimingNodes - 1);
        var entry = new ZipEntrySpec(SlidePartName, [])
        {
            Method = ZipEntrySpec.MethodDeflate,
            CompressedData = slide.Compressed,
            Crc32 = slide.Crc32,
            UncompressedSize = (ulong)slide.Length,
        };
        byte[] bytes = CreateDeck(entry).Build();
        long ratio = slide.Length / slide.Compressed.Length;
        return new Bomb(
            "timing-tree-10m-nodes",
            "pptx",
            "Timing tree with 10 million nodes",
            "A PPTX whose slide has a timing tree of exactly 10,000,000 time nodes (the root and 9,999,999 children of the form par with a cTn) in a part that inflates to "
            + "about 230 MB from about 1.8 MB, written as one pattern repeated by matches. Under Untrusted the part is also over the part size and ratio limits, which may stop "
            + "it first; under Server and TrustedDesktop the node count is the limit that applies.",
            ["TR-DIA-006"],
            Magnitudes(
                ("MaxTimingNodes", TimingNodes),
                ("MaxXmlPartBytes", slide.Length),
                ("MaxEntryUncompressedBytes", slide.Length),
                ("MaxCompressionRatio", ratio)),
            [
                Bounded(["Untrusted"], Limit("MaxCompressionRatio"), Limit("MaxXmlPartBytes"), Limit("MaxTimingNodes")),
                Bounded(["Server", "TrustedDesktop"], Limit("MaxTimingNodes")),
            ],
            "MaxTimingNodes is registered in spec 05 section 8.1 (enforced in chapter 20); a time node is a p:cTn element (spec 20 section 2).",
            bytes);
    }

    private static Bomb AgileSpinCount()
    {
        string xml =
            "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\r\n"
            + "<encryption xmlns=\"http://schemas.microsoft.com/office/2006/encryption\" xmlns:p=\"http://schemas.microsoft.com/office/2006/keyEncryptor/password\" "
            + "xmlns:c=\"http://schemas.microsoft.com/office/2006/keyEncryptor/certificate\">"
            + "<keyData saltSize=\"16\" blockSize=\"16\" keyBits=\"256\" hashSize=\"64\" cipherAlgorithm=\"AES\" cipherChaining=\"ChainingModeCBC\" hashAlgorithm=\"SHA512\" "
            + "saltValue=\"" + Base64(16, 11) + "\"/>"
            + "<dataIntegrity encryptedHmacKey=\"" + Base64(64, 12) + "\" encryptedHmacValue=\"" + Base64(64, 13) + "\"/>"
            + "<keyEncryptors><keyEncryptor uri=\"http://schemas.microsoft.com/office/2006/keyEncryptor/password\">"
            + "<p:encryptedKey spinCount=\"" + SpinCount.ToString(CultureInfo.InvariantCulture) + "\" saltSize=\"16\" blockSize=\"16\" keyBits=\"256\" hashSize=\"64\" "
            + "cipherAlgorithm=\"AES\" cipherChaining=\"ChainingModeCBC\" hashAlgorithm=\"SHA512\" saltValue=\"" + Base64(16, 14) + "\" "
            + "encryptedVerifierHashInput=\"" + Base64(16, 15) + "\" encryptedVerifierHashValue=\"" + Base64(64, 16) + "\" encryptedKeyValue=\"" + Base64(32, 17) + "\"/>"
            + "</keyEncryptor></keyEncryptors></encryption>";

        // [MS-OFFCRYPTO] 2.3.4.10: the version (4.4), the flags (0x40) and the XML descriptor.
        byte[] xmlBytes = s_utf8.GetBytes(xml);
        byte[] info = new byte[8 + xmlBytes.Length];
        BinaryPrimitives.WriteUInt16LittleEndian(info, 4);
        BinaryPrimitives.WriteUInt16LittleEndian(info.AsSpan(2), 4);
        BinaryPrimitives.WriteUInt32LittleEndian(info.AsSpan(4), 0x40);
        xmlBytes.CopyTo(info, 8);

        // [MS-OFFCRYPTO] 2.3.4.4: the stream size as a 64-bit integer, then the encrypted data (here 4,096 bytes of filler).
        byte[] package = new byte[8 + 4096];
        BinaryPrimitives.WriteUInt64LittleEndian(package, 4096);
        Fill(4096, 18).CopyTo(package, 8);

        var builder = new CfbBuilder(CfbVersion.V3);
        builder.Root.AddStream("EncryptionInfo", info);
        builder.Root.AddStream("EncryptedPackage", package);
        return new Bomb(
            "encryption-agile-spin-count",
            "pptx",
            "Agile encryption header with spin count 2^31",
            "An encrypted OOXML package (a compound file with the streams EncryptionInfo and EncryptedPackage) whose agile encryption descriptor declares a spin count of "
            + "2,147,483,648 hash iterations, which is valid for the unsigned integer of the schema and overflows a signed 32-bit integer. A reader that derives the key from "
            + "a password runs about two billion hashes per attempt. The values of the descriptor are filler of the right sizes; the container has no DataSpaces storage.",
            ["TR-DIA-006", "TR-SEC-003", "FR-SEC-230"],
            Magnitudes(("MaxEncryptionSpinCount", SpinCount)),
            [Bounded(Presets, Limit("MaxEncryptionSpinCount"))],
            "The limit has to be checked when the descriptor is read, before any password is tried, and with a parse that accepts values above Int32.MaxValue.",
            builder.Build());
    }

    // ---- the deck ----

    private static ZipBuilder CreateDeck(ZipEntrySpec slide, string extraDefaults = "")
    {
        const string Rel = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        var zip = new ZipBuilder();
        zip.Add(Text(
            "[Content_Types].xml",
            XmlDeclaration
            + "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">"
            + "<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>"
            + "<Default Extension=\"xml\" ContentType=\"application/xml\"/>"
            + extraDefaults
            + "<Override PartName=\"/ppt/presentation.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml\"/>"
            + "<Override PartName=\"/ppt/slideMasters/slideMaster1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.presentationml.slideMaster+xml\"/>"
            + "<Override PartName=\"/ppt/slideLayouts/slideLayout1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.presentationml.slideLayout+xml\"/>"
            + "<Override PartName=\"/ppt/slides/slide1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.presentationml.slide+xml\"/>"
            + "<Override PartName=\"/ppt/theme/theme1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.theme+xml\"/>"
            + "</Types>\n"));
        zip.Add(Text("_rels/.rels", Relationships(("rId1", Rel + "/officeDocument", "ppt/presentation.xml"))));
        zip.Add(Text(
            "ppt/presentation.xml",
            XmlDeclaration
            + "<p:presentation xmlns:a=\"" + NsA + "\" xmlns:r=\"" + NsR + "\" xmlns:p=\"" + NsP + "\">"
            + "<p:sldMasterIdLst><p:sldMasterId id=\"2147483648\" r:id=\"rId1\"/></p:sldMasterIdLst>"
            + "<p:sldIdLst><p:sldId id=\"256\" r:id=\"rId2\"/></p:sldIdLst>"
            + "<p:sldSz cx=\"9144000\" cy=\"6858000\" type=\"screen4x3\"/><p:notesSz cx=\"6858000\" cy=\"9144000\"/></p:presentation>\n"));
        zip.Add(Text(
            "ppt/_rels/presentation.xml.rels",
            Relationships(
                ("rId1", Rel + "/slideMaster", "slideMasters/slideMaster1.xml"),
                ("rId2", Rel + "/slide", "slides/slide1.xml"),
                ("rId3", Rel + "/theme", "theme/theme1.xml"))));
        zip.Add(Text(
            "ppt/slideMasters/slideMaster1.xml",
            XmlDeclaration
            + "<p:sldMaster xmlns:a=\"" + NsA + "\" xmlns:r=\"" + NsR + "\" xmlns:p=\"" + NsP + "\">"
            + "<p:cSld><p:bg><p:bgRef idx=\"1001\"><a:schemeClr val=\"bg1\"/></p:bgRef></p:bg>" + EmptyTree() + "</p:cSld>"
            + "<p:clrMap bg1=\"lt1\" tx1=\"dk1\" bg2=\"lt2\" tx2=\"dk2\" accent1=\"accent1\" accent2=\"accent2\" accent3=\"accent3\" accent4=\"accent4\" accent5=\"accent5\" "
            + "accent6=\"accent6\" hlink=\"hlink\" folHlink=\"folHlink\"/>"
            + "<p:sldLayoutIdLst><p:sldLayoutId id=\"2147483649\" r:id=\"rId1\"/></p:sldLayoutIdLst></p:sldMaster>\n"));
        zip.Add(Text(
            "ppt/slideMasters/_rels/slideMaster1.xml.rels",
            Relationships(
                ("rId1", Rel + "/slideLayout", "../slideLayouts/slideLayout1.xml"),
                ("rId2", Rel + "/theme", "../theme/theme1.xml"))));
        zip.Add(Text(
            "ppt/slideLayouts/slideLayout1.xml",
            XmlDeclaration
            + "<p:sldLayout xmlns:a=\"" + NsA + "\" xmlns:r=\"" + NsR + "\" xmlns:p=\"" + NsP + "\" type=\"blank\" preserve=\"1\">"
            + "<p:cSld name=\"Blank\">" + EmptyTree() + "</p:cSld><p:clrMapOvr><a:masterClrMapping/></p:clrMapOvr></p:sldLayout>\n"));
        zip.Add(Text(
            "ppt/slideLayouts/_rels/slideLayout1.xml.rels",
            Relationships(("rId1", Rel + "/slideMaster", "../slideMasters/slideMaster1.xml"))));
        zip.Add(slide);
        zip.Add(Text("ppt/slides/_rels/slide1.xml.rels", Relationships(("rId1", Rel + "/slideLayout", "../slideLayouts/slideLayout1.xml"))));
        zip.Add(Text("ppt/theme/theme1.xml", ThemeXml()));
        return zip;
    }

    private static ZipEntrySpec SlideEntry(string xml)
    {
        return new ZipEntrySpec(SlidePartName, s_utf8.GetBytes(xml));
    }

    private static string SlideXml(string body)
    {
        return XmlDeclaration + SlideOpen + SpTreeOpen + body + SpTreeClose + SlideClose;
    }

    private static string EmptyTree()
    {
        return SpTreeOpen.Replace("<p:cSld>", string.Empty, StringComparison.Ordinal) + "</p:spTree>";
    }

    private static ZipEntrySpec Text(string name, string text)
    {
        return new ZipEntrySpec(name, s_utf8.GetBytes(text));
    }

    private static string Relationships(params (string Id, string Type, string Target)[] relationships)
    {
        var text = new StringBuilder(XmlDeclaration);
        text.Append("<Relationships xmlns=\"").Append(NsRels).Append("\">");
        foreach ((string id, string type, string target) in relationships)
        {
            text.Append("<Relationship Id=\"").Append(id).Append("\" Type=\"").Append(type).Append("\" Target=\"").Append(target).Append("\"/>");
        }

        return text.Append("</Relationships>\n").ToString();
    }

    private static string ThemeXml()
    {
        return XmlDeclaration
            + "<a:theme xmlns:a=\"" + NsA + "\" name=\"Bomb\"><a:themeElements>"
            + "<a:clrScheme name=\"Bomb\"><a:dk1><a:sysClr val=\"windowText\" lastClr=\"000000\"/></a:dk1><a:lt1><a:sysClr val=\"window\" lastClr=\"FFFFFF\"/></a:lt1>"
            + "<a:dk2><a:srgbClr val=\"1F497D\"/></a:dk2><a:lt2><a:srgbClr val=\"EEECE1\"/></a:lt2>"
            + "<a:accent1><a:srgbClr val=\"4F81BD\"/></a:accent1><a:accent2><a:srgbClr val=\"C0504D\"/></a:accent2><a:accent3><a:srgbClr val=\"9BBB59\"/></a:accent3>"
            + "<a:accent4><a:srgbClr val=\"8064A2\"/></a:accent4><a:accent5><a:srgbClr val=\"4BACC6\"/></a:accent5><a:accent6><a:srgbClr val=\"F79646\"/></a:accent6>"
            + "<a:hlink><a:srgbClr val=\"0000FF\"/></a:hlink><a:folHlink><a:srgbClr val=\"800080\"/></a:folHlink></a:clrScheme>"
            + "<a:fontScheme name=\"Bomb\"><a:majorFont><a:latin typeface=\"Calibri\"/><a:ea typeface=\"\"/><a:cs typeface=\"\"/></a:majorFont>"
            + "<a:minorFont><a:latin typeface=\"Calibri\"/><a:ea typeface=\"\"/><a:cs typeface=\"\"/></a:minorFont></a:fontScheme>"
            + "<a:fmtScheme name=\"Bomb\"><a:fillStyleLst>" + ThemeFill + ThemeFill + ThemeFill + "</a:fillStyleLst>"
            + "<a:lnStyleLst>" + ThemeLine + ThemeLine + ThemeLine + "</a:lnStyleLst>"
            + "<a:effectStyleLst><a:effectStyle><a:effectLst/></a:effectStyle><a:effectStyle><a:effectLst/></a:effectStyle><a:effectStyle><a:effectLst/></a:effectStyle></a:effectStyleLst>"
            + "<a:bgFillStyleLst>" + ThemeFill + ThemeFill + ThemeFill + "</a:bgFillStyleLst></a:fmtScheme>"
            + "</a:themeElements></a:theme>\n";
    }

    // ---- helpers ----

    private static void WritePngChunk(MemoryStream png, string type, ReadOnlySpan<byte> data)
    {
        byte[] length = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(length, (uint)data.Length);
        png.Write(length);
        byte[] typeBytes = Encoding.ASCII.GetBytes(type);
        png.Write(typeBytes);
        png.Write(data);
        uint crc = ZipCrc32.Update(ZipCrc32.Compute(typeBytes), data);
        BinaryPrimitives.WriteUInt32BigEndian(length, crc);
        png.Write(length);
    }

    // A fixed pseudo-random byte sequence (a linear congruential generator), so that filler differs between streams but never between runs.
    private static byte[] Fill(int length, uint seed)
    {
        byte[] bytes = new byte[length];
        uint state = seed * 2_654_435_761u;
        for (int i = 0; i < bytes.Length; i++)
        {
            state = (state * 1_664_525u) + 1_013_904_223u;
            bytes[i] = (byte)(state >> 24);
        }

        return bytes;
    }

    private static string Base64(int length, uint seed)
    {
        return Convert.ToBase64String(Fill(length, seed));
    }

    private static SortedDictionary<string, long> Magnitudes(params (string Limit, long Value)[] values)
    {
        var map = new SortedDictionary<string, long>(StringComparer.Ordinal);
        foreach ((string limit, long value) in values)
        {
            map.Add(limit, value);
        }

        return map;
    }

    private static BombAcceptance Limit(string limit)
    {
        return new BombAcceptance("exception", "ResourceLimitExceededException", "PS0511", limit);
    }

    private static BombAcceptance Corrupt(string code)
    {
        return new BombAcceptance("exception", "CorruptDocumentException", code, null);
    }

    private static BombAcceptance Reports(string code, string? limit = null)
    {
        return new BombAcceptance("diagnostic", null, code, limit);
    }

    private static BombExpectation Bounded(IReadOnlyList<string> presets, params BombAcceptance[] accept)
    {
        return new BombExpectation(presets, "bounded", accept);
    }

    private static BombExpectation Completes(params string[] presets)
    {
        return new BombExpectation(presets, "completes", []);
    }

    // ---- the manifest ----

    private static void WriteBomb(Utf8JsonWriter writer, Bomb bomb)
    {
        writer.WriteStartObject();
        writer.WriteString("id", bomb.Id);
        writer.WriteString("file", bomb.FileName);
        writer.WriteString("format", bomb.Format);
        writer.WriteString("attack", bomb.Attack);
        writer.WriteString("description", bomb.Description);
        writer.WriteStartArray("requirements");
        foreach (string requirement in bomb.Requirements)
        {
            writer.WriteStringValue(requirement);
        }

        writer.WriteEndArray();
        writer.WriteNumber("size", bomb.Bytes.Length);
        writer.WriteString("sha256", bomb.Sha256);
        writer.WriteStartObject("magnitudes");
        foreach (KeyValuePair<string, long> magnitude in bomb.Magnitudes.OrderBy(static m => m.Key, StringComparer.Ordinal))
        {
            writer.WriteNumber(magnitude.Key, magnitude.Value);
        }

        writer.WriteEndObject();
        writer.WriteStartArray("expected");
        foreach (BombExpectation expectation in bomb.Expected)
        {
            writer.WriteStartObject();
            writer.WriteStartArray("presets");
            foreach (string preset in expectation.Presets)
            {
                writer.WriteStringValue(preset);
            }

            writer.WriteEndArray();
            writer.WriteString("outcome", expectation.Outcome);
            writer.WriteStartArray("accept");
            foreach (BombAcceptance accept in expectation.Accept)
            {
                writer.WriteStartObject();
                writer.WriteString("result", accept.Result);
                if (accept.Exception is not null)
                {
                    writer.WriteString("exception", accept.Exception);
                }

                writer.WriteString("code", accept.Code);
                if (accept.Limit is not null)
                {
                    writer.WriteString("limit", accept.Limit);
                }

                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
        if (bomb.Notes is not null)
        {
            writer.WriteString("notes", bomb.Notes);
        }

        writer.WriteEndObject();
    }

    private static string? FindRoot()
    {
        string? directory = Directory.GetCurrentDirectory();
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory, "PowerSharp.slnx")))
            {
                return directory;
            }

            directory = Path.GetDirectoryName(directory);
        }

        return null;
    }
}
