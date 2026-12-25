// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Testing;
using PowerSharp.Testing.Suites;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Imaging.Tests.Codecs.Png;

/// <summary>
/// Runs the PngSuite (Willem van Schaik, release 2017jul19, 176 images) through the PNG decoder (T14.02.05, TR-IMG-001). The archive is the
/// corpus file <c>public-web/pngsuite-2017jul19.zip</c>: it is not in git, <c>tools/corpus fetch</c> puts it into <c>corpus/.cache/</c> and
/// <see cref="CorpusApi"/> verifies its SHA-256 before a test reads it (a test that finds it missing ends as inconclusive). Its license and the
/// notice are described in <c>THIRD-PARTY-NOTICES.md</c> and <c>corpus/permissions.json</c>.
/// </summary>
/// <remarks>
/// <para>
/// <b>How the expected pixels were made.</b> <c>pngsuite-golden.json</c> (an embedded resource, generated once by <c>pngsuite_golden.py</c> next to
/// it) holds, for every valid image, the SHA-256 of its pixels in a canonical RGBA form. The pixels come from decoders that share no code with
/// PowerSharp: pypng 0.20220715.0 (pure Python) supplied the raw samples of every image (deinterlaced, unfiltered, with PLTE and tRNS), the
/// script converted them to the canonical form with the rules below, and Pillow 13.0.0 decoded all 162 images a second time; its RGBA output
/// equals the canonical form for every image (16-bit gray exactly, the other 16-bit images on the high byte within one; the alpha of the
/// 1-, 2- and 4-bit gray images with a tRNS key is not compared, because Pillow tests the key against the already scaled sample and so never
/// matches, a Pillow limitation: for those images the pypng samples alone decide, with the key compared to the raw sample as PNG section 11.3.2.1
/// says). PowerSharp's own decoder was never used to produce an expectation.
/// </para>
/// <para>
/// <b>Canonical form.</b> Row by row, top to bottom, no row padding, four samples R, G, B, A per pixel. Images with a bit depth of 16 are held at
/// 16 bits, every sample as two bytes, least significant byte first (the layout of <see cref="PixelFormat.Rgba64"/>); every other image is held at
/// 8 bits (<see cref="PixelFormat.Rgba32"/>), where a sample of 1, 2 or 4 bits is scaled by bit replication (v × 255 ÷ (2^depth − 1)), as
/// FR-IMG-225 says. Gray is replicated to R, G and B, palette entries and their tRNS alpha are used as stored, alpha is the maximum where the
/// image has no alpha, and 0 where the tRNS colour key matches. <b>No colour management is applied:</b> gAMA, cHRM, sRGB, iCCP and bKGD are
/// ignored by the decoder until T14.02.06 and by the reference, so the hashes compare raw samples. When T14.02.06 applies gamma (beyond 1% of
/// 45455), the <c>g*</c> images need a decode option that keeps raw samples or a second set of hashes; do not regenerate these hashes from the
/// decoder.
/// </para>
/// <para>
/// <b>What is checked.</b> (1) The default decode of every valid image has the nearest <see cref="PixelFormat"/> (FR-IMG-192) and, expanded to
/// the canonical form by a few lines of test code, the golden hash; the stream overload gives the same bytes. (2) Asking for the canonical format
/// as <see cref="DecodeOptions.PreferredFormat"/> gives the golden hash directly. (3) The two images with a wrong CRC of a critical chunk
/// (<c>xhdn0g08</c>, <c>xcsn0g01</c>) decode to the pixels of the repaired file and report PS1403 (FR-IMG-212); the reference decoders refuse
/// <c>xhdn0g08</c> and accept <c>xcsn0g01</c> (they do not check the IDAT CRC), so the hashes are those of the file with the chunk CRCs
/// recomputed. (4) The twelve other <c>x*</c> files fail with an
/// <see cref="ImageDecodeException"/> and the diagnostic the decoder documents; a signature that does not sniff as PNG ends in PS1404 (no decoder
/// for the bytes), the other damage in PS1402 (FR-IMG-193, FR-IMG-210). (5) Every valid image, cut short at several places, either decodes with
/// PS1402 or fails with an <see cref="ImageDecodeException"/>; no other exception escapes.
/// </para>
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-IMG-001")]
public sealed class PngSuiteTests
{
    private const string ArchiveId = "public-web/pngsuite-2017jul19.zip";

    // The most bytes one archive entry may have; the largest PngSuite image is a few kilobytes.
    private const long MaxEntryBytes = 1 << 20;

    // The documented outcome of each corrupt file through the public entry point: a signature that is not the PNG signature does not sniff as
    // PNG, so the bytes have no decoder and PS1404 is reported (ImageFormat.Unknown); damage behind a valid signature is PS1402.
    private static readonly Dictionary<string, (string Code, ImageFormat Format)> s_expectedFailures = new(StringComparer.Ordinal)
    {
        ["xs1n0g01"] = ("PS1404", ImageFormat.Unknown),
        ["xs2n0g01"] = ("PS1404", ImageFormat.Unknown),
        ["xs4n0g01"] = ("PS1404", ImageFormat.Unknown),
        ["xs7n0g01"] = ("PS1404", ImageFormat.Unknown),
        ["xcrn0g04"] = ("PS1404", ImageFormat.Unknown),
        ["xlfn0g04"] = ("PS1404", ImageFormat.Unknown),
        ["xc1n0g08"] = ("PS1402", ImageFormat.Png),
        ["xc9n2c08"] = ("PS1402", ImageFormat.Png),
        ["xd0n2c08"] = ("PS1402", ImageFormat.Png),
        ["xd3n2c08"] = ("PS1402", ImageFormat.Png),
        ["xd9n2c08"] = ("PS1402", ImageFormat.Png),
        ["xdtn0g01"] = ("PS1402", ImageFormat.Png),
    };

    private static readonly string[] s_ps1403 = ["PS1403"];

    private static readonly Lazy<Golden> s_golden = new(Golden.Load, LazyThreadSafetyMode.ExecutionAndPublication);

    private static readonly Lazy<Dictionary<string, byte[]>> s_files = new(LoadArchive, LazyThreadSafetyMode.ExecutionAndPublication);

    public static IEnumerable<object[]> ValidImages => s_golden.Value.Images.Select(static image => new object[] { image.Name });

    public static IEnumerable<object[]> CrcDamagedImages => s_golden.Value.CrcDamaged.Select(static image => new object[] { image.Name });

    public static IEnumerable<object[]> RejectedImages => s_golden.Value.Rejected.Select(static image => new object[] { image.Name });

    // ---- The archive ----

    [TestMethod]
    [Requirement("TR-IMG-001")]
    public void Archive_HoldsExactlyTheImagesTheGoldenDataDescribes()
    {
        Golden golden = s_golden.Value;
        string[] described = [.. golden.Images.Select(static i => i.Name), .. golden.CrcDamaged.Select(static i => i.Name), .. golden.Rejected.Select(static i => i.Name)];
        Array.Sort(described, StringComparer.Ordinal);

        string[] present = [.. s_files.Value.Keys];
        Array.Sort(present, StringComparer.Ordinal);

        Assert.AreEqual(176, present.Length);
        CollectionAssert.AreEqual(described, present);
        Assert.AreEqual(162, golden.Images.Count);
        Assert.AreEqual(2, golden.CrcDamaged.Count);
        Assert.AreEqual(12, golden.Rejected.Count);
    }

    [TestMethod]
    [Requirement("FR-TST-371")]
    [Requirement("FR-TST-373")]
    public void RegistryOfTheSuites_HasTheArchiveAndExpectsEveryImageToPass()
    {
        ExternalSuite suite = ExternalSuites.Open(ExternalSuites.FindRepositoryRoot(AppContext.BaseDirectory)).Get("pngsuite-2017jul19");
        Golden golden = s_golden.Value;

        Assert.AreEqual(CorpusApi.Default.Get(ArchiveId).Sha256, suite.Archives.Single().Sha256);
        CollectionAssert.AreEqual(new[] { golden.Images.Count, golden.CrcDamaged.Count, golden.Rejected.Count }, suite.ExpectedPass.Select(static pass => pass.Cases).ToArray());
        Assert.IsEmpty(suite.KnownFailures);
    }

    // ---- Valid images (FR-IMG-211, FR-IMG-213..215, FR-IMG-225, FR-IMG-192) ----

    [TestMethod]
    [DynamicData(nameof(ValidImages))]
    [Requirement("FR-IMG-192")]
    [Requirement("FR-IMG-211")]
    [Requirement("FR-IMG-213")]
    [Requirement("FR-IMG-214")]
    [Requirement("FR-IMG-215")]
    [Requirement("FR-IMG-225")]
    public void ValidImage_DecodesToTheNearestFormatAndTheGoldenHash(string name)
    {
        GoldenImage expected = s_golden.Value.Images.Single(i => i.Name == name);
        byte[] file = s_files.Value[name];
        var sink = new CollectingDiagnosticsSink();

        using var image = RasterImage.Decode(file, new DecodeOptions { Diagnostics = sink, ApplyPngGamma = false });

        Assert.AreEqual(expected.Width, image.Width, name);
        Assert.AreEqual(expected.Height, image.Height, name);
        Assert.AreEqual(expected.Format, image.PixelFormat, name);
        byte[] pixels = Pixels(image);
        Assert.AreEqual(expected.Sha256, Hash(ToCanonical(pixels, image.PixelFormat, expected.Canonical)), name);
        Assert.IsEmpty(sink.Diagnostics, name + ": " + Describe(sink));

        // The stream overload reads the same bytes through another path.
        using var stream = new MemoryStream(file);
        using var fromStream = RasterImage.Decode(stream, new DecodeOptions { ApplyPngGamma = false });
        CollectionAssert.AreEqual(pixels, Pixels(fromStream), name);
    }

    [TestMethod]
    [DynamicData(nameof(ValidImages))]
    [Requirement("FR-IMG-225")]
    public void ValidImage_DecodedInTheCanonicalFormat_HasTheGoldenHash(string name)
    {
        GoldenImage expected = s_golden.Value.Images.Single(i => i.Name == name);
        var sink = new CollectingDiagnosticsSink();

        using var image = RasterImage.Decode(s_files.Value[name], new DecodeOptions { Diagnostics = sink, PreferredFormat = expected.Canonical, ApplyPngGamma = false });

        Assert.AreEqual(expected.Canonical, image.PixelFormat, name);
        Assert.AreEqual(expected.Sha256, Hash(Pixels(image)), name);
        Assert.IsEmpty(sink.Diagnostics, name + ": " + Describe(sink));
    }

    [TestMethod]
    [Requirement("FR-IMG-215")]
    public void InterlacedImages_GiveTheSamePixelsAsTheirNonInterlacedTwins()
    {
        // PngSuite holds each basic image twice, as basn (plain) and basi (Adam7); the two hashes of a pair must be equal.
        int pairs = 0;
        foreach (GoldenImage interlaced in s_golden.Value.Images.Where(static i => i.Name.StartsWith("basi", StringComparison.Ordinal)))
        {
            GoldenImage plain = s_golden.Value.Images.Single(i => i.Name == "basn" + interlaced.Name[4..]);

            Assert.IsTrue(interlaced.Interlaced, interlaced.Name);
            Assert.IsFalse(plain.Interlaced, plain.Name);
            Assert.AreEqual(plain.Sha256, interlaced.Sha256, interlaced.Name);
            pairs++;
        }

        Assert.AreEqual(15, pairs);
    }

    // ---- Wrong CRC of a critical chunk (FR-IMG-212) ----

    [TestMethod]
    [DynamicData(nameof(CrcDamagedImages))]
    [Requirement("FR-IMG-212")]
    public void CrcDamagedImage_ReportsPs1403AndDecodesToTheRepairedPixels(string name)
    {
        GoldenImage expected = s_golden.Value.CrcDamaged.Single(i => i.Name == name);
        var sink = new CollectingDiagnosticsSink();

        using var image = RasterImage.Decode(s_files.Value[name], new DecodeOptions { Diagnostics = sink, PreferredFormat = expected.Canonical, ApplyPngGamma = false });

        string[] codes = [.. sink.Diagnostics.Select(static d => d.Code.Value)];
        CollectionAssert.AreEqual(s_ps1403, codes, name + ": " + Describe(sink));
        Assert.AreEqual(expected.Width, image.Width, name);
        Assert.AreEqual(expected.Height, image.Height, name);
        Assert.AreEqual(expected.Sha256, Hash(Pixels(image)), name);
    }

    // ---- The corrupt files (FR-IMG-193, FR-IMG-210, FR-IMG-224) ----

    [TestMethod]
    [DynamicData(nameof(RejectedImages))]
    [Requirement("FR-IMG-193")]
    [Requirement("FR-IMG-210")]
    public void CorruptImage_FailsWithTheDocumentedDiagnostic(string name)
    {
        (string code, ImageFormat format) = s_expectedFailures[name];
        byte[] file = s_files.Value[name];
        var sink = new CollectingDiagnosticsSink();

        ImageDecodeException exception = Assert.ThrowsExactly<ImageDecodeException>(
            () => RasterImage.Decode(file, new DecodeOptions { Diagnostics = sink }).Dispose(),
            name);

        Assert.AreEqual(code, exception.Code.Value, $"{name}: {exception.Message}");
        Assert.AreEqual(format, exception.Format, name);
        Assert.IsTrue(sink.Diagnostics.Any(d => d.Code.Value == code), name + ": " + Describe(sink));
        Assert.IsEmpty(sink.Diagnostics.Where(d => d.Code.Value != code), name + ": " + Describe(sink));
    }

    // ---- Truncated data never crashes ----

    [TestMethod]
    [DynamicData(nameof(ValidImages))]
    [Requirement("FR-IMG-193")]
    public void TruncatedImage_DecodesWithPs1402OrFailsWithImageDecodeException(string name)
    {
        byte[] file = s_files.Value[name];
        foreach (int length in new[] { 7, 8, 33, file.Length / 4, file.Length / 2, file.Length - 13, file.Length - 1 }.Distinct())
        {
            var sink = new CollectingDiagnosticsSink();
            try
            {
                using var image = RasterImage.Decode(file.AsSpan(0, length), new DecodeOptions { Diagnostics = sink });
                Assert.IsGreaterThan(0, image.Width, $"{name} cut to {length}");
                Assert.IsTrue(sink.Diagnostics.Any(d => d.Code.Value == "PS1402"), $"{name} cut to {length}: a cut file decoded without PS1402. {Describe(sink)}");
            }
            catch (ImageDecodeException exception)
            {
                Assert.AreEqual(length < 8 ? ImageFormat.Unknown : ImageFormat.Png, exception.Format, $"{name} cut to {length}");
                Assert.IsTrue(sink.Diagnostics.Any(d => d.Code.Value == exception.Code.Value), $"{name} cut to {length}: {exception.Message}");
            }
        }
    }

    // ---- Helpers ----

    private static Dictionary<string, byte[]> LoadArchive()
    {
        using Stream archiveStream = CorpusApi.Default.Get(ArchiveId).OpenRead();
        using var archive = new ZipArchive(archiveStream, ZipArchiveMode.Read);
        Dictionary<string, byte[]> files = new(StringComparer.Ordinal);
        foreach (ZipArchiveEntry entry in archive.Entries)
        {
            // The archive is data, not code: only top-level .png entries are read, with a size cap, and nothing is extracted to disk.
            if (entry.FullName.Contains('/', StringComparison.Ordinal) || !entry.Name.EndsWith(".png", StringComparison.Ordinal))
            {
                continue;
            }

            Assert.IsLessThanOrEqualTo(MaxEntryBytes, entry.Length, entry.FullName);
            using Stream stream = entry.Open();
            byte[] content = new byte[(int)entry.Length];
            stream.ReadExactly(content);
            files.Add(entry.Name[..^4], content);
        }

        return files;
    }

    private static byte[] Pixels(RasterImage image)
    {
        int rowBytes = image.Width * image.PixelFormat.GetBytesPerPixel();
        byte[] all = new byte[rowBytes * image.Height];
        for (int y = 0; y < image.Height; y++)
        {
            image.GetRowSpan(y)[..rowBytes].CopyTo(all.AsSpan(y * rowBytes));
        }

        return all;
    }

    private static string Hash(byte[] bytes)
    {
        return Convert.ToHexStringLower(SHA256.HashData(bytes));
    }

    private static string Describe(CollectingDiagnosticsSink sink)
    {
        return sink.Diagnostics.Count == 0
            ? "no diagnostics"
            : string.Join("; ", sink.Diagnostics.Select(static d => d.Code.Value + " " + d.Message));
    }

    /// <summary>
    /// Expands the pixels of a decoded image to the canonical form (Rgba32 or Rgba64): gray is replicated, a missing alpha is the maximum.
    /// This is the whole conversion the golden hashes need from the nearest formats of the decoder.
    /// </summary>
    private static byte[] ToCanonical(byte[] pixels, PixelFormat format, PixelFormat canonical)
    {
        int bytes = format.GetBytesPerPixel();
        int sampleBytes = canonical == PixelFormat.Rgba64 ? 2 : 1;
        int count = pixels.Length / bytes;
        byte[] result = new byte[count * 4 * sampleBytes];
        for (int index = 0; index < count; index++)
        {
            Span<byte> output = result.AsSpan(index * 4 * sampleBytes, 4 * sampleBytes);
            ReadOnlySpan<byte> input = pixels.AsSpan(index * bytes, bytes);
            switch (format)
            {
                case PixelFormat.Gray8:
                    output[0] = output[1] = output[2] = input[0];
                    output[3] = 0xFF;
                    break;
                case PixelFormat.GrayAlpha16:
                    output[0] = output[1] = output[2] = input[0];
                    output[3] = input[1];
                    break;
                case PixelFormat.Rgb24:
                    input.CopyTo(output);
                    output[3] = 0xFF;
                    break;
                case PixelFormat.Rgba32:
                    input.CopyTo(output);
                    break;
                case PixelFormat.Gray16:
                    input.CopyTo(output[..2]);
                    input.CopyTo(output[2..4]);
                    input.CopyTo(output[4..6]);
                    output[6] = output[7] = 0xFF;
                    break;
                case PixelFormat.Rgb48:
                    input.CopyTo(output);
                    output[6] = output[7] = 0xFF;
                    break;
                case PixelFormat.Rgba64:
                    input.CopyTo(output);
                    break;
                default:
                    Assert.Fail($"The nearest format {format} is not one of the formats the PNG decoder produces.");
                    break;
            }
        }

        return result;
    }

    private sealed record GoldenImage(
        string Name,
        int Width,
        int Height,
        PixelFormat Format,
        PixelFormat Canonical,
        bool Interlaced,
        string Sha256);

    private sealed record Golden(
        IReadOnlyList<GoldenImage> Images,
        IReadOnlyList<GoldenImage> CrcDamaged,
        IReadOnlyList<GoldenImage> Rejected)
    {
        private static readonly JsonDocumentOptions s_strict = new()
        {
            AllowTrailingCommas = false,
            CommentHandling = JsonCommentHandling.Disallow,
            AllowDuplicateProperties = false,
        };

        internal static Golden Load()
        {
            using Stream stream = typeof(PngSuiteTests).Assembly.GetManifestResourceStream("pngsuite-golden.json")
                ?? throw new InvalidOperationException("The embedded resource pngsuite-golden.json is missing.");
            using var document = JsonDocument.Parse(stream, s_strict);
            JsonElement root = document.RootElement;
            Assert.AreEqual("PngSuite-2017jul19", root.GetProperty("suite").GetString());
            return new Golden(
                [.. root.GetProperty("images").EnumerateArray().Select(Read)],
                [.. root.GetProperty("crcDamaged").EnumerateArray().Select(Read)],
                [.. root.GetProperty("rejected").EnumerateArray().Select(Read)]);
        }

        private static GoldenImage Read(JsonElement element)
        {
            bool described = element.TryGetProperty("sha256", out JsonElement sha256);
            return new GoldenImage(
                element.GetProperty("name").GetString()!,
                described ? element.GetProperty("width").GetInt32() : 0,
                described ? element.GetProperty("height").GetInt32() : 0,
                described ? Enum.Parse<PixelFormat>(element.GetProperty("format").GetString()!) : default,
                described ? Enum.Parse<PixelFormat>(element.GetProperty("canonical").GetString()!) : default,
                element.TryGetProperty("interlaced", out JsonElement interlaced) && interlaced.GetBoolean(),
                described ? sha256.GetString()! : string.Empty);
        }
    }
}
