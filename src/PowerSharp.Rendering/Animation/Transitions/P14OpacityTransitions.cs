// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Transitions;

namespace PowerSharp.Rendering.Animation;

/// <summary>Draws flash and reveal (FR-ANI-540, FR-ANI-541). The times were read from exported videos.</summary>
internal static class P14OpacityTransitions
{
    /// <summary>When a flash is white, as a part of the time.</summary>
    internal const double WhiteFrom = 0.16;

    /// <summary>When the slide that comes begins to be seen.</summary>
    internal const double WhiteTo = 0.37;

    // The fade of a reveal runs over the page with a front of four times its width.
    private const double RevealFront = 4;
    private const int FadeSamples = 32;

    internal static void Draw(TransitionKind kind, TransitionFrame frame)
    {
        double t = frame.Time;
        if (kind == TransitionKind.Flash)
        {
            // The slide that leaves turns white almost at once, and the other one comes out of the white slowly.
            bool isBefore = t < WhiteFrom;
            frame.Draw(isBefore ? TransitionPage.Outgoing : TransitionPage.Incoming);
            frame.Fill(TransitionFrame.White, isBefore ? t / WhiteFrom : 1 - TransitionEasing.Part(t, WhiteTo, 1 - WhiteTo));
            return;
        }

        var options = (RevealOptions)frame.Options;
        frame.Turn(options.Direction);
        if (options.ThroughBlack)
        {
            frame.Fill(TransitionFrame.Black);
        }
        else
        {
            frame.FillBackground();
        }

        bool isOut = t < 0.5;
        double q = options.ThroughBlack
            ? isOut ? TransitionEasing.Part(t, 0, 0.5) : TransitionEasing.Part(t, 0.49, 0.47)
            : isOut ? TransitionEasing.Part(t, 0, 0.47) : TransitionEasing.Part(t, 0.53, 0.47);

        // Measured for a reveal to the left: the old contents go first at the right and the new ones come first at the left. Through black both are the other way round.
        bool isFromTheRight = isOut != options.ThroughBlack;
        DrawFading(frame, isOut ? TransitionPage.Outgoing : TransitionPage.Incoming, options.ThroughBlack, away =>
        {
            double alpha = SoftReveals.GetAlpha(isFromTheRight ? away : 1 - away, RevealFront, q);
            return isOut ? 1 - alpha : alpha;
        });
    }

    private static void DrawFading(TransitionFrame frame, TransitionPage page, bool withBackground, Func<double, double> alpha)
    {
        DisplayListBuilder mask = frame.Builder.BeginSubList();
        var stops = new GradientStop[FadeSamples + 1];
        for (int i = 0; i <= FadeSamples; i++)
        {
            stops[i] = new GradientStop(i / (float)FadeSamples, new ColorF(1, 1, 1, (float)alpha(i / (double)FadeSamples)));
        }

        mask.FillPath(mask.AddPath(TransitionFrame.Rectangle(0, 0, frame.Width, frame.Height)), mask.AddPaint(new LinearGradientPaint(new PointF(frame.Width, 0), default, GradientStops.Create(stops))));
        frame.Builder.PushLayer(new LayerParams(1, isolated: true, mask: SoftMask.CreateAlpha(mask.EndSubList())));
        if (withBackground)
        {
            frame.Draw(page);
        }
        else
        {
            frame.DrawContent(page);
        }

        frame.Builder.PopLayer();
    }
}
