// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Bench;
using PowerSharp.Benchmarks.SmartArt;
using PowerSharp.SmartArt;
using DiagramRenderBenchmarks = PowerSharp.Benchmarks.SmartArt.RenderBenchmarks;

namespace PowerSharp.Benchmarks.Harness;

/// <summary>The SmartArt benchmarks of story S18.29 on the harness: load, build, layout, definitions and pictures (NFR-SMA-001 to 005).</summary>
internal static class SmartArtBenchmarks
{
    public static IEnumerable<IBenchmark> Create()
    {
        // The budget of NFR-SMA-001 is for the difference.
        yield return Load("smartart.load.without", withDiagram: false, 0);
        yield return Load("smartart.load.50", withDiagram: true, 0, "NFR-SMA-001");
        yield return Load("smartart.load.50.drawing", withDiagram: true, LoadBenchmarks.NodeCount, "NFR-SMA-001");

        yield return new Case<Deck>(
            static () => Micro.Describe("smartart.build.100", "smartart", "NFR-SMA-002"),
            static () => new Deck(SmartArtLayout.BasicBlockList, BuildBenchmarks.NodeCount),
            static deck => BuildBenchmarks.Build(deck.Frame.Diagram),
            before: static deck => SmartArtBenchmarkDeck.Touch(deck.Frame.Diagram));

        foreach (SmartArtLayout layout in (SmartArtLayout[])[SmartArtLayout.BasicBlockList, SmartArtLayout.VerticalBulletList, SmartArtLayout.BasicProcess, SmartArtLayout.BasicChevronProcess])
        {
            yield return Layout("smartart.layout.50." + layout, layout, LayoutBenchmarks.NodeCount, trace: false, "NFR-SMA-003");
        }

        // FR-SMA-283: the trace costs only the layout that asks for it.
        yield return Layout("smartart.layout.50.BasicProcess.trace", SmartArtLayout.BasicProcess, LayoutBenchmarks.NodeCount, trace: true);
        yield return Layout("smartart.layout.500.OrganizationChart", SmartArtLayout.OrganizationChart, LayoutBenchmarks.ChartNodeCount, trace: false, "NFR-SMA-003");

        // The largest definition, read from a file, with the tree of its one node.
        var definition = new Lazy<byte[]>(LibraryBenchmarks.CreateDeck);
        yield return new Case<Loaded>(
            static () => Micro.Describe("smartart.definition.read", "smartart", "NFR-SMA-005"),
            static () => new Loaded(),
            static state => BuildBenchmarks.Build(state.Diagram),
            before: state => state.Presentation = Presentation.Load(definition.Value),
            after: static state => state.Dispose());

        yield return Render("render.smartart.fresh.1080p", asShapes: false, "NFR-SMA-004");
        yield return Render("render.smartart.shapes.1080p", asShapes: true);
    }

    private static IBenchmark Load(string id, bool withDiagram, int shapes, params string[] budgets)
    {
        return Micro.Of(id, "smartart", () => new Tuple<byte[]>(LoadBenchmarks.CreateDeck(withDiagram)), deck => LoadBenchmarks.Load(deck.Item1, shapes), budgets);
    }

    private static IBenchmark Layout(string id, SmartArtLayout layout, int nodes, bool trace, params string[] budgets)
    {
        return Micro.Of(id, "smartart", () => new Deck(layout, nodes), deck => _ = LayoutBenchmarks.Layout(deck.Frame, trace: trace), budgets);
    }

    private static IBenchmark Render(string id, bool asShapes, params string[] budgets)
    {
        return Micro.Of(id, "render", () => Presentation.Load(DiagramRenderBenchmarks.CreateDeck(asShapes)), DiagramRenderBenchmarks.Render, budgets);
    }

    private sealed class Deck : IDisposable
    {
        private readonly Presentation _presentation;

        public Deck(SmartArtLayout layout, int nodes)
        {
            (_presentation, Frame) = SmartArtBenchmarkDeck.Create(layout, nodes);
        }

        public SmartArtFrame Frame { get; }

        public void Dispose()
        {
            _presentation.Dispose();
        }
    }

    private sealed class Loaded : IDisposable
    {
        public Presentation? Presentation { get; set; }

        public SmartArtDiagram Diagram => Presentation!.Slides[0].Shapes.Shapes.OfType<SmartArtFrame>().Single().Diagram;

        public void Dispose()
        {
            Presentation?.Dispose();
            Presentation = null;
        }
    }
}
