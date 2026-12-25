// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Transitions;
using static PowerSharp.Rendering.Tests.Animation.Transitions.TransitionProbe;

namespace PowerSharp.Rendering.Tests.Animation.Transitions;

/// <summary>T20.20.05: the kinds that move pages.</summary>
[TestClass]
[TestCategory("req:FR-ANI-513")]
[TestCategory("req:FR-ANI-514")]
[TestCategory("req:FR-ANI-521")]
[TestCategory("req:FR-ANI-522")]
public sealed class MotionTransitionTests
{
    [TestMethod]
    [DataRow(SideDirection.Left, -1, 0)]
    [DataRow(SideDirection.Up, 0, -1)]
    [DataRow(SideDirection.Right, 1, 0)]
    [DataRow(SideDirection.Down, 0, 1)]
    public void Push_MovesBothPages(SideDirection direction, int dx, int dy)
    {
        foreach (double p in Moments)
        {
            double q = p < 0.5 ? 2 * p * p : 1 - (2 * (1 - p) * (1 - p));
            AssertFrame(TransitionKind.Push, new SideDirectionOptions(direction), p, (x, y) =>
            {
                double fromX = x - (dx * q * Width);
                double fromY = y - (dy * q * Height);
                return fromX is >= 0 and < Width && fromY is >= 0 and < Height ? Out(fromX, fromY) : In(fromX + (dx * Width), fromY + (dy * Height));
            });
        }
    }

    [TestMethod]
    [DataRow(EightDirection.Left, -1, 0)]
    [DataRow(EightDirection.Up, 0, -1)]
    [DataRow(EightDirection.Right, 1, 0)]
    [DataRow(EightDirection.Down, 0, 1)]
    [DataRow(EightDirection.LeftUp, -1, -1)]
    [DataRow(EightDirection.RightUp, 1, -1)]
    [DataRow(EightDirection.LeftDown, -1, 1)]
    [DataRow(EightDirection.RightDown, 1, 1)]
    public void CoverAndPull_MoveOnePage(EightDirection direction, int dx, int dy)
    {
        foreach (double p in Moments)
        {
            bool isCorner = dx * dy != 0;
            double q = isCorner ? Logistic(p, 0.272, 9.1) : Logistic(p, 0.5, 12.5);
            AssertFrame(TransitionKind.Cover, new EightDirectionOptions(direction), p, (x, y) =>
            {
                double fromX = x + (dx * (1 - q) * Width);
                double fromY = y + (dy * (1 - q) * Height);
                return fromX is >= 0 and < Width && fromY is >= 0 and < Height ? In(fromX, fromY) : Out(x, y);
            });
            q = isCorner ? Logistic(p, 0.249, 23.7) : Logistic(p, 0.5, 11);
            AssertFrame(TransitionKind.Pull, new EightDirectionOptions(direction), p, (x, y) =>
            {
                double fromX = x - (dx * q * Width);
                double fromY = y - (dy * q * Height);
                return fromX is >= 0 and < Width && fromY is >= 0 and < Height ? Out(fromX, fromY) : In(x, y);
            });
        }
    }

    [TestMethod]
    [DataRow(TransitionOrientation.Horizontal, 7)]
    [DataRow(TransitionOrientation.Vertical, 10)]
    public void Comb_DropsTeethToBothSides(TransitionOrientation orientation, int teeth)
    {
        foreach (double p in Moments)
        {
            AssertFrame(TransitionKind.Comb, new OrientationOptions(orientation), p, (x, y) =>
            {
                bool isLevel = orientation == TransitionOrientation.Horizontal;
                double place = (isLevel ? y / Height : x / Width) * teeth;
                if (Math.Abs(place - Math.Round(place)) < 0.1)
                {
                    // The edges of two teeth are drawn one after the other.
                    return Out(double.NaN, double.NaN);
                }

                int tooth = (int)Math.Floor(place);
                double time = isLevel ? 1.597 * (p - 0.025 - (0.0475 * (6 - tooth))) : 2.12 * (p - 0.166);
                double away = Math.Min(1, Math.Pow(Math.Max(0, time), 2)) * (tooth % 2 == (isLevel ? 0 : 1) ? 1 : -1);
                double fromX = isLevel ? x - (away * Width) : x;
                double fromY = isLevel ? y : y - (away * Height);
                return fromX is >= 0 and < Width && fromY is >= 0 and < Height ? Out(fromX, fromY) : In(x, y);
            });
        }
    }

    private static double Logistic(double p, double center, double slope)
    {
        double from = Raw(0);
        return (Raw(p) - from) / (Raw(1) - from);

        double Raw(double at)
        {
            return 1 / (1 + Math.Exp((center - at) * slope));
        }
    }
}
