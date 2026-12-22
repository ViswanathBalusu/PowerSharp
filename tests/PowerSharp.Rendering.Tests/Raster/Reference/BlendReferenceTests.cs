// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using Color = PowerSharp.Rendering.Tests.Raster.Reference.W3cCompositingReference.Color;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Tests.Raster.Reference;

/// <summary>All 16 blend modes and both soft-mask kinds against <see cref="W3cCompositingReference"/> (TR-RAS-004, T25.14.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-RAS-004")]
[Requirement("RR-RAS-009")]
[Requirement("RR-RAS-003")]
public sealed class BlendReferenceTests
{
    private const int Size = 64;

    private static readonly Path s_page = Square(0f, 0f, Size, Size);
    private static readonly Path s_first = Square(0f, 0f, 48f, Size);
    private static readonly Path s_second = Square(24f, 0f, Size, Size);
    private static readonly double[] s_alphas = [0.25, 0.5, 1.0];

    public static IEnumerable<object[]> Modes()
    {
        foreach (BlendMode mode in Enum.GetValues<BlendMode>())
        {
            yield return [mode];
        }
    }

    private static Path Square(float left, float top, float right, float bottom)
    {
        return new PathBuilder()
            .MoveTo(new Vector2(left, top))
            .LineTo(new Vector2(right, top))
            .LineTo(new Vector2(right, bottom))
            .LineTo(new Vector2(left, bottom))
            .Close()
            .ToPath();
    }

    private static void Fill(DisplayListBuilder builder, Path path, Paint paint)
    {
        builder.FillPath(builder.AddPath(path), builder.AddPaint(paint));
    }

    private static LinearGradientPaint Gradient(float alpha)
    {
        var stops = GradientStops.Create(
        [
            new GradientStop(0f, new ColorF(0f, 0.1f, 1f, alpha)),
            new GradientStop(0.5f, new ColorF(0.9f, 0.8f, 0.1f, 1f)),
            new GradientStop(1f, new ColorF(1f, 0.3f, 0.6f, alpha)),
        ]);
        return new LinearGradientPaint(new PointF(0f, 0f), new PointF(Size, 20f), stops);
    }

    // A solid paint whose premultiplied bytes are exactly the given colour scaled by the alpha.
    private static (Paint Paint, Color Color) Solid(int red, int green, int blue, double alpha)
    {
        int a = (int)Math.Round(alpha * 255);
        byte[] p = [(byte)(red * a / 255), (byte)(green * a / 255), (byte)(blue * a / 255), (byte)a];
        var color = new ColorF(p[0] / (float)a, p[1] / (float)a, p[2] / (float)a, a / 255f);
        return (new SolidPaint(color), Color.FromBytes(p));
    }

    private static Color Stored(Color c)
    {
        static double Round(double value)
        {
            return Math.Floor((value * 255) + 0.5) / 255;
        }

        return new Color(Round(c.R), Round(c.G), Round(c.B), Round(c.A));
    }

    private static byte[] Backdrop(float alpha)
    {
        var builder = new DisplayListBuilder(new SizeF(Size, Size));
        Fill(builder, s_page, Gradient(alpha));
        return RasterScene.Render(builder.Build(), Size, Size);
    }

    private static void AssertMatches(byte[] actual, Func<int, int, Color> expected, string what)
    {
        for (int y = 0; y < Size; y++)
        {
            for (int x = 0; x < Size; x++)
            {
                Color e = expected(x, y);
                int o = ((y * Size) + x) * 4;
                double[] channels = [e.R, e.G, e.B, e.A];
                for (int c = 0; c < 4; c++)
                {
                    double wanted = Math.Floor((channels[c] * 255) + 0.5);
                    if (Math.Abs(wanted - actual[o + c]) > 1)
                    {
                        Assert.Fail($"{what}: pixel ({x}, {y}) channel {c}: reference {wanted}, backend {actual[o + c]}.");
                    }
                }
            }
        }
    }

    [TestMethod]
    [DynamicData(nameof(Modes))]
    public void EveryMode_OverAGradient_IsolatedAndNot(BlendMode mode)
    {
        foreach (float backdropAlpha in (ReadOnlySpan<float>)[1f, 0.6f])
        {
            byte[] backdrop = Backdrop(backdropAlpha);
            foreach (double alpha in s_alphas)
            {
                foreach (bool isolated in (ReadOnlySpan<bool>)[true, false])
                {
                    (Paint first, Color firstColor) = Solid(230, 120, 40, alpha);
                    (Paint second, Color secondColor) = Solid(60, 200, 180, alpha);
                    var builder = new DisplayListBuilder(new SizeF(Size, Size));
                    Fill(builder, s_page, Gradient(backdropAlpha));

                    // Opacity just below 1 rounds to 255; it keeps a Normal non-isolated layer from drawing straight into its parent.
                    builder.PushLayer(new LayerParams(0.999f, mode, isolated));
                    Fill(builder, s_first, first);
                    Fill(builder, s_second, second);
                    builder.PopLayer();
                    byte[] actual = RasterScene.Render(builder.Build(), Size, Size);

                    AssertMatches(
                        actual,
                        (x, y) =>
                        {
                            var under = Color.FromBytes(backdrop.AsSpan(((y * Size) + x) * 4, 4));
                            Color group = isolated ? default : under;
                            double groupAlpha = 0;
                            foreach ((bool inside, Color source) in (ReadOnlySpan<(bool, Color)>)[(x < 48, firstColor), (x >= 24, secondColor)])
                            {
                                if (inside)
                                {
                                    // The layer is an 8-bit surface: each composite is stored rounded.
                                    group = Stored(W3cCompositingReference.Composite(source, group, BlendMode.Normal));
                                    groupAlpha = Stored(source with { A = source.A + (groupAlpha * (1 - source.A)) }).A;
                                }
                            }

                            Color result = isolated ? group : W3cCompositingReference.RemoveBackdrop(group, Stored(under.Times(1 - groupAlpha)), groupAlpha);
                            return W3cCompositingReference.Composite(result, under, mode);
                        },
                        $"{mode}, alpha {alpha}, backdrop {backdropAlpha}, {(isolated ? "isolated" : "non-isolated")}");
                }
            }
        }
    }

    [TestMethod]
    [DataRow(SoftMaskKind.Alpha, true)]
    [DataRow(SoftMaskKind.Alpha, false)]
    [DataRow(SoftMaskKind.Luminosity, true)]
    [DataRow(SoftMaskKind.Luminosity, false)]
    public void BothMaskKinds_MultiplyTheLayerContent(SoftMaskKind kind, bool isolated)
    {
        byte[] backdrop = Backdrop(1f);
        byte[] maskPixels = Backdrop(0.2f);
        (Paint paint, Color color) = Solid(200, 90, 160, 1.0);
        var builder = new DisplayListBuilder(new SizeF(Size, Size));
        Fill(builder, s_page, Gradient(1f));
        DisplayListBuilder mask = builder.BeginSubList();
        Fill(mask, s_page, Gradient(0.2f));
        SubListId maskId = mask.EndSubList();
        SoftMask softMask = kind == SoftMaskKind.Alpha ? SoftMask.CreateAlpha(maskId) : SoftMask.CreateLuminosity(maskId);
        builder.PushLayer(new LayerParams(1f, isolated: isolated, mask: softMask));
        Fill(builder, s_page, paint);
        builder.PopLayer();

        byte[] actual = RasterScene.Render(builder.Build(), Size, Size);

        AssertMatches(
            actual,
            (x, y) =>
            {
                int o = ((y * Size) + x) * 4;
                var m = Color.FromBytes(maskPixels.AsSpan(o, 4));
                double value = kind == SoftMaskKind.Alpha ? m.A : W3cCompositingReference.Luminosity(m);
                return W3cCompositingReference.Composite(color.Times(value), Color.FromBytes(backdrop.AsSpan(o, 4)), BlendMode.Normal);
            },
            $"{kind} mask");
    }
}
