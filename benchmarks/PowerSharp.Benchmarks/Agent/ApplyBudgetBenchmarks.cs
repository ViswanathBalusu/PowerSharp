// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Bench;
using PowerSharp.Benchmarks.Harness;
using PowerSharp.CorpusGen;
using PowerSharp.Shapes;

namespace PowerSharp.Benchmarks.Agent;

/// <summary>
/// T38.14.02: batches as an agent sends them, as JSON text with the default options, on 50 slides. A batch of 50 operations of several kinds, none of them with an image, is validated and applied in
/// under 20 ms (NFR-AIX-002), and an empty batch in at most 0.2 ms, which is what the engine itself takes (NFR-AIX-004). <see cref="OperationBenchmarks"/> has the batches of one kind without JSON.
/// </summary>
internal static class ApplyBudgetBenchmarks
{
    private const int Operations = 50;

    public static IEnumerable<IBenchmark> Create()
    {
        var deck = Input.Deck(SizeClass.M);
        yield return Apply(deck, "agent.apply.budget.mixed50.M", "NFR-AIX-002", Operations);
        yield return Apply(deck, "agent.apply.budget.empty.M", "NFR-AIX-004", 0);
    }

    private static Case<State> Apply(Input deck, string id, string budget, int operations)
    {
        return new Case<State>(() => deck.Describe(id, "agent", budget), () => new State(deck.Bytes, operations), static state => state.Apply());
    }

    private sealed class State : IDisposable
    {
        private readonly Presentation _presentation;
        private readonly OperationEngine _engine = new(OperationRegistry.Core);
        private readonly byte[] _request;
        private readonly int _operations;

        public State(byte[] deck, int operations)
        {
            _presentation = Presentation.Load(deck);
            _operations = operations;
            _request = Encoding.UTF8.GetBytes(new JsonObject { ["ops"] = new JsonArray([.. Enumerable.Range(0, operations).Select(Operation)]) }.ToJsonString());
        }

        // Every operation gives the same deck when it is applied again, so the deck does not grow from one iteration to the next.
        public void Apply()
        {
            ApplyResult result = _engine.ApplyJson(_presentation, _request);
            if (result.Status != ApplyStatus.Applied || result.Operations.Count != _operations)
            {
                throw new InvalidOperationException("The batch of the benchmark failed: " + (result.Errors.Count == 0 ? result.Status.ToString() : result.Errors[0].Message));
            }
        }

        public void Dispose()
        {
            _presentation.Dispose();
        }

        private JsonNode Operation(int index)
        {
            Slide slide = _presentation.Slides[index % _presentation.Slides.Count];
            AutoShape shape = slide.Shapes.Shapes.OfType<AutoShape>().First();
            string number = index.ToString(CultureInfo.InvariantCulture);
            string slideRef = "slide:" + slide.Id.ToString(CultureInfo.InvariantCulture);
            string shapeRef = slideRef + "/shape:" + shape.Id.ToString(CultureInfo.InvariantCulture);
            return (index % 5) switch
            {
                0 => new JsonObject { ["op"] = "setText", ["target"] = shapeRef, ["text"] = "Edited " + number },
                1 => new JsonObject { ["op"] = "formatText", ["target"] = shapeRef + "/text", ["format"] = new JsonObject { ["bold"] = true, ["color"] = "accent1" } },
                2 => new JsonObject { ["op"] = "setBounds", ["target"] = shapeRef, ["x"] = "1in", ["y"] = "1in", ["width"] = "8in", ["height"] = "1in" },
                3 => new JsonObject { ["op"] = "setNotes", ["slide"] = slideRef, ["text"] = "Notes " + number },
                _ => new JsonObject { ["op"] = "setAltText", ["target"] = shapeRef, ["altText"] = "Text " + number },
            };
        }
    }
}
