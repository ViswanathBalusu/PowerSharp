// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Threading;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Backends;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing.Fonts;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Rendering.Tests.Text;

/// <summary>A slide with one line of text of 100 points in the <see cref="ColorTestFont"/>, whose glyphs are squares of 100 points; pixels are points.</summary>
internal sealed class ColorGlyphScene : IDisposable
{
    /// <summary>The character of glyph 4, which has no outline.</summary>
    internal const string Blank = "\U0001F600";

    /// <summary>The character of glyph 5, whose outline is a square.</summary>
    internal const string Square = "\U0001F601";

    private readonly FontProvider _fonts;
    private readonly TestSceneEnvironment _scene;
    private readonly RenderSession _session;
    private readonly RasterIsland _pixels;

    internal ColorGlyphScene(string text, (string Tag, byte[] Data)[] tables, ColorGlyphMode mode = ColorGlyphMode.PowerPoint, Action<RunProperties>? format = null)
    {
        _fonts = FontProvider.Create(new FontOptions { Sources = new FontSources { IncludeSystemFonts = false } })
            .WithDocumentFonts(FontFace.Load(ColorTestFont.Create(tables)));
        _scene = new TestSceneEnvironment(slides: 1) { Fonts = _fonts };
        AutoShape shape = _scene.Presentation.Slides[0].Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, TestSceneEnvironment.Box(0, 0, 600, 300), "text");
        shape.Format.Fill = Fill.None;
        shape.Format.Line = new LineProperties(fill: Fill.None);
        TextBodyProperties body = shape.TextBody!.Properties;
        body.InsetLeft = body.InsetTop = body.InsetRight = body.InsetBottom = Length.Zero;
        shape.TextBody.Paragraphs[0].RemoveItemAt(0);
        var font = new TextFont("Color Test");
        var properties = new RunProperties
        {
            Language = "en-US",
            Size = Length.FromPoints(100),
            Latin = font,
            EastAsian = font,
            ComplexScript = font,
            Symbol = font,
            Fill = Fill.Solid(ColorSpec.FromSrgb(0, 0, 0)),
        };
        format?.Invoke(properties);
        _ = shape.TextBody.Paragraphs[0].AppendRun(text, properties);
        _session = _scene.NewSession(new RenderOptions { ColorGlyphs = mode });
        Page = _session.BuildPage(_session.GetPages(PageSelection.AllSlides)[0]);
        Runs = [.. Page.Commands(Opcode.DrawGlyphRun).Select(command => command.AsDrawGlyphRun(Page.DisplayList.Payloads))];
        Origin = Run(0).Origin;
        var backend = new ManagedRasterBackend(new RasterBackendOptions { ImageMaterializer = _session.ImageMaterializer });
        _pixels = backend.Render(IslandRequest.ForPage(Page.DisplayList, new RectangleF(0, 0, 600, 300), 72), CancellationToken.None);
    }

    /// <summary>Gets the page.</summary>
    internal ScenePage Page { get; }

    /// <summary>Gets the commands that draw glyph runs.</summary>
    internal DrawGlyphRunView[] Runs { get; }

    /// <summary>Gets the origin of the first glyph.</summary>
    internal PointF Origin { get; }

    /// <summary>Gets the codes of the diagnostics.</summary>
    internal string[] Codes => [.. _scene.Sink.Codes];

    internal GlyphRun Run(int index)
    {
        return (GlyphRun)Page.DisplayList.Resources.GlyphRuns[Runs[index].GlyphRun];
    }

    /// <summary>Gets the pixel at a point of the glyph square: 0, 0 is its lower left corner and 100, 100 the upper right one.</summary>
    internal (int R, int G, int B) At(int x, int y)
    {
        int column = (int)MathF.Round(Origin.X) + x;
        int row = (int)MathF.Round(Origin.Y) - y;
        ReadOnlySpan<byte> pixel = _pixels.Image.Pixels.Slice((row * _pixels.Image.Stride) + (column * 4), 4);
        return (pixel[0], pixel[1], pixel[2]);
    }

    public void Dispose()
    {
        _pixels.Dispose();
        _session.Dispose();
        _scene.Dispose();
        _fonts.Dispose();
    }
}
