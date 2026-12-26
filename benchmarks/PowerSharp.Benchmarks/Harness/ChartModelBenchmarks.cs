// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Bench;
using PowerSharp.Benchmarks.Charts;
using PowerSharp.Charts;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Spreadsheet;
using PowerSharp.Testing;

namespace PowerSharp.Benchmarks.Harness;

/// <summary>The benchmarks of chart parts, workbooks, formulas and number formats on the harness (T16.29.06, T16.29.07, NFR-CHM-001 to 010, TR-CHM-023).</summary>
/// <remarks>The budgets of NFR-CHM-001 and NFR-CHM-007 are for the difference between a benchmark and the one that ends in <c>.without</c>.</remarks>
internal static class ChartModelBenchmarks
{
    private const int Series = 10;
    private const int Points = 1000;

    public static IEnumerable<IBenchmark> Create()
    {
        yield return Micro.Of("chart.load.without", "chart", static () => new Tuple<byte[]>(ChartLoadBenchmarks.CreatePackage(0)), static deck => ChartLoadBenchmarks.Load(deck.Item1));
        yield return new Case<Tuple<byte[]>>(
            static () => Micro.Describe("chart.load.10x1000", "chart", "NFR-CHM-001", "NFR-CHM-002"),
            static () => new Tuple<byte[]>(ChartLoadBenchmarks.CreatePackage(Series, Points)),
            static deck => ChartLoadBenchmarks.Load(deck.Item1))
        {
            Figures = static deck => new Dictionary<string, double>(StringComparer.Ordinal) { ["workbookReadBytes"] = ChartLoadBenchmarks.CountWorkbookBytes(deck.Item1) },
        };
        yield return Save("chart.save.without", static deck => deck.Presentation.Slides[0].Name = deck.NextName());
        yield return Save("chart.save.10x1000", static deck => deck.Chart.RoundedCorners = !deck.Chart.RoundedCorners, "NFR-CHM-007");

        // An edit of the data writes the workbook too, which NFR-CHM-007 does not limit.
        yield return Save("chart.save.10x1000.data", static deck => ChartWriteBenchmarks.Edit(deck.Chart, deck.Next()));

        // The effective chart is kept until the presentation changes.
        yield return new Case<Deck>(
            static () => Micro.Describe("chart.effective.20", "chart", "NFR-CHM-009"),
            static () => new Deck(1, 20, 10),
            static deck => _ = deck.Chart.GetEffective().Series.Count,
            before: static deck => deck.Chart.RoundedCorners = !deck.Chart.RoundedCorners);
        yield return Micro.Of("chart.deckview.50", "chart", static () => new Deck(50, 3, 4), static deck => _ = deck.Presentation.Describe(new DescribeOptions(DetailLevel.Content)), "NFR-CHM-010");
        yield return new PointMemory();

        yield return new Case<Deck>(
            static () => Micro.Describe("workbook.load.10000", "chart", "NFR-CHM-003"),
            static () => new Deck(1, 9, Points),
            static deck => _ = WorkbookBenchmarks.ReadCells(deck.Loaded!),
            before: static deck => deck.Load(),
            after: static deck => deck.Unload());
        yield return Micro.Of("workbook.refresh.100000", "chart", static () => new Deck(1, 10, 10_000), static deck => _ = deck.Chart.Data.Refresh(), "NFR-CHM-005");
        yield return Micro.Of("workbook.recalculate.full.10000", "chart", static () => new Formulas(), static formulas => formulas.RecalculateAll(), "NFR-CHM-004");
        yield return new Case<Formulas>(
            static () => Micro.Describe("workbook.recalculate.edit.100", "chart", "NFR-CHM-004"),
            static () => new Formulas(),
            static formulas => formulas.Recalculate(),
            before: static formulas => formulas.Edit());
        yield return Micro.Of("numberformat.number.x1000", "chart", static () => NumberFormatCode.Parse("0.00"), static format => NumberFormatBenchmarks.Format(format, Micro.Batch), "NFR-CHM-006");
        yield return Micro.Of("numberformat.date.x1000", "chart", static () => NumberFormatCode.Parse("yyyy-mm-dd"), static format => NumberFormatBenchmarks.Format(format, Micro.Batch), "NFR-CHM-006");
    }

    private static Case<Deck> Save(string id, Action<Deck> edit, params string[] budgets)
    {
        return new Case<Deck>(
            () => Micro.Describe(id, "chart", budgets),
            static () => new Deck(1, Series, Points).Reopen(),
            static deck => deck.Save(),
            before: edit);
    }

    private sealed class Deck : IDisposable
    {
        private readonly Lazy<byte[]> _package;
        private readonly MemoryStream _target = new();
        private Presentation? _loaded;
        private int _edit;

        public Deck(int charts, int series, int points)
        {
            Presentation = ChartBenchmarkDecks.Create(charts, series, points);
            Chart = ChartBenchmarkDecks.ChartOf(Presentation);
            _package = new Lazy<byte[]>(() => ChartBenchmarkDecks.Save(Presentation));
        }

        public Presentation Presentation { get; private set; }

        public Chart Chart { get; private set; }

        public Chart? Loaded { get; private set; }

        /// <summary>Goes on with the deck as it is loaded from its file, where a save writes only what was edited.</summary>
        public Deck Reopen()
        {
            Load();
            Presentation.Dispose();
            (Presentation, Chart) = (_loaded!, Loaded!);
            (_loaded, Loaded) = (null, null);
            return this;
        }

        public int Next()
        {
            return ++_edit;
        }

        public string NextName()
        {
            return (Next() % 2) == 0 ? "a" : "b";
        }

        public void Save()
        {
            _target.SetLength(0);
            Presentation.Save(_target, DocumentFormat.Pptx);
        }

        public void Load()
        {
            _loaded = Presentation.Load(new MemoryStream(_package.Value));
            Loaded = ChartBenchmarkDecks.ChartOf(_loaded);
        }

        public void Unload()
        {
            _loaded?.Dispose();
            (_loaded, Loaded) = (null, null);
        }

        public void Dispose()
        {
            Unload();
            Presentation.Dispose();
            _target.Dispose();
        }
    }

    private sealed class Formulas : IDisposable
    {
        private readonly Presentation _presentation;
        private readonly ChartWorkbook _workbook;
        private readonly Worksheet _sheet;
        private int _edit = 1;

        public Formulas()
        {
            (_presentation, _workbook, _sheet) = RecalculationBenchmarks.Create();
            RecalculateAll();
        }

        public void RecalculateAll()
        {
            _ = _workbook.Recalculate(new RecalculationOptions { Full = true });
        }

        public void Edit()
        {
            _sheet[0, 3].SetValue(++_edit);
        }

        public void Recalculate()
        {
            _ = _workbook.Recalculate();
        }

        public void Dispose()
        {
            _presentation.Dispose();
        }
    }

    /// <summary>What the numbers of a chart keep in memory: a scatter chart of 50 series with 10,000 points, which have two numbers each, is loaded, and the same chart with one point is subtracted (NFR-CHM-008).</summary>
    private sealed class PointMemory : IBenchmark
    {
        private byte[] _points = [];
        private byte[] _plain = [];

        public BenchmarkDescriptor Descriptor => Micro.Describe("chart.memory.1000000", "chart", "NFR-CHM-008");

        public void Setup(int degreeOfParallelism)
        {
            _points = CreatePackage(10_000);
            _plain = CreatePackage(1);
        }

        public void Run(int worker)
        {
            ChartLoadBenchmarks.Load(_points);
        }

        public IReadOnlyDictionary<string, double> Measure()
        {
            return new Dictionary<string, double>(StringComparer.Ordinal) { ["pointsBytes"] = Retained(_points) - Retained(_plain) };
        }

        private static byte[] CreatePackage(int points)
        {
            using var presentation = Presentation.Create();
            Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
            var bounds = new Rect2D(Length.FromPoints(10), Length.FromPoints(10), Length.FromPoints(600), Length.FromPoints(400));
            NewChartSeries[] series = [.. Enumerable.Range(1, 50).Select(s => new NewChartSeries("s" + s.ToString(CultureInfo.InvariantCulture), [.. Enumerable.Range(1, points).Select(i => (double?)(i * s % 97))]))];
            _ = slide.Shapes.Shapes.AddChart(ChartType.ScatterWithMarkers, bounds, new NewChartData(series) { XValues = [.. Enumerable.Range(1, points).Select(static i => (double)i)] });
            return ChartBenchmarkDecks.Save(presentation);
        }

        private static long Retained(byte[] package)
        {
            long before = RetainedMemory.Read();
            using var presentation = Presentation.Load(new MemoryStream(package));
            _ = ChartBenchmarkDecks.ChartOf(presentation).Series.Count;
            long bytes = RetainedMemory.Read() - before;
            GC.KeepAlive(presentation);
            return bytes;
        }
    }
}
