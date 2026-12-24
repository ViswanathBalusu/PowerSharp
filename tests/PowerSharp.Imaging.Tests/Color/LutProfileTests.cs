// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Color;

/// <summary>
/// Tests of profiles with lookup tables (T14.29.05). The profiles are those of <see cref="IccTestLut"/>; the reference colours of <c>LutReferenceColors.g.cs</c> are what Little CMS
/// 2.19 gives for them (<c>transicc -c0 -t</c><i>intent</i><c> -i</c><i>profile</i><c> -osRGB-v2.icc</c>, the profile of the library). With the built-in sRGB of transicc, a version 4 profile, the
/// perceptual intent would add black point compensation, which spec 14 section 6.12 does not have.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-615")]
public sealed class LutProfileTests
{
    public static IEnumerable<object[]> References => LutReferenceColors.All.Select(static set => new object[] { set.Profile, set.Intent });

    [TestMethod]
    [DynamicData(nameof(References))]
    public void ConvertColor_IsWithinOneDeltaEOfTheReference(string name, int intent)
    {
        IccProfile profile = Of(name);
        var transform = IccTransform.ToSrgb(profile, (IccRenderingIntent)intent);
        (_, _, double[] values) = LutReferenceColors.All.Single(set => set.Profile == name && set.Intent == intent);
        int row = profile.ComponentCount + 3;
        double worst = 0;
        for (int at = 0; at < values.Length; at += row)
        {
            float[] components = [.. values[at..(at + profile.ComponentCount)].Select(static value => (float)value)];
            var expected = new ColorF((float)(values[at + row - 3] / 255), (float)(values[at + row - 2] / 255), (float)(values[at + row - 1] / 255), 1f);

            ColorF actual = transform.ConvertColor(components);

            double difference = ColorMetrics.DeltaE2000(expected, actual);
            Assert.IsLessThanOrEqualTo(1.0, difference, $"{string.Join(' ', components)}: {expected} and {actual}");
            worst = Math.Max(worst, difference);
        }

        Assert.IsGreaterThanOrEqualTo(row * 20, values.Length);
        Console.WriteLine($"{name}, intent {intent}: {worst:F3}");
    }

    [TestMethod]
    public void ConvertPixels_GivesTheColoursOfConvertColor()
    {
        var transform = IccTransform.ToSrgb(Of("cmyk-mft2"));
        byte[] inks = new byte[4 * 300];
        new Random(5).NextBytes(inks);
        inks.AsSpan(0, 40).Clear();
        byte[] narrow = new byte[3 * 300];
        byte[] wide = new byte[8 * 300];

        transform.ConvertPixels(inks, PixelFormat.Cmyk32, narrow, PixelFormat.Rgb24, 300);
        transform.ConvertPixels(inks, PixelFormat.Cmyk32, wide, PixelFormat.Rgba64, 300);

        for (int i = 0; i < 300; i++)
        {
            ColorF color = transform.ConvertColor([inks[i * 4] / 255f, inks[(i * 4) + 1] / 255f, inks[(i * 4) + 2] / 255f, inks[(i * 4) + 3] / 255f]);
            Assert.AreEqual(color.R * 255, narrow[i * 3], 1.01);
            Assert.AreEqual(color.G * 255, narrow[(i * 3) + 1], 1.01);
            Assert.AreEqual(color.B * 255, narrow[(i * 3) + 2], 1.01);
            Assert.AreEqual(65535, wide[(i * 8) + 6] | (wide[(i * 8) + 7] << 8));
            Assert.AreEqual(narrow[i * 3], (wide[i * 8] | (wide[(i * 8) + 1] << 8)) / 257.0, 0.51);
        }

        _ = Assert.ThrowsExactly<ArgumentException>(() => transform.ConvertPixels(inks, PixelFormat.Rgba32, narrow, PixelFormat.Rgb24, 1));
        _ = Assert.ThrowsExactly<ArgumentException>(() => transform.ConvertPixels(inks, PixelFormat.Cmyk32, narrow, PixelFormat.Cmyk32, 1));
        Assert.IsFalse(transform.TryConvertInPlace(inks, PixelFormat.Cmyk32, 1));
    }

    [TestMethod]
    public void ToSrgb_TheIntentChoosesTheTable()
    {
        IccProfile profile = Of("cmyk-mft2");
        float[] black = [1, 1, 1, 1];

        ColorF perceptual = IccTransform.ToSrgb(profile, IccRenderingIntent.Perceptual).ConvertColor(black);
        ColorF colorimetric = IccTransform.ToSrgb(profile, IccRenderingIntent.MediaRelativeColorimetric).ConvertColor(black);
        var saturation = IccTransform.ToSrgb(profile, IccRenderingIntent.Saturation);

        Assert.IsGreaterThan(colorimetric.G + 0.02f, perceptual.G);
        Assert.AreEqual(IccRenderingIntent.Perceptual, saturation.Intent, "Without a table of its own the intent of the header applies.");
        ColorF paper = IccTransform.ToSrgb(profile, IccRenderingIntent.IccAbsoluteColorimetric).ConvertColor([0, 0, 0, 0]);
        Assert.IsLessThan(0.95f, paper.G, "The media white has a luminance of 0.83.");
        Assert.IsGreaterThan(0.999f, IccTransform.ToSrgb(profile, IccRenderingIntent.MediaRelativeColorimetric).ConvertColor([0, 0, 0, 0]).G);
    }

    [TestMethod]
    public void Evaluate_MbaElement_RunsTheStagesFromTheOtherEnd()
    {
        // Only curves: B, matrix, M; the M curves are powers of 2.2 and the B curves two lines.
        IccLut table = IccLut.TryRead(IccTestLut.Elements(false, toDevice: true), xyzInput: false)!;
        float[] values = new float[IccLut.MaxChannels];
        (values[0], values[1], values[2]) = (0.5f, 0.25f, 1f);

        table.Evaluate(values);

        double x = 20000 / 65535.0;
        double y = x / 2;
        Assert.AreEqual(Math.Pow((0.21 * x) + (0.19 * y) + 0.07 + 0.002, 2.2), values[0], 1e-4);
        Assert.AreEqual(Math.Pow((0.11 * x) + (0.36 * y) + 0.03 + 0.001, 2.2), values[1], 1e-4);
        Assert.AreEqual(Math.Pow((0.01 * x) + (0.05 * y) + 0.35 + 0.003, 2.2), values[2], 1e-4);
        Assert.IsNotNull(IccLut.TryRead(IccTestLut.Elements(true, toDevice: true), xyzInput: false));
    }

    [TestMethod]
    public void Evaluate_TetrahedraKeepLinearColours()
    {
        // A table whose nodes are linear in the channels gives the line between them everywhere.
        byte[] element = IccTestLut.Table(3, 4, wide: true, [0, 1], static v => [(0.2 * v[0]) + (0.5 * v[1]) + (0.3 * v[2]), v[2], 1 - v[0]]);
        IccLut table = IccLut.TryRead(element, xyzInput: false)!;
        var random = new Random(3);
        for (int i = 0; i < 200; i++)
        {
            float[] values = new float[IccLut.MaxChannels];
            (float x, float y, float z) = (values[0], values[1], values[2]) = (random.NextSingle(), random.NextSingle(), random.NextSingle());

            table.Evaluate(values);

            Assert.AreEqual(((0.2 * x) + (0.5 * y) + (0.3 * z)) * 65280 / 65535, values[0], 5e-5);
            Assert.AreEqual(z * 65280 / 65535, values[1], 5e-5);
            Assert.AreEqual((1 - x) * 65280 / 65535, values[2], 5e-5);
        }
    }

    [TestMethod]
    public void TryRead_DamagedElements_GiveNothingOrATableThatWorks()
    {
        byte[][] elements =
        [
            IccTestLut.Elements(true), IccTestLut.Elements(false), IccTestLut.Elements(true, toDevice: true),
            IccTestLut.Table(3, 3, wide: false, [0, 1], static v => v), IccTestLut.Table(3, 3, wide: true, [0, 1], static v => v),
        ];
        var random = new Random(11);
        int refused = 0;
        foreach (byte[] element in elements)
        {
            Assert.IsNotNull(IccLut.TryRead(element, xyzInput: true));
            for (int length = 0; length < element.Length; length += 1 + (length / 40))
            {
                Assert.IsNull(IccLut.TryRead(element.AsMemory(0, length), xyzInput: true), $"{length} of {element.Length} bytes");
            }

            for (int i = 0; i < 2000; i++)
            {
                byte[] damaged = [.. element];
                for (int change = 0; change < 3; change++)
                {
                    damaged[random.Next(Math.Min(damaged.Length, change == 0 ? 64 : damaged.Length))] = (byte)random.Next(256);
                }

                if (IccLut.TryRead(damaged, xyzInput: true) is not { } table)
                {
                    refused++;
                    continue;
                }

                float[] values = [.. Enumerable.Range(0, IccLut.MaxChannels).Select(_ => random.NextSingle())];
                table.Evaluate(values);
                Assert.IsTrue(values.All(float.IsFinite));
            }
        }

        Assert.IsGreaterThan(500, refused);
    }

    [TestMethod]
    public void TryRead_ManyInksWithAFineGrid_IsRefusedWithoutMemory()
    {
        byte[] element = IccTestLut.Table(3, 3, wide: false, [0, 1], static v => v);
        element[8] = 15;
        element[10] = 255;
        long before = GC.GetAllocatedBytesForCurrentThread();

        Assert.IsNull(IccLut.TryRead(element, xyzInput: false));
        Assert.IsLessThan(10_000, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    private static IccProfile Of(string name)
    {
        return IccProfile.Parse(IccTestLut.Corpus().Single(entry => entry.Name == name).Data);
    }
}
