// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Imaging;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Animation;
using PowerSharp.Transitions;
using static PowerSharp.Rendering.Tests.Animation.Transitions.TransitionProbe;

namespace PowerSharp.Rendering.Tests.Animation.Transitions;

/// <summary>T20.20.03: the kinds that show the slide that comes in a growing region, each compared with the words of its requirement.</summary>
[TestClass]
[TestCategory("req:FR-ANI-510")]
public sealed class RevealTransitionTests
{
    private const double Wide = 1;
    private const double Narrow = 1 / 3.0;

    [TestMethod]
    public void Circle_ReachesTheCorners()
    {
        Check(TransitionKind.Circle, null, Narrow, (x, y) => Math.Sqrt(((x - 160) * (x - 160)) + ((y - 90) * (y - 90))) / Math.Sqrt((160.0 * 160) + (90 * 90)));
    }

    [TestMethod]
    public void Diamond_HasTheProportionsOfThePage()
    {
        Check(TransitionKind.Diamond, null, Narrow, (x, y) => (Math.Abs(x - 160) / 320) + (Math.Abs(y - 90) / 180));
    }

    [TestMethod]
    public void Plus_IsTwoBandsOverEachOther()
    {
        foreach (double p in Moments)
        {
            AssertMix(TransitionKind.Plus, null, p, (x, y) => 1 - ((1 - Alpha(Math.Abs(x - 160) / 160, Narrow, p)) * (1 - Alpha(Math.Abs(y - 90) / 90, Narrow, p))));
        }
    }

    [TestMethod]
    [DataRow(TransitionOrientation.Horizontal, InOutDirection.Out)]
    [DataRow(TransitionOrientation.Horizontal, InOutDirection.In)]
    [DataRow(TransitionOrientation.Vertical, InOutDirection.Out)]
    [DataRow(TransitionOrientation.Vertical, InOutDirection.In)]
    public void Split_OpensOrCloses(TransitionOrientation orientation, InOutDirection direction)
    {
        Check(TransitionKind.Split, new SplitOptions(orientation, direction), Wide, (x, y) =>
        {
            double away = orientation == TransitionOrientation.Horizontal ? Math.Abs(y - 90) / 90 : Math.Abs(x - 160) / 160;
            return direction == InOutDirection.Out ? away : 1 - away;
        });
    }

    [TestMethod]
    [DataRow(CornerDirection.LeftUp)]
    [DataRow(CornerDirection.RightUp)]
    [DataRow(CornerDirection.LeftDown)]
    [DataRow(CornerDirection.RightDown)]
    public void Strips_StartInTheOppositeCorner(CornerDirection direction)
    {
        Check(TransitionKind.Strips, new CornerDirectionOptions(direction), Wide, (x, y) =>
        {
            double fromX = direction is CornerDirection.LeftUp or CornerDirection.LeftDown ? 1 - (x / 320) : x / 320;
            double fromY = direction is CornerDirection.LeftUp or CornerDirection.RightUp ? 1 - (y / 180) : y / 180;
            return (fromX + fromY) / 2;
        });
    }

    [TestMethod]
    public void Wedge_OpensFromTheTopToBothSides()
    {
        Check(TransitionKind.Wedge, null, Narrow, (x, y) => Math.Abs(Turn(x, y)) * 2);
    }

    [TestMethod]
    [DataRow(1, true)]
    [DataRow(2, true)]
    [DataRow(3, true)]
    [DataRow(4, true)]
    [DataRow(8, true)]
    [DataRow(1, false)]
    [DataRow(4, false)]
    public void Wheel_SweepsFromEqualDistances(int spokes, bool isClockwise)
    {
        // The angles jump where a spoke starts and in the middle, so the pixels there are left out.
        foreach (double p in Moments)
        {
            AssertFrame(
                isClockwise ? TransitionKind.Wheel : TransitionKind.WheelReverse,
                new WheelOptions(spokes),
                p,
                (x, y) =>
                {
                    double place = (((isClockwise ? Turn(x, y) : -Turn(x, y)) + 1) * spokes) % 1;
                    return Alpha(place + 0.02, 1 / 8.0, p) == 1 ? In(x, y) : Alpha(place - 0.02, 1 / 8.0, p) == 0 ? Out(x, y) : new Seen(TransitionPage.Outgoing, double.NaN, double.NaN);
                },
                fewest: 0.25);
        }
    }

    [TestMethod]
    [DataRow(SideDirection.Left)]
    [DataRow(SideDirection.Up)]
    [DataRow(SideDirection.Right)]
    [DataRow(SideDirection.Down)]
    public void Wipe_FollowsItsFront(SideDirection direction)
    {
        Check(TransitionKind.Wipe, new SideDirectionOptions(direction), Wide, (x, y) => direction switch
        {
            SideDirection.Left => 1 - (x / 320),
            SideDirection.Right => x / 320,
            SideDirection.Up => 1 - (y / 180),
            _ => y / 180,
        });
    }

    [TestMethod]
    [DataRow(TransitionOrientation.Horizontal, 14)]
    [DataRow(TransitionOrientation.Vertical, 18)]
    public void Blinds_TurnTheMiddleSlatsFirst(TransitionOrientation orientation, int slats)
    {
        bool isLevel = orientation == TransitionOrientation.Horizontal;
        double[] parts = Parts(0.4);

        // By then the slats in the middle are nearly done, those at the edges have hardly begun, and none is behind its outer neighbor.
        Assert.IsGreaterThan(0.8, parts[slats / 2]);
        Assert.IsLessThan(0.1, parts[0]);
        Assert.IsLessThan(0.1, parts[^1]);
        for (int i = 1; i < slats / 2; i++)
        {
            Assert.IsGreaterThanOrEqualTo(parts[i - 1] - 0.02, parts[i]);
        }

        Assert.IsTrue(Parts(0.1).All(part => part == 0));
        Assert.IsTrue(Parts(0.75).All(part => part == 1));

        // Gets the part of the slide that comes in every slat, which starts at the far edge.
        double[] Parts(double p)
        {
            using RasterImage image = Rasterize(TransitionComposer.Compose(TransitionKind.Blinds, new OrientationOptions(orientation), p, Plain(new ColorF(0, 1, 0, 1)), Plain(new ColorF(1, 0, 0, 1))));
            double[] result = new double[slats];
            int length = isLevel ? Height : Width;
            for (int i = 0; i < slats; i++)
            {
                int first = (int)Math.Ceiling(i * length / (double)slats);
                int last = (int)Math.Floor((i + 1) * length / (double)slats) - 1;
                int incoming = 0;
                for (int at = first; at <= last; at++)
                {
                    Span<byte> pixel = isLevel ? image.GetRowSpan(at)[..4] : image.GetRowSpan(0).Slice(at * 4, 4);
                    incoming += pixel[0] > pixel[1] ? 1 : 0;
                }

                result[i] = incoming / (double)(last - first + 1);
            }

            return result;
        }
    }

    [TestMethod]
    [DataRow(TransitionOrientation.Horizontal)]
    [DataRow(TransitionOrientation.Vertical)]
    public void Checker_TurnsTilesFromOneSide(TransitionOrientation orientation)
    {
        bool isAcross = orientation == TransitionOrientation.Horizontal;
        using RasterImage image = Rasterize(TransitionComposer.Compose(TransitionKind.Checker, new OrientationOptions(orientation), 0.53, Outgoing, Incoming));

        // The first line of tiles is done after 0.08 + 0.14 + 0.3 of the time at the latest; the last one starts after 0.08 + 0.4 at the earliest, slowly.
        for (int at = 3; at < (isAcross ? Height : Width); at += 7)
        {
            Assert.IsLessThan(30, image.GetRowSpan(isAcross ? at : 5)[((isAcross ? 5 : at) * 4) + 2]);
        }

        using RasterImage early = Rasterize(TransitionComposer.Compose(TransitionKind.Checker, new OrientationOptions(orientation), 0.47, Outgoing, Incoming));
        for (int at = 3; at < (isAcross ? Height : Width); at += 7)
        {
            Assert.IsGreaterThan(220, early.GetRowSpan(isAcross ? at : Height - 6)[((isAcross ? Width - 6 : at) * 4) + 2]);
        }
    }

    // The commands, which the pixels do not show: one region for all cells, and each page recorded once.
    [TestMethod]
    [DataRow(TransitionKind.Blinds)]
    [DataRow(TransitionKind.Checker)]
    [DataRow(TransitionKind.Circle)]
    [DataRow(TransitionKind.Diamond)]
    [DataRow(TransitionKind.Plus)]
    [DataRow(TransitionKind.Split)]
    [DataRow(TransitionKind.Strips)]
    [DataRow(TransitionKind.Wedge)]
    [DataRow(TransitionKind.Wheel)]
    [DataRow(TransitionKind.Wipe)]
    public void Frame_MatchesItsSnapshot(TransitionKind kind)
    {
        TransitionSnapshots.AssertMatches(kind, TransitionFamilies.DefaultOf(kind), 0.4, kind.ToString().ToLowerInvariant());
    }

    private static void Check(TransitionKind kind, TransitionOptions? options, double front, Func<double, double, double> distance)
    {
        foreach (double p in Moments)
        {
            AssertMix(kind, options, p, (x, y) => Alpha(distance(x, y), front, p));
        }
    }

    // The measured law: the front has a width of its own, and the reveal starts and ends with the front outside the page.
    private static double Alpha(double distance, double front, double p)
    {
        return Smooth(((p * (1 + front)) - distance) / front);
    }

    // The angle clockwise from the top on the page stretched to a square, from -0.5 to 0.5 turns.
    private static double Turn(double x, double y)
    {
        return Math.Atan2((x - 160) / 160, (90 - y) / 90) / (2 * Math.PI);
    }
}
