// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Fuzz.Targets;

/// <summary>
/// The PPTX reader (T21.18.01, TR-PPTX-012, S21.18): the input is a presentation package, mutated by <see cref="Mutators.PptxPackageMutator"/>. The target loads it as
/// <see cref="PowerSharp.Presentation.Load(Stream, LoadOptions?)"/> does, through <see cref="PptxPresentationLoader"/>, and scans the text of the package
/// (<see cref="PptxTextScanner"/>, which reads the same parts a second way, and the comments). A deck of several slides is also loaded with several threads
/// (<see cref="ParallelSlideParser"/>), which has to give the same deck.
/// </summary>
/// <remarks>
/// <para>
/// A load that refuses the package or its main part ends the run with a <see cref="PowerSharpException"/>, which the oracle accepts; the failure of any other part is a repair of the
/// load (PS2103, PS2108), and the run goes on. What escapes otherwise is a finding. The digest holds the counts of the parts and of what was read from them, with the repairs of the load, for the
/// determinism check of FR-TST-213.
/// </para>
/// </remarks>
internal sealed class PptxReaderTarget : IFuzzTarget
{
    /// <summary>The label of a run in which every part that was read was read to its end.</summary>
    public const string Ok = "ok";

    /// <summary>The label of a run in which at least one part failed and the load went on.</summary>
    public const string PartError = "part-error";

    private const int ParallelDegree = 3;

    // The repairs of a part that could not be read and of one with the root of another kind (spec 21 section 6.10).
    private const string PartUnreadable = "PS2103";
    private const string UnexpectedRoot = "PS2108";

    /// <inheritdoc />
    public string Name => "pptx-reader";

    /// <inheritdoc />
    public FuzzInputFormat InputFormat => FuzzInputFormat.Pptx;

    /// <inheritdoc />
    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } = [.. PptxSeedPackages.Templates, PptxSeedPackages.TwoSlides, ZipFuzz.MinimalPackage()];

    /// <inheritdoc />
    public IReadOnlyList<string> Dictionary => PptxSeedPackages.Dictionary;

    /// <inheritdoc />
    public bool CheckDeterminism => true;

    /// <inheritdoc />
    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        byte[] bytes = input.ToArray();
        (string read, int parts, int slides, bool failed) = Load(bytes, OptionsOf(scope), scope);
        if (slides > 1)
        {
            // The same file with the slides parsed ahead on other threads (ParallelSlideParser, FR-PPTX-034): it has to give the same deck and the same repairs.
            // Its diagnostics are not reported a second time.
            var options = new LoadOptions { Limits = scope.Limits, TimeProvider = scope.TimeProvider, MaxDegreeOfParallelism = ParallelDegree, Diagnostics = new DiagnosticsOptions { Sink = DiagnosticsSinks.Null, EmitTelemetry = false } };
            if (ParallelSlideParser.CountWorkers(options) > 0 && !string.Equals(Load(bytes, options, scope).Digest, read, StringComparison.Ordinal))
            {
                throw new InvalidOperationException("A load with several threads reads another deck than one with a single thread.");
            }
        }

        var digest = new StringBuilder(read);
        using (var stream = new MemoryStream(bytes, writable: false))
        using (OpcPackage package = PptxReader.OpenPackage(stream, PackageReadOptions.Default, scope))
        {
            PptxTextScan scan = new PptxTextScanner(package, new PptxReadContext(scope, conformance: package.Conformance)).ScanAll(new PptxTextScanOptions(true, true, true, true));
            _ = digest.Append(CultureInfo.InvariantCulture, $"scan|{scan.Slides.Count}|{scan.Items.Count}|{ZipFuzz.HashOf(string.Concat(scan.Items.Select(static item => item.Text)))}\n");
        }

        return new FuzzRunResult(parts, failed ? PartError : Ok, ZipFuzz.HashOf(digest.ToString()));
    }

    private static (string Digest, int Parts, int Slides, bool Failed) Load(byte[] bytes, LoadOptions options, OperationScope scope)
    {
        var digest = new StringBuilder();
        int parts;
        bool failed = false;
        int slides;
        using (var stream = new MemoryStream(bytes, writable: false))
        using (PowerSharp.Presentation presentation = PptxPresentationLoader.Load(stream, DocumentFormat.Pptx, options, cancellationToken: scope.Cancellation))
        {
            PackageContent content = presentation.SourcePackage!.Content;
            slides = presentation.Slides.Count;
            // The parts of the graph, and those that were read: the main part, the masters, the layouts and the slides.
            parts = content.Parts!.Parts.Count + 1 + presentation.Masters.Count + presentation.Masters.Sum(static master => master.Layouts.Count) + presentation.Slides.Count;
            _ = digest.Append(CultureInfo.InvariantCulture, $"parts|{parts}|{content.Parts.Graph.UnreachableParts.Count}|{content.Dropped.Count}\n");
            foreach (DispatchedPart part in content.Parts.Parts)
            {
                _ = digest.Append(part.Kind).Append(':').Append(part.Basis).Append('\n');
            }

            foreach (SlideMaster master in presentation.Masters)
            {
                AppendPage(digest, "sldMaster", master);
                foreach (SlideLayout layout in master.Layouts)
                {
                    AppendPage(digest, "sldLayout", layout);
                }
            }

            foreach (Slide slide in presentation.Slides)
            {
                AppendPage(digest, "sld", slide);
            }

            foreach (LoadRepair repair in presentation.LoadReport.Repairs)
            {
                failed |= repair.Code.Value is PartUnreadable or UnexpectedRoot;
                _ = digest.Append(CultureInfo.InvariantCulture, $"repair|{repair.Code}|{repair.PartName}|{repair.Occurrences}\n");
            }
        }

        return (digest.ToString(), parts, slides, failed);
    }

    // The load runs in an operation of its own; its limits are those of the run, and the run sees its diagnostics, which the engine tells behaviours apart by.
    internal static LoadOptions OptionsOf(OperationScope scope)
    {
        IDiagnosticsSink sink = DiagnosticsSinks.Callback(diagnostic =>
        {
            scope.Diagnostics.Report(diagnostic);
            return DiagnosticAction.Continue;
        });
        return new LoadOptions { Limits = scope.Limits, TimeProvider = scope.TimeProvider, Diagnostics = new DiagnosticsOptions { Sink = sink, EmitTelemetry = false } };
    }

    private static void AppendPage(StringBuilder digest, string root, SlideBase page)
    {
        _ = digest.Append(CultureInfo.InvariantCulture, $"{root}|{page.Shapes.Descendants().Count()}|{page.Preserved.Count}\n");
    }
}
