// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Bench;
using PowerSharp.Benchmarks.Harness;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Benchmarks.Values;

/// <summary>
/// T04.14.02: sine, cosine and power of <see cref="DeterministicMath"/> and of <see cref="Math"/> over the same 1,000 arguments
/// (NFR-CORE-004: at most twice the time). Each pair of IDs <c>core.math.*.deterministic</c> and <c>.system</c> is read together.
/// </summary>
internal static class DeterministicMathBenchmarks
{
    private static double s_sink;

    public static IEnumerable<IBenchmark> Create()
    {
        yield return Unary("sin.deterministic", DeterministicMath.Sin);
        yield return Unary("sin.system", Math.Sin);
        yield return Unary("cos.deterministic", DeterministicMath.Cos);
        yield return Unary("cos.system", Math.Cos);
        yield return Unary("pow.deterministic", static x => DeterministicMath.Pow(x, 2.2));
        yield return Unary("pow.system", static x => Math.Pow(x, 2.2));
    }

    private static IBenchmark Unary(string name, Func<double, double> function)
    {
        double[] arguments = [.. Enumerable.Range(0, Micro.Batch).Select(static i => (i * 0.0123) + 0.001)];
        return Micro.Of("core.math." + name + ".x1000", "core", () =>
        {
            double sum = 0;
            foreach (double x in arguments)
            {
                sum += function(x);
            }

            s_sink = sum;
        }, "NFR-CORE-004");
    }
}
