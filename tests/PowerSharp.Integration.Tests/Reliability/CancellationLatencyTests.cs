// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using System.Globalization;
using System.Text;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Slides;
using PowerSharp.AgentInterface.Operations.Text;
using PowerSharp.Conversion;
using PowerSharp.CorpusGen;
using PowerSharp.Import.Markdown;
using PowerSharp.Import.Pdf;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Raster;
using PowerSharp.Testing;

namespace PowerSharp.Integration.Tests.Reliability;

/// <summary>
/// A cancellation is seen within 100 ms wherever it comes (T35.10.03): loads, renders, saves, exports, imports and batches of operations are cancelled at random points of their run. The night does it
/// on the deck of size class L at many points, a run in between on the one of class S at a few.
/// </summary>
/// <remarks>
/// What is measured is the longest way of the code between two looks at the token. A computer that does something else makes a wait longer and never shorter, so a point that was slow is tried again,
/// and the shortest of the tries counts: code that does not look at its token is slow at that point each time.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Integration)]
[TestCategory(TestCategories.Slow)]
[DoNotParallelize] // It measures time.
[Requirement("NFR-NFR-152")]
[Requirement("TR-NFR-014")]
public sealed class CancellationLatencyTests
{
    private const double BudgetMilliseconds = 100;
    private const int Retries = 6;

    private static readonly Lazy<byte[]> s_pdf = new(static () =>
    {
        using var output = new MemoryStream();
        _ = Converter.Convert(Shared.Value, output, ExportFormat.Pdf, Options());
        return output.ToArray();
    });

    private static readonly Lazy<Presentation> s_shared = new(static () => ReliabilityDecks.Load(Size));

    private static SizeClass Size => ReliabilityDecks.IsNightly ? SizeClass.L : SizeClass.S;

    private static Lazy<Presentation> Shared => s_shared;

    public static IEnumerable<object[]> Exports => Enum.GetValues<ExportFormat>().Where(static format => ExportFormats.GetKind(format) != ExportFormatKind.PerSlide).Select(static format => new object[] { format });

    [ClassCleanup]
    public static void DisposeDeck()
    {
        if (s_shared.IsValueCreated)
        {
            s_shared.Value.Dispose();
        }
    }

    [TestMethod]
    [DataRow(DocumentFormat.Pptx, 1)]
    [DataRow(DocumentFormat.Pptx, 4)]
    [DataRow(DocumentFormat.Ppt, 1)]
    [DataRow(DocumentFormat.Odp, 1)]
    [Timeout(TestTimeouts.Slow)]
    public void Load(DocumentFormat format, int degree)
    {
        byte[] file = ReliabilityDecks.File(Size, format);
        Measure(token =>
        {
            using Presentation deck = Presentation.LoadAsync(new MemoryStream(file), new LoadOptions { Fonts = ReliabilityDecks.Fonts, MaxDegreeOfParallelism = degree }, token).AsTask().GetAwaiter().GetResult();
        });
    }

    [TestMethod]
    [DynamicData(nameof(Exports))]
    [Timeout(TestTimeouts.Slow)]
    public void Export(ExportFormat format)
    {
        Presentation deck = Shared.Value;
        Measure(token => _ = ReliabilityDecks.Convert(deck, format, Options(), token));
    }

    [TestMethod]
    [DataRow(3840)]
    [DataRow(960)]
    [Timeout(TestTimeouts.Slow)]
    public void Render(int width)
    {
        Presentation deck = Shared.Value;
        Measure(token =>
        {
            foreach (Slide slide in deck.Slides.Take(8))
            {
                using RenderedImage image = slide.RenderToImage(new RasterOptions { Width = width }, ReliabilityDecks.Render(), token);
            }
        });
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void ImportPdf()
    {
        byte[] pdf = s_pdf.Value;
        Measure(token =>
        {
            using var deck = Presentation.Create();
            _ = PdfImporter.ImportPages(deck, pdf, null, token);
        });
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void ImportMarkdown()
    {
        var text = new StringBuilder();
        int slides = ReliabilityDecks.IsNightly ? 3000 : 150;
        for (int slide = 0; slide < slides; slide++)
        {
            _ = text.Append(CultureInfo.InvariantCulture, $"# Slide {slide}\n\n- first *point* of the list\n- second **point** with [a link](https://example.com/{slide})\n\n| a | b |\n|---|---|\n| 1 | 2 |\n\n---\n\n");
        }

        string markdown = text.ToString();
        Measure(token => MarkdownImporter.Import(markdown, null, null, token).Presentation?.Dispose());
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void OperationBatch()
    {
        Presentation deck = Shared.Value;
        List<DeckOperation> operations = [];
        while (operations.Count < (ReliabilityDecks.IsNightly ? 5000 : 1000))
        {
            foreach (Slide slide in deck.Slides)
            {
                operations.Add(new ReplaceTextOperation { Targets = [$"slide:{slide.Id}"], Find = "a", Replace = "b" });
                operations.Add(new SetSlideNameOperation { Slides = [$"slide:{slide.Id}"], Name = "name" });
            }
        }

        // A batch that is cancelled changes nothing, and a dry run neither, so the presentation stays the one of the other tests. A batch does not throw: its result says that it was cancelled.
        Measure(token =>
        {
            ApplyResult result = deck.Apply(operations, new ApplyOptions(DryRun: true), token);
            if (result.Errors.Any(static error => error.Code == "PSA0502"))
            {
                throw new OperationCanceledException(token);
            }

            Assert.IsEmpty(result.Errors);
        });
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void Lint()
    {
        Presentation deck = Shared.Value;
        Measure(token => _ = new DeckLinter().Lint(deck, null, token));
    }

    private static ConvertOptions Options()
    {
        return new ConvertOptions { Rendering = ReliabilityDecks.Render(), Raster = new RasterOptions { MaxLongEdge = 640 } };
    }

    private static void Measure(Action<CancellationToken> operation)
    {
        // Once for the code that is compiled on first use, once for the length of the run.
        operation(CancellationToken.None);
        long started = Stopwatch.GetTimestamp();
        operation(CancellationToken.None);
        TimeSpan duration = Stopwatch.GetElapsedTime(started);

        int points = ReliabilityDecks.IsNightly ? 60 : 8;
        TimeSpan budget = ReliabilityDecks.IsNightly ? TimeSpan.FromSeconds(60) : TimeSpan.FromSeconds(6);
        var random = new Random(20261225);
        int cancelled = 0;
        double longest = 0;
        List<string> slow = [];
        started = Stopwatch.GetTimestamp();
        for (int point = 0; point < points && (cancelled == 0 || Stopwatch.GetElapsedTime(started) < budget); point++)
        {
            TimeSpan delay = duration * random.NextDouble() * 0.95;
            double? latency = Cancel(operation, delay);
            for (int retry = 0; retry < Retries && latency >= BudgetMilliseconds; retry++)
            {
                latency = Min(latency, Cancel(operation, delay));
            }

            if (latency is not { } milliseconds)
            {
                continue;
            }

            cancelled++;
            longest = Math.Max(longest, milliseconds);
            if (milliseconds >= BudgetMilliseconds)
            {
                slow.Add(string.Create(CultureInfo.InvariantCulture, $"{milliseconds:F0} ms at {delay.TotalMilliseconds:F0} of {duration.TotalMilliseconds:F0} ms"));
            }
        }

        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"run {duration.TotalMilliseconds:F0} ms, {cancelled} cancelled, longest {longest:F1} ms"));
        Assert.IsEmpty(slow, string.Join('\n', slow));
        Assert.IsGreaterThan(0, cancelled, "No run was cancelled.");
    }

    private static double? Min(double? left, double? right)
    {
        return right is { } value && value < left ? value : left;
    }

    // Gets the time from the request to the exception, or nothing when the run ended before.
    private static double? Cancel(Action<CancellationToken> operation, TimeSpan delay)
    {
        using var source = new CancellationTokenSource();
        long requested = 0;

        // A thread of its own, so that a busy thread pool does not decide when the request comes.
        var canceller = new Thread(() =>
        {
            Thread.Sleep(delay);
            Volatile.Write(ref requested, Stopwatch.GetTimestamp());
            source.Cancel();
        });
        canceller.Start();
        double? latency = null;
        try
        {
            operation(source.Token);
        }
        catch (OperationCanceledException)
        {
            latency = Stopwatch.GetElapsedTime(Volatile.Read(ref requested)).TotalMilliseconds;
        }

        canceller.Join();
        return latency;
    }
}
