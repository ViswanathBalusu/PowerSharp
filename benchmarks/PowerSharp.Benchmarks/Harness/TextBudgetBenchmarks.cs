// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Bench;
using PowerSharp.Benchmarks.Harness;
using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.Benchmarks.Text;

/// <summary>
/// The text model on the harness (TR-TXT-017, T11.26.01): NFR-TXT-003 to NFR-TXT-007 with the decks of <see cref="TextMemoryBenchmarks"/>,
/// <see cref="TextReaderBenchmarks"/> and <see cref="TextSearchBenchmarks"/>. NFR-TXT-001 and NFR-TXT-002 are in <see cref="EarlierEpicBenchmarks"/>.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item><description>Memory (003): the bytes of an object are the allocation of the benchmark divided by 1,000, and the set-up fails when the heap keeps more than the budget.</description></item>
/// <item><description>Search (004): under 50 ms for the literal and 200 ms for the regular expression.</description></item>
/// <item><description>Reading (005): the ID of the input has the bytes of the slide parts; 50 MB/s are 20 ms for each megabyte.</description></item>
/// <item><description>Linearity (006): ten times the items may take about ten times as long.</description></item>
/// <item><description>Agent text (007): under 10 ms for the deck of 20,000 runs.</description></item>
/// </list>
/// </remarks>
internal static class TextBudgetBenchmarks
{
    private static readonly RunFormatPatch s_bold = new() { Bold = true };

    public static IEnumerable<IBenchmark> Create()
    {
        yield return Memory("text.memory.run.x1000", static () => new Run("text"));
        yield return Memory(
            "text.memory.properties.x1000",
            static () => new RunProperties { Size = Length.FromPoints(12), Bold = true, Italic = true, Underline = TextUnderline.Single });

        yield return Micro.Of("text.search.literal.100000", "text", static () => TextSearchBenchmarks.CreateDeck(), static deck => TextSearchBenchmarks.FindLiteral(deck), "NFR-TXT-004");
        yield return Micro.Of("text.search.regex.100000", "text", static () => TextSearchBenchmarks.CreateDeck(), static deck => TextSearchBenchmarks.FindRegex(deck), "NFR-TXT-004");

        long bytes = 0;
        yield return new Case<byte[]>(
            () => new BenchmarkDescriptor("text.read.50slides", "text", "none", string.Create(CultureInfo.InvariantCulture, $"built:20000-runs;{bytes}-bytes"), "not-hashed", ["NFR-TXT-005"]),
            () =>
            {
                (byte[] package, bytes) = TextReaderBenchmarks.CreatePackage();
                return package;
            },
            TextReaderBenchmarks.Read);

        foreach (int runs in (int[])[2_000, 20_000])
        {
            string size = runs.ToString(CultureInfo.InvariantCulture) + "-runs";
            yield return Edit("text.normalize." + size, runs, static paragraph => paragraph.NormalizeRuns());
            yield return Edit("text.split." + size, runs, static paragraph => paragraph.GetRange(3, AgentText.GetLength(paragraph) - 6).ApplyRunFormat(s_bold));
            yield return Micro.Of("text.agent." + size, "text", () => new Edited(runs), static state => _ = AgentText.GetText(state.Paragraph), "NFR-TXT-006");
        }

        yield return Micro.Of("text.agent.50slides", "text", static () => EffectiveTextBenchmarks.CreateDeck(), static deck => _ = TextSearchBenchmarks.ReadAgentText(deck), "NFR-TXT-007");
    }

    private static IBenchmark Memory(string id, Func<object> create)
    {
        return Micro.Of(
            id,
            "text",
            static () =>
            {
                TextMemoryResult result = TextMemoryBenchmarks.Measure();
                return result.WithinBudget ? new object[Micro.Batch] : throw new InvalidOperationException("A run or its properties are over the budget: " + result);
            },
            keep =>
            {
                for (int i = 0; i < keep.Length; i++)
                {
                    keep[i] = create();
                }
            },
            "NFR-TXT-003");
    }

    private static Case<Edited> Edit(string id, int runs, Action<Paragraph> edit)
    {
        return new Case<Edited>(() => Micro.Describe(id, "text", "NFR-TXT-006"), () => new Edited(runs), state => edit(state.Paragraph), before: static state => state.Fill());
    }

    // The deck stays and only the runs are made anew: only the measured time counts for the length of an iteration, so that a costly set-up would take minutes.
    private sealed class Edited : IDisposable
    {
        private readonly Presentation _deck;
        private readonly int _runs;

        public Edited(int runs)
        {
            _runs = runs;
            (_deck, Paragraph) = TextSearchBenchmarks.CreateParagraph(runs);
        }

        public Paragraph Paragraph { get; private set; }

        public void Fill()
        {
            TextBody body = ((AutoShape)_deck.Slides[0].Shapes.Shapes[^1]).TextBody!;
            body.SetText("x");
            Paragraph = body.Paragraphs[0];
            for (int r = 0; r < _runs; r++)
            {
                _ = Paragraph.AppendRun("word ");
            }
        }

        public void Dispose()
        {
            _deck.Dispose();
        }
    }
}
