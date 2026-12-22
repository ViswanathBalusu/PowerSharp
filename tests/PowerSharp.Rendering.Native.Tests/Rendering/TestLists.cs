// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Testing;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Rendering.Native.Tests.Rendering;

/// <summary>Small display lists for the binding tests.</summary>
internal static class TestLists
{
    /// <summary>One image and one glyph run with the glyphs 1, 2, 1.</summary>
    public static DisplayList ImageAndGlyphs()
    {
        var builder = new DisplayListBuilder(new SizeF(100f, 100f));
        ImageId image = builder.AddImage(ImageResource.CreateRaster(BlobId.Compute(Encoding.UTF8.GetBytes("picture")), ImageFormat.Png, new Size2I(8, 8), 96f, 96f));
        builder.DrawImage(image, System.Numerics.Matrix3x2.CreateScale(50f), new RectangleF(0f, 0f, 1f, 1f), ImageInterpolation.Bilinear, 1f);
        var run = GlyphRun.Create(
            BoxGlyphFontFace.Default,
            12f,
            [1u, 2u, 1u],
            GlyphPositions.FromAdvances([6f, 6f, 6f]),
            new PointF(10f, 80f),
            GlyphOrientation.Horizontal,
            0,
            "en-US",
            "aba",
            [new GlyphCluster(0, 1), new GlyphCluster(1, 1), new GlyphCluster(2, 1)]);
        builder.DrawGlyphRun(builder.AddGlyphRun(run), builder.AddPaint(new SolidPaint(new ColorF(0f, 0f, 0f, 1f))));
        return builder.Build();
    }
}
