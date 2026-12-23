// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Numerics;
using System.Text;
using PowerSharp.Animation;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Animation;
using PowerSharp.Testing.Snapshots;
using PowerSharp.Transitions;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Tests.Animation.Masks;

/// <summary>T20.20.02: the masks of the filters, checked point by point against their definition, and their paths against a snapshot.</summary>
[TestClass]
[TestCategory("req:FR-ANI-441")]
[TestCategory("req:RR-ANI-013")]
public sealed class RevealMaskTests
{
    private static readonly SizeF s_box = new(160, 90);

    private static readonly (FilterKind Kind, FilterParameter? Parameter, int? Spokes)[] s_filters =
    [
        (FilterKind.Barn, FilterParameter.InHorizontal, null), (FilterKind.Barn, FilterParameter.InVertical, null), (FilterKind.Barn, FilterParameter.OutHorizontal, null), (FilterKind.Barn, FilterParameter.OutVertical, null),
        (FilterKind.Blinds, FilterParameter.Horizontal, null), (FilterKind.Blinds, FilterParameter.Vertical, null), (FilterKind.Box, FilterParameter.In, null), (FilterKind.Box, FilterParameter.Out, null),
        (FilterKind.Checkerboard, FilterParameter.Across, null), (FilterKind.Checkerboard, FilterParameter.Down, null), (FilterKind.Circle, FilterParameter.In, null), (FilterKind.Circle, FilterParameter.Out, null),
        (FilterKind.Diamond, FilterParameter.In, null), (FilterKind.Diamond, FilterParameter.Out, null), (FilterKind.Dissolve, null, null), (FilterKind.Pixelate, null, null), (FilterKind.Plus, FilterParameter.In, null),
        (FilterKind.Plus, FilterParameter.Out, null), (FilterKind.RandomBar, FilterParameter.Horizontal, null), (FilterKind.RandomBar, FilterParameter.Vertical, null), (FilterKind.Strips, FilterParameter.DownLeft, null),
        (FilterKind.Strips, FilterParameter.DownRight, null), (FilterKind.Strips, FilterParameter.UpLeft, null), (FilterKind.Strips, FilterParameter.UpRight, null), (FilterKind.Wedge, null, null), (FilterKind.Wheel, null, 1),
        (FilterKind.Wheel, null, 4), (FilterKind.Wheel, null, 8), (FilterKind.Wipe, FilterParameter.Up, null), (FilterKind.Wipe, FilterParameter.Down, null), (FilterKind.Wipe, FilterParameter.Left, null),
        (FilterKind.Wipe, FilterParameter.Right, null),
    ];

    [TestMethod]
    [DataRow(FilterKind.Wipe, FilterParameter.Up)]
    [DataRow(FilterKind.Wipe, FilterParameter.Down)]
    [DataRow(FilterKind.Wipe, FilterParameter.Left)]
    [DataRow(FilterKind.Wipe, FilterParameter.Right)]
    [DataRow(FilterKind.Barn, FilterParameter.InHorizontal)]
    [DataRow(FilterKind.Barn, FilterParameter.InVertical)]
    [DataRow(FilterKind.Barn, FilterParameter.OutHorizontal)]
    [DataRow(FilterKind.Barn, FilterParameter.OutVertical)]
    [DataRow(FilterKind.Box, FilterParameter.In)]
    [DataRow(FilterKind.Box, FilterParameter.Out)]
    [DataRow(FilterKind.Circle, FilterParameter.In)]
    [DataRow(FilterKind.Circle, FilterParameter.Out)]
    [DataRow(FilterKind.Diamond, FilterParameter.In)]
    [DataRow(FilterKind.Diamond, FilterParameter.Out)]
    [DataRow(FilterKind.Plus, FilterParameter.In)]
    [DataRow(FilterKind.Plus, FilterParameter.Out)]
    [DataRow(FilterKind.Blinds, FilterParameter.Horizontal)]
    [DataRow(FilterKind.Blinds, FilterParameter.Vertical)]
    public void Region_IsThatOfTheDefinition(FilterKind kind, FilterParameter parameter)
    {
        foreach (double q in (double[])[0.12, 0.25, 0.5, 0.75, 0.88])
        {
            Path region = RevealMasks.Of(State(kind, parameter, null, q), s_box).Region!;
            Path hidden = RevealMasks.Of(State(kind, parameter, null, 1 - q, isOut: true), s_box).Region!;
            int compared = 0;
            for (double y = 0.5; y < 90; y += 3)
            {
                for (double x = 0.5; x < 160; x += 3)
                {
                    bool expected = IsShown(kind, parameter, x, y, q);
                    if (IsShown(kind, parameter, x - 0.3, y - 0.3, q) != expected || IsShown(kind, parameter, x + 0.3, y + 0.3, q) != expected
                        || IsShown(kind, parameter, x - 0.3, y + 0.3, q) != expected || IsShown(kind, parameter, x + 0.3, y - 0.3, q) != expected)
                    {
                        continue;
                    }

                    compared++;
                    Assert.AreEqual(expected, Contains(region, x, y), $"{kind} {parameter} at {q}: ({x}, {y})");

                    // An exit takes away what the entrance brings.
                    Assert.AreEqual(!expected, Contains(hidden, x, y), $"{kind} {parameter} out at {q}: ({x}, {y})");
                }
            }

            Assert.IsGreaterThan(1000, compared);
        }
    }

    [TestMethod]
    public void EveryFilter_GrowsFromNothingToTheBox()
    {
        foreach ((FilterKind kind, FilterParameter? parameter, int? spokes) in s_filters)
        {
            Assert.IsTrue(RevealMasks.Of(State(kind, parameter, spokes, 0), s_box).IsEmpty);
            Assert.AreEqual(RevealMask.Whole, RevealMasks.Of(State(kind, parameter, spokes, 1), s_box));
            double before = 0;
            for (int i = 1; i < 8; i++)
            {
                double part = GetShare(RevealMasks.Of(State(kind, parameter, spokes, i / 8.0), s_box).Region!);
                Assert.IsGreaterThanOrEqualTo(before, part, $"{kind} {parameter} at {i / 8.0}");
                before = part;
            }

            Assert.IsGreaterThan(0.75, before, $"{kind} {parameter}");
        }
    }

    [TestMethod]
    public void Slide_ComesInFromAnEdge()
    {
        Assert.AreEqual(Matrix3x2.CreateTranslation(-120, 0), RevealMasks.Of(State(FilterKind.Slide, FilterParameter.FromLeft, null, 0.25), s_box).Placement);
        Assert.AreEqual(Matrix3x2.CreateTranslation(120, 0), RevealMasks.Of(State(FilterKind.Slide, FilterParameter.FromRight, null, 0.25), s_box).Placement);
        Assert.AreEqual(Matrix3x2.CreateTranslation(0, -67.5f), RevealMasks.Of(State(FilterKind.Slide, FilterParameter.FromTop, null, 0.25), s_box).Placement);
        Assert.AreEqual(Matrix3x2.CreateTranslation(0, 67.5f), RevealMasks.Of(State(FilterKind.Slide, FilterParameter.FromBottom, null, 0.25), s_box).Placement);
    }

    [TestMethod]
    [DataRow(FilterParameter.FromLeft, 0f, 0f, 40f, 90f)]
    [DataRow(FilterParameter.FromRight, 120f, 0f, 160f, 90f)]
    [DataRow(FilterParameter.FromTop, 0f, 0f, 160f, 22.5f)]
    [DataRow(FilterParameter.FromBottom, 0f, 67.5f, 160f, 90f)]
    [DataRow(FilterParameter.Across, 60f, 0f, 100f, 90f)]
    public void Stretch_GrowsFromAnEdge(FilterParameter parameter, float left, float top, float right, float bottom)
    {
        Matrix3x2 place = RevealMasks.Of(State(FilterKind.Stretch, parameter, null, 0.25), s_box).Placement;
        Assert.AreEqual(new Vector2(left, top), Vector2.Transform(Vector2.Zero, place));
        Assert.AreEqual(new Vector2(right, bottom), Vector2.Transform(new Vector2(160, 90), place));
    }

    [TestMethod]
    [DataRow(FilterKind.Fade)]
    [DataRow(FilterKind.Image)]
    [DataRow(FilterKind.Unknown)]
    public void Fade_IsAnOpacity(FilterKind kind)
    {
        Assert.AreEqual(new RevealMask(null, Matrix3x2.Identity, 0.3), RevealMasks.Of(State(kind, null, null, 0.3), s_box));
        Assert.AreEqual(new RevealMask(null, Matrix3x2.Identity, 0.3), RevealMasks.Of(State(kind, null, null, 0.3, isOut: true), s_box));
    }

    [TestMethod]
    public void RandomMasks_DependOnTheSeed()
    {
        foreach (FilterKind kind in (FilterKind[])[FilterKind.Dissolve, FilterKind.Pixelate, FilterKind.RandomBar])
        {
            Path first = RevealMasks.Of(State(kind, null, null, 0.4, seed: 5), s_box).Region!;
            Assert.AreEqual(Write(first), Write(RevealMasks.Of(State(kind, null, null, 0.4, seed: 5), s_box).Region!));
            Assert.AreNotEqual(Write(first), Write(RevealMasks.Of(State(kind, null, null, 0.4, seed: 6), s_box).Region!));
        }
    }

    [TestMethod]
    public void EmptyBoxes_HaveMasksToo()
    {
        foreach (SizeF size in (SizeF[])[default, new(0, 90), new(160, 0)])
        {
            foreach ((FilterKind kind, FilterParameter? parameter, int? spokes) in s_filters)
            {
                foreach (bool isOut in (bool[])[false, true])
                {
                    Assert.IsNotNull(RevealMasks.Of(State(kind, parameter, spokes, 0.5, isOut), size).Region);
                }
            }
        }
    }

    [TestMethod]
    public void Paths_MatchTheirSnapshot()
    {
        var text = new StringBuilder();
        foreach ((FilterKind kind, FilterParameter? parameter, int? spokes) in s_filters)
        {
            foreach (double q in (double[])[0, 0.25, 0.5, 0.75, 1])
            {
                RevealMask mask = RevealMasks.Of(State(kind, parameter, spokes, q), s_box);
                _ = text.Append(CultureInfo.InvariantCulture, $"{kind} {parameter?.ToString() ?? spokes?.ToString(CultureInfo.InvariantCulture) ?? "-"} {q}: {(mask.Region is null ? "all" : Write(mask.Region))}\n");
            }
        }

        Snapshot.Match(text.ToString());
    }

    private static FilterState State(FilterKind kind, FilterParameter? parameter, int? spokes, double shown, bool isOut = false, long seed = 1)
    {
        return new FilterState(kind, parameter, spokes, shown, isOut, seed);
    }

    // The definitions of section 6.7 of the chapter, written for a point.
    private static bool IsShown(FilterKind kind, FilterParameter parameter, double x, double y, double q)
    {
        double across = Math.Abs(x - 80) / 80;
        double down = Math.Abs(y - 45) / 45;
        bool isIn = parameter == FilterParameter.In;
        double distance = kind switch
        {
            FilterKind.Box => Math.Max(across, down),
            FilterKind.Circle => Math.Sqrt(((x - 80) * (x - 80)) + ((y - 45) * (y - 45))) / Math.Sqrt((80 * 80) + (45 * 45)),
            FilterKind.Diamond => (across + down) / 2,
            FilterKind.Plus => Math.Min(across, down),
            _ => 0,
        };
        return kind switch
        {
            FilterKind.Wipe => parameter switch
            {
                FilterParameter.Up => y < 90 * q,
                FilterParameter.Down => y > 90 * (1 - q),
                FilterParameter.Right => x > 160 * (1 - q),
                _ => x < 160 * q,
            },
            FilterKind.Barn => parameter switch
            {
                FilterParameter.InHorizontal => down > 1 - q,
                FilterParameter.InVertical => across > 1 - q,
                FilterParameter.OutHorizontal => down < q,
                _ => across < q,
            },
            FilterKind.Blinds => (parameter == FilterParameter.Vertical ? x / 160 : y / 90) * 6 % 1 < q,
            _ => isIn ? distance > 1 - q : distance < q,
        };
    }

    private static double GetShare(Path region)
    {
        int inside = 0;
        for (int i = 0; i < 40; i++)
        {
            for (int j = 0; j < 23; j++)
            {
                inside += Contains(region, (i * 4) + 0.7, (j * 3.9) + 0.7) ? 1 : 0;
            }
        }

        return inside / (40.0 * 23);
    }

    private static bool Contains(Path region, double x, double y)
    {
        return HitTester.ContainsPoint(region, new Vector2((float)x, (float)y), FillRule.EvenOdd, 0.01f);
    }

    private static string Write(Path path)
    {
        var text = new StringBuilder();
        _ = text.Append(CultureInfo.InvariantCulture, $"{path.Verbs.Length} verbs");
        ulong hash = 14695981039346656037UL;
        int written = 0;
        foreach (Vector2 point in path.Points)
        {
            string at = string.Create(CultureInfo.InvariantCulture, $" {Math.Round(point.X, 2) + 0.0:0.##},{Math.Round(point.Y, 2) + 0.0:0.##}");
            if (written++ < 24)
            {
                _ = text.Append(at);
            }
            else
            {
                foreach (char value in at)
                {
                    hash = unchecked((hash ^ value) * 1099511628211UL);
                }
            }
        }

        return written > 24 ? text.Append(CultureInfo.InvariantCulture, $" ... {path.Points.Length} points {hash:x16}").ToString() : text.ToString();
    }
}
