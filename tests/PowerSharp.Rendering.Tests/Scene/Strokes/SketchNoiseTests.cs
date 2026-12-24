// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Graphics.Paths;
using PowerSharp.Rendering.Scene;
using PowerSharp.Testing;
using GraphicsPath = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Tests.Scene.Strokes;

/// <summary>The noise and the samples of sketched lines (T24.23.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SCN-107")]
public sealed class SketchNoiseTests
{
    /// <summary>The values were computed with integers of any size by another program from the definition of xorshift32, after the 8 numbers that are left out.</summary>
    [TestMethod]
    public void Generator_GivesTheSameNumbersEverywhere()
    {
        uint[] expected =
        [
            3120216979, 1067267639, 2989017562, 3379058227, 3060050788, 1108305632, 1958019241, 1084823001,
            542285520, 43795860, 3489566947, 2713533522, 3235419753, 2427335427, 2399237348, 2452169066,
        ];
        var noise = new SketchNoise(42);

        Assert.AreSequenceEqual(expected, Enumerable.Range(0, 16).Select(_ => noise.Next()));
    }

    [TestMethod]
    public void Noise_IsSmoothAndMeetsItsValues()
    {
        float[] values = [0, 1, -0.5f, 0];

        Assert.AreEqual(1, SketchNoise.At(values, 1 / 3f, isClosed: false), 1e-5);
        Assert.AreEqual(-0.5, SketchNoise.At(values, 2 / 3f, isClosed: false), 1e-5);
        Assert.AreEqual(0.25, SketchNoise.At(values, 0.5f, isClosed: false), 1e-5);
        float before = 0;
        for (int i = 1; i <= 1000; i++)
        {
            float value = SketchNoise.At(values, i / 1000f, isClosed: false);
            Assert.IsLessThan(0.01, Math.Abs(value - before), $"{i}");
            before = value;
        }
    }

    [TestMethod]
    public void OpenNoise_IsZeroAtItsEnds()
    {
        float[] values = new SketchNoise(42).Next(6, isClosed: false);

        Assert.AreEqual((0f, 0f), (values[0], values[^1]));
        Assert.IsTrue(values[1..^1].All(static value => value is > -1 and < 1 and not 0));
    }

    [TestMethod]
    public void Line_IsSampledEveryFourPoints()
    {
        (List<Vector2> samples, _) = Sample(new PathBuilder().MoveTo(new(10, 20)).LineTo(new(110, 20)).ToPath(), isClosed: false);

        Assert.HasCount(26, samples);
        for (int i = 0; i < samples.Count; i++)
        {
            Assert.AreEqual(0, Vector2.Distance(new(10 + (4 * i), 20), samples[i]), 1e-3, $"{i}");
            Assert.AreEqual(new Vector2(0, 1), OutlineResampler.GetNormal(samples, i, isClosed: false), $"{i}");
        }
    }

    /// <summary>The normal is on the right of the line, which is outside of a figure that runs counterclockwise on the page and inside of the reversed one.</summary>
    [TestMethod]
    [DataRow(false, 1)]
    [DataRow(true, -1)]
    public void Circle_HasNormalsAlongItsRadii(bool isClockwise, int sign)
    {
        const int Count = 360;
        const float Radius = 50;
        var center = new Vector2(100, 80);
        var builder = new PathBuilder();
        for (int i = 0; i < Count; i++)
        {
            double angle = 2 * Math.PI * i / Count * (isClockwise ? 1 : -1);
            Vector2 point = center + (Radius * new Vector2((float)Math.Cos(angle), (float)Math.Sin(angle)));
            _ = i == 0 ? builder.MoveTo(point) : builder.LineTo(point);
        }

        (List<Vector2> samples, float length) = Sample(builder.Close().ToPath(), isClosed: true);

        Assert.AreEqual(2 * Math.PI * Radius, length, 0.1);
        Assert.HasCount(79, samples);
        for (int i = 0; i < samples.Count; i++)
        {
            var outward = Vector2.Normalize(samples[i] - center);
            Assert.IsGreaterThan(0.999f, sign * Vector2.Dot(outward, OutlineResampler.GetNormal(samples, i, isClosed: true)), $"{i}");
        }
    }

    private static (List<Vector2> Samples, float Length) Sample(GraphicsPath path, bool isClosed)
    {
        (ReadOnlyMemory<Vector2> points, ReadOnlyMemory<FlatSubpath> subpaths) = OutlineResampler.Flatten(path);
        FlatSubpath subpath = subpaths.Span[0];
        Assert.AreEqual(isClosed, subpath.IsClosed);
        (List<Vector2> samples, _, float length) = OutlineResampler.Sample(OutlineResampler.Distinct(points.Span.Slice(subpath.Start, subpath.Count), isClosed), isClosed);
        return (samples, length);
    }
}
