// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Import.Pdf.Color.Functions;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Color;

/// <summary>Tests of <see cref="FunctionCache"/> (T31.08.06), which count the evaluations.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-149")]
public sealed class FunctionCacheTests
{
    private static double Evaluate(FunctionCache cache, params double[] inputs)
    {
        Span<double> output = [0];
        cache.Evaluate(inputs, output);
        return output[0];
    }

    [TestMethod]
    public void AnImageWithRepeatedValues_EvaluatesEachValueOnce()
    {
        // 1000 by 100 samples of 8 bits.
        var cache = new FunctionCache(new ExponentialFunction([0, 1], null, [0], [100], 1));
        for (int pixel = 0; pixel < 100_000; pixel++)
        {
            int sample = pixel * 7 % 256;
            Assert.AreEqual(sample / 255.0 * 100, Evaluate(cache, sample / 255.0), 1e-9);
        }

        Assert.AreEqual(256, cache.EvaluationCount);
        Assert.AreEqual(256, cache.Count);
    }

    [TestMethod]
    public void Values_AreKeptUpToTheCapacity()
    {
        var cache = new FunctionCache(new ExponentialFunction([0, 10_000], null, [0], [1], 1));
        for (int round = 0; round < 3; round++)
        {
            for (int i = 0; i < FunctionCache.Capacity; i++)
            {
                Assert.AreEqual(i, Evaluate(cache, i));
            }
        }

        Assert.AreEqual(4096, cache.EvaluationCount);
        Assert.AreEqual(5000, Evaluate(cache, 5000));
        Assert.AreEqual(1, cache.Count, "It starts anew.");
        Assert.AreEqual(17, Evaluate(cache, 17));
        Assert.AreEqual(4098, cache.EvaluationCount);
    }

    [TestMethod]
    public void AllInputs_AreCompared()
    {
        var cache = new FunctionCache(new Sum());
        HashSet<(double, double)> seen = [];
        for (int i = 0; i < 2000; i++)
        {
            (double x, double y) = (i % 40, i % 25);
            _ = seen.Add((x, y));
            Assert.AreEqual(x + (100 * y), Evaluate(cache, x, y));
            Assert.AreEqual(y + (100 * x), Evaluate(cache, y, x));
            _ = seen.Add((y, x));
        }

        Assert.AreEqual(seen.Count, (int)cache.EvaluationCount);
    }

    private sealed class Sum() : PdfFunction([0, 100, 0, 100], null, 1)
    {
        protected override bool TryCompute(ReadOnlySpan<double> inputs, Span<double> outputs)
        {
            outputs[0] = inputs[0] + (100 * inputs[1]);
            return true;
        }
    }
}
