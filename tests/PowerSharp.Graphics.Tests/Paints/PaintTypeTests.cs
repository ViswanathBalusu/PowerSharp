// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Testing;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Graphics.Tests.Paints;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DLS-030")]
[Requirement("FR-DLS-032")]
[Requirement("FR-DLS-036")]
public sealed class PaintTypeTests
{
    private static readonly ColorF s_red = new(1f, 0f, 0f, 1f);
    private static readonly ColorF s_blue = new(0f, 0f, 1f, 1f);
    private static readonly GradientStops s_stops = GradientStops.Create([new GradientStop(0f, s_red), new GradientStop(1f, s_blue)]);
    private static readonly GradientStops s_otherStops = GradientStops.Create([new GradientStop(0f, s_red), new GradientStop(0.5f, s_blue), new GradientStop(1f, s_red)]);
    private static readonly Matrix3x2 s_rotate = Matrix3x2.CreateRotation(0.5f);
    private static readonly RectangleF s_rectangle = new(10f, 20f, 100f, 50f);
    private static readonly RectangleF s_otherRectangle = new(0f, 0f, 200f, 100f);

    private static readonly string[] s_kindNames =
        ["ImagePaint", "LinearGradientPaint", "PatternPaint", "RadialGradientPaint", "RectGradientPaint", "ShapeGradientPaint", "SolidPaint", "SweepGradientPaint"];

    private static readonly ImageTileMode[] s_tileModesInOrder =
        [ImageTileMode.None, ImageTileMode.Tile, ImageTileMode.FlipX, ImageTileMode.FlipY, ImageTileMode.FlipXY];

    private static Paint[] AllKinds()
    {
        return
        [
            new SolidPaint(s_red),
            new LinearGradientPaint(new PointF(0f, 0f), new PointF(10f, 0f), s_stops),
            new RadialGradientPaint(new PointF(1f, 1f), 0f, new PointF(2f, 2f), 5f, s_stops),
            new RectGradientPaint(s_rectangle, s_otherRectangle, s_stops),
            new ShapeGradientPaint(new PathId(2), s_rectangle, s_stops),
            PatternPaint.FromSubList(new SubListId(1), s_rectangle),
            new ImagePaint(new ImageId(3)),
            new SweepGradientPaint(new PointF(5f, 6f), 0.5f, 3f, s_stops),
        ];
    }

    [TestMethod]
    public void PaintHasExactlyEightSealedKinds()
    {
        Type[] kinds = typeof(Paint).Assembly.GetTypes().Where(static t => t.IsSubclassOf(typeof(Paint))).ToArray();

        Assert.IsTrue(typeof(Paint).IsAbstract);
        Assert.HasCount(8, kinds);
        Assert.IsTrue(kinds.All(static t => t.IsSealed && t.IsPublic), "Every kind is a public sealed class.");

        string[] names = kinds.Select(static t => t.Name).Order(StringComparer.Ordinal).ToArray();
        CollectionAssert.AreEqual(s_kindNames, names);
    }

    [TestMethod]
    public void PaintHierarchyIsClosed()
    {
        ConstructorInfo[] constructors = typeof(Paint).GetConstructors(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        Assert.HasCount(1, constructors);
        Assert.IsTrue(constructors[0].IsFamilyAndAssembly, "The constructor is private protected, so no other assembly can derive from Paint.");
    }

    [TestMethod]
    public void Kind_IdentifiesEachSealedClassOnce()
    {
        Paint[] paints = AllKinds();

        CollectionAssert.AreEqual(
            new[]
            {
                PaintKind.Solid, PaintKind.LinearGradient, PaintKind.RadialGradient, PaintKind.RectGradient,
                PaintKind.ShapeGradient, PaintKind.Pattern, PaintKind.Image, PaintKind.SweepGradient,
            },
            paints.Select(static p => p.Kind).ToArray());
        Assert.HasCount(Enum.GetValues<PaintKind>().Length, paints);
    }

    [TestMethod]
    public void SolidPaint_StoresItsColor()
    {
        var color = new ColorF(0.1f, 0.2f, 0.3f, 0.4f);

        var paint = new SolidPaint(color);

        Assert.AreEqual(color, paint.Color);
    }

    [TestMethod]
    public void LinearGradientPaint_StoresFieldsAndHasDocumentedDefaults()
    {
        var paint = new LinearGradientPaint(new PointF(1f, 2f), new PointF(30f, 40f), s_stops);

        Assert.AreEqual(new PointF(1f, 2f), paint.Start);
        Assert.AreEqual(new PointF(30f, 40f), paint.End);
        Assert.AreSame(s_stops, paint.Stops);
        Assert.AreEqual(ExtendMode.Pad, paint.Extend);
        Assert.AreEqual(GradientSpace.Srgb, paint.Space);
        Assert.AreEqual(AlphaInterpolation.Premultiplied, paint.AlphaInterpolation);
        Assert.AreEqual(Matrix3x2.Identity, paint.Transform);
    }

    [TestMethod]
    public void LinearGradientPaint_StoresExplicitModesAndTransform()
    {
        var paint = new LinearGradientPaint(
            new PointF(0f, 0f),
            new PointF(1f, 1f),
            s_stops,
            ExtendMode.Reflect,
            GradientSpace.LinearSrgb,
            AlphaInterpolation.Straight,
            s_rotate);

        Assert.AreEqual(ExtendMode.Reflect, paint.Extend);
        Assert.AreEqual(GradientSpace.LinearSrgb, paint.Space);
        Assert.AreEqual(AlphaInterpolation.Straight, paint.AlphaInterpolation);
        Assert.AreEqual(s_rotate, paint.Transform);
    }

    [TestMethod]
    public void RadialGradientPaint_StoresFieldsAndDefaults()
    {
        var paint = new RadialGradientPaint(new PointF(1f, 2f), 3f, new PointF(4f, 5f), 6f, s_stops, ExtendMode.Repeat, transform: s_rotate);

        Assert.AreEqual(new PointF(1f, 2f), paint.FocalCenter);
        Assert.AreEqual(3f, paint.FocalRadius);
        Assert.AreEqual(new PointF(4f, 5f), paint.Center);
        Assert.AreEqual(6f, paint.Radius);
        Assert.AreSame(s_stops, paint.Stops);
        Assert.AreEqual(ExtendMode.Repeat, paint.Extend);
        Assert.AreEqual(GradientSpace.Srgb, paint.Space);
        Assert.AreEqual(AlphaInterpolation.Premultiplied, paint.AlphaInterpolation);
        Assert.AreEqual(s_rotate, paint.Transform);
    }

    [TestMethod]
    public void RectGradientPaint_StoresFieldsAndDefaults()
    {
        var paint = new RectGradientPaint(s_rectangle, s_otherRectangle, s_stops, GradientSpace.LinearSrgb);

        Assert.AreEqual(s_rectangle, paint.Focus);
        Assert.AreEqual(s_otherRectangle, paint.Bounds);
        Assert.AreSame(s_stops, paint.Stops);
        Assert.AreEqual(GradientSpace.LinearSrgb, paint.Space);
        Assert.AreEqual(AlphaInterpolation.Premultiplied, paint.AlphaInterpolation);
        Assert.AreEqual(Matrix3x2.Identity, paint.Transform);
    }

    [TestMethod]
    public void ShapeGradientPaint_StoresFieldsAndDefaults()
    {
        var paint = new ShapeGradientPaint(new PathId(7), s_rectangle, s_stops, alphaInterpolation: AlphaInterpolation.Straight);

        Assert.AreEqual(new PathId(7), paint.Boundary);
        Assert.AreEqual(s_rectangle, paint.Focus);
        Assert.AreSame(s_stops, paint.Stops);
        Assert.AreEqual(GradientSpace.Srgb, paint.Space);
        Assert.AreEqual(AlphaInterpolation.Straight, paint.AlphaInterpolation);
        Assert.AreEqual(Matrix3x2.Identity, paint.Transform);
    }

    [TestMethod]
    public void PatternPaint_SubListTile_HasExactlyOneSource()
    {
        var paint = PatternPaint.FromSubList(new SubListId(4), s_rectangle, s_rotate);

        Assert.AreEqual(new SubListId(4), paint.TileSubList);
        Assert.IsNull(paint.TileImage);
        Assert.AreEqual(s_rectangle, paint.TileRect);
        Assert.AreEqual(s_rotate, paint.Transform);
    }

    [TestMethod]
    public void PatternPaint_ImageTile_HasExactlyOneSource()
    {
        var paint = PatternPaint.FromImage(new ImageId(5), s_rectangle);

        Assert.AreEqual(new ImageId(5), paint.TileImage);
        Assert.IsNull(paint.TileSubList);
        Assert.AreEqual(s_rectangle, paint.TileRect);
        Assert.AreEqual(Matrix3x2.Identity, paint.Transform);
    }

    [TestMethod]
    public void ImagePaint_StoresFieldsAndDefaults()
    {
        var defaults = new ImagePaint(new ImageId(2));
        var paint = new ImagePaint(new ImageId(2), ImageTileMode.FlipXY, ImageAlignment.BottomRight, 0.5f, 2f, s_rotate);

        Assert.AreEqual(ImageTileMode.None, defaults.TileMode);
        Assert.AreEqual(ImageAlignment.TopLeft, defaults.Alignment);
        Assert.AreEqual(1f, defaults.ScaleX);
        Assert.AreEqual(1f, defaults.ScaleY);
        Assert.AreEqual(Matrix3x2.Identity, defaults.Transform);
        Assert.AreEqual(new ImageId(2), paint.Image);
        Assert.AreEqual(ImageTileMode.FlipXY, paint.TileMode);
        Assert.AreEqual(ImageAlignment.BottomRight, paint.Alignment);
        Assert.AreEqual(0.5f, paint.ScaleX);
        Assert.AreEqual(2f, paint.ScaleY);
        Assert.AreEqual(s_rotate, paint.Transform);
    }

    [TestMethod]
    public void ImagePaint_AcceptsEveryTileModeAndNinePositions()
    {
        ImageTileMode[] modes = Enum.GetValues<ImageTileMode>();
        ImageAlignment[] positions = Enum.GetValues<ImageAlignment>();

        Assert.HasCount(5, modes);
        Assert.HasCount(9, positions);
        foreach (ImageTileMode mode in modes)
        {
            foreach (ImageAlignment position in positions)
            {
                var paint = new ImagePaint(new ImageId(0), mode, position);

                Assert.AreEqual(mode, paint.TileMode);
                Assert.AreEqual(position, paint.Alignment);
            }
        }
    }

    [TestMethod]
    public void Equality_PaintsWithEqualFieldsAreEqualWithEqualHashCodes()
    {
        Paint[] first = AllKinds();
        Paint[] second = AllKinds();

        for (int i = 0; i < first.Length; i++)
        {
            Assert.AreNotSame(first[i], second[i]);
            Assert.AreEqual(first[i], second[i], first[i].Kind.ToString());
            Assert.IsTrue(first[i].Equals((object)second[i]));
            Assert.AreEqual(first[i].GetHashCode(), second[i].GetHashCode(), first[i].Kind.ToString());
            Assert.AreEqual(first[i].ToString(), second[i].ToString());
        }
    }

    [TestMethod]
    public void Equality_EquivalentInputsGiveEqualPaints()
    {
        // Unsorted, unclamped stops and an explicit identity transform describe the same paint as the normalized form.
        var messy = GradientStops.Create([new GradientStop(3f, s_blue), new GradientStop(-1f, s_red)]);
        var left = new LinearGradientPaint(new PointF(0f, 0f), new PointF(5f, 5f), s_stops);
        var right = new LinearGradientPaint(new PointF(0f, 0f), new PointF(5f, 5f), messy, transform: Matrix3x2.Identity);
        var negativeZero = new LinearGradientPaint(new PointF(-0f, 0f), new PointF(5f, 5f), s_stops);

        Assert.AreEqual(left, right);
        Assert.AreEqual(left.GetHashCode(), right.GetHashCode());
        Assert.AreEqual(left, negativeZero);
        Assert.AreEqual(left.GetHashCode(), negativeZero.GetHashCode());
    }

    [TestMethod]
    public void Equality_PaintsOfDifferentKindsAreNotEqual()
    {
        Paint[] paints = AllKinds();

        for (int i = 0; i < paints.Length; i++)
        {
            for (int j = 0; j < paints.Length; j++)
            {
                Assert.AreEqual(i == j, paints[i].Equals(paints[j]), $"{paints[i].Kind} vs {paints[j].Kind}");
            }

            Assert.IsFalse(paints[i].Equals((Paint?)null));
            Assert.IsFalse(paints[i].Equals((object?)null));
            Assert.IsFalse(paints[i].Equals((object)"paint"));
        }
    }

    [TestMethod]
    public void Equality_PatternSourcesAreDistinguishedEvenWithTheSameIndex()
    {
        Paint subList = PatternPaint.FromSubList(new SubListId(3), s_rectangle);
        Paint image = PatternPaint.FromImage(new ImageId(3), s_rectangle);

        Assert.AreNotEqual(subList, image);
    }

    [TestMethod]
    public void Equality_EveryFieldTakesPart()
    {
        var variants = new List<(string Name, Paint Baseline, Paint Changed)>
        {
            ("solid color", new SolidPaint(s_red), new SolidPaint(s_blue)),
            ("linear start", Linear(), Linear(start: new PointF(1f, 0f))),
            ("linear end", Linear(), Linear(end: new PointF(9f, 9f))),
            ("linear stops", Linear(), Linear(stops: s_otherStops)),
            ("linear extend", Linear(), Linear(extend: ExtendMode.Repeat)),
            ("linear space", Linear(), Linear(space: GradientSpace.LinearSrgb)),
            ("linear alpha", Linear(), Linear(alpha: AlphaInterpolation.Straight)),
            ("linear transform", Linear(), Linear(transform: s_rotate)),
            ("radial focal center", Radial(), Radial(focalCenter: new PointF(9f, 9f))),
            ("radial focal radius", Radial(), Radial(focalRadius: 1f)),
            ("radial center", Radial(), Radial(center: new PointF(9f, 9f))),
            ("radial radius", Radial(), Radial(radius: 9f)),
            ("radial stops", Radial(), Radial(stops: s_otherStops)),
            ("radial extend", Radial(), Radial(extend: ExtendMode.Reflect)),
            ("radial space", Radial(), Radial(space: GradientSpace.LinearSrgb)),
            ("radial alpha", Radial(), Radial(alpha: AlphaInterpolation.Straight)),
            ("radial transform", Radial(), Radial(transform: s_rotate)),
            ("rect focus", RectGradient(), RectGradient(focus: s_otherRectangle)),
            ("rect bounds", RectGradient(), RectGradient(bounds: s_rectangle)),
            ("rect stops", RectGradient(), RectGradient(stops: s_otherStops)),
            ("rect space", RectGradient(), RectGradient(space: GradientSpace.LinearSrgb)),
            ("rect alpha", RectGradient(), RectGradient(alpha: AlphaInterpolation.Straight)),
            ("rect transform", RectGradient(), RectGradient(transform: s_rotate)),
            ("shape boundary", ShapeGradient(), ShapeGradient(boundary: new PathId(5))),
            ("shape focus", ShapeGradient(), ShapeGradient(focus: s_otherRectangle)),
            ("shape stops", ShapeGradient(), ShapeGradient(stops: s_otherStops)),
            ("shape space", ShapeGradient(), ShapeGradient(space: GradientSpace.LinearSrgb)),
            ("shape alpha", ShapeGradient(), ShapeGradient(alpha: AlphaInterpolation.Straight)),
            ("shape transform", ShapeGradient(), ShapeGradient(transform: s_rotate)),
            ("pattern sub-list", PatternPaint.FromSubList(new SubListId(1), s_rectangle), PatternPaint.FromSubList(new SubListId(2), s_rectangle)),
            ("pattern image", PatternPaint.FromImage(new ImageId(1), s_rectangle), PatternPaint.FromImage(new ImageId(2), s_rectangle)),
            ("pattern tile rect", PatternPaint.FromSubList(new SubListId(1), s_rectangle), PatternPaint.FromSubList(new SubListId(1), s_otherRectangle)),
            ("pattern transform", PatternPaint.FromSubList(new SubListId(1), s_rectangle), PatternPaint.FromSubList(new SubListId(1), s_rectangle, s_rotate)),
            ("image id", Image(), Image(image: new ImageId(9))),
            ("image tile mode", Image(), Image(mode: ImageTileMode.Tile)),
            ("image alignment", Image(), Image(alignment: ImageAlignment.Center)),
            ("image scale x", Image(), Image(scaleX: 2f)),
            ("image scale y", Image(), Image(scaleY: 2f)),
            ("image transform", Image(), Image(transform: s_rotate)),
        };

        foreach ((string name, Paint baseline, Paint changed) in variants)
        {
            Assert.AreNotEqual(baseline, changed, name);
            Assert.AreNotEqual(changed, baseline, name);
        }
    }

    [TestMethod]
    public void Validation_RejectsNonFiniteAndNegativeNumbers()
    {
        var nan = new PointF(float.NaN, 0f);
        var infinite = new PointF(0f, float.PositiveInfinity);

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new SolidPaint(new ColorF(float.NaN, 0f, 0f, 1f)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Linear(start: nan));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Linear(end: infinite));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Radial(focalCenter: nan));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Radial(center: infinite));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Radial(focalRadius: -1f));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Radial(radius: -0.5f));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Radial(radius: float.NaN));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Radial(radius: float.PositiveInfinity));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => RectGradient(focus: new RectangleF(0f, 0f, -1f, 1f)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => RectGradient(bounds: new RectangleF(float.NaN, 0f, 1f, 1f)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ShapeGradient(focus: new RectangleF(0f, 0f, 1f, float.PositiveInfinity)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Image(scaleX: 0f));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Image(scaleY: -1f));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Image(scaleX: float.NaN));
    }

    [TestMethod]
    public void Validation_RejectsEmptyTileRectangles()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PatternPaint.FromSubList(new SubListId(0), new RectangleF(0f, 0f, 0f, 10f)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PatternPaint.FromImage(new ImageId(0), new RectangleF(0f, 0f, 10f, -1f)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PatternPaint.FromImage(new ImageId(0), new RectangleF(0f, 0f, float.NaN, 10f)));
    }

    [TestMethod]
    public void Validation_RejectsNonFiniteTransformsButAcceptsSingularOnes()
    {
        var singular = new Matrix3x2(1f, 2f, 2f, 4f, 0f, 0f);
        var broken = new Matrix3x2(1f, 0f, 0f, float.NaN, 0f, 0f);

        Assert.AreEqual(singular, Linear(transform: singular).Transform);
        Assert.AreEqual(new Matrix3x2(), Image(transform: new Matrix3x2()).Transform, "The all-zero matrix is singular and kept as given.");
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Linear(transform: broken));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Radial(transform: new Matrix3x2(1f, 0f, 0f, 1f, float.PositiveInfinity, 0f)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => RectGradient(transform: broken));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ShapeGradient(transform: broken));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PatternPaint.FromSubList(new SubListId(0), s_rectangle, broken));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Image(transform: broken));
    }

    [TestMethod]
    public void Validation_RejectsUndefinedEnumerationValues()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Linear(extend: (ExtendMode)3));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Linear(extend: (ExtendMode)(-1)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Linear(space: (GradientSpace)2));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Radial(alpha: (AlphaInterpolation)2));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => RectGradient(space: (GradientSpace)9));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ShapeGradient(alpha: (AlphaInterpolation)9));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Image(mode: (ImageTileMode)5));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Image(alignment: (ImageAlignment)9));
    }

    [TestMethod]
    public void Validation_RejectsNullStopsAndNegativeResourceIndices()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new LinearGradientPaint(new PointF(0f, 0f), new PointF(1f, 1f), null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => new RadialGradientPaint(new PointF(0f, 0f), 0f, new PointF(0f, 0f), 1f, null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => new RectGradientPaint(s_rectangle, s_otherRectangle, null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => new ShapeGradientPaint(new PathId(0), s_rectangle, null!));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ShapeGradient(boundary: new PathId(-1)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PatternPaint.FromSubList(new SubListId(-1), s_rectangle));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PatternPaint.FromImage(new ImageId(-1), s_rectangle));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Image(image: new ImageId(-1)));
    }

    [TestMethod]
    public void Validation_AcceptsDegenerateGeometryThatEvaluatorsDefine()
    {
        var sameEnds = new LinearGradientPaint(new PointF(3f, 3f), new PointF(3f, 3f), s_stops);
        RadialGradientPaint zeroRadii = Radial(focalRadius: 0f, radius: 0f);
        RectGradientPaint emptyBounds = RectGradient(focus: new RectangleF(1f, 1f, 0f, 0f), bounds: new RectangleF(1f, 1f, 0f, 0f));

        Assert.AreEqual(sameEnds.Start, sameEnds.End);
        Assert.AreEqual(0f, zeroRadii.Radius);
        Assert.AreEqual(0f, emptyBounds.Bounds.Width);
    }

    [TestMethod]
    public void SingleStopGradientsAreAcceptedAndReportSolidStops()
    {
        var paint = new LinearGradientPaint(new PointF(0f, 0f), new PointF(1f, 0f), GradientStops.Solid(s_red));

        Assert.IsTrue(paint.Stops.IsSolid);
    }

    [TestMethod]
    public void ToString_NamesTheKindAndUsesInvariantFormatting()
    {
        Assert.AreEqual("SolidPaint (1, 0, 0, 1)", new SolidPaint(s_red).ToString());
        Assert.AreEqual(
            "LinearGradientPaint (0, 0) -> (10, 0), 2 stops [0: (1, 0, 0, 1), 1: (0, 0, 1, 1)], Pad, Srgb, Premultiplied",
            Linear(end: new PointF(10f, 0f)).ToString());
        Assert.AreEqual(
            "PatternPaint sub-list 1, tile (10, 20, 100, 50)",
            PatternPaint.FromSubList(new SubListId(1), s_rectangle).ToString());
        Assert.AreEqual(
            "ImagePaint image 3, None, TopLeft, scale (1.5, 1), transform [1, 0, 0, 1, 2.5, 0]",
            Image(image: new ImageId(3), scaleX: 1.5f, transform: Matrix3x2.CreateTranslation(2.5f, 0f)).ToString());
    }

    [TestMethod]
    [Requirement("IR-DLS-001")]
    public void EveryPaintTypeIsImmutable()
    {
        foreach (Type type in typeof(Paint).Assembly.GetTypes().Where(static t => t == typeof(Paint) || t.IsSubclassOf(typeof(Paint))))
        {
            ImmutabilityAssert.IsImmutable(type);
        }

        ImmutabilityAssert.IsImmutable(typeof(PaintKind));
        ImmutabilityAssert.IsImmutable(typeof(ExtendMode));
        ImmutabilityAssert.IsImmutable(typeof(GradientSpace));
        ImmutabilityAssert.IsImmutable(typeof(AlphaInterpolation));
        ImmutabilityAssert.IsImmutable(typeof(ImageTileMode));
        ImmutabilityAssert.IsImmutable(typeof(ImageAlignment));
    }

    [TestMethod]
    public void Enumerations_HaveTheDocumentedStableValues()
    {
        Assert.AreEqual(0, (int)GradientSpace.Srgb);
        Assert.AreEqual(1, (int)GradientSpace.LinearSrgb);
        Assert.AreEqual(0, (int)AlphaInterpolation.Premultiplied);
        Assert.AreEqual(1, (int)AlphaInterpolation.Straight);
        Assert.AreEqual(0, (int)ExtendMode.Pad);
        Assert.AreEqual(1, (int)ExtendMode.Repeat);
        Assert.AreEqual(2, (int)ExtendMode.Reflect);
        CollectionAssert.AreEqual(s_tileModesInOrder, Enum.GetValues<ImageTileMode>());
    }

    private static LinearGradientPaint Linear(
        PointF? start = null,
        PointF? end = null,
        GradientStops? stops = null,
        ExtendMode extend = ExtendMode.Pad,
        GradientSpace space = GradientSpace.Srgb,
        AlphaInterpolation alpha = AlphaInterpolation.Premultiplied,
        Matrix3x2? transform = null)
    {
        return new LinearGradientPaint(start ?? new PointF(0f, 0f), end ?? new PointF(5f, 5f), stops ?? s_stops, extend, space, alpha, transform);
    }

    private static RadialGradientPaint Radial(
        PointF? focalCenter = null,
        float focalRadius = 0f,
        PointF? center = null,
        float radius = 5f,
        GradientStops? stops = null,
        ExtendMode extend = ExtendMode.Pad,
        GradientSpace space = GradientSpace.Srgb,
        AlphaInterpolation alpha = AlphaInterpolation.Premultiplied,
        Matrix3x2? transform = null)
    {
        return new RadialGradientPaint(focalCenter ?? new PointF(1f, 1f), focalRadius, center ?? new PointF(2f, 2f), radius, stops ?? s_stops, extend, space, alpha, transform);
    }

    private static RectGradientPaint RectGradient(
        RectangleF? focus = null,
        RectangleF? bounds = null,
        GradientStops? stops = null,
        GradientSpace space = GradientSpace.Srgb,
        AlphaInterpolation alpha = AlphaInterpolation.Premultiplied,
        Matrix3x2? transform = null)
    {
        return new RectGradientPaint(focus ?? s_rectangle, bounds ?? s_otherRectangle, stops ?? s_stops, space, alpha, transform);
    }

    private static ShapeGradientPaint ShapeGradient(
        PathId? boundary = null,
        RectangleF? focus = null,
        GradientStops? stops = null,
        GradientSpace space = GradientSpace.Srgb,
        AlphaInterpolation alpha = AlphaInterpolation.Premultiplied,
        Matrix3x2? transform = null)
    {
        return new ShapeGradientPaint(boundary ?? new PathId(2), focus ?? s_rectangle, stops ?? s_stops, space, alpha, transform);
    }

    private static ImagePaint Image(
        ImageId? image = null,
        ImageTileMode mode = ImageTileMode.None,
        ImageAlignment alignment = ImageAlignment.TopLeft,
        float scaleX = 1f,
        float scaleY = 1f,
        Matrix3x2? transform = null)
    {
        return new ImagePaint(image ?? new ImageId(3), mode, alignment, scaleX, scaleY, transform);
    }
}
