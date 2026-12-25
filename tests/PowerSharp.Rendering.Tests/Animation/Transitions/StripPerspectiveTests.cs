// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Animation.Formulas;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Imaging;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Animation;
using PowerSharp.Transitions;
using static PowerSharp.Rendering.Tests.Animation.Transitions.TransitionProbe;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Tests.Animation.Transitions;

/// <summary>T20.20.07: a page that turns in space. The exact projection is computed here from a rotation about an axis in the middle of the page and an eye at twice the longer side.</summary>
[TestClass]
[TestCategory("req:FR-ANI-505")]
public sealed class StripPerspectiveTests
{
    [TestMethod]
    [DataRow(SideDirection.Left, 20.0)]
    [DataRow(SideDirection.Left, 60.0)]
    [DataRow(SideDirection.Left, -75.0)]
    [DataRow(SideDirection.Up, 45.0)]
    [DataRow(SideDirection.Up, -60.0)]
    [DataRow(SideDirection.Right, 45.0)]
    public void StripCorners_AreThoseOfTheProjection(SideDirection direction, double degrees)
    {
        foreach (int strips in (int[])[8, StripPerspective.StripCount, 48])
        {
            TransitionFrame frame = NewFrame();
            frame.Turn(direction);
            double angle = degrees * Math.PI / 180;
            StripPerspective.Draw(frame, TransitionPage.Outgoing, TurnedPage.About(frame.Width / 2, frame.Width / 2, 0, angle), strips: strips);
            Path[] clips = GetClips(frame.Build());

            // The page, the outline, then the strips; all are in the space of the turned frame.
            Assert.HasCount(strips + 2, clips);
            Vector2[] outline = clips[1].Points.ToArray();
            Near(Project(frame, 0, 0, angle), outline[0]);
            Near(Project(frame, frame.Width, 0, angle), outline[1]);
            Near(Project(frame, frame.Width, frame.Height, angle), outline[2]);
            Near(Project(frame, 0, frame.Height, angle), outline[3]);
            for (int i = 0; i < strips; i++)
            {
                RectangleF bounds = clips[i + 2].Bounds;
                double from = frame.Width * i / (double)strips;
                Assert.AreEqual(Project(frame, from, 0, angle).X, bounds.Left, 0.5);

                // The strip is cut off at the outline, which is straight: its corners lie on it where the exact ones do.
                float onOutline = outline[0].Y + ((outline[1].Y - outline[0].Y) * (bounds.Left - outline[0].X) / (outline[1].X - outline[0].X));
                Assert.AreEqual(Project(frame, from, 0, angle).Y, onOutline, 0.5);
            }
        }
    }

    [TestMethod]
    [DataRow(30.0)]
    [DataRow(-50.0)]
    public void Pixels_AreThoseOfTheProjection(double degrees)
    {
        double angle = degrees * Math.PI / 180;
        TransitionFrame frame = NewFrame();
        StripPerspective.Draw(frame, TransitionPage.Outgoing, TurnedPage.About(160, 160, 0, angle), contentOnly: true);
        using RasterImage image = Rasterize(frame.Build());
        for (int column = 0; column < 16; column++)
        {
            for (int row = 0; row < 9; row++)
            {
                // The middle of every cell is where it belongs.
                (double x, double y) = Project(frame, (column * 20) + 10, (row * 20) + 10, angle);
                if (x is < 0 or >= Width || y is < 0 or >= Height)
                {
                    continue;
                }

                Span<byte> pixel = image.GetRowSpan((int)y).Slice((int)x * 4, 4);
                Assert.AreEqual(10 + (15 * column), pixel[0], 3);
                Assert.AreEqual(10 + (25 * row), pixel[1], 3);
                Assert.AreEqual(230, pixel[2], 3);
            }
        }
    }

    [TestMethod]
    public void Shade_GrowsWithTheAngle()
    {
        // 0.5 * (1 - cos 60 degrees)^2 = an eighth of black.
        TransitionFrame frame = NewFrame();
        StripPerspective.Draw(frame, TransitionPage.Outgoing, TurnedPage.About(160, 160, 0, Math.PI / 3));
        using RasterImage image = Rasterize(frame.Build());
        Assert.AreEqual(230 * 0.875, image.GetRowSpan(90)[(160 * 4) + 2], 3);
    }

    [TestMethod]
    public void PageSeenFromItsEdge_ShowsNothing()
    {
        TransitionFrame frame = NewFrame();
        StripPerspective.Draw(frame, TransitionPage.Outgoing, TurnedPage.About(160, 160, 0, Math.PI / 2));
        Assert.HasCount(1, GetClips(frame.Build()));
    }

    private static TransitionFrame NewFrame()
    {
        return new TransitionFrame(Outgoing, Incoming, TransitionKind.Cube, TransitionFamilies.DefaultOf(TransitionKind.Cube), 0.5, new SeededRandom(1));
    }

    private static (double X, double Y) Project(TransitionFrame frame, double x, double y, double angle)
    {
        double eye = 2.0 * Math.Max(frame.Width, frame.Height);
        double fromAxis = x - (frame.Width / 2.0);
        double depth = fromAxis * Math.Sin(angle);
        double scale = eye / (eye + depth);
        return ((frame.Width / 2.0) + (fromAxis * Math.Cos(angle) * scale), (frame.Height / 2.0) + ((y - (frame.Height / 2.0)) * scale));
    }

    private static void Near((double X, double Y) expected, Vector2 actual)
    {
        Assert.AreEqual(expected.X, actual.X, 0.5);
        Assert.AreEqual(expected.Y, actual.Y, 0.5);
    }

    private static Path[] GetClips(DisplayList list)
    {
        var clips = new List<Path>();
        foreach (Command command in list.Commands)
        {
            if (command.Opcode == Opcode.PushClip)
            {
                clips.Add(list.Resources.Paths[command.AsPushClip().Path]);
            }
        }

        return [.. clips];
    }
}
