// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using System.Reflection;
using System.Runtime.InteropServices;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Effects;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Tags;
using PowerSharp.Graphics.Testing;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using Path = PowerSharp.Graphics.Paths.Path;
using TableSet = PowerSharp.Graphics.Resources.DisplayListResources<PowerSharp.Graphics.Paths.Path, PowerSharp.Graphics.Paints.Paint, PowerSharp.Graphics.Paths.StrokeStyle, object, object, PowerSharp.Graphics.SubList, object, object>;

namespace PowerSharp.Fuzz.Raster;

/// <summary>A generated page and the output it is to be rendered at.</summary>
internal sealed record GeneratedScene(DisplayList Page, int Width, int Height, Matrix3x2 DeviceTransform);

/// <summary>The kinds of invalid input that the validator has to reject.</summary>
internal enum InvalidKind
{
    UnmatchedPop,
    UnclosedScope,
    UnknownOpcode,
    DanglingId,
    SubListCycle,
}

/// <summary>A raw command stream with its side tables and resource tables that the validator has to reject.</summary>
internal sealed record InvalidScene(InvalidKind Kind, Command[] Commands, CommandPayloads Payloads, TableSet Resources);

/// <summary>
/// Seeded random display lists for the raster fuzz target (spec 25, TR-RAS-012, T25.15.02). The same seed always gives the same list.
/// Valid lists are built through <see cref="DisplayListBuilder"/> and cover every command, paint kind, stroke option, blend mode,
/// composite operator, soft mask, effect, interpolation and glyph runs on the box-glyph face, with extreme coordinates and sizes.
/// </summary>
internal static class RandomDisplayListGenerator
{
    /// <summary>The largest device coordinate that is generated, in pixels.</summary>
    internal const float Far = 1 << 23;

    /// <summary>The number of layers of a list that nests up to the limit.</summary>
    internal const int DeepNesting = 64;

    /// <summary>The widest output.</summary>
    internal const int Widest = 32768;

    internal static GeneratedScene Generate(int seed)
    {
        var scene = new Scene(new Random(seed));
        return scene.Build(seed);
    }

    internal static InvalidScene GenerateInvalid(int seed)
    {
        var random = new Random(seed);
        var kind = (InvalidKind)(seed % Enum.GetValues<InvalidKind>().Length);

        // A real list gives the side tables, and real commands that refer to them.
        var builder = new DisplayListBuilder(new SizeF(100f, 100f));
        DisplayListBuilder sub = builder.BeginSubList();
        sub.FillPath(sub.AddPath(Square()), sub.AddPaint(new SolidPaint(new ColorF(1f, 0f, 0f, 1f))));
        SubListId id = sub.EndSubList();
        builder.DrawList(id, Matrix3x2.CreateTranslation(1f, 2f));
        DisplayList real = builder.Build();
        Command drawList = real.Commands[0];
        int missing = 1 + random.Next(1000);

        Command[] commands = kind switch
        {
            InvalidKind.UnmatchedPop => [Raw(Pick(random, [Opcode.PopClip, Opcode.PopLayer, Opcode.PopTransform, Opcode.EndTag, Opcode.EndArtifact, Opcode.EndElement]))],
            InvalidKind.UnclosedScope => [Raw(Opcode.PushClip)],
            InvalidKind.UnknownOpcode => [Raw((Opcode)(20 + random.Next(200)))],
            InvalidKind.DanglingId => [Raw(Pick(random, [Opcode.FillPath, Opcode.StrokePath]), missing, missing, missing)],
            _ => [drawList],
        };

        // In the cycle, the only sub-list draws itself.
        ConstructorInfo constructor = typeof(SubList).GetConstructor(
            BindingFlags.Instance | BindingFlags.NonPublic,
            [typeof(Command[]), typeof(CommandPayloads), typeof(int)])!;
        var subList = (SubList)constructor.Invoke([new[] { drawList }, real.Payloads, 1]);
        var resources = new TableSet(
            ResourceTable.Create<PathId, Path>([Square()]),
            ResourceTable.Create<PaintId, Paint>([new SolidPaint(new ColorF(0f, 0f, 0f, 1f))]),
            ResourceTable.Create<StrokeId, StrokeStyle>([new StrokeStyle(1f)]),
            ResourceTable.Create<ImageId, object>([]),
            ResourceTable.Create<GlyphRunId, object>([]),
            ResourceTable.Create<SubListId, SubList>([subList]),
            ResourceTable.Create<LinkId, object>([]),
            ResourceTable.Create<TagId, object>([]));
        return new InvalidScene(kind, commands, real.Payloads, resources);
    }

    private static T Pick<T>(Random random, ReadOnlySpan<T> values)
    {
        return values[random.Next(values.Length)];
    }

    // The 16 bytes of a command (spec 03 section 4.1): opcode, flags, padding and three operands.
    private static Command Raw(Opcode opcode, int operand0 = 0, int operand1 = 0, int operand2 = 0)
    {
        Span<byte> bytes = stackalloc byte[16];
        bytes.Clear();
        bytes[0] = (byte)opcode;
        BitConverter.TryWriteBytes(bytes[4..], operand0);
        BitConverter.TryWriteBytes(bytes[8..], operand1);
        BitConverter.TryWriteBytes(bytes[12..], operand2);
        return MemoryMarshal.Read<Command>(bytes);
    }

    private static Path Square()
    {
        return Polygon([new(0f, 0f), new(10f, 0f), new(10f, 10f), new(0f, 10f)]);
    }

    private static Path Polygon(ReadOnlySpan<Vector2> points)
    {
        PathBuilder path = new PathBuilder().MoveTo(points[0]);
        for (int i = 1; i < points.Length; i++)
        {
            path.LineTo(points[i]);
        }

        return path.Close().ToPath();
    }

    // One valid list being generated.
    private sealed class Scene(Random random)
    {
        private const float Page = 100f;

        private int _commands;

        internal GeneratedScene Build(int seed)
        {
            var builder = new DisplayListBuilder(new SizeF(Page, Page), background: Chance(3) ? Colour() : null);
            if (Chance(50))
            {
                Nest(builder);
            }

            int count = 2 + random.Next(10);
            for (int i = 0; i < count; i++)
            {
                Command(builder, 0);
            }

            DisplayList page = builder.Build();
            (int width, int height) = (seed % 16) switch
            {
                0 => (1, 1),
                1 => (Widest, 1 + random.Next(4)),
                _ => (1 + random.Next(256), 1 + random.Next(256)),
            };

            // Sometimes the page is placed far from the origin or scaled far up, so that coordinates reach ±2^23 device pixels.
            Matrix3x2 device = random.Next(12) switch
            {
                0 => Matrix3x2.CreateTranslation(Chance(2) ? Far : -Far, Chance(2) ? Far : -Far),
                1 => Matrix3x2.CreateScale(Far / Page),
                2 => Matrix3x2.CreateScale(1f / 4096f),
                _ => Matrix3x2.CreateScale(width / Page, height / Page),
            };
            return new GeneratedScene(page, width, height, device);
        }

        private bool Chance(int oneIn)
        {
            return random.Next(oneIn) == 0;
        }

        private float Between(float low, float high)
        {
            return low + ((float)random.NextDouble() * (high - low));
        }

        private float Coordinate()
        {
            return random.Next(20) switch
            {
                0 => Far,
                1 => -Far,
                2 => Between(0f, 1f / 256f),
                _ => Between(-20f, Page + 20f),
            };
        }

        private Vector2 Point()
        {
            return new Vector2(Coordinate(), Coordinate());
        }

        private RectangleF Rectangle()
        {
            return new RectangleF(Between(-10f, Page), Between(-10f, Page), Between(0.001f, Page), Between(0.001f, Page));
        }

        private ColorF Colour()
        {
            return new ColorF((float)random.NextDouble(), (float)random.NextDouble(), (float)random.NextDouble(), Chance(3) ? 1f : (float)random.NextDouble());
        }

        private T Any<T>()
            where T : struct, Enum
        {
            T[] values = Enum.GetValues<T>();
            return values[random.Next(values.Length)];
        }

        private Matrix3x2 Transform()
        {
            return Matrix3x2.CreateScale(Between(0.1f, 3f), Between(0.1f, 3f))
                * Matrix3x2.CreateRotation(Between(-3f, 3f))
                * Matrix3x2.CreateTranslation(Between(-20f, 80f), Between(-20f, 80f));
        }

        private PathId AnyPath(DisplayListBuilder builder)
        {
            if (Chance(10))
            {
                // A path without area.
                Vector2 point = Point();
                return builder.AddPath(Polygon([point, point, point]));
            }

            if (Chance(5))
            {
                PathBuilder path = new PathBuilder().MoveTo(Point());
                path.QuadTo(Point(), Point()).CubicTo(Point(), Point(), Point()).Close();
                return builder.AddPath(path.ToPath());
            }

            var points = new Vector2[3 + random.Next(4)];
            for (int i = 0; i < points.Length; i++)
            {
                points[i] = Point();
            }

            return builder.AddPath(Polygon(points));
        }

        private GradientStops Stops()
        {
            var stops = new GradientStop[2 + random.Next(3)];
            for (int i = 0; i < stops.Length; i++)
            {
                stops[i] = new GradientStop((float)i / (stops.Length - 1), Colour());
            }

            return GradientStops.Create(stops);
        }

        private ImageId Image(DisplayListBuilder builder, int depth)
        {
            var blob = BlobId.Compute(BitConverter.GetBytes(random.Next(8)));
            RectangleF? crop = Chance(4) ? new RectangleF(0.25f, 0.25f, 0.5f, 0.5f) : null;
            if (depth < 2 && Chance(4))
            {
                SubListId content = SubList(builder, depth);
                return builder.AddImage(ImageResource.CreateVector(blob, ImageFormat.Svg, content, new SizeF(Page, Page), crop));
            }

            var size = new Size2I(1 + random.Next(64), 1 + random.Next(64));
            return builder.AddImage(ImageResource.CreateRaster(blob, ImageFormat.Png, size, crop: crop));
        }

        private SubListId SubList(DisplayListBuilder builder, int depth)
        {
            DisplayListBuilder sub = builder.BeginSubList();
            int count = 1 + random.Next(3);
            for (int i = 0; i < count; i++)
            {
                Command(sub, depth + 1);
            }

            return sub.EndSubList();
        }

        private PaintId Paint(DisplayListBuilder builder, int depth)
        {
            ExtendMode extend = Any<ExtendMode>();
            GradientSpace space = Any<GradientSpace>();
            AlphaInterpolation alpha = Any<AlphaInterpolation>();
            Matrix3x2? transform = Chance(3) ? Transform() : null;
            var start = new PointF(Coordinate(), Coordinate());
            var end = new PointF(Coordinate(), Coordinate());
            Paint paint = random.Next(depth < 2 ? 10 : 8) switch
            {
                0 => new SolidPaint(Colour()),
                1 => new LinearGradientPaint(start, end, Stops(), extend, space, alpha, transform),
                2 => new RadialGradientPaint(start, Between(0f, 10f), end, Between(0.001f, Page), Stops(), extend, space, alpha, transform),
                3 => new SweepGradientPaint(start, Between(-7f, 7f), Between(-7f, 7f), Stops(), extend, space, alpha, transform),
                4 => new RectGradientPaint(Rectangle(), Rectangle(), Stops(), space, alpha, transform),
                5 => new ShapeGradientPaint(AnyPath(builder), Rectangle(), Stops(), space, alpha, transform),
                6 => new ImagePaint(Image(builder, 2), Any<ImageTileMode>(), Any<ImageAlignment>(), Between(0.1f, 3f), Between(0.1f, 3f), transform),
                7 => PatternPaint.FromImage(Image(builder, 2), Rectangle(), transform),
                _ => PatternPaint.FromSubList(SubList(builder, depth), Rectangle(), transform),
            };
            return builder.AddPaint(paint);
        }

        private StrokeId Stroke(DisplayListBuilder builder)
        {
            float width = Chance(8) ? 0f : Chance(8) ? Between(0f, 1f / 256f) : Between(0.1f, 20f);
            float[] dashes = Chance(2) ? [] : [Between(0.1f, 10f), Between(0.1f, 10f)];
            return builder.AddStroke(new StrokeStyle(width, Any<StrokeCap>(), Any<StrokeJoin>(), Between(1f, 20f), dashes, Between(-5f, 5f), Chance(2)));
        }

        private GlyphRunId Glyphs(DisplayListBuilder builder)
        {
            int count = 1 + random.Next(4);
            uint[] ids = new uint[count];
            float[] advances = new float[count];
            var clusters = new GlyphCluster[count];
            for (int i = 0; i < count; i++)
            {
                ids[i] = (uint)(1 + random.Next(100));
                advances[i] = Between(0f, 20f);
                clusters[i] = new GlyphCluster(i, 1);
            }

            var run = GlyphRun.Create(
                BoxGlyphFontFace.Default,
                Between(1f, 40f),
                ids,
                GlyphPositions.FromAdvances(advances),
                new PointF(Between(0f, Page), Between(0f, Page)),
                GlyphOrientation.Horizontal,
                0,
                null,
                new string('x', count),
                clusters);
            return builder.AddGlyphRun(run);
        }

        private Effect Effect(DisplayListBuilder builder, int depth)
        {
            // Radii reach the clamp limit and beyond.
            float radius = Chance(8) ? 1000f : Chance(8) ? 100000f : Between(0f, 10f);
            float distance = Between(0f, 20f);
            float direction = Between(-7f, 7f);
            return random.Next(7) switch
            {
                0 => new BlurEffect(radius, Chance(2)),
                1 => new FillOverlayEffect(Paint(builder, depth + 2), Any<BlendMode>()),
                2 => new GlowEffect(Colour(), radius),
                3 => new InnerShadowEffect(Colour(), radius, distance, direction),
                4 => new OuterShadowEffect(Colour(), radius, distance, direction, Between(0.5f, 2f), Between(-2f, 2f), Between(-0.5f, 0.5f), Between(-0.5f, 0.5f), Any<EffectAlignment>(), Chance(2)),
                5 => new ReflectionEffect(radius, (float)random.NextDouble(), (float)random.NextDouble(), 0f, 1f, distance, direction, Between(-7f, 7f), 1f, -1f, 0f, 0f, Any<EffectAlignment>(), Chance(2)),
                _ => new SoftEdgeEffect(radius),
            };
        }

        private LayerParams Layer(DisplayListBuilder builder, int depth)
        {
            SoftMask? mask = null;
            if (depth < 2 && Chance(6))
            {
                SubListId content = SubList(builder, depth);
                byte[] table = new byte[Chance(2) ? 256 : 0];
                random.NextBytes(table);
                mask = Chance(2) ? SoftMask.CreateAlpha(content, table) : SoftMask.CreateLuminosity(content, Colour(), table);
            }

            EffectStack? effects = Chance(4) ? EffectStack.Create(Effect(builder, depth), Effect(builder, depth)) : null;
            return new LayerParams(
                Chance(3) ? 1f : (float)random.NextDouble(),
                Any<BlendMode>(),
                Chance(2),
                Chance(6) ? AnyPath(builder) : null,
                mask,
                effects,
                Chance(3) ? Rectangle() : null,
                Chance(3) ? Any<CompositeOperator>() : CompositeOperator.SourceOver);
        }

        // Layers and transforms up to the depth limit around one fill.
        private void Nest(DisplayListBuilder builder)
        {
            for (int i = 0; i < DeepNesting; i++)
            {
                builder.PushLayer(new LayerParams(0.99f, bounds: new RectangleF(0f, 0f, 20f, 20f)));
                builder.PushTransform(Matrix3x2.CreateTranslation(0.001f, 0.001f));
            }

            builder.FillPath(builder.AddPath(Square()), builder.AddPaint(new SolidPaint(Colour())));
            builder.CloseScopesTo(0);
        }

        // One command, or one scope with commands inside it.
        private void Command(DisplayListBuilder builder, int depth)
        {
            // A budget keeps a list small whatever the dice say.
            bool leaf = depth >= 3 || ++_commands > 40;
            switch (random.Next(leaf ? 5 : 13))
            {
                case 0:
                    builder.FillPath(AnyPath(builder), Paint(builder, depth), Any<FillRule>());
                    break;
                case 1:
                    builder.StrokePath(AnyPath(builder), Stroke(builder), Paint(builder, depth));
                    break;
                case 2:
                    builder.DrawImage(
                        Image(builder, depth),
                        Matrix3x2.CreateScale(Between(0.5f, 60f), Between(0.5f, 60f)) * Transform(),
                        Chance(2) ? new RectangleF(0f, 0f, 1f, 1f) : new RectangleF(0.1f, 0.2f, 0.5f, 0.6f),
                        Any<ImageInterpolation>(),
                        Chance(2) ? 1f : (float)random.NextDouble());
                    break;
                case 3:
                    {
                        PaintId? fill = Chance(3) ? null : Paint(builder, depth);
                        bool stroked = Chance(3);
                        builder.DrawGlyphRun(Glyphs(builder), fill, stroked ? Stroke(builder) : null, stroked ? Paint(builder, depth) : null);
                        break;
                    }

                case 4:
                    builder.Link(AnyPath(builder), builder.AddLink("https://example.com/"));
                    break;
                case 5:
                    Scoped(builder, builder.Transform(Transform()), depth);
                    break;
                case 6:
                    Scoped(builder, builder.Clip(AnyPath(builder), Any<FillRule>(), Chance(2)), depth);
                    break;
                case 7:
                    Scoped(builder, builder.ClipGlyphs(Glyphs(builder)), depth);
                    break;
                case 8:
                    Scoped(builder, builder.Layer(Layer(builder, depth)), depth);
                    break;
                case 9:
                    Scoped(builder, builder.Tag(builder.AddTag(new StructureTag(Any<StructureRole>()))), depth);
                    break;
                case 10:
                    Scoped(builder, builder.Artifact(Any<ArtifactKind>()), depth);
                    break;
                case 11:
                    Scoped(builder, builder.Element("s" + random.Next(100).ToString(System.Globalization.CultureInfo.InvariantCulture)), depth);
                    break;
                default:
                    builder.DrawList(SubList(builder, depth), Chance(2) ? Transform() : null);
                    break;
            }
        }

        private void Scoped(DisplayListBuilder builder, BuilderScope scope, int depth)
        {
            using (scope)
            {
                int count = 1 + random.Next(3);
                for (int i = 0; i < count; i++)
                {
                    Command(builder, depth + 1);
                }
            }
        }
    }
}
