// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Bench;
using PowerSharp.Benchmarks.Harness;

// The benchmarks that are on the harness; the other classes of this project move over with the area tasks of epic E35.
return BenchmarkCli.Run(args, new BenchmarkCatalog([new PptxLoadBenchmark(), new PptxSaveUnchangedBenchmark()]), Console.Out, Console.Error);
