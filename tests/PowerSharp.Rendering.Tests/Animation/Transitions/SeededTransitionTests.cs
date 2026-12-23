// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation.Formulas;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Debug;
using PowerSharp.Imaging;
using PowerSharp.Rendering.Animation;
using PowerSharp.Transitions;
using static PowerSharp.Rendering.Tests.Animation.Transitions.TransitionProbe;

namespace PowerSharp.Rendering.Tests.Animation.Transitions;

/// <summary>T20.20.04: dissolve, random bars and random.</summary>
[TestClass]
[TestCategory("req:FR-ANI-502")]
[TestCategory("req:FR-ANI-517")]
[TestCategory("req:FR-ANI-523")]
[TestCategory("req:FR-ANI-524")]
public sealed class SeededTransitionTests
{
    [TestMethod]
    [DataRow(TransitionKind.Dissolve)]
    [DataRow(TransitionKind.RandomBar)]
    [DataRow(TransitionKind.Random)]
    public void Frame_DependsOnTheSeedOnly(TransitionKind kind)
    {
        // The default seed comes from the slide that comes, so another slide has another frame.
        DisplayList other = Plain(Incoming.Background!.Value, "s:300");
        DisplayList same = Plain(Incoming.Background!.Value, "s:257");
        Assert.AreEqual(Text(kind, same, null), Text(kind, same, null));
        Assert.AreNotEqual(Text(kind, same, null), Text(kind, other, null));
        Assert.AreEqual(Text(kind, same, 7), Text(kind, same, 7));
        Assert.AreNotEqual(Text(kind, same, 7), Text(kind, same, 12));
    }

    [TestMethod]
    [DataRow(TransitionKind.Dissolve, 0.03)]
    public void Coverage_GrowsWithTheProgress(TransitionKind kind, double tolerance)
    {
        bool[]? before = null;
        for (int i = 1; i < 10; i++)
        {
            bool[] now = GetIncoming(kind, TransitionFamilies.DefaultOf(kind), i / 10.0);
            double part = now.Count(value => value) / (double)now.Length;
            Assert.AreEqual(i / 10.0, part, tolerance);
            if (before is not null)
            {
                // What has been seen once stays.
                for (int j = 0; j < now.Length; j++)
                {
                    Assert.IsTrue(now[j] || !before[j]);
                }
            }

            before = now;
        }
    }

    [TestMethod]
    public void Dissolve_HasCellsOfTheirSize()
    {
        // 55 by 42 cells; the middle of each is as its surroundings.
        bool[] seen = GetIncoming(TransitionKind.Dissolve, TransitionFamilies.None, 0.5);
        int changes = 0;
        for (int row = 0; row < 42; row++)
        {
            for (int column = 0; column < 55; column++)
            {
                int x = (int)((column + 0.5) * 320 / 55);
                int y = (int)((row + 0.5) * 180 / 42);
                bool now = seen[(y * Width) + x];
                Assert.AreEqual(now, seen[(y * Width) + x - 1]);
                Assert.AreEqual(now, seen[(y * Width) + x + 1]);
                changes += column > 0 && now != seen[(y * Width) + (int)((column - 0.5) * 320 / 55)] ? 1 : 0;
            }
        }

        // Neighbors differ in about half of the cases.
        Assert.AreEqual(42 * 54 / 2, changes, 42 * 54 * 0.05);
    }

    [TestMethod]
    [DataRow(TransitionOrientation.Horizontal)]
    [DataRow(TransitionOrientation.Vertical)]
    public void RandomBars_AppearAlongTheirOrientation(TransitionOrientation orientation)
    {
        double before = 0;
        foreach (double p in Moments)
        {
            using RasterImage image = Rasterize(TransitionComposer.Compose(TransitionKind.RandomBar, new OrientationOptions(orientation), p, Plain(new(0, 0, 0, 1)), Plain(new(1, 1, 1, 1))));
            double sum = 0;
            int least = 255;
            int most = 0;
            for (int y = 0; y < Height; y++)
            {
                for (int x = 0; x < Width; x++)
                {
                    int now = image.GetRowSpan(y)[x * 4];
                    Assert.AreEqual(orientation == TransitionOrientation.Horizontal ? image.GetRowSpan(y)[0] : image.GetRowSpan(0)[x * 4], now, 1);
                    sum += now;
                    least = Math.Min(least, now);
                    most = Math.Max(most, now);
                }
            }

            double mean = sum / (255.0 * Width * Height);
            Assert.IsGreaterThan(before, mean);
            before = mean;
            if (p == 0.5)
            {
                Assert.AreEqual(0.5, mean, 0.1);
                Assert.IsLessThan(20, least);
                Assert.IsGreaterThan(235, most);
            }
        }
    }

    [TestMethod]
    public void Random_PicksEveryKindButNoneCutAndItself()
    {
        var picked = new HashSet<TransitionKind>();
        for (ulong seed = 0; seed < 2000; seed++)
        {
            TransitionKind kind = SeededTransitions.Pick(new SeededRandom(seed));
            Assert.IsTrue(TransitionFallbacks.IsEcma(kind));
            _ = picked.Add(kind);
        }

        CollectionAssert.AreEquivalent(
            Enum.GetValues<TransitionKind>().Where(kind => kind <= TransitionKind.Zoom && kind is not (TransitionKind.None or TransitionKind.Cut or TransitionKind.Random)).ToArray(),
            picked.ToArray());
    }

    private static string Text(TransitionKind kind, DisplayList incoming, long? seed)
    {
        DisplayList outgoing = Plain(Outgoing.Background!.Value);
        return DisplayListTextWriter.ToText(TransitionComposer.Compose(kind, TransitionFamilies.DefaultOf(kind), 0.4, outgoing, incoming, new TransitionComposeOptions { Seed = seed }));
    }

    private static bool[] GetIncoming(TransitionKind kind, TransitionOptions options, double progress)
    {
        using RasterImage image = Rasterize(TransitionComposer.Compose(kind, options, progress, Outgoing, Incoming));
        bool[] seen = new bool[Width * Height];
        for (int y = 0; y < Height; y++)
        {
            Span<byte> row = image.GetRowSpan(y);
            for (int x = 0; x < Width; x++)
            {
                seen[(y * Width) + x] = row[(x * 4) + 2] < 125;
            }
        }

        return seen;
    }
}
