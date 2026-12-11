// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Testing;
using PowerSharp.Graphics.Tests.Building;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Graphics.Tests.Paints;

// T03.14.01 (FR-DLS-038): the fields, validation, value equality and builder registration of SweepGradientPaint, written like the checks of the
// other paint kinds in PaintTypeTests. The evaluator is checked in SweepGradientEvaluatorTests.
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DLS-038")]
[Requirement("FR-DLS-030")]
public sealed class SweepGradientPaintTests
{
    private static readonly ColorF s_red = new(1f, 0f, 0f, 1f);
    private static readonly ColorF s_blue = new(0f, 0f, 1f, 1f);
    private static readonly GradientStops s_stops = GradientStops.Create([new GradientStop(0f, s_red), new GradientStop(1f, s_blue)]);
    private static readonly GradientStops s_otherStops = GradientStops.Create([new GradientStop(0f, s_red), new GradientStop(0.5f, s_blue), new GradientStop(1f, s_red)]);
    private static readonly Matrix3x2 s_rotate = Matrix3x2.CreateRotation(0.5f);

    private static SweepGradientPaint Sweep(
        PointF? center = null,
        float startAngle = 0.5f,
        float endAngle = 3f,
        GradientStops? stops = null,
        ExtendMode extend = ExtendMode.Pad,
        GradientSpace space = GradientSpace.Srgb,
        AlphaInterpolation alpha = AlphaInterpolation.Premultiplied,
        Matrix3x2? transform = null)
    {
        return new SweepGradientPaint(center ?? new PointF(5f, 6f), startAngle, endAngle, stops ?? s_stops, extend, space, alpha, transform);
    }

    [TestMethod]
    public void StoresItsFieldsAndHasTheDocumentedDefaults()
    {
        var defaults = new SweepGradientPaint(new PointF(1f, 2f), 0.25f, 4f, s_stops);
        var paint = new SweepGradientPaint(new PointF(1f, 2f), -1f, 9f, s_otherStops, ExtendMode.Reflect, GradientSpace.LinearSrgb, AlphaInterpolation.Straight, s_rotate);

        Assert.AreEqual(PaintKind.SweepGradient, paint.Kind);
        Assert.AreEqual(7, (int)PaintKind.SweepGradient);
        Assert.AreEqual(new PointF(1f, 2f), defaults.Center);
        Assert.AreEqual(0.25f, defaults.StartAngle);
        Assert.AreEqual(4f, defaults.EndAngle);
        Assert.AreSame(s_stops, defaults.Stops);
        Assert.AreEqual(ExtendMode.Pad, defaults.Extend);
        Assert.AreEqual(GradientSpace.Srgb, defaults.Space);
        Assert.AreEqual(AlphaInterpolation.Premultiplied, defaults.AlphaInterpolation);
        Assert.AreEqual(Matrix3x2.Identity, defaults.Transform);
        Assert.AreEqual(-1f, paint.StartAngle);
        Assert.AreEqual(9f, paint.EndAngle, "The angles are not limited to one turn.");
        Assert.AreSame(s_otherStops, paint.Stops);
        Assert.AreEqual(ExtendMode.Reflect, paint.Extend);
        Assert.AreEqual(GradientSpace.LinearSrgb, paint.Space);
        Assert.AreEqual(AlphaInterpolation.Straight, paint.AlphaInterpolation);
        Assert.AreEqual(s_rotate, paint.Transform);
    }

    [TestMethod]
    public void AcceptsEqualAnglesAReversedRangeAndASingularTransform()
    {
        // The evaluator defines the result for each of these (T03.14.01); the paint stores them.
        Assert.AreEqual(1f, Sweep(startAngle: 1f, endAngle: 1f).StartAngle);
        Assert.AreEqual(3f, Sweep(startAngle: 3f, endAngle: 1f).StartAngle);
        var singular = new Matrix3x2(1f, 2f, 2f, 4f, 0f, 0f);
        Assert.AreEqual(singular, Sweep(transform: singular).Transform);
    }

    [TestMethod]
    public void Validation_RejectsNonFiniteNumbers()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Sweep(center: new PointF(float.NaN, 0f)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Sweep(center: new PointF(0f, float.PositiveInfinity)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Sweep(startAngle: float.NaN));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Sweep(startAngle: float.NegativeInfinity));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Sweep(endAngle: float.NaN));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Sweep(endAngle: float.PositiveInfinity));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Sweep(transform: new Matrix3x2(1f, 0f, 0f, float.NaN, 0f, 0f)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Sweep(transform: new Matrix3x2(1f, 0f, 0f, 1f, float.PositiveInfinity, 0f)));
    }

    [TestMethod]
    public void Validation_RejectsNullStopsAndUndefinedEnumerationValues()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new SweepGradientPaint(new PointF(0f, 0f), 0f, 1f, null!));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Sweep(extend: (ExtendMode)3));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Sweep(extend: (ExtendMode)(-1)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Sweep(space: (GradientSpace)2));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Sweep(alpha: (AlphaInterpolation)2));
    }

    [TestMethod]
    public void Equality_EqualFieldsGiveEqualPaintsWithEqualHashCodesAndText()
    {
        SweepGradientPaint left = Sweep(transform: s_rotate);
        SweepGradientPaint right = Sweep(transform: s_rotate);

        Assert.AreNotSame(left, right);
        Assert.AreEqual(left, right);
        Assert.IsTrue(left.Equals((object)right));
        Assert.AreEqual(left.GetHashCode(), right.GetHashCode());
        Assert.AreEqual(left.ToString(), right.ToString());
        Assert.AreEqual(Sweep(startAngle: -0f, endAngle: 3f), Sweep(startAngle: 0f, endAngle: 3f));
        Assert.AreEqual(Sweep(startAngle: -0f, endAngle: 3f).GetHashCode(), Sweep(startAngle: 0f, endAngle: 3f).GetHashCode());
        Assert.IsFalse(left.Equals((Paint?)null));
        Assert.IsFalse(left.Equals((object?)null));
        Assert.IsFalse(left.Equals(new LinearGradientPaint(new PointF(0f, 0f), new PointF(1f, 0f), s_stops)));
    }

    [TestMethod]
    public void Equality_EveryFieldTakesPart()
    {
        var variants = new List<(string Name, SweepGradientPaint Changed)>
        {
            ("center", Sweep(center: new PointF(9f, 9f))),
            ("start angle", Sweep(startAngle: 0.75f)),
            ("end angle", Sweep(endAngle: 3.5f)),
            ("stops", Sweep(stops: s_otherStops)),
            ("extend", Sweep(extend: ExtendMode.Repeat)),
            ("space", Sweep(space: GradientSpace.LinearSrgb)),
            ("alpha", Sweep(alpha: AlphaInterpolation.Straight)),
            ("transform", Sweep(transform: s_rotate)),
        };

        SweepGradientPaint baseline = Sweep();
        foreach ((string name, SweepGradientPaint changed) in variants)
        {
            Assert.AreNotEqual(baseline, changed, name);
            Assert.AreNotEqual(changed, baseline, name);
        }

        // Swapping the angles is a different paint: the color line runs the other way.
        Assert.AreNotEqual(Sweep(startAngle: 0.5f, endAngle: 3f), Sweep(startAngle: 3f, endAngle: 0.5f));
    }

    [TestMethod]
    public void ToString_NamesTheKindAndUsesInvariantFormatting()
    {
        Assert.AreEqual(
            "SweepGradientPaint center (5, 6), angles 0.5 to 3, 2 stops [0: (1, 0, 0, 1), 1: (0, 0, 1, 1)], Pad, Srgb, Premultiplied",
            Sweep().ToString());
        Assert.AreEqual(
            "SweepGradientPaint center (5, 6), angles -1.5 to 2.25, 2 stops [0: (1, 0, 0, 1), 1: (0, 0, 1, 1)], Repeat, LinearSrgb, Straight, transform [1, 0, 0, 1, 2.5, 0]",
            Sweep(startAngle: -1.5f, endAngle: 2.25f, extend: ExtendMode.Repeat, space: GradientSpace.LinearSrgb, alpha: AlphaInterpolation.Straight, transform: Matrix3x2.CreateTranslation(2.5f, 0f)).ToString());
    }

    [TestMethod]
    public void IsImmutable()
    {
        ImmutabilityAssert.IsImmutable(typeof(SweepGradientPaint));
    }

    [TestMethod]
    public void PaintSpace_UsesTheTransformOfTheSweepGradient()
    {
        Matrix3x2 transform = Matrix3x2.CreateScale(2f, 3f) * Matrix3x2.CreateTranslation(4f, 5f);

        Assert.AreEqual(transform, PaintSpace.TransformOf(Sweep(transform: transform)));
        Assert.AreEqual(Matrix3x2.Identity, PaintSpace.TransformOf(Sweep()));
        Assert.IsTrue(PaintSpace.TryCompute(Sweep(transform: transform), Matrix3x2.Identity, out Matrix3x2 space));
        Assert.AreEqual(transform, space);
        Assert.IsFalse(PaintSpace.TryCompute(Sweep(transform: new Matrix3x2(1f, 0f, 0f, 0f, 0f, 0f)), Matrix3x2.Identity, out _));
    }

    [TestMethod]
    public void Builder_RegistersAndInternsSweepGradients()
    {
        var builder = new DisplayListBuilder(BuilderFixtures.Page);

        PaintId first = builder.AddPaint(Sweep(transform: s_rotate));
        PaintId again = builder.AddPaint(Sweep(transform: s_rotate));
        PaintId other = builder.AddPaint(Sweep(endAngle: 4f, transform: s_rotate));
        PaintId reversed = builder.AddPaint(Sweep(startAngle: 3f, endAngle: 0.5f, transform: s_rotate));

        Assert.AreEqual(first, again, "Equal sweep gradients share one ID.");
        Assert.AreNotEqual(first, other);
        Assert.AreNotEqual(first, reversed);
        Assert.AreNotEqual(other, reversed);
        DisplayList list = builder.Build();
        Assert.AreEqual(3, list.Resources.PaintCount);
        Assert.AreEqual(Sweep(transform: s_rotate), list.Resources[first]);
        Assert.AreEqual(Sweep(endAngle: 4f, transform: s_rotate), list.Resources[other]);
    }

    [TestMethod]
    public void Builder_FillWithASweepGradientRecordsTheCommand()
    {
        var builder = new DisplayListBuilder(BuilderFixtures.Page);
        PathId path = builder.AddPath(BuilderFixtures.Square);

        builder.FillPath(path, builder.AddPaint(Sweep()));

        Assert.AreEqual(1, builder.Build().CommandCount);
    }
}
