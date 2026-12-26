// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Concurrent;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Conversion;
using PowerSharp.CorpusGen;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Raster;
using PowerSharp.Testing;

namespace PowerSharp.Integration.Tests.Reliability;

/// <summary>
/// Several threads read and draw one presentation that nobody changes (T35.10.05): every result is the one of a single thread. The threads begin on a presentation that was just loaded, because
/// a race is most likely where something is computed and kept on first use; the run is therefore a row of short rounds, each with a presentation of its own. The night runs for ten minutes,
/// in parts that stay below the limit of a slow test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Integration)]
[TestCategory(TestCategories.Slow)]
[DoNotParallelize] // Eight threads of its own, and the results are compared, not the time.
[Requirement("NFR-NFR-155")]
[Requirement("TR-NFR-013")]
public sealed class ConcurrentReadStressTests
{
    private const int Threads = 8;
    private const int Parts = 4;

    private static readonly (string Name, Func<Presentation, byte[]> Read)[] s_operations =
    [
        ("describe", static deck => Encoding.UTF8.GetBytes(deck.Describe(new DescribeOptions(DetailLevel.Full)).ToJson())),
        ("lint", static deck => Encoding.UTF8.GetBytes(string.Join('\n', new DeckLinter().Lint(deck).Findings.Select(static finding => finding.ToString())))),
        ("render", static deck => RenderAll(deck)),
        ("pptx", static deck => Converted(deck, ExportFormat.Pptx)),
        ("ppt", static deck => Converted(deck, ExportFormat.Ppt)),
        ("odp", static deck => Converted(deck, ExportFormat.Odp)),
        ("pdf", static deck => Converted(deck, ExportFormat.Pdf)),
        ("xps", static deck => Converted(deck, ExportFormat.Xps)),
        ("html", static deck => Converted(deck, ExportFormat.Html)),
        ("html5", static deck => Converted(deck, ExportFormat.Html5)),
        ("markdown", static deck => Converted(deck, ExportFormat.Markdown)),
        ("text", static deck => Converted(deck, ExportFormat.Text)),
    ];

    public static IEnumerable<object[]> PartNumbers => Enumerable.Range(0, Parts).Select(static part => new object[] { part });

    [TestMethod]
    [DynamicData(nameof(PartNumbers))]
    [Timeout(TestTimeouts.Slow)]
    public void EightThreads_ReadAndDrawOnePresentation_WithTheResultsOfOne(int part)
    {
        TimeSpan duration = ReliabilityDecks.IsNightly ? TimeSpan.FromSeconds(150) : TimeSpan.FromSeconds(8);
        byte[] file = ReliabilityDecks.File(SizeClass.S);
        string[] expected = Expected(file);
        var failures = new ConcurrentDictionary<string, string>(StringComparer.Ordinal);
        long started = Stopwatch.GetTimestamp();
        int round = 0;
        do
        {
            // The parts begin with other operations next to each other.
            int offset = (part * s_operations.Length / Parts) + round;
            RunRound(file, expected, offset, failures);
            round++;
        }
        while (failures.IsEmpty && Stopwatch.GetElapsedTime(started) < duration);

        Console.WriteLine($"{round} rounds");
        Assert.IsTrue(failures.IsEmpty, string.Join('\n', failures.Select(static failure => failure.Key + ": " + failure.Value)));
    }

    private static string[] Expected(byte[] file)
    {
        // Each operation has a presentation of its own, so nothing that another one computed is there.
        string[] expected = new string[s_operations.Length];
        for (int i = 0; i < expected.Length; i++)
        {
            using Presentation deck = Load(file);
            expected[i] = Hash(s_operations[i].Read(deck));
        }

        return expected;
    }

    private static void RunRound(byte[] file, string[] expected, int offset, ConcurrentDictionary<string, string> failures)
    {
        using Presentation deck = Load(file);
        long version = deck.Version;
        using var barrier = new Barrier(Threads);
        Thread[] threads = [.. Enumerable.Range(0, Threads).Select(number => new Thread(() =>
        {
            barrier.SignalAndWait();

            // Two threads begin with the same operation, the others with the next ones.
            for (int step = 0; step < 3; step++)
            {
                int index = (offset + (number / 2) + step) % s_operations.Length;
                (string name, Func<Presentation, byte[]> read) = s_operations[index];
                try
                {
                    if (Hash(read(deck)) != expected[index])
                    {
                        _ = failures.TryAdd(name, "another result than with one thread");
                    }
                }
#pragma warning disable CA1031 // An exception on a thread of the test would end the process.
                catch (Exception exception)
#pragma warning restore CA1031
                {
                    _ = failures.TryAdd(name, exception.ToString());
                }
            }
        }))];
        Array.ForEach(threads, static thread => thread.Start());
        Array.ForEach(threads, static thread => thread.Join());
        if (deck.Version != version)
        {
            _ = failures.TryAdd("version", "reading changed the version of the presentation");
        }
    }

    private static Presentation Load(byte[] file)
    {
        return Presentation.Load(file, new LoadOptions { Fonts = ReliabilityDecks.Fonts });
    }

    private static byte[] RenderAll(Presentation deck)
    {
        using var output = new MemoryStream();
        deck.SaveAsTiff(output, new TiffOptions { Compression = TiffOutputCompression.None, Raster = new RasterOptions { Format = RasterFormat.Tiff, Dpi = 48f }, Render = ReliabilityDecks.Render() });
        return output.ToArray();
    }

    private static byte[] Converted(Presentation deck, ExportFormat format)
    {
        return ReliabilityDecks.Convert(deck, format, new ConvertOptions { Rendering = ReliabilityDecks.Render(), Raster = new RasterOptions { MaxLongEdge = 240 } });
    }

    private static string Hash(byte[] data)
    {
        return Convert.ToHexString(SHA256.HashData(data));
    }
}
