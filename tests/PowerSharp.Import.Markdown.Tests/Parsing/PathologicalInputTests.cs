// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using System.Globalization;
using System.Runtime;
using System.Text;
using PowerSharp.Import.Markdown.Parsing;
using PowerSharp.Import.Markdown.Syntax;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Import.Markdown.Tests.Parsing;

// Parser limits and pathological inputs (T40.10.06, FR-ENH-401). Two halves:
//
// 1. Limits: input size, block nesting and inline nesting are bounded with ResourceLimitExceededException (PS0511, with the
//    limit, the configured and the observed value and the place), after the diagnostic reached the reporter (FR-DIA-112).
// 2. Time: every pathological case of InlinePathologicalTests (the shapes of the reference implementations' suites: deep
//    nesting, many unclosed brackets and emphasis delimiters, long backtick runs, unclosed comments and links, GFM tables
//    and autolinks) and the block-level shapes below are parsed at 10 and at 100 times a base size. The 10x growth in input
//    size may cost at most 20x the time, which a linear parser meets with room to spare and a quadratic one (100x) misses.
//    A case above 20x is measured once more at 100 and 1,000 times the base size, with the same bound. The first pair can
//    straddle the processor caches: the tree of 40,000 characters (4 to 11 MB) fits them and the tree of 400,000 does not,
//    so linear cases measured 20x to 25x on an Apple M2 Max, although the parser retires the same number of instructions
//    for each character at 40,000, 400,000 and 4 million characters and allocates the same number of bytes. In the second
//    pair both trees are larger than the caches, and ten small inputs are parsed for each large one with all trees kept, so
//    that both runs fill the same memory; linear cases then measure 10x to 13x. Quadratic time grows by a larger factor at
//    larger sizes, never a smaller one, so the second measurement cannot pass a quadratic parser that the first one failed.
//    The time cases raise the depth limits so that the deep inputs are parsed, not rejected; the limits are tested above.
//    The runs are timed inside a no-GC region sized from the allocation of a warm-up parse: the parser allocates the whole
//    tree (some 100 to 500 bytes per character), and with the collector running, the repeated generation 1 and 2 collections
//    that mark the growing tree add a cost that grows faster than the input (about 25x for 10x on a linear parse) and has
//    nothing to do with the algorithm. Without a region (when the runtime refuses one) the runs are timed as they are.
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-401")]
[DoNotParallelize]
public sealed class PathologicalInputTests
{
    // The base size in characters; the cases are measured at 10 times and at 100 times this size.
    private const int BaseCharacters = 4_000;

    private const int SmallFactor = 10;

    private const int LargeFactor = 100;

    // The second measurement takes both sizes this many times larger.
    private const int ConfirmationFactor = 10;

    // The most the time may grow when the input grows by a factor of 10 (linear: about 10; quadratic: about 100).
    private const double MaxGrowth = 20;

    private const int RunsPerRound = 3;

    private const int MaxRounds = 3;

    // The smaller time is not taken below this: a sub-millisecond measurement is timer and cache noise.
    private const double MinSmallMilliseconds = 1;

    // Below this many milliseconds for the larger input the ratio is timer noise and only the absolute bound applies.
    private const double MinMeasurableMilliseconds = 20;

    // A quadratic parser needs minutes at the larger size; a linear one needs well under a second.
    private const double MaxLargeMilliseconds = 5_000;

    private static readonly MarkdownLimits s_unboundedDepth = new()
    {
        MaxInputLength = int.MaxValue,
        MaxBlockDepth = int.MaxValue,
        MaxInlineDepth = int.MaxValue,
    };

    public TestContext TestContext { get; set; } = null!;

    public static IEnumerable<object[]> Cases
    {
        get
        {
            foreach (object[] row in InlinePathologicalTests.Cases)
            {
                yield return row;
            }

            yield return ["deeply nested block quotes", (Func<int, string>)(n => new string('>', n) + " x\n")];
            yield return ["block quotes nested deeper on every line", (Func<int, string>)(n => NestedQuotes((int)Math.Sqrt(n)))];
            yield return ["nested list markers on one line", (Func<int, string>)(n => Repeat("- ", n / 2) + "x\n")];
            yield return ["nested ordered list markers on one line", (Func<int, string>)(n => Repeat("1. ", n / 3) + "x\n")];
            yield return ["lists nested by indentation", (Func<int, string>)(n => NestedLists((int)Math.Sqrt(n)))];
            yield return ["block quotes and lists alternating", (Func<int, string>)(n => Repeat("> - ", n / 4) + "x\n")];
            yield return ["lines at the default maximum depth", (Func<int, string>)(n => Repeat(new string('>', MarkdownLimits.DefaultMaxBlockDepth) + " x\n", n / 70))];
            yield return ["long tight lists", (Func<int, string>)(n => Repeat("- a\n", n / 4))];
            yield return ["long loose lists", (Func<int, string>)(n => Repeat("- a\n\n", n / 5))];
            yield return ["many setext headings", (Func<int, string>)(n => Repeat("a\n===\n", n / 6))];
            yield return ["many link reference definitions", (Func<int, string>)(n => Repeat("[a]: /u\n\n", n / 9))];
            yield return ["unclosed link reference definition titles", (Func<int, string>)(n => Repeat("[a]: /u\n(x\n", n / 11))];
            yield return ["unclosed fenced code block", (Func<int, string>)(n => "```\n" + Repeat("a\n", n / 2))];
            yield return ["many fences that do not close each other", (Func<int, string>)(n => Repeat("```\n~~~\n", n / 8))];
            yield return ["many HTML blocks", (Func<int, string>)(n => Repeat("<div>\nx\n</div>\n\n", n / 16))];
            yield return ["many thematic breaks", (Func<int, string>)(n => Repeat("***\n", n / 4))];
            yield return ["many blank lines", (Func<int, string>)(n => Repeat("\n", n))];
            yield return ["many indented code lines", (Func<int, string>)(n => Repeat("    a\n", n / 6))];
            yield return ["lazy continuation lines", (Func<int, string>)(n => "> a\n" + Repeat("b\n", n / 2))];
            yield return ["one very long line", (Func<int, string>)(n => new string('a', n))];
            yield return ["very many tab characters", (Func<int, string>)(n => Repeat("\t", n))];
            yield return ["tabs in container prefixes", (Func<int, string>)(n => Repeat(">\t>\t- \tx\n", n / 8))];
        }
    }

    public static string CaseName(System.Reflection.MethodInfo method, object[] data)
    {
        return (string)data[0];
    }

    // ---------------------------------------------------------------- time

    [TestMethod]
    [DynamicData(nameof(Cases), DynamicDataDisplayName = nameof(CaseName))]
    public void Parse_PathologicalInput_GrowsLinearlyWithTheSize(string name, Func<int, string> build)
    {
        string small = Build(build, BaseCharacters * SmallFactor);
        string large = Build(build, BaseCharacters * LargeFactor);
        (double smallTime, double largeTime, double growth) = Measure(Parse, small, large);
        double firstLargeTime = largeTime;
        if (largeTime >= MinMeasurableMilliseconds && growth >= MaxGrowth)
        {
            TestContext.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{name}: growth {growth:F1}, measured again at larger sizes."));
            small = large;
            large = Build(build, BaseCharacters * LargeFactor * ConfirmationFactor);
            (smallTime, largeTime, growth) = Confirm(Parse, small, large);
        }

        string report = string.Create(
            CultureInfo.InvariantCulture,
            $"{name}: {small.Length} chars {smallTime:F1} ms, {large.Length} chars {largeTime:F1} ms, growth {growth:F1}");
        TestContext.WriteLine(report);

        if (largeTime >= MinMeasurableMilliseconds)
        {
            Assert.IsLessThan(MaxGrowth, growth, report);
        }

        Assert.IsLessThan(MaxLargeMilliseconds, firstLargeTime, report);
    }

    [TestMethod]
    public void Measure_QuadraticWork_IsAboveTheBound()
    {
        // The control of the measurement: work that is quadratic in the size must be measured above the bound, or the cases above prove nothing.
        string small = new('a', BaseCharacters * SmallFactor);
        string large = new('a', BaseCharacters * LargeFactor);

        (double smallTime, double largeTime, double growth) = Measure(text => Quadratic(text, 1_000), small, large);

        Assert.IsGreaterThan(MaxGrowth * 2, growth, string.Create(CultureInfo.InvariantCulture, $"{smallTime:F1} ms, {largeTime:F1} ms, growth {growth:F1}"));
    }

    [TestMethod]
    public void Confirm_QuadraticWork_IsAboveTheBound()
    {
        // The control of the second measurement, with a hundredth of the work of the first control for the larger sizes.
        string small = new('a', BaseCharacters * LargeFactor);
        string large = new('a', BaseCharacters * LargeFactor * ConfirmationFactor);

        (double smallTime, double largeTime, double growth) = Confirm(text => Quadratic(text, 100_000), small, large);

        Assert.IsGreaterThan(MaxGrowth * 2, growth, string.Create(CultureInfo.InvariantCulture, $"{smallTime:F1} ms, {largeTime:F1} ms, growth {growth:F1}"));
    }
    [TestMethod]
    public void Parse_Cases_ProduceInputsOfTheRequestedSize()
    {
        // A case that builds almost nothing measures nothing and always passes.
        foreach (object[] row in Cases)
        {
            string text = Build((Func<int, string>)row[1], BaseCharacters * SmallFactor);

            Assert.IsGreaterThan(BaseCharacters * SmallFactor / 4, text.Length, (string)row[0]);
        }
    }

    // ---------------------------------------------------------------- the default limits end the deep inputs early

    [TestMethod]
    public void Parse_DeepInputsWithTheDefaultLimits_AreRejectedInLinearTime()
    {
        string quotes = new('>', 1_000_000);
        string emphasis = Repeat("*a **a ", 100_000) + "b" + Repeat(" a** a*", 100_000);
        string images = Repeat("![", 100_000) + "a" + Repeat("](b)", 100_000);
        var stopwatch = Stopwatch.StartNew();

        ResourceLimitExceededException block = Assert.Throws<ResourceLimitExceededException>(() => MarkdownParser.Parse(quotes));
        ResourceLimitExceededException inlineEmphasis = Assert.Throws<ResourceLimitExceededException>(() => MarkdownParser.Parse(emphasis));
        ResourceLimitExceededException inlineImages = Assert.Throws<ResourceLimitExceededException>(() => MarkdownParser.Parse(images));

        Assert.AreEqual(MarkdownLimits.BlockDepthLimitName, block.LimitId.Name);
        Assert.AreEqual(MarkdownLimits.InlineDepthLimitName, inlineEmphasis.LimitId.Name);
        Assert.AreEqual(MarkdownLimits.InlineDepthLimitName, inlineImages.LimitId.Name);
        Assert.IsLessThan(5_000, stopwatch.Elapsed.TotalMilliseconds);
    }

    // ---------------------------------------------------------------- input size

    [TestMethod]
    public void Limits_Default_BoundTheInputBlockAndInlineNesting()
    {
        Assert.AreEqual(10 * 1024 * 1024, MarkdownLimits.Default.MaxInputLength);
        Assert.AreEqual(64, MarkdownLimits.Default.MaxBlockDepth);
        Assert.AreEqual(64, MarkdownLimits.Default.MaxInlineDepth);
    }

    [TestMethod]
    public void Parse_SourceLongerThanTheDefaultLimit_ThrowsBeforeReadingIt()
    {
        string source = new('a', MarkdownLimits.DefaultMaxInputLength + 1);
        var stopwatch = Stopwatch.StartNew();

        ResourceLimitExceededException exception = Assert.Throws<ResourceLimitExceededException>(() => MarkdownParser.Parse(source));

        Assert.AreEqual(MarkdownLimits.InputLengthLimitName, exception.LimitId.Name);
        Assert.AreEqual(10L * 1024 * 1024, exception.ConfiguredValue);
        Assert.AreEqual(10L * 1024 * 1024 + 1, exception.ObservedValue);
        Assert.IsLessThan(1_000, stopwatch.Elapsed.TotalMilliseconds);
    }

    [TestMethod]
    public void Parse_SourceAtTheLimit_Parses()
    {
        MarkdownLimits limits = new() { MaxInputLength = 1_000 };

        BlockParseResult result = MarkdownParser.Parse(new string('a', 1_000), limits);

        Assert.HasCount(1, result.Document.Children);
    }

    // ---------------------------------------------------------------- the exception, the code and the report

    [TestMethod]
    [Requirement("FR-DIA-110")]
    [Requirement("FR-DIA-111")]
    public void LimitException_IsAPowerSharpExceptionWithCodePs0511()
    {
        PowerSharpException exception = Assert.Throws<ResourceLimitExceededException>(() => MarkdownParser.Parse("abc", new MarkdownLimits { MaxInputLength = 2 }));

        Assert.AreEqual("PS0511", exception.Code.ToString());
        Assert.Contains("MaxMarkdownInputLength", exception.Message);
    }

    [TestMethod]
    [Requirement("FR-DIA-112")]
    public void Parse_EveryLimit_DeliversPs0511BeforeItThrows()
    {
        (string Source, MarkdownLimits Limits, string Name)[] cases =
        [
            ("abc", new MarkdownLimits { MaxInputLength = 2 }, MarkdownLimits.InputLengthLimitName),
            ("> > > x", new MarkdownLimits { MaxBlockDepth = 2 }, MarkdownLimits.BlockDepthLimitName),
            ("*a **b *c* b** a*", new MarkdownLimits { MaxInlineDepth = 2 }, MarkdownLimits.InlineDepthLimitName),
        ];

        foreach ((string source, MarkdownLimits limits, string name) in cases)
        {
            CollectingDiagnosticsSink sink = new();
            DiagnosticsReporter reporter = new DiagnosticsOptions { Sink = sink }.CreateReporter();

            ResourceLimitExceededException exception = Assert.Throws<ResourceLimitExceededException>(() => MarkdownParser.Parse(source, limits, diagnostics: reporter));

            Diagnostic diagnostic = Assert.ContainsSingle(sink.Diagnostics);
            Assert.AreEqual("PS0511", diagnostic.Code.ToString(), name);
            Assert.AreEqual(DiagnosticSeverity.Error, diagnostic.Severity, name);
            Assert.Contains(name, diagnostic.Message);
            Assert.AreEqual(exception.Message, diagnostic.Message, name);
        }
    }

    // ---------------------------------------------------------------- block nesting

    [TestMethod]
    public void Parse_NestedBlocksAtTheDefaultDepth_Parse()
    {
        BlockParseResult quotes = MarkdownParser.Parse(Repeat("> ", 64) + "x");
        BlockParseResult lists = MarkdownParser.Parse(Repeat("- ", 32) + "x");

        Assert.AreEqual(64, quotes.Document.Descendants().OfType<BlockQuoteNode>().Count());
        Assert.AreEqual(32, lists.Document.Descendants().OfType<ListNode>().Count());
    }

    [TestMethod]
    public void Parse_NestedBlocksOneLevelBeyondTheDefaultDepth_Throw()
    {
        ResourceLimitExceededException quotes = Assert.Throws<ResourceLimitExceededException>(() => MarkdownParser.Parse(Repeat("> ", 65) + "x"));
        ResourceLimitExceededException lists = Assert.Throws<ResourceLimitExceededException>(() => MarkdownParser.Parse(Repeat("- ", 33) + "x"));

        Assert.AreEqual(65L, quotes.ObservedValue);
        Assert.AreEqual(66L, lists.ObservedValue);
        Assert.AreEqual(64L, quotes.ConfiguredValue);
    }

    // ---------------------------------------------------------------- inline nesting

    [TestMethod]
    public void Parse_NestedInlinesAtTheDefaultDepth_Parse()
    {
        string emphasis = Repeat("*a **a ", 32) + "b" + Repeat(" a** a*", 32);
        string images = Repeat("![", 64) + "a" + Repeat("](b)", 64);

        BlockParseResult nestedEmphasis = MarkdownParser.Parse(emphasis);
        BlockParseResult nestedImages = MarkdownParser.Parse(images);

        Assert.AreEqual(64, nestedEmphasis.Document.Descendants().OfType<InlineContainerNode>().Count());
        Assert.AreEqual(64, nestedImages.Document.Descendants().OfType<ImageNode>().Count());
    }

    [TestMethod]
    public void Parse_NestedInlinesOneLevelBeyondTheDefaultDepth_Throw()
    {
        string emphasis = Repeat("*a **a ", 32) + "*c " + "b" + " c*" + Repeat(" a** a*", 32);
        string images = Repeat("![", 65) + "a" + Repeat("](b)", 65);

        ResourceLimitExceededException nestedEmphasis = Assert.Throws<ResourceLimitExceededException>(() => MarkdownParser.Parse(emphasis));
        ResourceLimitExceededException nestedImages = Assert.Throws<ResourceLimitExceededException>(() => MarkdownParser.Parse(images));

        Assert.AreEqual(MarkdownLimits.InlineDepthLimitName, nestedEmphasis.LimitId.Name);
        Assert.AreEqual(64L, nestedEmphasis.ConfiguredValue);
        Assert.AreEqual(65L, nestedEmphasis.ObservedValue);
        Assert.AreEqual(65L, nestedImages.ObservedValue);
    }

    [TestMethod]
    public void Parse_InlineDepth_CountsEveryKindOfContainerAndResetsPerBlock()
    {
        MarkdownLimits limits = new() { MaxInlineDepth = 3 };

        // Emphasis, strikethrough, strong emphasis, a link and an image are containers of one level each; the depth starts again in the next block.
        BlockParseResult ok = MarkdownParser.Parse("*~~**a**~~*\n\n[*![b](c)*](d)\n\n*~~**a**~~*\n", limits);
        ResourceLimitExceededException strikethrough = Assert.Throws<ResourceLimitExceededException>(() => MarkdownParser.Parse("*~~**_a_**~~*", limits));
        ResourceLimitExceededException link = Assert.Throws<ResourceLimitExceededException>(() => MarkdownParser.Parse("[*![**b**](c)*](d)", limits));

        Assert.AreEqual(3, ok.Document.Children.Count);
        Assert.AreEqual(4L, strikethrough.ObservedValue);
        Assert.AreEqual(4L, link.ObservedValue);
    }

    [TestMethod]
    public void Parse_InlineDepthLimit_ReportsTheLineAndColumnOfTheContainerThatExceedsIt()
    {
        ResourceLimitExceededException exception = Assert.Throws<ResourceLimitExceededException>(
            () => MarkdownParser.Parse("para\n\n*a **b** c*\n", new MarkdownLimits { MaxInlineDepth = 1 }));

        Assert.AreEqual(3, exception.Location!.Line);
        Assert.AreEqual(4, exception.Location.Column);
    }

    [TestMethod]
    public void Parse_InlineDepthInEveryBlockOfADocument_IsNotAccumulated()
    {
        string paragraph = Repeat("*a **a ", 32) + "b" + Repeat(" a** a*", 32) + "\n\n";

        BlockParseResult result = MarkdownParser.Parse(Repeat(paragraph, 200));

        Assert.HasCount(200, result.Document.Children);
    }

    // ---------------------------------------------------------------- helpers

    // The input of a case with about the requested number of characters: the cases take a number of repetitions, and the
    // length of one repetition is measured on a sample.
    private static string Build(Func<int, string> build, int characters)
    {
        const int Sample = 1_000;
        double perUnit = Math.Max(0.01, (double)build(Sample).Length / Sample);
        return build((int)Math.Ceiling(characters / perUnit));
    }

    private static string NestedQuotes(int lines)
    {
        StringBuilder builder = new();
        for (int i = 1; i <= lines; i++)
        {
            for (int j = 0; j < i; j++)
            {
                builder.Append("> ");
            }

            builder.Append("x\n");
        }

        return builder.ToString();
    }

    private static string NestedLists(int depth)
    {
        StringBuilder builder = new();
        for (int i = 0; i < depth; i++)
        {
            builder.Append(' ', 2 * i).Append("- x\n");
        }

        return builder.ToString();
    }

    private static string Repeat(string text, int count)
    {
        StringBuilder builder = new(text.Length * count);
        for (int i = 0; i < count; i++)
        {
            builder.Append(text);
        }

        return builder.ToString();
    }

    // The best times of the work on a small and a large input, and their ratio. Another round of runs is taken only when the ratio is above
    // the bound (the best time of each size over all runs so far counts), so that a busy machine does not fail a linear case, while a
    // quadratic case (a ratio near 100) fails after the last round.
    private static (double Small, double Large, double Growth) Measure(Func<string, object> work, string small, string large)
    {
        _ = work(small);
        _ = work(small);
        long smallAllocation = Allocation(work, small);
        long largeAllocation = Allocation(work, large);

        double smallTime = double.MaxValue;
        double largeTime = double.MaxValue;
        double growth = double.MaxValue;
        for (int round = 0; round < MaxRounds && growth >= MaxGrowth && largeTime >= MinMeasurableMilliseconds; round++)
        {
            for (int run = 0; run < RunsPerRound; run++)
            {
                smallTime = Math.Min(smallTime, Time(work, small, 1, smallAllocation));
                largeTime = Math.Min(largeTime, Time(work, large, 1, largeAllocation));
            }

            growth = largeTime / Math.Max(smallTime, MinSmallMilliseconds);
        }

        return (smallTime, largeTime, growth);
    }

    // The second measurement: ten small inputs, all trees kept, against one large input, so that both fill the same memory. One warm-up and at
    // most two runs keep the case within the time limit of a test; the small time is that of one input.
    private static (double Small, double Large, double Growth) Confirm(Func<string, object> work, string small, string large)
    {
        long allocation = ConfirmationFactor * Allocation(work, small);
        double smallTime = double.MaxValue;
        double largeTime = double.MaxValue;
        double growth = double.MaxValue;
        for (int round = 0; round < 2 && growth >= MaxGrowth; round++)
        {
            smallTime = Math.Min(smallTime, Time(work, small, ConfirmationFactor, allocation));
            largeTime = Math.Min(largeTime, Time(work, large, 1, allocation));
            growth = largeTime / (Math.Max(smallTime, MinSmallMilliseconds) / ConfirmationFactor);
        }

        return (smallTime / ConfirmationFactor, largeTime, growth);
    }

    private static int Quadratic(string text, int divisor)
    {
        int sum = 0;
        for (int i = 0; i < text.Length; i++)
        {
            for (int j = 0; j < text.Length / divisor; j++)
            {
                sum += text[j] ^ i;
            }
        }

        return sum;
    }

    private static long Allocation(Func<string, object> work, string text)
    {
        long before = GC.GetAllocatedBytesForCurrentThread();
        _ = work(text);
        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    // The time to do the work a number of times with every result kept until the end, as one large result keeps all of its parts.
    private static double Time(Func<string, object> work, string text, int times, long allocation)
    {
        object[] results = new object[times];
        GC.Collect();
        GC.WaitForPendingFinalizers();
        bool region = TryEnterNoGcRegion(allocation + (allocation / 2) + 8_000_000);
        try
        {
            var stopwatch = Stopwatch.StartNew();
            for (int i = 0; i < results.Length; i++)
            {
                results[i] = work(text);
            }

            return stopwatch.Elapsed.TotalMilliseconds;
        }
        finally
        {
            if (region)
            {
                ExitNoGcRegion();
            }

            GC.KeepAlive(results);
        }
    }

    private static bool TryEnterNoGcRegion(long bytes)
    {
        try
        {
            return GC.TryStartNoGCRegion(bytes);
        }
        catch (ArgumentOutOfRangeException)
        {
            // The runtime allows no region of that size: the run is timed with the collector on.
            return false;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    private static void ExitNoGcRegion()
    {
        // A collection inside the region (the parse allocated more than the estimate) has already ended it.
        if (GCSettings.LatencyMode == GCLatencyMode.NoGCRegion)
        {
            GC.EndNoGCRegion();
        }
    }

    private static object Parse(string markdown)
    {
        return MarkdownParser.Parse(markdown, s_unboundedDepth, InlineExtensions.All);
    }
}
