// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Text;
using PowerSharp.Bench;
using PowerSharp.Benchmarks.Harness;
using PowerSharp.CorpusGen;
using PowerSharp.Rendering.Lint;
using PowerSharp.Shapes;

namespace PowerSharp.Benchmarks.Agent;

/// <summary>T35.06.02: one operation, a 50-operation batch, a dry run, undo and lint on 50 slides (NFR-NFR-083, 084, 090).</summary>
internal static class OperationBenchmarks
{
    public static IEnumerable<IBenchmark> Create()
    {
        var deck = Input.Deck(SizeClass.M);
        yield return Apply(deck, "agent.apply.single.M", 1, new ApplyOptions(), "NFR-NFR-083");
        yield return Apply(deck, "agent.apply.batch50.M", 50, new ApplyOptions(), "NFR-NFR-083");
        yield return Apply(deck, "agent.apply.dryrun50.M", 50, new ApplyOptions { DryRun = true }, "NFR-NFR-083");

        yield return new Case<Tuple<Presentation, OperationEngine, IReadOnlyList<DeckOperation>>>(
            () => deck.Describe("agent.undo.batch50.M", "agent", "NFR-NFR-090"),
            () => Prepare(deck.Bytes, 50, history: true),
            static state => _ = state.Item1.History!.Undo(),
            // Redo brings the batch back in about the time of the undo. Applying it again would take many times as long, and the runner repeats
            // the operation until enough time of the undo alone has passed.
            before: static state => Restore(state.Item1, state.Item2, state.Item3));

        yield return Lint(deck, "agent.lint.structural.M", static () => new DeckLinter());
        yield return Lint(deck, "agent.lint.layout.M", static () =>
            new DeckLinter(new LintRuleRegistryBuilder().AddCore().Add(new RenderingLintModule(new LayoutMeasurement())).Build()));
    }

    private static Case<Tuple<Presentation, OperationEngine, IReadOnlyList<DeckOperation>>> Apply(Input deck, string id, int count, ApplyOptions options, string budget)
    {
        return new Case<Tuple<Presentation, OperationEngine, IReadOnlyList<DeckOperation>>>(
            () => deck.Describe(id, "agent", budget),
            () => Prepare(deck.Bytes, count, history: false),
            state => Check(state.Item2.Apply(state.Item1, state.Item3, options)));
    }

    private static Case<Tuple<Presentation, DeckLinter>> Lint(Input deck, string id, Func<DeckLinter> linter)
    {
        return new Case<Tuple<Presentation, DeckLinter>>(
            () => deck.Describe(id, "agent", "NFR-NFR-084"),
            () => Tuple.Create(Presentation.Load(deck.Bytes), linter()),
            static state => _ = state.Item2.Lint(state.Item1),
            before: static state => Input.ChangeSharedContent(state.Item1));
    }

    // setText operations on the first text boxes of the deck, one per slide in turn.
    private static Tuple<Presentation, OperationEngine, IReadOnlyList<DeckOperation>> Prepare(byte[] deck, int count, bool history)
    {
        var presentation = Presentation.Load(deck, new LoadOptions { EnableHistory = history });
        DeckOperation[] operations =
        [
            .. Enumerable.Range(0, count).Select(i =>
            {
                Slide slide = presentation.Slides[i % presentation.Slides.Count];
                AutoShape shape = slide.Shapes.Shapes.OfType<AutoShape>().First();
                return new SetTextOperation
                {
                    Target = string.Create(CultureInfo.InvariantCulture, $"slide:{slide.Id}/shape:{shape.Id}"),
                    Text = "edited " + i.ToString(CultureInfo.InvariantCulture),
                };
            }),
        ];
        return Tuple.Create(presentation, new OperationEngine(OperationRegistry.Core), (IReadOnlyList<DeckOperation>)operations);
    }

    private static void Restore(Presentation presentation, OperationEngine engine, IReadOnlyList<DeckOperation> operations)
    {
        if (presentation.History!.CanRedo)
        {
            _ = presentation.History.Redo();
        }
        else
        {
            Check(engine.Apply(presentation, operations));
        }
    }

    private static void Check(ApplyResult result)
    {
        if (result.Errors.Count > 0)
        {
            throw new InvalidOperationException("The operations of the benchmark failed: " + result.Errors[0].Message);
        }
    }
}
