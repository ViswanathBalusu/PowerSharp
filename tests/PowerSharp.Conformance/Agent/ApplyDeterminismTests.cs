// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Conformance.Determinism;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Conformance.Agent;

/// <summary>
/// Applying recorded batches gives byte-identical saves, twice in one process and in a child process (T38.11.07; FR-AIX-036). The comparison across RIDs is the job of the cross-RID
/// comparison of the determinism harness (T36.16.03).
/// </summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("FR-AIX-036")]
public sealed class ApplyDeterminismTests
{
    // Recorded against the minimal deck: slide 256 with a title (shape 2) and a body (shape 3).
    private static readonly string[] s_recorded =
    [
        """{ "ops": [ { "op": "setRotation", "target": "slide:256/shape:2", "degrees": 30 }, { "op": "setFlip", "target": "slide:256/shape:3", "horizontal": true } ] }""",
        """{ "ops": [ { "op": "alignShapes", "targets": [ "slide:256/shape:2", "slide:256/shape:3" ], "alignment": "left", "relativeTo": "slide", "bounds": "rotatedFrame" } ] }""",
        """{ "ops": [ { "op": "setZOrder", "targets": [ "slide:256/shape:3" ], "action": "sendToBack" } ] }""",
    ];

    [TestMethod]
    [Timeout(900_000, CooperativeCancellation = true)]
    public void RecordedBatches_OnTheMinimalDeck_SaveTheSameBytes()
    {
        Assert.IsNull(DeterminismHarness.Run(new DeterminismSubject("apply-recorded", ApplyRecorded), [("minimal", MinimalPptx.Transitional())]));
    }

    [TestMethod]
    [Timeout(900_000, CooperativeCancellation = true)]
    public void BatchesOnTheCorpusDecks_SaveTheSameBytes()
    {
        (string, byte[])[] inputs =
        [
            .. CorpusApi.Query("format:pptx and not malformed and not hostile")
                .Where(static f => f.IsCached && f.Id.StartsWith("team-authored/", StringComparison.Ordinal))
                .Where(static f => !f.ManualTags.Contains("conformance-form:strict")) // an edited Strict file cannot be saved yet (T21.07.01)
                .Select(static f => (f.Id, f.ReadAllBytes())),
        ];
        if (inputs.Length == 0)
        {
            Assert.Inconclusive("The corpus cache holds no team-authored deck (corpus fetch has not run).");
        }

        Assert.IsNull(DeterminismHarness.Run(new DeterminismSubject("apply-corpus", ApplyToShapesOfTheDeck), inputs));
    }

    internal static byte[] ApplyRecorded(byte[] input)
    {
        using Presentation presentation = Load(input);
        var engine = new OperationEngine(OperationRegistry.Core);
        foreach (string batch in s_recorded)
        {
            ApplyResult result = engine.ApplyJson(presentation, batch);
            if (!result.Succeeded)
            {
                throw new InvalidOperationException("The batch was refused: " + batch + " " + string.Join("; ", result.Errors.Select(static e => e.ToString())));
            }
        }

        return Save(presentation);
    }

    // The batch of a corpus deck turns, flips and aligns the first two shapes of each slide that has two. A refusal is part of the output, which must be the same too.
    internal static byte[] ApplyToShapesOfTheDeck(byte[] input)
    {
        using Presentation presentation = Load(input);
        var engine = new OperationEngine(OperationRegistry.Core);
        var outcomes = new StringBuilder();
        foreach (Slide slide in presentation.Slides.ToArray())
        {
            Shape[] shapes = [.. slide.Shapes.Shapes.Where(static s => s is AutoShape).Take(2)];
            if (shapes.Length < 2)
            {
                continue;
            }

            string Ref(Shape shape)
            {
                return string.Create(CultureInfo.InvariantCulture, $"slide:{slide.Id}/shape:{shape.Id}");
            }

            string batch = $$"""
                { "ops": [ { "op": "setRotation", "target": "{{Ref(shapes[0])}}", "degrees": 15 },
                  { "op": "setFlip", "target": "{{Ref(shapes[1])}}", "toggle": true, "horizontal": true },
                  { "op": "alignShapes", "targets": [ "{{Ref(shapes[0])}}", "{{Ref(shapes[1])}}" ], "alignment": "top", "relativeTo": "slide", "bounds": "rotatedFrame" } ] }
                """;
            outcomes.Append(engine.ApplyJson(presentation, batch).Status).Append(';');
        }

        return [.. Save(presentation), .. Encoding.UTF8.GetBytes(outcomes.ToString())];
    }

    private static Presentation Load(byte[] input)
    {
        return Presentation.Load(new MemoryStream(input, writable: false), new LoadOptions { Format = DocumentFormat.Pptx });
    }

    private static byte[] Save(Presentation presentation)
    {
        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Pptx);
        return output.ToArray();
    }
}
