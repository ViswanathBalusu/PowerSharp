// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO.Hashing;
using System.Numerics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Testing;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Graphics.Tests.Building;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DLS-011")]
[Requirement("FR-DLS-014")]
public sealed class InterningTests
{
    private static readonly BlobId s_blob = BlobId.Compute("interned image"u8);

    private static DisplayListBuilder NewBuilder(ResourceLimits? limits = null)
    {
        return new DisplayListBuilder(BuilderFixtures.Page, limits: limits);
    }

    private static Path Segment(float x0, float y0, float x1, float y1)
    {
        return new PathBuilder().MoveTo(new Vector2(x0, y0)).LineTo(new Vector2(x1, y1)).ToPath();
    }

    private static Path Triangle()
    {
        return new PathBuilder().MoveTo(new Vector2(0f, 0f)).LineTo(new Vector2(10f, 0f)).LineTo(new Vector2(0f, 10f)).Close().ToPath();
    }

    private static GradientStops Stops()
    {
        return GradientStops.Create([new GradientStop(0f, new ColorF(1f, 0f, 0f, 1f)), new GradientStop(1f, new ColorF(0f, 0f, 1f, 1f))]);
    }

    private static GlyphRun Run(string text = "Hi", IFontFaceRef? face = null)
    {
        return GlyphRun.Create(
            face ?? BoxGlyphFontFace.Default,
            12f,
            [43u, 76u],
            GlyphPositions.FromAdvances([7.2f, 3.6f]),
            new PointF(72f, 100f),
            GlyphOrientation.Horizontal,
            0,
            "en-US",
            text,
            [new GlyphCluster(0, 1), new GlyphCluster(1, 1)]);
    }

    private static ImageResource Image(RectangleF? crop = null)
    {
        return ImageResource.CreateRaster(s_blob, ImageFormat.Png, new Size2I(640, 480), 96f, 96f, crop: crop);
    }

    // ------------------------------------------------------------------ paths

    [TestMethod]
    public void IdenticalPaths_ShareAnId()
    {
        DisplayListBuilder builder = NewBuilder();

        PathId first = builder.AddPath(Triangle());
        PathId second = builder.AddPath(Triangle());

        Assert.AreEqual(first, second);
        Assert.AreEqual(1, builder.Build().Resources.PathCount);
    }

    [TestMethod]
    public void PositiveAndNegativeZero_AreDifferentPaths()
    {
        DisplayListBuilder builder = NewBuilder();

        PathId positive = builder.AddPath(Segment(0f, 0f, 10f, 0f));
        PathId negative = builder.AddPath(Segment(-0f, 0f, 10f, 0f));

        Assert.AreNotEqual(positive, negative);
        Assert.AreEqual(2, builder.Build().Resources.PathCount);
    }

    [TestMethod]
    public void TenThousandDistinctPaths_GetDistinctIdsInFirstUseOrder()
    {
        DisplayListBuilder builder = NewBuilder();
        for (int i = 0; i < 10_000; i++)
        {
            Assert.AreEqual(new PathId(i), builder.AddPath(Segment(i, 0f, i, 1f)));
        }

        // Adding them again in another order finds every one.
        for (int i = 9_999; i >= 0; i--)
        {
            Assert.AreEqual(new PathId(i), builder.AddPath(Segment(i, 0f, i, 1f)));
        }

        Assert.AreEqual(10_000, builder.Build().Resources.PathCount);
    }

    [TestMethod]
    public void PathsThatDifferOnlyInVerbs_AreDifferent()
    {
        DisplayListBuilder builder = NewBuilder();
        var open = new PathBuilder().MoveTo(new Vector2(0f, 0f)).LineTo(new Vector2(5f, 5f)).ToPath();
        var closed = new PathBuilder().MoveTo(new Vector2(0f, 0f)).LineTo(new Vector2(5f, 5f)).Close().ToPath();

        Assert.AreNotEqual(builder.AddPath(open), builder.AddPath(closed));
        Assert.AreNotEqual(builder.AddPath(Path.Empty), builder.AddPath(open));
    }

    // ------------------------------------------------------------------ paints, strokes, images and glyph runs

    [TestMethod]
    public void EqualPaints_ShareAnId()
    {
        DisplayListBuilder builder = NewBuilder();
        PathId boundary = builder.AddPath(Triangle());
        PathId sameBoundary = builder.AddPath(Triangle());
        ImageId image = builder.AddImage(Image());
        DisplayListBuilder sub = builder.BeginSubList();
        sub.FillPath(boundary, builder.AddPaint(BuilderFixtures.Red));
        SubListId tile = sub.EndSubList();
        var transform = Matrix3x2.CreateRotation(0.5f);
        Func<Paint>[] paints =
        [
            static () => new SolidPaint(new ColorF(0.2f, 0.4f, 0.6f, 1f)),
            () => new LinearGradientPaint(new PointF(0f, 0f), new PointF(10f, 0f), Stops(), ExtendMode.Reflect, transform: transform),
            () => new RadialGradientPaint(new PointF(1f, 1f), 0f, new PointF(5f, 5f), 5f, Stops(), ExtendMode.Repeat),
            () => new RectGradientPaint(new RectangleF(4f, 4f, 2f, 2f), new RectangleF(0f, 0f, 10f, 10f), Stops()),
            () => new ShapeGradientPaint(boundary, new RectangleF(4f, 4f, 2f, 2f), Stops()),
            () => PatternPaint.FromSubList(tile, new RectangleF(0f, 0f, 4f, 4f), transform),
            () => PatternPaint.FromImage(image, new RectangleF(0f, 0f, 4f, 4f)),
            () => new ImagePaint(image, ImageTileMode.Tile, ImageAlignment.Center, 0.5f, 2f),
        ];

        var ids = new PaintId[paints.Length];
        for (int i = 0; i < paints.Length; i++)
        {
            ids[i] = builder.AddPaint(paints[i]());
        }

        for (int i = 0; i < paints.Length; i++)
        {
            Assert.AreEqual(ids[i], builder.AddPaint(paints[i]()), $"paint {i}");
        }

        Assert.AreEqual(sameBoundary, boundary, "The boundary paths are interned, so the shape gradients refer to the same ID.");
        Assert.AreEqual(ids[4], builder.AddPaint(new ShapeGradientPaint(sameBoundary, new RectangleF(4f, 4f, 2f, 2f), Stops())));
        Assert.AreEqual(paints.Length + 1, builder.Build().Resources.PaintCount, "The red paint of the tile plus one of each.");
    }

    [TestMethod]
    public void PaintsThatDifferInOneValue_AreDifferent()
    {
        DisplayListBuilder builder = NewBuilder();
        var red = new ColorF(1f, 0f, 0f, 1f);
        Paint[] paints =
        [
            new SolidPaint(red),
            new SolidPaint(new ColorF(1f, -0f, 0f, 1f)),
            new LinearGradientPaint(new PointF(0f, 0f), new PointF(10f, 0f), Stops()),
            new LinearGradientPaint(new PointF(0f, 0f), new PointF(10f, 0f), Stops(), ExtendMode.Repeat),
            new LinearGradientPaint(new PointF(0f, 0f), new PointF(10f, 0f), Stops(), space: GradientSpace.LinearSrgb),
            new LinearGradientPaint(new PointF(0f, 0f), new PointF(10f, 0f), Stops(), transform: Matrix3x2.CreateTranslation(-0f, 0f)),
            new LinearGradientPaint(new PointF(0f, 0f), new PointF(10f, 0f), GradientStops.Solid(red)),
            new RectGradientPaint(new RectangleF(0f, 0f, 1f, 1f), new RectangleF(0f, 0f, 10f, 10f), Stops()),
            new RectGradientPaint(new RectangleF(0f, 0f, 1f, 1f), new RectangleF(0f, 0f, 10f, 10f), Stops(), alphaInterpolation: AlphaInterpolation.Straight),
        ];

        for (int i = 0; i < paints.Length; i++)
        {
            Assert.AreEqual(new PaintId(i), builder.AddPaint(paints[i]), $"paint {i}");
        }
    }

    [TestMethod]
    public void EqualStrokes_ShareAnId_AndDifferentOnesDoNot()
    {
        DisplayListBuilder builder = NewBuilder();

        StrokeId dashed = builder.AddStroke(new StrokeStyle(2f, StrokeCap.Round, dashArray: [6f, 2f]));

        Assert.AreEqual(dashed, builder.AddStroke(new StrokeStyle(2f, StrokeCap.Round, dashArray: [6f, 2f])));
        Assert.AreEqual(new StrokeId(1), builder.AddStroke(new StrokeStyle(2f, StrokeCap.Round, dashArray: [6f, 3f])));
        Assert.AreEqual(new StrokeId(2), builder.AddStroke(new StrokeStyle(2f, StrokeCap.Round, dashArray: [6f, 2f], capsOnDashes: false)));
        Assert.AreEqual(new StrokeId(3), builder.AddStroke(new StrokeStyle(0f)));
        Assert.AreEqual(new StrokeId(4), builder.AddStroke(new StrokeStyle(-0f)), "A width of -0 is a different value with the same meaning; interning keeps it apart.");
        Assert.AreEqual(new StrokeId(3), builder.AddStroke(StrokeStyle.Hairline));
    }

    [TestMethod]
    public void EqualImages_ShareAnId_AndDifferentOnesDoNot()
    {
        DisplayListBuilder builder = NewBuilder();

        ImageId image = builder.AddImage(Image());

        Assert.AreEqual(image, builder.AddImage(Image()));
        Assert.AreEqual(new ImageId(1), builder.AddImage(Image(new RectangleF(0.1f, 0f, 0.9f, 1f))));
        Assert.AreEqual(new ImageId(2), builder.AddImage(ImageResource.CreateRaster(BlobId.Compute("another image"u8), ImageFormat.Png, new Size2I(640, 480), 96f, 96f)));
        Assert.AreEqual(new ImageId(1), builder.AddImage(Image(new RectangleF(0.1f, 0f, 0.9f, 1f))));
        Assert.AreEqual(3, builder.Build().Resources.ImageCount);
    }

    [TestMethod]
    public void EqualGlyphRuns_ShareAnId_AndDifferentOnesDoNot()
    {
        DisplayListBuilder builder = NewBuilder();

        GlyphRunId run = builder.AddGlyphRun(Run());

        Assert.AreEqual(run, builder.AddGlyphRun(Run(face: new BoxGlyphFontFace())), "Faces with equal identities draw alike.");
        Assert.AreEqual(new GlyphRunId(1), builder.AddGlyphRun(Run("Ho")));
        Assert.AreEqual(new GlyphRunId(2), builder.AddGlyphRun(Run(face: new BoxGlyphFontFace("Other Box"))));
        Assert.AreEqual(3, builder.Build().Resources.GlyphRunCount);
    }

    [TestMethod]
    public void ValuesWithoutACanonicalForm_AreStoredEachTime()
    {
        DisplayListBuilder builder = NewBuilder();
        object placeholder = new();

        Assert.AreEqual(new ImageId(0), builder.AddImage(placeholder));
        Assert.AreEqual(new ImageId(1), builder.AddImage(placeholder));
        Assert.AreEqual(new GlyphRunId(0), builder.AddGlyphRun(placeholder));
        Assert.AreEqual(new GlyphRunId(1), builder.AddGlyphRun(placeholder));
    }

    // ------------------------------------------------------------------ sharing, limits and determinism

    [TestMethod]
    public void AnEqualPathInASubList_GetsTheParentsId()
    {
        DisplayListBuilder page = NewBuilder();
        PathId path = page.AddPath(Triangle());
        DisplayListBuilder sub = page.BeginSubList();

        Assert.AreEqual(path, sub.AddPath(Triangle()));
        Assert.AreEqual(page.AddPaint(new SolidPaint(new ColorF(1f, 0f, 0f, 1f))), sub.AddPaint(new SolidPaint(new ColorF(1f, 0f, 0f, 1f))));
    }

    [TestMethod]
    public void AnInternedResource_CountsOnceAgainstTheLimits()
    {
        DisplayListBuilder builder = NewBuilder(new ResourceLimits { MaxDisplayListResourcesPerKind = 1, MaxDisplayListPathPoints = 4 });
        builder.AddPath(Triangle());
        builder.AddPaint(new SolidPaint(new ColorF(1f, 0f, 0f, 1f)));
        builder.AddStroke(new StrokeStyle(1f));
        builder.AddImage(Image());
        builder.AddGlyphRun(Run());

        Assert.AreEqual(new PathId(0), builder.AddPath(Triangle()));
        Assert.AreEqual(new PaintId(0), builder.AddPaint(new SolidPaint(new ColorF(1f, 0f, 0f, 1f))));
        Assert.AreEqual(new StrokeId(0), builder.AddStroke(new StrokeStyle(1f)));
        Assert.AreEqual(new ImageId(0), builder.AddImage(Image()));
        Assert.AreEqual(new GlyphRunId(0), builder.AddGlyphRun(Run()));

        ResourceLimitExceededException exception = Assert.Throws<ResourceLimitExceededException>(() => builder.AddImage(Image(new RectangleF(0f, 0f, 0.5f, 0.5f))));
        Assert.AreEqual("MaxDisplayListResourcesPerKind", exception.LimitId.Name);
        Assert.AreEqual(1, builder.Build().Resources.ImageCount, "The rejected image was not stored.");
    }

    [TestMethod]
    public void TwoBuildsOfTheSameSequence_YieldIdenticalResourceTables()
    {
        DisplayList first = BuildSequence();
        DisplayList second = BuildSequence();

        Assert.AreEqual(first.Resources.PathCount, second.Resources.PathCount);
        Assert.AreEqual(first.Resources.PaintCount, second.Resources.PaintCount);
        Assert.AreEqual(first.Resources.StrokeCount, second.Resources.StrokeCount);
        Assert.AreEqual(first.Resources.ImageCount, second.Resources.ImageCount);
        Assert.AreEqual(first.Resources.GlyphRunCount, second.Resources.GlyphRunCount);
        for (int i = 0; i < first.Resources.PathCount; i++)
        {
            Assert.AreEqual(first.Resources[new PathId(i)], second.Resources[new PathId(i)], $"path {i}");
        }

        for (int i = 0; i < first.Resources.PaintCount; i++)
        {
            Assert.AreEqual(first.Resources[new PaintId(i)], second.Resources[new PaintId(i)], $"paint {i}");
        }

        for (int i = 0; i < first.Resources.StrokeCount; i++)
        {
            Assert.AreEqual(first.Resources[new StrokeId(i)], second.Resources[new StrokeId(i)], $"stroke {i}");
        }

        Assert.AreEqual(first.Resources[new ImageId(0)], second.Resources[new ImageId(0)]);
        Assert.AreEqual(first.Resources[new GlyphRunId(0)], second.Resources[new GlyphRunId(0)]);
        CollectionAssert.AreEqual(first.Commands.ToArray(), second.Commands.ToArray());
    }

    // Every call creates new instances, so only structural interning can make the IDs agree.
    private static DisplayList BuildSequence()
    {
        DisplayListBuilder builder = NewBuilder();
        builder.AddImage(Image());
        builder.AddGlyphRun(Run());
        for (int i = 0; i < 50; i++)
        {
            PathId path = builder.AddPath(Segment(i % 7, 0f, 10f, i % 5));
            PaintId paint = builder.AddPaint(new SolidPaint(new ColorF((i % 3) / 2f, 0f, 0f, 1f)));
            StrokeId stroke = builder.AddStroke(new StrokeStyle(i % 4));
            builder.StrokePath(path, stroke, paint);
            builder.FillPath(builder.AddPath(Triangle()), paint);
        }

        return builder.Build();
    }

    // ------------------------------------------------------------------ the interner and the canonical form

    [TestMethod]
    public void HashCollisions_AreResolvedByFullComparison()
    {
        var interner = new ResourceInterner<Path>(new StructuralHasher(), new StructuralHasher(), static _ => 42UL);
        Func<Path>[] paths =
        [
            static () => Segment(0f, 0f, 1f, 1f),
            static () => Segment(-0f, 0f, 1f, 1f),
            static () => Segment(0f, 0f, 1f, 2f),
            Triangle,
        ];

        for (int i = 0; i < paths.Length; i++)
        {
            Path path = paths[i]();
            ResourceInterner<Path>.Lookup lookup = interner.Find(path);
            Assert.IsFalse(lookup.Found, $"path {i}");
            Assert.AreEqual(42UL, lookup.Hash);
            Assert.AreEqual(i, interner.Add(path, lookup));
        }

        for (int i = 0; i < paths.Length; i++)
        {
            Assert.AreEqual(i, interner.Find(paths[i]()).Index, $"path {i}");
        }

        Assert.AreEqual(paths.Length, interner.Count);
    }

    [TestMethod]
    public void CanonicalForm_IsLittleEndianWithLengthsAndFloatBits()
    {
        var hasher = new StructuralHasher();

        Assert.IsTrue(hasher.TryWrite(Segment(1f, -0f, 0f, 2f)));

        byte[] expected =
        [
            1, // path
            2, 0, 0, 0, (byte)PathVerb.MoveTo, (byte)PathVerb.LineTo,
            4, 0, 0, 0, // four floats
            0x00, 0x00, 0x80, 0x3F, // 1
            0x00, 0x00, 0x00, 0x80, // -0
            0x00, 0x00, 0x00, 0x00, // 0
            0x00, 0x00, 0x00, 0x40, // 2
        ];
        CollectionAssert.AreEqual(expected, hasher.Written.ToArray());
        Assert.AreEqual(XxHash3.HashToUInt64(expected), StructuralHasher.Hash(hasher.Written));
    }

    [TestMethod]
    public void CanonicalForm_IsTheSameForEqualResourcesAndDiffersByKind()
    {
        var first = new StructuralHasher();
        var second = new StructuralHasher();
        object[] resources =
        [
            Triangle(),
            new StrokeStyle(1f, dashArray: [2f, 2f]),
            new SolidPaint(new ColorF(1f, 0f, 0f, 1f)),
            new LinearGradientPaint(new PointF(0f, 0f), new PointF(1f, 0f), Stops()),
            Image(),
            Run(),
        ];
        object[] copies =
        [
            Triangle(),
            new StrokeStyle(1f, dashArray: [2f, 2f]),
            new SolidPaint(new ColorF(1f, 0f, 0f, 1f)),
            new LinearGradientPaint(new PointF(0f, 0f), new PointF(1f, 0f), Stops()),
            Image(),
            Run(),
        ];

        for (int i = 0; i < resources.Length; i++)
        {
            Assert.IsTrue(first.TryWrite(resources[i]));
            Assert.IsTrue(second.TryWrite(copies[i]));
            Assert.IsTrue(first.Written.SequenceEqual(second.Written), $"resource {i}");
            Assert.IsTrue(StructuralHasher.SameOutsideCanonicalForm(resources[i], copies[i]), $"resource {i}");
        }

        Assert.IsFalse(first.TryWrite(new object()));
        Assert.IsTrue(first.Written.IsEmpty);
    }

    [TestMethod]
    public void CanonicalForm_GrowsForLargePaths()
    {
        PathBuilder builder = new PathBuilder().MoveTo(Vector2.Zero);
        for (int i = 1; i <= 5_000; i++)
        {
            builder.LineTo(new Vector2(i, i * 0.5f));
        }

        var large = builder.ToPath();
        var hasher = new StructuralHasher();

        Assert.IsTrue(hasher.TryWrite(large));

        Assert.AreEqual(1 + 4 + large.VerbCount + 4 + (large.PointCount * 8), hasher.Written.Length);
    }
}
