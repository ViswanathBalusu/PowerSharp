// Copyright (c) PowerSharp contributors. Licensed under the MIT license.
// The generator of tools/bombs/GenerateDamagedZips.cs (T06.07.04): two base decks and the damaged archives made from them, with the
// parts that recovery must find in each. This file is compiled into the file-based app with #:include and into
// tests/PowerSharp.Conformance, which regenerates the archives in process and checks them against corpus/damaged/manifest.json.

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using PowerSharp.Testing.Builders;

namespace PowerSharp.Bombs;

/// <summary>How the data of a part of a base deck is stored.</summary>
internal enum DeckMethod
{
    /// <summary>Method 0: the bytes as they are.</summary>
    Stored,

    /// <summary>Method 8 with one final block of fixed Huffman codes (RFC 1951 BTYPE 01), written by <see cref="FixedHuffmanDeflate"/>.</summary>
    FixedHuffman,

    /// <summary>Method 8 with uncompressed blocks (RFC 1951 BTYPE 00).</summary>
    StoredBlocks,
}

/// <summary>One part of a base deck: its item name, its content and how the archive stores it.</summary>
/// <param name="Name">The ZIP item name.</param>
/// <param name="Data">The uncompressed content.</param>
/// <param name="Method">How the data is stored.</param>
/// <param name="Descriptor">Whether a data descriptor (general-purpose bit 3) follows the data and the local header has no CRC and sizes.</param>
/// <param name="SignedDescriptor">Whether the descriptor starts with the optional signature.</param>
internal sealed record DeckPart(string Name, byte[] Data, DeckMethod Method, bool Descriptor = false, bool SignedDescriptor = true);

/// <summary>A base deck: an intact archive that the damage is applied to.</summary>
/// <param name="Id">The identifier used in the manifest.</param>
/// <param name="Format">The format the deck imitates (<c>pptx</c> or <c>odp</c>); also the file extension.</param>
/// <param name="Description">What the deck contains and why.</param>
/// <param name="Parts">The parts, in the order of the archive.</param>
internal sealed record Deck(string Id, string Format, string Description, IReadOnlyList<DeckPart> Parts);

/// <summary>What opening a damaged archive must give under one recovery mode.</summary>
/// <param name="Opens">Whether the archive opens; when no entry can be recovered it fails with PS0610.</param>
/// <param name="Recovered">Whether the entry list was rebuilt from the local headers (PS0615).</param>
/// <param name="TruncatedEntry">Whether a cut-off final entry is reported (PS0616).</param>
/// <param name="Parts">The item names of the entries that can be read, in archive order.</param>
internal sealed record RecoveryExpectation(bool Opens, bool Recovered, bool TruncatedEntry, IReadOnlyList<string> Parts)
{
    /// <summary>Returns whether another expectation says the same.</summary>
    /// <param name="other">The other expectation.</param>
    /// <returns><see langword="true"/> when every field is equal.</returns>
    public bool SameAs(RecoveryExpectation other)
    {
        return Opens == other.Opens
            && Recovered == other.Recovered
            && TruncatedEntry == other.TruncatedEntry
            && Parts.SequenceEqual(other.Parts, StringComparer.Ordinal);
    }
}

/// <summary>One generated archive: its bytes, the damage and what recovery must find.</summary>
/// <param name="Id">The identifier: <c>&lt;deck&gt;/&lt;damage&gt;</c>.</param>
/// <param name="Deck">The deck that was damaged.</param>
/// <param name="Damage">The kind of damage: <c>none</c>, <c>truncate</c>, <c>central-directory-removed</c>, <c>central-directory-and-end-record-removed</c>,
/// <c>central-directory-zeroed</c>, <c>garbage-prefix</c>, <c>corrupted-local-header</c> or <c>corrupted-local-header-without-central-directory</c>.</param>
/// <param name="Description">A sentence that says what was done.</param>
/// <param name="Offset">The offset of the cut (truncation) or of the damaged byte, or <see langword="null"/>.</param>
/// <param name="Bytes">The archive.</param>
/// <param name="OnFailure">The expectation with <c>ZipRecoveryMode.OnFailure</c>, the default.</param>
/// <param name="Always">The expectation with <c>ZipRecoveryMode.Always</c>.</param>
internal sealed record DamagedArchive(
    string Id,
    Deck Deck,
    string Damage,
    string Description,
    long? Offset,
    byte[] Bytes,
    RecoveryExpectation OnFailure,
    RecoveryExpectation Always)
{
    /// <summary>Gets the SHA-256 of the archive, in lower-case hexadecimal.</summary>
    public string Sha256 => Convert.ToHexStringLower(SHA256.HashData(Bytes));

    /// <summary>Gets the file name for <c>--out</c>: the identifier without the slash, with the extension of the deck format.</summary>
    public string FileName => Id.Replace('/', '-') + "." + Deck.Format;
}

/// <summary>
/// Generates the damaged archives of the corpus group <c>malformed</c> for ZIP recovery (T06.07.04, FR-PKG-080, FR-PKG-083; spec 06 section 6.4):
/// two base decks built byte by byte with <see cref="ZipBuilder"/> (independent of every PowerSharp writer and of <c>ZipArchive</c>), and for each deck
/// the intact archive, truncations at ten places, the central directory removed in three ways, a garbage prefix and one corrupted local header (with
/// the central directory intact and without it).
/// </summary>
/// <remarks>
/// <para>
/// Everything is computed from the layout that the builder reports and from the rules of spec 06 section 6.4 and FR-PKG-083, never from the code
/// under test: an entry survives a cut when its data ends before the cut; the scan stops at a local header that is not a local header; a cut inside an
/// entry drops that entry and is reported with PS0616; any other end of the scan is not.
/// </para>
/// <para>
/// The output depends on nothing but this file and the builder: the content of the parts is literal text and a fixed pseudo-random sequence, and the
/// Deflate data is written by <see cref="FixedHuffmanDeflate"/>, not by the runtime's zlib, so the bytes and their hashes are the same on every
/// platform and runtime version.
/// </para>
/// </remarks>
internal static class DamagedZipGenerator
{
    /// <summary>The path of the manifest below the repository root.</summary>
    public const string ManifestPath = "corpus/damaged/manifest.json";

    /// <summary>The number of places where each deck is cut off.</summary>
    public const int TruncationCount = 10;

    private const int CorruptedEntryIndex = 5;
    private const int FixedHeaderLength = 30;
    private const int SignatureLength = 4;
    private const int PrefixLength = 37;
    private const int ManifestSchemaVersion = 1;

    /// <summary>Builds the two base decks.</summary>
    /// <returns>The decks, deck A first.</returns>
    public static IReadOnlyList<Deck> Decks()
    {
        return [DeckA(), DeckB()];
    }

    /// <summary>Builds the intact archive of a deck, with the layout of its structures.</summary>
    /// <param name="deck">The deck.</param>
    /// <returns>The bytes and the offsets.</returns>
    public static ZipLayout BuildIntact(Deck deck)
    {
        ArgumentNullException.ThrowIfNull(deck);
        var builder = new ZipBuilder();
        foreach (DeckPart part in deck.Parts)
        {
            builder.Add(ToSpec(part));
        }

        return builder.BuildLayout();
    }

    /// <summary>Generates every archive of every deck.</summary>
    /// <returns>The archives, grouped by deck, in a fixed order.</returns>
    public static IReadOnlyList<DamagedArchive> Generate()
    {
        List<DamagedArchive> archives = [];
        foreach (Deck deck in Decks())
        {
            archives.AddRange(GenerateDeck(deck));
        }

        return archives;
    }

    /// <summary>Writes the manifest: the decks, and for each archive its size, its hash, the damage and the expected result.</summary>
    /// <param name="archives">The archives of <see cref="Generate"/>.</param>
    /// <returns>The JSON text, with LF line ends and a final line end.</returns>
    public static string BuildManifest(IReadOnlyList<DamagedArchive> archives)
    {
        ArgumentNullException.ThrowIfNull(archives);
        using var stream = new MemoryStream();
        var options = new JsonWriterOptions { Indented = true, NewLine = "\n", IndentSize = 2 };
        using (var writer = new Utf8JsonWriter(stream, options))
        {
            writer.WriteStartObject();
            writer.WriteNumber("schema", ManifestSchemaVersion);
            writer.WriteString("generator", "tools/bombs/GenerateDamagedZips.cs");
            writer.WriteString(
                "description",
                "Damaged ZIP archives for the recovery of spec 06 section 6.4 (T06.07.04). Regenerate with: dotnet run tools/bombs/GenerateDamagedZips.cs. "
                + "onFailure is the result with ZipRecoveryMode.OnFailure (the default); always is the result with ZipRecoveryMode.Always and is left out when it is the same. "
                + "parts lists the item names that can be read, in archive order.");
            writer.WriteStartArray("decks");
            foreach (Deck deck in Decks())
            {
                WriteDeck(writer, deck);
            }

            writer.WriteEndArray();
            writer.WriteStartArray("archives");
            foreach (DamagedArchive archive in archives)
            {
                WriteArchive(writer, archive);
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray()) + "\n";
    }

    /// <summary>The command line of <c>tools/bombs/GenerateDamagedZips.cs</c>.</summary>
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
                    error.WriteLine("Usage: GenerateDamagedZips.cs [--check] [--root <dir>] [--manifest <file>] [--out <dir>]");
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

        IReadOnlyList<DamagedArchive> archives = Generate();
        string manifest = BuildManifest(archives);
        if (outDirectory is not null)
        {
            Directory.CreateDirectory(outDirectory);
            foreach (DamagedArchive archive in archives)
            {
                File.WriteAllBytes(Path.Combine(outDirectory, archive.FileName), archive.Bytes);
            }

            output.WriteLine("Wrote " + archives.Count.ToString(CultureInfo.InvariantCulture) + " archives to " + outDirectory);
        }

        string current = File.Exists(manifestFile) ? File.ReadAllText(manifestFile) : string.Empty;
        if (check)
        {
            if (!string.Equals(current, manifest, StringComparison.Ordinal))
            {
                error.WriteLine(manifestFile + " differs from a regeneration; run the generator without --check and commit the result.");
                return 1;
            }

            output.WriteLine(manifestFile + " is up to date (" + archives.Count.ToString(CultureInfo.InvariantCulture) + " archives).");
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

    // ---- the decks ----

    private static Deck DeckA()
    {
        const string ContentTypes =
            "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n"
            + "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">\n"
            + "  <Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>\n"
            + "  <Default Extension=\"xml\" ContentType=\"application/xml\"/>\n"
            + "  <Default Extension=\"png\" ContentType=\"image/png\"/>\n"
            + "  <Override PartName=\"/ppt/presentation.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml\"/>\n"
            + "  <Override PartName=\"/ppt/slideMasters/slideMaster1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.presentationml.slideMaster+xml\"/>\n"
            + "  <Override PartName=\"/ppt/slideLayouts/slideLayout1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.presentationml.slideLayout+xml\"/>\n"
            + "  <Override PartName=\"/ppt/slides/slide1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.presentationml.slide+xml\"/>\n"
            + "  <Override PartName=\"/ppt/theme/theme1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.theme+xml\"/>\n"
            + "  <Override PartName=\"/docProps/core.xml\" ContentType=\"application/vnd.openxmlformats-package.core-properties+xml\"/>\n"
            + "  <Override PartName=\"/docProps/app.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.extended-properties+xml\"/>\n"
            + "</Types>\n";
        const string PackageRels =
            "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n"
            + "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">\n"
            + "  <Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"ppt/presentation.xml\"/>\n"
            + "  <Relationship Id=\"rId2\" Type=\"http://schemas.openxmlformats.org/package/2006/relationships/metadata/core-properties\" Target=\"docProps/core.xml\"/>\n"
            + "  <Relationship Id=\"rId3\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/extended-properties\" Target=\"docProps/app.xml\"/>\n"
            + "</Relationships>\n";
        const string PresentationRels =
            "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n"
            + "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">\n"
            + "  <Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/slideMaster\" Target=\"slideMasters/slideMaster1.xml\"/>\n"
            + "  <Relationship Id=\"rId2\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/slide\" Target=\"slides/slide1.xml\"/>\n"
            + "  <Relationship Id=\"rId3\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/theme\" Target=\"theme/theme1.xml\"/>\n"
            + "</Relationships>\n";
        const string SlideRels =
            "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n"
            + "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">\n"
            + "  <Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/slideLayout\" Target=\"../slideLayouts/slideLayout1.xml\"/>\n"
            + "  <Relationship Id=\"rId2\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/image\" Target=\"../media/image1.png\"/>\n"
            + "</Relationships>\n";

        List<DeckPart> parts =
        [
            new("[Content_Types].xml", Utf8(ContentTypes), DeckMethod.FixedHuffman),
            new("_rels/.rels", Utf8(PackageRels), DeckMethod.FixedHuffman),
            new("ppt/presentation.xml", Filler("p:presentation", "http://schemas.openxmlformats.org/presentationml/2006/main", "slide list entry", 24, 2), DeckMethod.FixedHuffman, Descriptor: true),
            new("ppt/_rels/presentation.xml.rels", Utf8(PresentationRels), DeckMethod.FixedHuffman),
            new("ppt/slideMasters/slideMaster1.xml", Filler("p:sldMaster", "http://schemas.openxmlformats.org/presentationml/2006/main", "master shape", 30, 4), DeckMethod.FixedHuffman, Descriptor: true, SignedDescriptor: false),
            new("ppt/slideLayouts/slideLayout1.xml", Filler("p:sldLayout", "http://schemas.openxmlformats.org/presentationml/2006/main", "layout placeholder", 18, 5), DeckMethod.StoredBlocks),
            new("ppt/slides/slide1.xml", Filler("p:sld", "http://schemas.openxmlformats.org/presentationml/2006/main", "slide paragraph", 40, 6), DeckMethod.FixedHuffman),
            new("ppt/slides/_rels/slide1.xml.rels", Utf8(SlideRels), DeckMethod.FixedHuffman),
            new("ppt/theme/theme1.xml", Filler("a:theme", "http://schemas.openxmlformats.org/drawingml/2006/main", "theme color", 36, 8), DeckMethod.FixedHuffman),
            new("ppt/media/image1.png", Noise(2_500, 0x1F2E3D4Cu, [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]), DeckMethod.Stored),
            new("docProps/core.xml", Filler("cp:coreProperties", "http://schemas.openxmlformats.org/package/2006/metadata/core-properties", "property", 6, 10), DeckMethod.FixedHuffman),
            new("docProps/app.xml", Filler("Properties", "http://schemas.openxmlformats.org/officeDocument/2006/extended-properties", "statistic", 8, 11), DeckMethod.FixedHuffman),
        ];
        return new Deck(
            "deck-a",
            "pptx",
            "A presentation package of twelve parts: Deflate with fixed Huffman blocks, one Deflate part in uncompressed blocks, one stored image, and two parts with data descriptors (one signed, one unsigned).",
            parts);
    }

    private static Deck DeckB()
    {
        const string Manifest =
            "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n"
            + "<manifest:manifest xmlns:manifest=\"urn:oasis:names:tc:opendocument:xmlns:manifest:1.0\" manifest:version=\"1.3\">\n"
            + "  <manifest:file-entry manifest:full-path=\"/\" manifest:media-type=\"application/vnd.oasis.opendocument.presentation\"/>\n"
            + "  <manifest:file-entry manifest:full-path=\"content.xml\" manifest:media-type=\"text/xml\"/>\n"
            + "  <manifest:file-entry manifest:full-path=\"styles.xml\" manifest:media-type=\"text/xml\"/>\n"
            + "  <manifest:file-entry manifest:full-path=\"meta.xml\" manifest:media-type=\"text/xml\"/>\n"
            + "  <manifest:file-entry manifest:full-path=\"Pictures/image1.png\" manifest:media-type=\"image/png\"/>\n"
            + "</manifest:manifest>\n";

        List<DeckPart> parts =
        [
            new("mimetype", Utf8("application/vnd.oasis.opendocument.presentation"), DeckMethod.Stored),
            new("content.xml", Filler("office:document-content", "urn:oasis:names:tc:opendocument:xmlns:office:1.0", "draw page", 40, 21), DeckMethod.Stored),
            new("styles.xml", Filler("office:document-styles", "urn:oasis:names:tc:opendocument:xmlns:office:1.0", "style definition", 30, 22), DeckMethod.Stored),
            new("meta.xml", Filler("office:document-meta", "urn:oasis:names:tc:opendocument:xmlns:office:1.0", "meta entry", 8, 23), DeckMethod.Stored),
            new("settings.xml", Filler("office:document-settings", "urn:oasis:names:tc:opendocument:xmlns:office:1.0", "setting", 12, 24), DeckMethod.Stored),
            new("META-INF/manifest.xml", Utf8(Manifest), DeckMethod.Stored),
            new("Pictures/image1.png", Noise(2_000, 0x0BADC0DEu, [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]), DeckMethod.Stored),
            new("Thumbnails/thumbnail.png", Noise(900, 0x5EEDF00Du, [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]), DeckMethod.Stored),
        ];
        return new Deck(
            "deck-b",
            "odp",
            "An OpenDocument-style presentation package of eight parts, every part stored without compression and without data descriptors, so that every entry is delimited by its size.",
            parts);
    }

    private static byte[] Utf8(string text)
    {
        return Encoding.UTF8.GetBytes(text);
    }

    // Repeating, deterministic markup of a few kilobytes: the root element, then one line per item with its number.
    private static byte[] Filler(string root, string ns, string noun, int items, int salt)
    {
        var builder = new StringBuilder();
        builder.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n");
        builder.Append(CultureInfo.InvariantCulture, $"<{root} xmlns=\"{ns}\">\n");
        for (int i = 0; i < items; i++)
        {
            builder.Append(CultureInfo.InvariantCulture, $"  <item id=\"{(salt * 1_000) + i}\">{noun} number {i} of the damaged archive corpus, part salt {salt}</item>\n");
        }

        builder.Append(CultureInfo.InvariantCulture, $"</{root}>\n");
        return Utf8(builder.ToString());
    }

    // A fixed pseudo-random sequence (xorshift32) behind a signature, standing for an image.
    private static byte[] Noise(int length, uint seed, byte[] signature)
    {
        byte[] bytes = new byte[length];
        signature.CopyTo(bytes, 0);
        uint state = seed;
        for (int i = signature.Length; i < length; i++)
        {
            state ^= state << 13;
            state ^= state >> 17;
            state ^= state << 5;
            bytes[i] = (byte)(state >> 8);
        }

        return bytes;
    }

    private static ZipEntrySpec ToSpec(DeckPart part)
    {
        var spec = new ZipEntrySpec(part.Name, part.Data);
        switch (part.Method)
        {
            case DeckMethod.Stored:
                spec.Method = ZipEntrySpec.MethodStored;
                break;
            case DeckMethod.FixedHuffman:
                spec.Method = ZipEntrySpec.MethodDeflate;
                spec.CompressedData = FixedHuffmanDeflate.Compress(part.Data);
                break;
            default:
                spec.Method = ZipEntrySpec.MethodDeflate;
                spec.DeflateMode = ZipDeflateMode.StoredBlocks;
                break;
        }

        if (part.Descriptor)
        {
            spec.DataDescriptor = true;
            spec.DescriptorSignature = part.SignedDescriptor;
        }

        return spec;
    }

    // ---- the damage ----

    private static List<DamagedArchive> GenerateDeck(Deck deck)
    {
        ZipLayout layout = BuildIntact(deck);
        byte[] intact = layout.ToArray();
        string[] all = [.. deck.Parts.Select(static p => p.Name)];
        long directoryStart = layout.CentralDirectoryOffset;
        long endRecord = layout.EndOfCentralDirectoryOffset;
        List<DamagedArchive> archives = [];

        RecoveryExpectation allRecovered = new(Opens: true, Recovered: true, TruncatedEntry: false, all);
        archives.Add(Make(
            deck,
            "none",
            "none",
            "The intact archive: the control. The central directory is read as it is; recovery that is forced rebuilds the same list.",
            null,
            intact,
            allRecovered with { Recovered = false },
            allRecovered));

        List<(string Key, string Text, long Offset)> points = TruncationPoints(layout);
        for (int i = 0; i < points.Count; i++)
        {
            (string key, string text, long offset) = points[i];
            archives.Add(Make(
                deck,
                "truncate-" + (i + 1).ToString("00", CultureInfo.InvariantCulture) + "-" + key,
                "truncate",
                "The archive is cut off " + text + ", at offset " + offset.ToString(CultureInfo.InvariantCulture) + ".",
                offset,
                intact[..(int)offset],
                TruncationExpectation(deck, layout, offset),
                null));
        }

        // The central directory headers are cut out and the end record stays: it names a directory that is not there.
        byte[] withoutDirectory = [.. intact[..(int)directoryStart], .. intact[(int)endRecord..]];
        archives.Add(Make(
            deck,
            "central-directory-removed",
            "central-directory-removed",
            "The central directory headers are cut out and the end record is kept: it still names the directory that is gone.",
            directoryStart,
            withoutDirectory,
            allRecovered,
            null));

        archives.Add(Make(
            deck,
            "central-directory-and-end-record-removed",
            "central-directory-and-end-record-removed",
            "The archive ends where the central directory started: no directory and no end record, as when a writer was stopped before it finished.",
            directoryStart,
            intact[..(int)directoryStart],
            allRecovered,
            null));

        byte[] zeroed = (byte[])intact.Clone();
        Array.Clear(zeroed, (int)directoryStart, (int)layout.CentralDirectoryLength);
        archives.Add(Make(
            deck,
            "central-directory-zeroed",
            "central-directory-zeroed",
            "The central directory headers are overwritten with zero bytes; the end record is intact.",
            directoryStart,
            zeroed,
            allRecovered,
            null));

        // The offsets of the end record and of the central directory are those of the archive without the prefix, so they no longer fit.
        byte[] prefix = GarbagePrefix();
        archives.Add(Make(
            deck,
            "garbage-prefix",
            "garbage-prefix",
            "Thirty-seven bytes that are no ZIP record come before the first local header, and the offsets of the end record were not adjusted.",
            0,
            [.. prefix, .. intact],
            allRecovered,
            null));

        ZipEntryLayout damaged = layout.Entries[CorruptedEntryIndex];
        byte[] corrupted = (byte[])intact.Clone();
        corrupted[damaged.LocalHeaderOffset + 2] ^= 0xFF;
        string[] before = all[..CorruptedEntryIndex];
        string[] otherThanDamaged = [.. all.Where((_, index) => index != CorruptedEntryIndex)];
        archives.Add(Make(
            deck,
            "corrupted-local-header",
            "corrupted-local-header",
            "The signature of the local header of entry " + CorruptedEntryIndex.ToString(CultureInfo.InvariantCulture) + " (" + all[CorruptedEntryIndex] + ") is damaged; the central directory is intact. "
            + "The central directory is read as it is and only that entry is lost; recovery that is forced stops at the damaged header.",
            damaged.LocalHeaderOffset,
            corrupted,
            new RecoveryExpectation(Opens: true, Recovered: false, TruncatedEntry: false, otherThanDamaged),
            new RecoveryExpectation(Opens: true, Recovered: true, TruncatedEntry: false, before)));

        archives.Add(Make(
            deck,
            "corrupted-local-header-without-central-directory",
            "corrupted-local-header-without-central-directory",
            "The signature of the local header of entry " + CorruptedEntryIndex.ToString(CultureInfo.InvariantCulture) + " (" + all[CorruptedEntryIndex] + ") is damaged and the central directory is gone: "
            + "the scan stops at the damaged header and the entries before it survive.",
            damaged.LocalHeaderOffset,
            corrupted[..(int)directoryStart],
            new RecoveryExpectation(Opens: true, Recovered: true, TruncatedEntry: false, before),
            null));

        return archives;
    }

    private static DamagedArchive Make(
        Deck deck,
        string name,
        string damage,
        string description,
        long? offset,
        byte[] bytes,
        RecoveryExpectation onFailure,
        RecoveryExpectation? always)
    {
        return new DamagedArchive(deck.Id + "/" + name, deck, damage, description, offset, bytes, onFailure, always ?? onFailure);
    }

    private static byte[] GarbagePrefix()
    {
        // Ordinary bytes in which the local header signature (PK 03 04) does not occur.
        byte[] bytes = new byte[PrefixLength];
        for (int i = 0; i < bytes.Length; i++)
        {
            bytes[i] = (byte)(0x41 + (i % 26));
        }

        return bytes;
    }

    // The ten places where a deck is cut off, each named for what it cuts. Every place is chosen so that the result does not depend on how a reader
    // treats an ambiguous cut: none lies inside the first three bytes of a signature or inside a data descriptor.
    private static List<(string Key, string Text, long Offset)> TruncationPoints(ZipLayout layout)
    {
        IReadOnlyList<ZipEntryLayout> entries = layout.Entries;
        List<(string, string, long)> points =
        [
            ("inside-first-header", "inside the fixed part of the first local header", entries[0].LocalHeaderOffset + 20),
            ("inside-data-of-entry-2", "in the middle of the data of entry 2", entries[2].DataOffset + (entries[2].DataLength / 2)),
            ("after-first-record", "exactly after the first entry", RecordEnd(entries[0])),
            ("inside-name-of-entry-3", "inside the name of the local header of entry 3", entries[3].LocalHeaderOffset + FixedHeaderLength + 3),
            ("inside-data-of-entry-5", "in the middle of the data of entry 5", entries[5].DataOffset + (entries[5].DataLength / 2)),
            ("last-byte-missing-of-entry-6", "one byte before the end of the data of entry 6", entries[6].DataOffset + entries[6].DataLength - 1),
            ("after-record-of-entry-4", "exactly after entry 4 and its data descriptor, if it has one", RecordEnd(entries[4])),
            ("inside-central-directory", "inside the first header of the central directory", layout.CentralDirectoryOffset + 25),
            ("inside-last-central-header", "five bytes before the end record, inside the last header of the central directory", layout.EndOfCentralDirectoryOffset - 5),
            ("inside-end-record", "inside the end record", layout.EndOfCentralDirectoryOffset + 12),
        ];

        if (points.Count != TruncationCount || points.Select(static p => p.Item3).Distinct().Count() != TruncationCount)
        {
            throw new InvalidOperationException("The truncation places are not ten distinct offsets.");
        }

        foreach ((string key, _, long offset) in points)
        {
            for (int i = 0; i < entries.Count; i++)
            {
                bool insideSignature = offset > entries[i].LocalHeaderOffset && offset < entries[i].LocalHeaderOffset + SignatureLength;
                bool insideDescriptor = entries[i].DescriptorLength > 0
                    && offset > entries[i].DescriptorOffset
                    && offset < entries[i].DescriptorOffset + entries[i].DescriptorLength;
                if (insideSignature || insideDescriptor)
                {
                    throw new InvalidOperationException("The truncation '" + key + "' lies inside a signature or a data descriptor, where readers may differ.");
                }
            }
        }

        return [.. points.Select(static p => (p.Item1, p.Item2, p.Item3))];
    }

    private static long RecordEnd(ZipEntryLayout entry)
    {
        return entry.DescriptorLength > 0 ? entry.DescriptorOffset + entry.DescriptorLength : entry.DataOffset + entry.DataLength;
    }

    // An entry survives a cut when its data ends before it (spec 06 section 6.4 step 3: the data is delimited by size or by the end of the Deflate
    // stream; a descriptor is optional). A cut inside an entry drops it and says so (FR-PKG-083); a cut at an entry boundary or in the central
    // directory does not. Without any entry the archive does not open.
    private static RecoveryExpectation TruncationExpectation(Deck deck, ZipLayout layout, long offset)
    {
        List<string> surviving = [];
        bool truncatedEntry = false;
        for (int i = 0; i < deck.Parts.Count; i++)
        {
            ZipEntryLayout entry = layout.Entries[i];
            if (entry.DataOffset + entry.DataLength <= offset)
            {
                surviving.Add(deck.Parts[i].Name);
                continue;
            }

            // The first entry that is not whole: it is cut off when its header has begun (the signature is there) and the scan got to it.
            truncatedEntry = offset >= entry.LocalHeaderOffset + SignatureLength;
            break;
        }

        return new RecoveryExpectation(surviving.Count > 0, Recovered: true, truncatedEntry, surviving);
    }

    // ---- the manifest ----

    private static void WriteDeck(Utf8JsonWriter writer, Deck deck)
    {
        ZipLayout layout = BuildIntact(deck);
        writer.WriteStartObject();
        writer.WriteString("id", deck.Id);
        writer.WriteString("format", deck.Format);
        writer.WriteString("description", deck.Description);
        writer.WriteNumber("size", layout.ToArray().Length);
        writer.WriteStartArray("parts");
        foreach (DeckPart part in deck.Parts)
        {
            writer.WriteStartObject();
            writer.WriteString("name", part.Name);
            writer.WriteString("method", part.Method switch
            {
                DeckMethod.Stored => "stored",
                DeckMethod.FixedHuffman => "deflate-fixed-huffman",
                _ => "deflate-stored-blocks",
            });
            writer.WriteBoolean("descriptor", part.Descriptor);
            writer.WriteNumber("size", part.Data.Length);
            writer.WriteString("sha256", Convert.ToHexStringLower(SHA256.HashData(part.Data)));
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
        writer.WriteEndObject();
    }

    private static void WriteArchive(Utf8JsonWriter writer, DamagedArchive archive)
    {
        writer.WriteStartObject();
        writer.WriteString("id", archive.Id);
        writer.WriteString("deck", archive.Deck.Id);
        writer.WriteString("damage", archive.Damage);
        writer.WriteString("description", archive.Description);
        if (archive.Offset is { } offset)
        {
            writer.WriteNumber("offset", offset);
        }

        writer.WriteNumber("size", archive.Bytes.Length);
        writer.WriteString("sha256", archive.Sha256);
        WriteExpectation(writer, "onFailure", archive.OnFailure);
        if (!archive.Always.SameAs(archive.OnFailure))
        {
            WriteExpectation(writer, "always", archive.Always);
        }

        writer.WriteEndObject();
    }

    private static void WriteExpectation(Utf8JsonWriter writer, string name, RecoveryExpectation expectation)
    {
        writer.WriteStartObject(name);
        writer.WriteBoolean("opens", expectation.Opens);
        writer.WriteBoolean("recovered", expectation.Recovered);
        writer.WriteBoolean("truncatedEntry", expectation.TruncatedEntry);
        writer.WriteStartArray("parts");
        foreach (string part in expectation.Parts)
        {
            writer.WriteStringValue(part);
        }

        writer.WriteEndArray();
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

/// <summary>
/// A Deflate encoder that writes one final block with the fixed Huffman codes of RFC 1951 section 3.2.6 and no matches: every byte is a literal.
/// The output is the same on every platform and runtime version, unlike that of <c>DeflateStream</c>, which depends on the zlib that the runtime
/// ships; and it is a real Huffman-coded stream, so that recovery has to decode it to find where it ends.
/// </summary>
internal static class FixedHuffmanDeflate
{
    /// <summary>Compresses bytes.</summary>
    /// <param name="data">The bytes.</param>
    /// <returns>The raw Deflate stream.</returns>
    public static byte[] Compress(ReadOnlySpan<byte> data)
    {
        var bits = new BitWriter();
        bits.Bits(1, 1); // BFINAL
        bits.Bits(1, 2); // BTYPE 01: fixed Huffman codes
        foreach (byte value in data)
        {
            if (value < 144)
            {
                bits.Code(0x30u + value, 8);
            }
            else
            {
                bits.Code(0x190u + (uint)(value - 144), 9);
            }
        }

        bits.Code(0, 7); // the end-of-block code, 256
        return bits.Finish();
    }

    private sealed class BitWriter
    {
        private readonly List<byte> _output = [];
        private uint _buffer;
        private int _count;

        // Data elements other than Huffman codes are packed starting at the least significant bit (RFC 1951 section 3.1.1).
        public void Bits(uint value, int count)
        {
            _buffer |= value << _count;
            _count += count;
            while (_count >= 8)
            {
                _output.Add((byte)_buffer);
                _buffer >>= 8;
                _count -= 8;
            }
        }

        // Huffman codes are packed starting at the most significant bit of the code.
        public void Code(uint code, int length)
        {
            for (int i = length - 1; i >= 0; i--)
            {
                Bits((code >> i) & 1, 1);
            }
        }

        public byte[] Finish()
        {
            if (_count > 0)
            {
                _output.Add((byte)_buffer);
                _buffer = 0;
                _count = 0;
            }

            return [.. _output];
        }
    }
}
