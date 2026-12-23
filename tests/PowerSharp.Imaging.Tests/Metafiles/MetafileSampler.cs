// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Text;
using PowerSharp.Imaging.Metafiles;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;

using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Imaging.Tests.Metafiles;

/// <summary>
/// Plays a metafile and tells the color of single points of the result, without a rasterizer: each command is asked whether it covers the point.
/// Glyphs are not painted; they are read from <see cref="Runs"/>.
/// </summary>
internal sealed class MetafileSampler : IDisposable
{
    private readonly BlobStore _blobs = new();
    private readonly ImageMaterializer _materializer;
    private readonly Dictionary<ImageId, MaterializedImage> _images = [];

    internal MetafileSampler(byte[] data, MetafileRecordPreference preference = default, ImageLimits? limits = null, bool withFonts = false, SizeF? pixelSize = null)
    {
        _materializer = new ImageMaterializer(new ImageMaterializerOptions { Blobs = _blobs });
        var options = new MetafileOptions
        {
            Blobs = _blobs,
            Diagnostics = Sink,
            Preference = preference,
            Fonts = withFonts ? TestFonts.Provider : null,

            // A pixel of the output is one of the reference device, unless a test sets another size.
            PixelSize = pixelSize ?? new SizeF(EmfBuilder.PointsPerPixel, EmfBuilder.PointsPerPixel),
        };
        Image = MetafileInterpreter.Interpret(data, limits is null ? options : options with { Limits = limits }, CancellationToken.None);
    }

    internal CollectingDiagnosticsSink Sink { get; } = new();

    internal VectorImage Image { get; }

    internal string[] Codes => [.. Sink.Diagnostics.Select(d => d.Code.ToString())];

    /// <summary>Gets the glyph runs with the matrix from their space to pixels of the reference device.</summary>
    internal List<(GlyphRun Run, Matrix3x2 Matrix)> Runs
    {
        get
        {
            var runs = new List<(GlyphRun, Matrix3x2)>();
            Collect(Image.Content.Commands, Image.Content.Payloads, Matrix3x2.CreateScale(1 / EmfBuilder.PointsPerPixel), runs);
            return runs;
        }
    }

    private DisplayListResources<Path, Paint, StrokeStyle, object, object, SubList, object, object> Resources => Image.Content.Resources;

    public void Dispose()
    {
        foreach (MaterializedImage image in _images.Values)
        {
            image.Dispose();
        }

        _blobs.Dispose();
    }

    /// <summary>Gets the color at a point in pixels of the reference device over white, as RRGGBB.</summary>
    internal string At(float x, float y)
    {
        Vector4 c = Sample(new Vector2(x, y) * EmfBuilder.PointsPerPixel);
        c += new Vector4(1 - c.W);
        return string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{Byte(c.X):X2}{Byte(c.Y):X2}{Byte(c.Z):X2}");
    }

    /// <summary>Gets the opacity at a point in pixels of the reference device.</summary>
    internal float AlphaAt(float x, float y)
    {
        return Sample(new Vector2(x, y) * EmfBuilder.PointsPerPixel).W;
    }

    private static int Byte(float value)
    {
        return (int)MathF.Round(Math.Clamp(value, 0, 1) * 255);
    }

    private Vector4 Sample(Vector2 point)
    {
        return Play(Image.Content.Commands, Image.Content.Payloads, point, default);
    }

    // Colors are multiplied by their opacity.
    private Vector4 Play(ReadOnlySpan<Command> commands, CommandPayloads payloads, Vector2 point, Vector4 start)
    {
        Vector4 current = start;
        var points = new Stack<Vector2>();
        var clips = new Stack<bool>();
        var layers = new Stack<(Vector4 Below, LayerParams Parameters, Vector2 Point)>();
        bool visible = true;
        foreach (Command command in commands)
        {
            switch (command.Opcode)
            {
                case Opcode.PushTransform:
                    points.Push(point);
                    point = Inverse(point, command.AsPushTransform(payloads).Transform);
                    break;
                case Opcode.PopTransform:
                    point = points.Pop();
                    break;
                case Opcode.PushClip:
                    clips.Push(visible);
                    PushClipView clip = command.AsPushClip();
                    visible = visible && HitTester.ContainsPoint(Resources.Paths[clip.Path], point, clip.FillRule, 0.001f);
                    break;
                case Opcode.PopClip:
                    visible = clips.Pop();
                    break;
                case Opcode.PushLayer:
                    layers.Push((current, command.AsPushLayer(payloads).Parameters, point));
                    current = default;
                    break;
                case Opcode.PopLayer:
                    (Vector4 below, LayerParams parameters, Vector2 at) = layers.Pop();
                    current = Blend(below, current * (parameters.Opacity * Mask(parameters, at)), parameters.Blend);
                    break;
                case Opcode.FillPath when visible:
                    FillPathView fill = command.AsFillPath();
                    if (HitTester.ContainsPoint(Resources.Paths[fill.Path], point, fill.FillRule, 0.001f))
                    {
                        current = Over(current, Resources.Paints[fill.Paint] is ImagePaint tiles ? TilesAt(tiles, Resources.Paths[fill.Path], point) : PaintAt(Resources.Paints[fill.Paint], point));
                    }

                    break;
                case Opcode.StrokePath when visible:
                    StrokePathView stroke = command.AsStrokePath();
                    StrokeStyle style = Resources.Strokes[stroke.Stroke];
                    bool isHit = style.IsHairline
                        ? HitTester.IsOnStroke(Resources.Paths[stroke.Path], style, point, 0.001f)
                        : HitTester.ContainsPoint(Stroker.Stroke(Resources.Paths[stroke.Path], style, Matrix3x2.Identity, 0.001f), point, FillRule.NonZero, 0.001f);
                    if (isHit)
                    {
                        current = Over(current, PaintAt(Resources.Paints[stroke.Paint], point));
                    }

                    break;
                case Opcode.DrawImage when visible:
                    DrawImageView draw = command.AsDrawImage(payloads);
                    Vector2 unit = Inverse(point, draw.Transform);
                    if (unit.X is >= 0 and < 1 && unit.Y is >= 0 and < 1)
                    {
                        RectangleF source = draw.SourceRect;
                        current = Over(current, ImageAt(draw.Image, new Vector2(source.X + (unit.X * source.Width), source.Y + (unit.Y * source.Height))) * draw.Opacity);
                    }

                    break;
                case Opcode.DrawList when visible:
                    DrawListView list = command.AsDrawList(payloads);
                    SubList content = Resources.SubLists[list.SubList];
                    current = Play(content.Commands, content.Payloads, Inverse(point, list.Transform), current);
                    break;
                default:
                    break;
            }
        }

        return current;
    }

    private float Mask(LayerParams parameters, Vector2 point)
    {
        if (parameters.Mask is not { } mask)
        {
            return 1;
        }

        Assert.AreEqual(SoftMaskKind.Luminosity, mask.Kind);
        SubList content = Resources.SubLists[mask.SubList];
        return Play(content.Commands, content.Payloads, point, new Vector4(0, 0, 0, 1)).X;
    }

    // The first tile is at the corner of what is filled, and the next ones are mirrored as the tile mode says.
    private Vector4 TilesAt(ImagePaint paint, Path path, Vector2 point)
    {
        Assert.AreEqual(ImageAlignment.TopLeft, paint.Alignment);
        Size2I size = ((ImageResource)Resources.Images[paint.Image]).PixelSize;
        RectangleF bounds = path.Bounds;
        Vector2 one = Inverse(new Vector2(bounds.X, bounds.Y), paint.Transform);
        Vector2 other = Inverse(new Vector2(bounds.Right, bounds.Bottom), paint.Transform);
        Vector2 tile = (Inverse(point, paint.Transform) - Vector2.Min(one, other)) / (new Vector2(size.Width * paint.ScaleX, size.Height * paint.ScaleY) * 0.75f);
        var index = new Vector2(MathF.Floor(tile.X), MathF.Floor(tile.Y));
        Vector2 at = tile - index;
        bool flipX = paint.TileMode is ImageTileMode.FlipX or ImageTileMode.FlipXY && index.X % 2 != 0;
        bool flipY = paint.TileMode is ImageTileMode.FlipY or ImageTileMode.FlipXY && index.Y % 2 != 0;
        return ImageAt(paint.Image, new Vector2(flipX ? 1 - at.X : at.X, flipY ? 1 - at.Y : at.Y));
    }

    private Vector4 PaintAt(Paint paint, Vector2 point)
    {
        switch (paint)
        {
            case SolidPaint solid:
                return Premultiply(solid.Color);
            case LinearGradientPaint linear:
                Vector2 local = Inverse(point, linear.Transform);
                var start = new Vector2(linear.Start.X, linear.Start.Y);
                Vector2 direction = new Vector2(linear.End.X, linear.End.Y) - start;
                float t = Vector2.Dot(local - start, direction) / direction.LengthSquared();
                t = linear.Extend switch
                {
                    ExtendMode.Repeat => t - MathF.Floor(t),
                    ExtendMode.Reflect => 1 - MathF.Abs(t - (2 * MathF.Floor(t / 2)) - 1),
                    _ => Math.Clamp(t, 0, 1),
                };
                return StopAt(linear.Stops, t);
            case PatternPaint pattern:
                Vector2 tile = Inverse(point, pattern.Transform);
                RectangleF box = pattern.TileRect;
                float u = (tile.X - box.X) / box.Width;
                float v = (tile.Y - box.Y) / box.Height;
                u -= MathF.Floor(u);
                v -= MathF.Floor(v);
                if (pattern.TileImage is { } image)
                {
                    return ImageAt(image, new Vector2(u, v));
                }

                SubList content = Resources.SubLists[pattern.TileSubList!.Value];
                return Play(content.Commands, content.Payloads, new Vector2(box.X + (u * box.Width), box.Y + (v * box.Height)), default);
            default:
                Assert.Fail("Paint " + paint.Kind);
                return default;
        }
    }

    private static Vector4 StopAt(GradientStops stops, float t)
    {
        GradientStop before = stops[0];
        foreach (int i in Enumerable.Range(1, stops.Count - 1))
        {
            GradientStop after = stops[i];
            if (t <= after.Offset)
            {
                float part = after.Offset > before.Offset ? Math.Clamp((t - before.Offset) / (after.Offset - before.Offset), 0, 1) : 0;
                return Vector4.Lerp(Premultiply(before.Color), Premultiply(after.Color), part);
            }

            before = after;
        }

        return Premultiply(before.Color);
    }

    private Vector4 ImageAt(ImageId id, Vector2 unit)
    {
        var resource = (ImageResource)Resources.Images[id];
        if (!_images.TryGetValue(id, out MaterializedImage? pixels))
        {
            pixels = _materializer.Materialize(resource, resource.PixelSize, CancellationToken.None);
            _images.Add(id, pixels);
        }

        Size2I size = pixels.Size;
        int x = Math.Clamp((int)(unit.X * size.Width), 0, size.Width - 1);
        int y = Math.Clamp((int)(unit.Y * size.Height), 0, size.Height - 1);
        ReadOnlySpan<byte> p = pixels.Pixels.Slice((y * pixels.Stride) + (x * 4), 4);
        return new Vector4(p[0], p[1], p[2], p[3]) / 255f;
    }

    private static Vector4 Premultiply(ColorF color)
    {
        return new Vector4(color.R * color.A, color.G * color.A, color.B * color.A, color.A);
    }

    private static Vector4 Over(Vector4 below, Vector4 above)
    {
        return above + (below * (1 - above.W));
    }

    // Compositing and Blending Level 1, sections 9.1 and 10, with colors multiplied by their opacity.
    private static Vector4 Blend(Vector4 below, Vector4 above, BlendMode mode)
    {
        Vector4 mixed = mode switch
        {
            BlendMode.Normal => above * below.W,
            BlendMode.Multiply => above * below,
            BlendMode.Screen => (above * below.W) + (below * above.W) - (above * below),
            BlendMode.Difference => Vector4.Abs((above * below.W) - (below * above.W)),
            BlendMode.Lighten => Vector4.Max(above * below.W, below * above.W),
            _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, null),
        };
        Vector4 result = (above * (1 - below.W)) + (below * (1 - above.W)) + mixed;
        result.W = above.W + (below.W * (1 - above.W));
        return result;
    }

    private static Vector2 Inverse(Vector2 point, Matrix3x2 matrix)
    {
        return Matrix3x2.Invert(matrix, out Matrix3x2 inverse) ? Vector2.Transform(point, inverse) : new Vector2(float.NaN);
    }

    private void Collect(ReadOnlySpan<Command> commands, CommandPayloads payloads, Matrix3x2 matrix, List<(GlyphRun Run, Matrix3x2 Matrix)> runs)
    {
        var saved = new Stack<Matrix3x2>();
        foreach (Command command in commands)
        {
            switch (command.Opcode)
            {
                case Opcode.PushTransform:
                    saved.Push(matrix);
                    matrix = command.AsPushTransform(payloads).Transform * matrix;
                    break;
                case Opcode.PopTransform:
                    matrix = saved.Pop();
                    break;
                case Opcode.DrawGlyphRun:
                    runs.Add(((GlyphRun)Resources.GlyphRuns[command.AsDrawGlyphRun(payloads).GlyphRun], matrix));
                    break;
                case Opcode.DrawList:
                    DrawListView list = command.AsDrawList(payloads);
                    SubList content = Resources.SubLists[list.SubList];
                    Collect(content.Commands, content.Payloads, list.Transform * matrix, runs);
                    break;
                default:
                    break;
            }
        }
    }
}
