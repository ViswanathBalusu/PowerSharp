// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Bench;
using PowerSharp.Benchmarks.Harness;
using PowerSharp.CorpusGen;
using PowerSharp.Export.Pdf;
using PowerSharp.Rendering.Export;

namespace PowerSharp.Benchmarks.Progress;

/// <summary>T05.14.02: the PDF export of the S deck without and with a progress handler that does nothing (NFR-DIA-004: under 1 % more).</summary>
internal static class ProgressBenchmarks
{
    public static IEnumerable<IBenchmark> Create()
    {
        var deck = Input.Deck(SizeClass.S);
        yield return Export(deck, "diag.progress.none.S", null);
        yield return Export(deck, "diag.progress.noop.S", new NoOp());
    }

    private static Case<Tuple<Presentation, MemoryStream>> Export(Input deck, string id, IProgress<ExportProgress>? progress)
    {
        var options = new PdfExportOptions();
        options = options with { Runtime = options.Runtime with { MaxDegreeOfParallelism = 1, Progress = progress } };
        return new Case<Tuple<Presentation, MemoryStream>>(
            () => deck.Describe(id, "diagnostics", "NFR-DIA-004"),
            () => Tuple.Create(Presentation.Load(deck.Bytes), new MemoryStream()),
            state => _ = state.Item1.SaveAsPdf(state.Item2, options),
            before: static state => state.Item2.SetLength(0));
    }

    private sealed class NoOp : IProgress<ExportProgress>
    {
        public void Report(ExportProgress value)
        {
        }
    }
}
