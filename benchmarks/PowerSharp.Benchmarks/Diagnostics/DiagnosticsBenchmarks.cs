// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Bench;
using PowerSharp.Benchmarks.Harness;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Benchmarks.Diagnostics;

/// <summary>
/// T05.14.01: 1,000 raises of a warning that is off (under 5 ns each, NFR-DIA-001), of one that is on and goes to a sink that ignores it, and
/// deliveries to <see cref="CollectingDiagnosticsSink"/> (under 1 µs each).
/// </summary>
internal static class DiagnosticsBenchmarks
{
    private static readonly DiagnosticDescriptor s_warning = new(
        DiagnosticCode.Parse("PS0402"),
        "UnknownColorToken",
        DiagnosticSeverity.Warning,
        DiagnosticCategory.MinorFormattingLoss,
        CompositeFormatTemplate.Parse("A warning of a benchmark."),
        "ps0402");

    public static IEnumerable<IBenchmark> Create()
    {
        yield return Raise("diag.raise.disabled", static () => new DiagnosticsReporter(new Ignore(), DiagnosticSeverity.Error));
        yield return Raise("diag.raise.enabled", static () => new DiagnosticsReporter(new Ignore(), maxPerCode: int.MaxValue, maxTotal: int.MaxValue));
        yield return Raise("diag.raise.collecting", static () => new DiagnosticsReporter(new CollectingDiagnosticsSink(), maxPerCode: int.MaxValue, maxTotal: int.MaxValue));
    }

    // A reporter for each iteration, because a reporter counts what it was given and a full sink would drop the rest.
    private static Case<Holder> Raise(string id, Func<DiagnosticsReporter> create)
    {
        return new Case<Holder>(
            () => Micro.Describe(id + ".x1000", "diagnostics", "NFR-DIA-001"),
            static () => new Holder(),
            static holder =>
            {
                for (int i = 0; i < Micro.Batch; i++)
                {
                    holder.Reporter!.Report(s_warning);
                }
            },
            before: holder => holder.Reporter = create());
    }

    private sealed class Holder
    {
        public DiagnosticsReporter? Reporter { get; set; }
    }

    private sealed class Ignore : IDiagnosticsSink
    {
        public DiagnosticAction Report(Diagnostic diagnostic)
        {
            return DiagnosticAction.Continue;
        }
    }
}
