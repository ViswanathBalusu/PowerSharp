// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Graphics.Tests.Building;

// Builders and resources shared by the builder tests. The builder issues IDs for what it is given, so a test that draws something
// first adds what it draws.
internal static class BuilderFixtures
{
    internal static readonly SizeF Page = new(960f, 540f);

    internal static readonly Path Triangle = new PathBuilder().MoveTo(new Vector2(0f, 0f)).LineTo(new Vector2(10f, 0f)).LineTo(new Vector2(0f, 10f)).Close().ToPath();

    internal static readonly Path Square = new PathBuilder().MoveTo(new Vector2(0f, 0f)).LineTo(new Vector2(8f, 0f)).LineTo(new Vector2(8f, 8f)).LineTo(new Vector2(0f, 8f)).Close().ToPath();

    internal static readonly Paint Red = new SolidPaint(new ColorF(1f, 0f, 0f, 1f));

    internal static readonly Paint Blue = new SolidPaint(new ColorF(0f, 0f, 1f, 1f));

    internal static readonly StrokeStyle Thin = new(1f);

    // A builder whose resource tables already hold the IDs that scope tests refer to by number: paths 0 and 1, glyph runs 0 to 3 and
    // tags 0 to 2.
    internal static DisplayListBuilder NewBuilder()
    {
        var builder = new DisplayListBuilder(Page);
        builder.AddPath(Triangle);
        builder.AddPath(Square);
        for (int i = 0; i < 4; i++)
        {
            builder.AddGlyphRun(new object());
        }

        for (int i = 0; i < 3; i++)
        {
            builder.AddTag(new object());
        }

        return builder;
    }
}
