// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using System.Reflection;
using System.Threading;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Testing;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster.Execution;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Tests.Raster.Images;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-RAS-177")]
public sealed class VectorImageDrawerTests
{
    private const int Size = 32;

    // A rotated placement, so that the edges are antialiased.
    private static readonly Matrix3x2 s_matrix = new(20f, 6f, -5f, 18f, 8f, 3f);

    // The intrinsic space is 10 x 10: a red square in the top-left quarter and a half-transparent blue one over its middle that
    // reaches outside the space.
    private static ImageResource AddVector(DisplayListBuilder builder, out SubListId content)
    {
        DisplayListBuilder sub = builder.BeginSubList();
        PathId red = sub.AddPath(Box(0f, 0f, 5f, 5f));
        PathId blue = sub.AddPath(Box(3f, 3f, 14f, 9f));
        sub.FillPath(red, sub.AddPaint(new SolidPaint(new ColorF(1f, 0f, 0f, 1f))));
        sub.FillPath(blue, sub.AddPaint(new SolidPaint(new ColorF(0f, 0f, 1f, 128f / 255f))));
        content = sub.EndSubList();
        return ImageResource.CreateVector(BlobId.Compute("vector"u8), ImageFormat.Svg, content, new SizeF(10f, 10f));
    }

    private static Path Box(float left, float top, float right, float bottom)
    {
        return new PathBuilder().MoveTo(new Vector2(left, top)).LineTo(new Vector2(right, top)).LineTo(new Vector2(right, bottom)).LineTo(new Vector2(left, bottom)).Close().ToPath();
    }

    private static byte[] Draw(RectangleF source, float opacity, out int calls)
    {
        using var budget = new ResourceBudget(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()), CancellationToken.None);
        var materializer = new FakeImageMaterializer(budget.Buffers);
        byte[] pixels = ImageTestSupport.Render(
            ImageTestSupport.Page(Size, b =>
            {
                ImageId id = b.AddImage(AddVector(b, out _));
                b.DrawImage(id, s_matrix, source, ImageInterpolation.Bilinear, opacity);
            }),
            Size,
            materializer);
        calls = materializer.CallCount;
        return pixels;
    }

    private static byte[] Equivalent(RectangleF source, float opacity)
    {
        return ImageTestSupport.Render(
            ImageTestSupport.Page(Size, b =>
            {
                ImageResource image = AddVector(b, out SubListId content);
                var corners = new PathBuilder()
                    .MoveTo(Vector2.Transform(Vector2.Zero, s_matrix))
                    .LineTo(Vector2.Transform(Vector2.UnitX, s_matrix))
                    .LineTo(Vector2.Transform(Vector2.One, s_matrix))
                    .LineTo(Vector2.Transform(Vector2.UnitY, s_matrix))
                    .Close()
                    .ToPath();
                using (b.Clip(b.AddPath(corners)))
                {
                    if (opacity < 1f)
                    {
                        using (b.Layer(new LayerParams(opacity, isolated: true, bounds: corners.Bounds)))
                        {
                            b.DrawList(content, VectorImage.DestinationTransform(image, s_matrix, source));
                        }
                    }
                    else
                    {
                        b.DrawList(content, VectorImage.DestinationTransform(image, s_matrix, source));
                    }
                }
            }),
            Size,
            null);
    }

    [TestMethod]
    [DataRow(1f, 1f)]
    [DataRow(0.5f, 1f)]
    [DataRow(1f, 0.5f)]
    public void AVectorImageIsTheClippedDrawListOfItsContent(float fraction, float opacity)
    {
        var source = new RectangleF(0f, 0f, fraction, fraction);
        byte[] image = Draw(source, opacity, out int calls);
        Assert.IsTrue(image.AsSpan().IndexOfAnyExcept((byte)0) >= 0);
        CollectionAssert.AreEqual(Equivalent(source, opacity), image);
        Assert.AreEqual(0, calls);
    }

    [TestMethod]
    public void ACropToTheTopLeftQuarter_ShowsItOverTheWholeDestination()
    {
        // The quarter is red with the blue square over its lower right part; the centre of the destination is at (2.5, 2.5): red.
        byte[] pixels = Draw(new RectangleF(0f, 0f, 0.5f, 0.5f), 1f, out _);
        var centre = Vector2.Transform(new Vector2(0.4f, 0.4f), s_matrix);
        Assert.AreEqual((255, 0, 0, 255), ImageTestSupport.Pixel(pixels, Size, (int)centre.X, (int)centre.Y));
    }

    [TestMethod]
    public void AVectorImageThatDrawsItself_IsRejectedAsACycle()
    {
        // A real DrawImage command of image 0, put into sub-list 0, which is the content of that image.
        var builder = new DisplayListBuilder(new SizeF(8f, 8f));
        ImageResource image = AddVector(builder, out _);
        builder.DrawImage(builder.AddImage(image), Matrix3x2.CreateScale(8f), ImageTestSupport.Whole);
        DisplayList page = builder.Build();
        ReadOnlySpan<Command> commands = page.Commands;
        var subList = (SubList)typeof(SubList)
            .GetConstructor(BindingFlags.Instance | BindingFlags.NonPublic, [typeof(Command[]), typeof(CommandPayloads), typeof(int)])!
            .Invoke([commands.ToArray(), page.Payloads, 1]);
        var tables = new DisplayListResources<Path, Paint, StrokeStyle, object, object, SubList, object, object>(
            ResourceTable.Create<PathId, Path>([]),
            ResourceTable.Create<PaintId, Paint>([]),
            ResourceTable.Create<StrokeId, StrokeStyle>([]),
            ResourceTable.Create<ImageId, object>([image]),
            ResourceTable.Create<GlyphRunId, object>([]),
            ResourceTable.Create<SubListId, SubList>([subList]),
            ResourceTable.Create<LinkId, object>([]),
            ResourceTable.Create<TagId, object>([]));
        Command[] outer = commands.ToArray();

        ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() => DisplayListValidator.Validate(outer, page.Payloads, tables));
        Assert.Contains("cycle", exception.Message);
    }
}
