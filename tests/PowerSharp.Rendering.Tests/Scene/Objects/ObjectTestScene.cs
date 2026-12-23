// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Commands;
using PowerSharp.Objects;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes;

namespace PowerSharp.Rendering.Tests.Scene.Objects;

// What the tests of the object drawings share.
internal static class ObjectTestScene
{
    public static readonly Uri Link = new("https://example.invalid/object.bin");

    public static PictureFill Picture(TestSceneEnvironment scene)
    {
        return new PictureFill(new Blip(PowerSharp.Rendering.Tests.Scene.Pictures.PictureScene.AddImage(scene)));
    }

    public static int Count(ScenePage page, Opcode opcode)
    {
        return page.DisplayList.Commands.ToArray().Count(command => command.Opcode == opcode);
    }

    public static InkBrush Brush(double widthPoints = 2, bool highlighter = false, InkTip tip = InkTip.Ellipse, InkEffect effect = InkEffect.None, bool curve = false)
    {
        var width = Length.FromPoints(widthPoints);
        return new InkBrush(null, ColorSpec.FromHex("FF0000"), width, width, tip, new Ratio(0), highlighter, false, curve, true, effect, null);
    }

    public static InkTrace Trace(InkBrush brush, params (double X, double Y, float? Pressure)[] points)
    {
        return new InkTrace(null, brush, [.. points.Select(static p => new InkPoint(Length.FromPoints(p.X), Length.FromPoints(p.Y), p.Pressure, null))], null, null);
    }
}
