// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.SmartArt;
using PowerSharp.Formats.Pptx.Text;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Rendering.SmartArt;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Rendering.Tests.Text;
using PowerSharp.SmartArt;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.SmartArt;

/// <summary>Diagrams of one presentation that nobody changes can be laid out by several threads (T18.29.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("NFR-SMA-006")]
public sealed class ParallelLayoutTests
{
    private const int Threads = 8;

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void EightThreads_GiveTheResultsOfOne()
    {
        using var deck = new FitTestDeck();
        SmartArtFrame[] frames = [.. CreateFrames(deck)];
        long version = deck.Presentation.Version;
        var service = new SmartArtLayoutService(deck.Fonts);

        // The threads come first, so that everything that is computed at the first use is computed by them.
        string[][] parallel = new string[Threads][];
        using var start = new Barrier(Threads);
        Thread[] threads =
        [
            .. Enumerable.Range(0, Threads).Select(index => new Thread(() =>
            {
                start.SignalAndWait();

                // Each thread starts with another diagram, and all threads meet at each one.
                string[] results = new string[frames.Length];
                for (int i = 0; i < frames.Length; i++)
                {
                    int at = (i + index) % frames.Length;
                    results[at] = Layout(service, frames[at]);
                }

                parallel[index] = results;
            })),
        ];
        foreach (Thread thread in threads)
        {
            thread.Start();
        }

        foreach (Thread thread in threads)
        {
            thread.Join();
        }

        string[] sequential = [.. frames.Select(frame => Layout(service, frame))];
        Assert.HasCount(frames.Length, sequential.Distinct());
        foreach (string[] results in parallel)
        {
            Assert.AreSequenceEqual(sequential, results);
        }

        Assert.AreEqual(version, deck.Presentation.Version);
    }

    private static IEnumerable<SmartArtFrame> CreateFrames(FitTestDeck deck)
    {
        Random random = TestRandom.Create(nameof(ParallelLayoutTests));
        foreach (SmartArtLayout layout in SmartArtLibrary.BuiltIn.Layouts.Where(static info => info.IsAvailable).Select(static info => info.Layout))
        {
            for (int count = 2; count <= 8; count += 3)
            {
                SmartArtNodeSpec[] nodes = [.. Enumerable.Range(0, count).Select(i => new SmartArtNodeSpec(Text(random), [new(Text(random)), new(Text(random))]))];
                yield return deck.Slide.Shapes.Shapes.AddSmartArt(FitTestDeck.Bounds(10, 10, 400 + (20 * count), 300), layout, new SmartArtCreateOptions { Nodes = nodes });
            }
        }
    }

    private static string Text(Random random)
    {
        return string.Join(' ', Enumerable.Range(0, 1 + random.Next(6)).Select(_ => new string((char)('a' + random.Next(26)), 1 + random.Next(9))));
    }

    // Everything that the engine says: the drawing part, the font sizes, the steps and what was reported.
    private static string Layout(SmartArtLayoutService service, SmartArtFrame frame)
    {
        SmartArtLayoutResult result = service.Layout(frame, new SmartArtLayoutRequest { Trace = true }, CancellationToken.None);
        using var output = new MemoryStream();
        using (var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null)))
        using (var writer = new PptxXmlWriter(output, scope, "/ppt/diagrams/drawing1.xml"))
        {
            DrawingPartWriter.Write(writer, result.Drawing, [], CanonicalNodeWriter.ImageHost.Instance, TextBodyWriter.CanonicalHyperlinkHost.Instance);
            writer.Complete();
        }

        return string.Join('\n', [System.Text.Encoding.UTF8.GetString(output.ToArray()), .. result.Fit.Select(static fit => fit.ToString()), .. result.Trace!.Entries.Select(static entry => entry.ToString()), .. result.Diagnostics.Select(static found => found.Code.ToString())]);
    }
}
