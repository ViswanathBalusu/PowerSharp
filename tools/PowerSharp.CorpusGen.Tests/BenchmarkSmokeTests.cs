// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics.Metrics;
using PowerSharp.Bench;
using PowerSharp.Benchmarks.Harness;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.CorpusGen.Tests;

[TestClass]
[DoNotParallelize]
public sealed class BenchmarkSmokeTests
{
    private static readonly string[] s_small = ["none", "XS", "S", "M"];

    private static readonly IReadOnlyList<IBenchmark> s_benchmarks = HarnessCatalog.Create();

    public static IEnumerable<object[]> Small => s_benchmarks.Where(benchmark => s_small.Contains(benchmark.Descriptor.SizeClass)).Select(benchmark => new object[] { benchmark.Descriptor.Id });

    [TestMethod]
    [DynamicData(nameof(Small))]
    public void Benchmark_OneIteration_Runs(string id)
    {
        IBenchmark benchmark = s_benchmarks.Single(candidate => candidate.Descriptor.Id == id);
        benchmark.Setup(1);
        try
        {
            benchmark.IterationSetup(0);
            benchmark.Run(0);
            benchmark.IterationTeardown(0);
            Assert.AreNotEqual("not-built", benchmark.Descriptor.InputSha256);

            // JSON has no infinity and no NaN, so a result with one could not be written.
            Assert.IsTrue((benchmark.Measure() ?? new Dictionary<string, double>()).Values.All(double.IsFinite));
        }
        finally
        {
            benchmark.Teardown();
        }
    }

    [TestMethod]
    public void Catalog_Ids_AreUnique()
    {
        _ = new BenchmarkCatalog(s_benchmarks);
    }

    [TestMethod]
    public void Load_MDeck_ReadsNoMediaPayloadBytes()
    {
        byte[] deck = CorpusGenerator.Generate(SizeClass.M);
        long read = 0;
        using var listener = new MeterListener
        {
            InstrumentPublished = static (instrument, published) =>
            {
                if (instrument.Meter.Name == PowerSharpTelemetry.SourceName && instrument.Name == BlobStoreMetrics.BytesReadInstrumentName)
                {
                    published.EnableMeasurementEvents(instrument);
                }
            },
        };
        listener.SetMeasurementEventCallback<long>((_, bytes, _, _) => Interlocked.Add(ref read, bytes));
        listener.Start();

        using (var presentation = Presentation.Load(deck))
        {
            Assert.HasCount(SizeClasses.For(SizeClass.M).Slides, presentation.Slides);
        }


        Assert.AreEqual(0, Interlocked.Read(ref read));
    }
    [TestMethod]
    public void Catalog_GeneratedInputs_AreRegistered()
    {
        DirectoryInfo? root = new(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "PowerSharp.slnx")))
        {
            root = root.Parent;
        }

        var catalog = InputCatalog.Load(Path.Combine(root!.FullName, "corpus", "perf", "manifest.json"));

        CollectionAssert.AreEqual(
            Array.Empty<string>(),
            s_benchmarks.Select(benchmark => benchmark.Descriptor.InputId).Where(id => id.StartsWith("corpusgen/", StringComparison.Ordinal) && catalog.Find(id) is null).Distinct().ToArray());
    }

}
