// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text;
using PowerSharp.Conformance.Determinism;
using PowerSharp.Export.Pdf;
using PowerSharp.Testing;

namespace PowerSharp.Conformance.Pdf;

/// <summary>
/// The bytes of PDF files across two runs, a child process with another environment and two degrees of parallelism (T27.24.03, TR-PDF-023). <see cref="InstructionSetTests"/> has them under other
/// instruction sets, and <see cref="DeterminismHashTests"/> writes the hashes that the last job of <c>ci.yml</c> compares between the RIDs. The <c>deflate</c> subject is the compression alone
/// (FR-PDF-391): when it differs and the unpacked content of the files does not, the deflater of the runtime is not the same everywhere.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Determinism)]
[Requirement("TR-PDF-023")]
[Requirement("FR-PDF-391")]
public sealed class DeterminismTests
{
    internal static readonly DeterminismSubject[] Subjects = [new("export-pdf", Pdf), new("export-pdf-uncompressed", PdfUncompressed), new("deflate", Deflate)];

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(600_000)]
    public void Export_GivesTheSameBytesInEveryRun()
    {
        (string, byte[])[] inputs = [.. DeterminismDecks.Built(), .. Determinism.DeterminismTests.CorpusInputs()];
        foreach (DeterminismSubject subject in Subjects)
        {
            Assert.IsNull(DeterminismHarness.Run(subject, inputs));
        }
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void Export_DoesNotDependOnTheDegreeOfParallelism()
    {
        foreach ((string name, byte[] deck) in DeterminismDecks.Built())
        {
            Assert.IsNull(DeterminismHarness.Describe(Export(deck, PdfStreamCompression.Flate, 1), Export(deck, PdfStreamCompression.Flate, 4)), name);
        }
    }

    /// <summary>The unpacked form is that of the content: another level of compression gives another file with the same one.</summary>
    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void TheUnpackedForm_DoesNotDependOnTheCompression()
    {
        byte[] deck = DeterminismDecks.Drawing();
        byte[] best = Export(deck, PdfStreamCompression.Flate, 1, CompressionLevel.SmallestSize);
        byte[] fast = Export(deck, PdfStreamCompression.Flate, 1, CompressionLevel.Fastest);

        Assert.AreNotEqual(best.Length, fast.Length);
        string unpacked = Encoding.Latin1.GetString(DeflateNeutral.Unpack(best)!);
        Assert.AreEqual(unpacked, Encoding.Latin1.GetString(DeflateNeutral.Unpack(fast)!));
        Assert.Contains(" re", unpacked);
    }

    public static byte[] Pdf(byte[] input)
    {
        return Export(input, PdfStreamCompression.Flate, EnvironmentVariation.CurrentMaxDegreeOfParallelism);
    }

    public static byte[] PdfUncompressed(byte[] input)
    {
        return Export(input, PdfStreamCompression.None, EnvironmentVariation.CurrentMaxDegreeOfParallelism);
    }

    /// <summary>Compresses, whatever the input is, bytes that have what a deflater searches for: repeats at short and long distances, runs, and noise.</summary>
    public static byte[] Deflate(byte[] input)
    {
        byte[] text = Encoding.ASCII.GetBytes(string.Concat(Enumerable.Range(0, 4000).Select(static i => FormattableString.Invariant($"{i % 97 * 0.25:F2} {i % 61 * 1.5:F1} l\n"))));
        byte[] noise = new byte[70_000];
        uint state = 1;
        for (int i = 0; i < noise.Length; i++)
        {
            state = (state * 1_103_515_245) + 12_345;
            noise[i] = (byte)((state >> 16) & (i / 10_000 * 36));
        }

        using var output = new MemoryStream();
        foreach (CompressionLevel level in (CompressionLevel[])[CompressionLevel.Fastest, CompressionLevel.Optimal, CompressionLevel.SmallestSize])
        {
            using var stream = new ZLibStream(output, level, leaveOpen: true);
            stream.Write(text);
            stream.Write(noise);
        }

        return output.ToArray();
    }

    private static byte[] Export(byte[] input, PdfStreamCompression compression, int degree, CompressionLevel level = CompressionLevel.Optimal)
    {
        using var presentation = Presentation.Load(new MemoryStream(input, writable: false), new LoadOptions { Format = DocumentFormat.Pptx });
        PdfExportOptions defaults = new();
        using var output = new MemoryStream();
        _ = presentation.SaveAsPdf(output, defaults with
        {
            Rendering = defaults.Rendering with { Fonts = DeterminismFonts.Options, Time = new TestClock() },
            Compression = defaults.Compression with { ContentStreams = compression, Level = level },
            Runtime = defaults.Runtime with { MaxDegreeOfParallelism = degree },
        });
        return output.ToArray();
    }
}
