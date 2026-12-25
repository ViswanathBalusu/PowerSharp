// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Numerics;
using System.Text;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paints.Evaluation;
using PowerSharp.Graphics.Testing;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Raster.Compositing;
using PowerSharp.Rendering.Raster.Paints;

namespace PowerSharp.Rendering.Tests.NativeFixtures;

/// <content>Sweep gradients (T26.19.01); <c>sweep.rs</c> in <c>native/crates/ps-paint/tests</c> reads the inputs from the file.</content>
internal static partial class KernelFixtureWriter
{
    private const int SweepRuns = 100;
    private const int SweepSamples = 24;

    /// <summary><c>sweep.txt</c>.</summary>
    public static string Sweeps()
    {
        var text = new StringBuilder(64 * 1024);
        var sequence = new Sequence(67);
        int index = 0;
        foreach (ConformanceSceneInfo info in ConformanceScenes.All.Where(static scene => scene.Name.StartsWith("paint-sweep-", StringComparison.Ordinal)))
        {
            var toPixels = Matrix3x2.CreateScale(GradientSide / info.PageWidth, GradientSide / info.PageHeight);
            foreach (SweepGradientPaint paint in ConformanceScenes.Load(info.Name).List.Resources.Paints.AsSpan().ToArray().OfType<SweepGradientPaint>())
            {
                Append(paint, toPixels);
            }
        }

        // The center is that of a pixel, so whole rows and columns are at 0, 90, 180 and 270 degrees.
        var center = new PointF(50.5f, 49.5f);
        foreach (ExtendMode extend in Enum.GetValues<ExtendMode>())
        {
            foreach ((float start, float end) in new[] { (0f, 360f), (45f, 135f), (270f, 90f), (-30f, 30f), (90f, 90f), (0f, 0f), (300f, 1000f) })
            {
                Append(new SweepGradientPaint(center, Degrees(start), Degrees(end), RandomStops(sequence), extend, (GradientSpace)sequence.Below(2), (AlphaInterpolation)sequence.Below(2)), Matrix3x2.Identity);
                Matrix3x2 own = Matrix3x2.CreateScale(1.7f, -0.6f) * Matrix3x2.CreateRotation(0.5f) * Matrix3x2.CreateTranslation(20f, 60f);
                Append(new SweepGradientPaint(new PointF(3f, -4f), Degrees(start), Degrees(end), RandomStops(sequence), extend, transform: own), new Matrix3x2(1.2f, 0.1f, -0.3f, 0.8f, 2f, 1f));
            }
        }

        // Two stops at the offset 0: below the angle it is the first of them, which the table does not have.
        var twice = GradientStops.Create([new GradientStop(0f, new ColorF(1f, 0.5f, 0f, 0.5f)), new GradientStop(0f, new ColorF(0f, 0f, 1f, 1f)), new GradientStop(1f, new ColorF(0f, 1f, 0f, 1f))]);
        Append(new SweepGradientPaint(center, 2f, 2f, twice, ExtendMode.Pad, GradientSpace.LinearSrgb), Matrix3x2.Identity);
        return text.ToString();

        static float Degrees(float value)
        {
            return value * MathF.PI / 180f;
        }

        void Append(SweepGradientPaint paint, Matrix3x2 current)
        {
            var ruled = new SweepGradientPaint(paint.Center, paint.StartAngle, paint.EndAngle, s_ruler, paint.Extend, transform: paint.Transform);
            ulong seed = (ulong)index + 6700;
            string modes = $"{paint.Extend} {paint.Space} {paint.AlphaInterpolation}";
            string angles = Hex([paint.Center.X, paint.Center.Y, paint.StartAngle, paint.EndAngle]);
            text.Append(CultureInfo.InvariantCulture, $"sweep.{index++} {modes} {Describe(paint.Stops)} {Hex(paint.Transform)} {Hex(current)} {angles} {seed} => {Shaded(ruled)} {Shaded(paint)} {Distant(ruled, current, seed)} {References(paint, current)}\n");

            string Shaded(Paint of)
            {
                return ShaderFactory.TryCreate(of, current, out SpanSource source) ? Shade(source, GradientSide) : "none";
            }
        }
    }

    // Runs of 100 pixels that begin anywhere within 4,096 pixels.
    private static string Distant(Paint paint, Matrix3x2 current, ulong seed)
    {
        if (!ShaderFactory.TryCreate(paint, current, out SpanSource source) || source.Shader is not { } shader)
        {
            return "none";
        }

        var sequence = new Sequence(seed);
        ulong sum = FnvOffset;
        byte[] run = new byte[SweepRuns * 4];
        for (int i = 0; i < SweepRuns; i++)
        {
            int x = (int)sequence.Below(8192) - 4096;
            int y = (int)sequence.Below(8192) - 4096;
            shader.Shade(x, y, run);
            sum = SumPixels(sum, run);
        }

        return sum.ToString("x16", CultureInfo.InvariantCulture);
    }

    // Pixels with their colors by the reference evaluator, "column,row,color" separated by semicolons. Where a color changes within a hundredth of a pixel, a rounding of the
    // position may take the other one, so those are left out. So are those where the color changes by more than a step within half an entry of the color table, which no table of
    // that size can show; the scenes, which are compared at every pixel, have no such ramps (ColrConformanceTests).
    private static string References(SweepGradientPaint paint, Matrix3x2 current)
    {
        if (!Matrix3x2.Invert(current, out Matrix3x2 inverse))
        {
            throw new InvalidOperationException("The transforms of the fixture can be inverted.");
        }

        float half = (paint.EndAngle - paint.StartAngle) / (2 * GradientLut.Size);
        SweepGradientPaint[] turned = [Turned(-half), Turned(half)];
        var samples = new List<string>();
        for (int i = 0; samples.Count < SweepSamples && i < 1000; i++)
        {
            (int x, int y) = ((i * 37) % GradientSide, (i * 61) % GradientSide);
            byte[] expected = Reference(paint, x + 0.5f, y + 0.5f);
            bool isEdge = turned.Any(other => Differs(Reference(other, x + 0.5f, y + 0.5f), expected));
            foreach ((float dx, float dy) in new[] { (-0.01f, -0.01f), (0.01f, -0.01f), (-0.01f, 0.01f), (0.01f, 0.01f) })
            {
                isEdge |= Differs(Reference(paint, x + 0.5f + dx, y + 0.5f + dy), expected);
            }

            if (!isEdge)
            {
                samples.Add(string.Create(CultureInfo.InvariantCulture, $"{x},{y},{Convert.ToHexStringLower(expected)}"));
            }
        }

        return string.Join(';', samples);

        SweepGradientPaint Turned(float angle)
        {
            return new SweepGradientPaint(paint.Center, paint.StartAngle + angle, paint.EndAngle + angle, paint.Stops, paint.Extend, paint.Space, paint.AlphaInterpolation, paint.Transform);
        }

        static bool Differs(byte[] a, byte[] b)
        {
            return a.Zip(b, static (one, other) => System.Math.Abs(one - other)).Max() > 1;
        }

        byte[] Reference(SweepGradientPaint of, float x, float y)
        {
            var point = Vector2.Transform(new Vector2(x, y), inverse);
            ColorF color = PaintEvaluator.Evaluate(of, new PointF(point.X, point.Y));
            double alpha = color.A;
            return [Round(color.R * alpha), Round(color.G * alpha), Round(color.B * alpha), Round(alpha)];
        }

        static byte Round(double value)
        {
            return (byte)System.Math.Floor((System.Math.Clamp(value, 0.0, 1.0) * 255.0) + 0.5);
        }
    }
}
