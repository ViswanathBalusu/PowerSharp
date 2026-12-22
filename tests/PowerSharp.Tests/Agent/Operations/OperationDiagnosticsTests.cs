// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using static PowerSharp.Tests.Agent.Operations.ProbeEngine;

namespace PowerSharp.Tests.Agent.Operations;

/// <summary>
/// Diagnostics and warnings in the result of an operation (T05.07.01, FR-DIA-310). The expected codes and texts are those of
/// <c>eng/diagnostics/registry.json</c>, written by hand.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DIA-310")]
public sealed class OperationDiagnosticsTests
{
    private static readonly OperationEngine s_clamping = Create(
        static (operation, context) =>
        {
            Rename(operation, context);
            context.Presentation.EditDiagnostics!.Report(Clamped, elementRef: operation.Target);
            context.ReportWarning("PSA0907", "/target", "Dropped the glow.", operation.Target, ["none"], "glow");
        },
        static (_, context) => context.ReportWarning("PSA0912", "/n", "The name exists."));

    [TestMethod]
    public void Apply_ClampedValueAndWarnings_LandInTheResultOfTheirOperation()
    {
        using Presentation deck = Deck(2);
        string first = ShapeRef(deck);

        ApplyResult result = s_clamping.Apply(deck, [new ProbeOperation { Target = first, N = 1 }, new ProbeOperation { Target = ShapeRef(deck, 1), N = 2 }]);

        Assert.AreEqual(ApplyStatus.Applied, result.Status);
        Assert.IsEmpty(result.Errors);
        IReadOnlyList<OperationDiagnostic> items = result.Operations[0].Diagnostics;
        Assert.AreEqual("PSA0912,PS0420,PSA0907", string.Join(",", items.Select(static d => d.Code)));
        Assert.AreEqual("/ops/0/n", items[0].JsonPointer);
        Assert.AreEqual(DiagnosticSeverity.Warning, items[0].Severity);
        Assert.StartsWith("Warning: another shape on the slide has the same name.", items[0].Hint!);
        Assert.AreEqual("A writer clamped a model value to its schema range.", items[1].Message);
        Assert.AreEqual(DiagnosticSeverity.Warning, items[1].Severity);
        Assert.AreEqual(first, items[1].Ref);
        Assert.IsNull(items[1].JsonPointer);
        Assert.StartsWith("A model value was outside its schema range", items[1].Hint!);
        Assert.AreEqual("glow", items[2].Found);
        Assert.AreEqual("none", items[2].Expected[0]);
        Assert.AreEqual("PSA0907 at /ops/0/target: Dropped the glow.", items[2].ToString());
        Assert.AreEqual("/ops/1/n", result.Operations[1].Diagnostics[0].JsonPointer);
        Assert.HasCount(3, result.Operations[1].Diagnostics);
        Assert.IsFalse(result.Operations[0].HasMoreDiagnostics);
    }

    [TestMethod]
    public void Apply_DryRun_ReportsTheSameAsTheRealRun()
    {
        using Presentation deck = Deck();
        DeckOperation[] batch = [new ProbeOperation { Target = ShapeRef(deck), N = 1 }];

        ApplyResult dry = s_clamping.Apply(deck, batch, new ApplyOptions(DryRun: true));
        ApplyResult real = s_clamping.Apply(deck, batch);

        Assert.AreEqual(3, real.Operations[0].Diagnostics.Count);
        Assert.AreEqual(Text(real), Text(dry));

        static string Text(ApplyResult result)
        {
            return string.Join("|", result.Operations[0].Diagnostics.Select(static d => d + d.Ref + d.Severity + d.Hint + d.Found));
        }
    }

    [TestMethod]
    public void Apply_ReporterOfThePresentation_GetsTheDiagnosticsOfAppliedRealBatchesOnly()
    {
        using Presentation deck = Deck();
        var sink = new RecordingDiagnosticsSink();
        var reporter = new DiagnosticsReporter(sink);
        deck.EditDiagnostics = reporter;
        DeckOperation[] batch = [new ProbeOperation { Target = ShapeRef(deck), N = 1 }];
        OperationEngine failing = Create(static (_, context) =>
        {
            context.Presentation.EditDiagnostics!.Report(Clamped);
            throw new InvalidOperationException();
        });

        _ = s_clamping.Apply(deck, batch, new ApplyOptions(DryRun: true));
        ApplyResult failed = failing.Apply(deck, batch);
        int before = sink.Diagnostics.Count;
        _ = s_clamping.Apply(deck, batch);

        Assert.AreEqual(0, before);
        Assert.AreEqual("PS0420", Assert.ContainsSingle(sink.Diagnostics).Code.ToString());
        Assert.AreSame(reporter, deck.EditDiagnostics);
        Assert.AreEqual(ApplyStatus.Rejected, failed.Status);
        Assert.AreEqual("PS0420", Assert.ContainsSingle(failed.Operations[0].Diagnostics).Code);
    }

    [TestMethod]
    public void Apply_ManyWarnings_AreCappedAndRepeatsAreDropped()
    {
        using Presentation deck = Deck();
        OperationEngine engine = Create(
            static (_, context) =>
            {
                for (int i = 0; i < 150; i++)
                {
                    context.ReportWarning("PSA0918", "/n", "Warning " + i.ToString(System.Globalization.CultureInfo.InvariantCulture));
                    context.ReportWarning("PSA0918", "/n", "Warning 0");
                }
            },
            static (_, context) => context.ReportWarning("PSA0918", "/n", "Warning 0"));

        ApplyResult result = engine.Apply(deck, [new ProbeOperation()]);

        Assert.HasCount(100, result.Operations[0].Diagnostics);
        Assert.IsTrue(result.Operations[0].HasMoreDiagnostics);
        Assert.AreEqual(ApplyStatus.Applied, result.Status);
    }

    [TestMethod]
    public void Apply_ManyDiagnosticsOfTheModel_EndWithTheSummaryOfTheReporter()
    {
        using Presentation deck = Deck();
        OperationEngine engine = Create(static (_, context) =>
        {
            for (int i = 0; i < 130; i++)
            {
                context.Scope.Diagnostics.Report(Clamped, deduplicationKey: i.ToString(System.Globalization.CultureInfo.InvariantCulture));
            }
        });

        OperationResult operation = engine.Apply(deck, [new ProbeOperation()]).Operations[0];

        Assert.IsTrue(operation.HasMoreDiagnostics);
        Assert.IsLessThanOrEqualTo(102, operation.Diagnostics.Count);
        Assert.StartsWith("PS05", operation.Diagnostics[^1].Code);
    }

    [TestMethod]
    public void Apply_SkippedOperation_HasNoDiagnostics()
    {
        using Presentation deck = Deck();
        OperationEngine engine = Create(static (_, _) => { }, static (_, context) => context.Report("PSA3806", "/n", "Bad."));

        ApplyResult result = engine.Apply(deck, [new ProbeOperation(), new ProbeOperation()]);

        Assert.AreEqual("Failed,Skipped", Statuses(result));
        Assert.IsEmpty(result.Operations[1].Diagnostics);
    }

    [TestMethod]
    public void ReportWarning_BadArguments_AreRejected()
    {
        using Presentation deck = Deck();
        var validation = new ValidationContext(deck, 0);
        var apply = new ApplyContext(deck, 0);

        Assert.Throws<ArgumentException>(() => validation.ReportWarning("PSA9999", "/n", "x"));
        Assert.Throws<ArgumentException>(() => validation.ReportWarning("PS0420", "/n", "x"), "A diagnostic goes through the reporter.");
        Assert.Throws<ArgumentException>(() => validation.ReportWarning("PSA0912", "n", "x"));
        Assert.Throws<ArgumentException>(() => apply.ReportWarning("PSA0912", "/n", string.Empty));
        Assert.Throws<ArgumentNullException>(() => apply.ReportWarning("PSA0912", "/n", null!));
        Assert.IsEmpty(validation.Diagnostics);
        Assert.IsFalse(validation.HasErrors);
    }

    [TestMethod]
    public void ShapeWarning_ReportedByAnApplier_LandsOnItsContext()
    {
        using Presentation deck = Deck();
        var apply = new ApplyContext(deck, 3);
        ShapeProblem error = ShapeOperationErrors.UnknownPreset("zzz", []);

        Assert.AreEqual("problem", Assert.Throws<ArgumentException>(() => ShapeOperationErrors.Report(apply, "/target", error)).ParamName);
        Assert.IsEmpty(apply.Diagnostics);
    }
}
