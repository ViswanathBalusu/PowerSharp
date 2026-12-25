// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Metafiles.EmfPlus;

/// <summary>
/// Path gradients with several surround colors and custom line caps (T14.18.02). The expected colors are those that GDI+ paints at the same
/// points of a bitmap of 100 by 100 pixels for the same brushes and pens.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-454")]
[Requirement("FR-IMG-455")]
[Requirement("RR-IMG-031")]
public sealed class PathGradientTests
{
    private const uint Red = 0xFFFF0000;
    private const uint Green = 0xFF00FF00;
    private const uint Blue = 0xFF0000FF;
    private const uint Yellow = 0xFFFFFF00;
    private const uint White = 0xFFFFFFFF;
    private const uint Black = 0xFF000000;

    private static readonly (int X, int Y)[] s_points =
        [(12, 20), (50, 50), (30, 30), (70, 30), (70, 70), (30, 70), (50, 15), (85, 50), (50, 85), (15, 50), (20, 20), (80, 80)];

    private static MetafileSampler Play(Action<EmfPlusTests.Builder> draw)
    {
        var builder = new EmfPlusTests.Builder();
        _ = builder.Start();
        draw(builder);
        return new MetafileSampler(builder.ToArray());
    }

    // Each channel within the tolerance, which covers that the image has its own pixels and that GDI+ samples at the corners of pixels.
    private static void AssertColors(MetafileSampler image, (int X, int Y)[] points, string expected, int tolerance)
    {
        string[] colors = expected.Split(' ');
        var failures = new List<string>();
        for (int i = 0; i < colors.Length; i++)
        {
            string actual = image.At(points[i].X, points[i].Y);
            for (int c = 0; c < 6; c += 2)
            {
                int difference = int.Parse(actual.AsSpan(c, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture)
                    - int.Parse(colors[i].AsSpan(c, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                if (Math.Abs(difference) > tolerance)
                {
                    failures.Add($"{points[i]}: {actual} for {colors[i]}");
                    break;
                }
            }
        }

        Assert.AreEqual("", string.Join("; ", failures));
    }

    // The points of the boundary, the center and the surround colors of a brush of [MS-EMFPLUS] section 2.2.2.29.
    private static object[] Brush(uint center, float x, float y, uint[] surround, float[] boundary, int flags = 0, params object[] optional)
    {
        var values = new List<object> { 3, flags, 4, center, x, y, surround.Length };
        values.AddRange(surround.Select(c => (object)c));
        values.Add(boundary.Length / 2);
        values.Add(boundary);
        values.AddRange(optional);
        return [.. values];
    }

    private static readonly float[] s_square = [10f, 10f, 90f, 10f, 90f, 90f, 10f, 90f];

    [TestMethod]
    public void SeveralSurroundColors_AreInterpolatedAlongTheSidesAndTowardsTheCenter()
    {
        using MetafileSampler image = Play(b => b.Object(0x100, Brush(White, 50, 50, [Red, Green, Blue, Yellow], s_square))
            .Record(0x400A, 0, 0, 1, 0f, 0f, 100f, 100f));
        AssertColors(image, s_points, "FF260D FFFFFF FF8080 80FF80 8080FF FFFF80 8F8F20 208F8F 8F8F8F FF8F20 FF4040 4040FF", 12);
        CollectionAssert.DoesNotContain(image.Codes, "PS1409");
    }

    [TestMethod]
    public void FewerColorsThanPoints_RepeatTheLast_AndBlendFactorsShapeTheWayToTheCenter()
    {
        float[] pentagon = [50f, 5f, 95f, 40f, 78f, 92f, 22f, 92f, 5f, 40f];
        using MetafileSampler image = Play(b => b.Object(0x100, Brush(Black, 50, 55, [Red, Blue], pentagon, 8, 3, 0f, 0.5f, 1f, 0f, 0.8f, 1f))
            .Record(0x400A, 0, 0, 1, 0f, 0f, 100f, 100f));
        AssertColors(image, s_points, "FFFFFF 290000 6B0081 690082 0000D7 0000D9 EB0000 0000ED 0000EC 0000EF FFFFFF 0000FA", 16);
    }

    [TestMethod]
    public void GradientOfAPen_TakesTheMeanColor_AndIsReported()
    {
        using MetafileSampler image = Play(b => b.Object(0x100, Brush(White, 50, 50, [Red, Blue], s_square))
            .Object(0x201, [0, 0, 0, 4f, 0xDBC01002u, .. Brush(White, 50, 50, [Red, Blue], s_square)]).Record(0x400D, 0x4001, 2, (short)10, (short)50, (short)90, (short)50));
        CollectionAssert.Contains(image.Codes, "PS1409");
    }

    [TestMethod]
    public void CustomCaps_BecomeFigures()
    {
        (int X, int Y)[] points = [(12, 50), (40, 50), (62, 50), (70, 50), (50, 40), (45, 38), (55, 62), (75, 50), (80, 50), (60, 42), (35, 45), (65, 58)];

        // An adjustable arrow of 5 by 6 pen widths, and a triangle given as a path.
        using MetafileSampler arrow = Play(b => b
            .Object(0x200, 0, 0x1000, 0, 6f, Cap(1, 5f, 6f, 0f, 1, 0, 0, 0, 0f, 1f), 0xDBC01002u, 0, Black)
            .Record(0x400D, 0x4000, 2, (short)10, (short)50, (short)60, (short)50));
        AssertColors(arrow, points, "000000 000000 FFFFFF FFFFFF FFFFFF FFFFFF FFFFFF FFFFFF FFFFFF FFFFFF 000000 FFFFFF", 0);

        byte[] triangle = EmfBuilder.Bytes(0xDBC01002u, 3, 0, new[] { -3f, -4f, 0f, 2f, 3f, -4f }, new byte[] { 0, 1, 0x81, 0 });
        using MetafileSampler path = Play(b => b
            .Object(0x200, 0, 0x1000, 0, 6f, Cap(0, 1, 0, 0f, 0, 0, 0, 0f, 1f, 0f, 0f, 0f, 0f, triangle.Length, triangle), 0xDBC01002u, 0, Black)
            .Record(0x400D, 0x4000, 2, (short)10, (short)50, (short)60, (short)50));
        AssertColors(path, [(12, 50), (50, 40), (45, 38), (70, 50), (75, 50), (80, 50)], "000000 000000 000000 000000 FFFFFF FFFFFF", 0);
    }

    private static byte[] Cap(int type, params object[] values)
    {
        byte[] data = EmfBuilder.Bytes([0xDBC01002u, type, .. values]);
        return EmfBuilder.Bytes(data.Length, data);
    }
}
