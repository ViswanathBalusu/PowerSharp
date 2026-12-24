// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Bench;

// The harness alone has no benchmarks: compare, startup and marker work here; run and list are started through
// benchmarks/PowerSharp.Benchmarks, which passes its catalog.
return BenchmarkCli.Run(args, new BenchmarkCatalog([]), Console.Out, Console.Error);
