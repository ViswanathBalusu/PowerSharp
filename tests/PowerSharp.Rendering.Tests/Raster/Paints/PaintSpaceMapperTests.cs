// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Graphics.Paints;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Raster.Compositing;
using PowerSharp.Rendering.Raster.Paints;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Raster.Paints;

/// <summary>
/// The paint-space mapper and the shader factory (T25.03.01, FR-RAS-130, FR-RAS-131, RR-RAS-001, spec 25 section 4.7): pixel centres
/// are mapped through the inverse of paint transform × current transform, directly and never accumulated, and a paint space that has no
/// inverse draws nothing. The expected points are worked out by hand from the row-vector convention p' = p × M (spec 03 section 3).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-RAS-131")]
[Requirement("RR-RAS-001")]
public sealed class PaintSpaceMapperTests
{
    private static PaintSpaceMapper Mapper(Matrix3x2 paintToDevice)
    {
        Assert.IsTrue(PaintSpaceMapper.TryCreate(paintToDevice, out PaintSpaceMapper mapper));
        return mapper;
    }

    private static LinearGradientPaint Gradient(Matrix3x2? transform)
    {
        var stops = GradientStops.Create([new GradientStop(0f, new ColorF(1f, 0f, 0f, 1f)), new GradientStop(1f, new ColorF(0f, 0f, 1f, 1f))]);
        return new LinearGradientPaint(new PointF(0f, 0f), new PointF(10f, 0f), stops, transform: transform);
    }

    [TestMethod]
    public void UnderTheIdentity_ThePixelCentreIsTheHalfIntegerPoint()
    {
        PaintSpaceMapper mapper = Mapper(Matrix3x2.Identity);

        mapper.Map(0, 0, out float x, out float y);
        Assert.AreEqual(0.5f, x);
        Assert.AreEqual(0.5f, y);

        mapper.Map(3, 7, out x, out y);
        Assert.AreEqual(3.5f, x);
        Assert.AreEqual(7.5f, y);
    }

    [TestMethod]
    public void UnderATranslation_ThePixelCentreIsShiftedBackIntoPaintSpace()
    {
        // The paint is moved by (10, 20) on the device, so device (3.5, 4.5) is paint (-6.5, -15.5).
        PaintSpaceMapper mapper = Mapper(Matrix3x2.CreateTranslation(10f, 20f));

        mapper.Map(3, 4, out float x, out float y);

        Assert.AreEqual(-6.5f, x);
        Assert.AreEqual(-15.5f, y);
    }

    [TestMethod]
    public void UnderAScale_ThePixelCentreIsDividedByTheFactors()
    {
        // Scale (2, 4): device (3.5, 4.5) is paint (1.75, 1.125); both are exact in binary.
        PaintSpaceMapper mapper = Mapper(Matrix3x2.CreateScale(2f, 4f));

        mapper.Map(3, 4, out float x, out float y);

        Assert.AreEqual(1.75f, x);
        Assert.AreEqual(1.125f, y);
    }

    [TestMethod]
    public void UnderARotation_ThePixelCentreIsRotatedBack()
    {
        // p' = p × M with M = [[0, 1], [-1, 0]] maps (x, y) to (-y, x); so device (u, v) is paint (v, -u).
        PaintSpaceMapper mapper = Mapper(new Matrix3x2(0f, 1f, -1f, 0f, 0f, 0f));

        mapper.Map(3, 4, out float x, out float y);

        Assert.AreEqual(4.5f, x);
        Assert.AreEqual(-3.5f, y);
    }

    [TestMethod]
    public void PaintSpaceIsThePaintTransformTimesTheCurrentTransform()
    {
        // The paint transform scales by 2 and the current transform rotates by a quarter turn and moves by (100, 0):
        // p × scale = (2x, 2y); × rotation = (-2y, 2x); + (100, 0) = (100 − 2y, 2x). The inverse is x = v ÷ 2, y = (100 − u) ÷ 2.
        LinearGradientPaint paint = Gradient(Matrix3x2.CreateScale(2f));
        var current = new Matrix3x2(0f, 1f, -1f, 0f, 100f, 0f);

        Assert.IsTrue(PaintSpaceMapper.TryCreate(paint, current, out PaintSpaceMapper mapper));

        mapper.Map(3, 4, out float x, out float y);
        Assert.AreEqual(2.25f, x);
        Assert.AreEqual(48.25f, y);
        Assert.AreEqual(new Matrix3x2(0f, 2f, -2f, 0f, 100f, 0f), mapper.PaintToDevice);
    }

    [TestMethod]
    public void TheOrderOfThePaintTransformAndTheCurrentTransformMatters()
    {
        // Translation by (10, 0) then scale by 2 puts the paint origin at device x = 20, not 10.
        LinearGradientPaint paint = Gradient(Matrix3x2.CreateTranslation(10f, 0f));

        Assert.IsTrue(PaintSpaceMapper.TryCreate(paint, Matrix3x2.CreateScale(2f), out PaintSpaceMapper mapper));

        // Device pixel 20 has its centre at 20.5, which is paint x = (20.5 − 20) ÷ 2 = 0.25.
        mapper.Map(20, 0, out float x, out float y);
        Assert.AreEqual(0.25f, x);
        Assert.AreEqual(0.25f, y);
    }

    [TestMethod]
    public void ThePointOfPixel4095_IsTheDirectEvaluationBitForBit()
    {
        var m = new Matrix3x2(1.3f, 0.2f, -0.4f, 0.9f, 17.25f, -3.5f);
        PaintSpaceMapper mapper = Mapper(m);

        // The inverse, worked out in double precision from the entries as floats and stored as float once.
        double a = m.M11;
        double b = m.M12;
        double c = m.M21;
        double d = m.M22;
        double e = m.M31;
        double f = m.M32;
        double det = (a * d) - (b * c);
        float ia = (float)(d / det);
        float ib = (float)(-b / det);
        float ic = (float)(-c / det);
        float id = (float)(a / det);
        float ie = (float)(((c * f) - (d * e)) / det);
        float iff = (float)(((b * e) - (a * f)) / det);

        foreach ((int px, int py) in new[] { (4095, 0), (4095, 77), (4095, 4095), (0, 4095), (1, 2) })
        {
            float cx = px + 0.5f;
            float cy = py + 0.5f;
            float expectedX = (ie + (cx * ia)) + (cy * ic);
            float expectedY = (iff + (cx * ib)) + (cy * id);

            mapper.Map(px, py, out float x, out float y);

            Assert.AreEqual(BitConverter.SingleToInt32Bits(expectedX), BitConverter.SingleToInt32Bits(x), $"x at ({px}, {py})");
            Assert.AreEqual(BitConverter.SingleToInt32Bits(expectedY), BitConverter.SingleToInt32Bits(y), $"y at ({px}, {py})");

            // And it is the true point to well within a thousandth of a paint unit.
            double dx = px + 0.5 - e;
            double dy = py + 0.5 - f;
            Assert.AreEqual(((dx * d) - (dy * c)) / det, x, 1e-3);
            Assert.AreEqual(((dy * a) - (dx * b)) / det, y, 1e-3);
        }
    }

    [TestMethod]
    public void ARowSegment_GivesEveryPixelTheValueOfItsDirectEvaluationWhereverTheSegmentStarts()
    {
        PaintSpaceMapper mapper = Mapper(new Matrix3x2(0.37f, 0.11f, -0.23f, 0.61f, 5.5f, -9.25f));
        float[] wholeX = new float[4200];
        float[] wholeY = new float[4200];
        mapper.MapRow(0, 31, wholeX, wholeY);

        foreach (int start in new[] { 0, 1, 3, 4, 5, 15, 16, 1023, 1024, 4095 })
        {
            foreach (int length in new[] { 1, 2, 3, 4, 7, 8, 100 })
            {
                float[] px = new float[length];
                float[] py = new float[length];
                mapper.MapRow(start, 31, px, py);

                for (int i = 0; i < length; i++)
                {
                    Assert.AreEqual(BitConverter.SingleToInt32Bits(wholeX[start + i]), BitConverter.SingleToInt32Bits(px[i]), $"x, start {start}, length {length}, pixel {i}");
                    Assert.AreEqual(BitConverter.SingleToInt32Bits(wholeY[start + i]), BitConverter.SingleToInt32Bits(py[i]), $"y, start {start}, length {length}, pixel {i}");
                }
            }
        }

        mapper.Map(4095, 31, out float x, out float y);
        Assert.AreEqual(BitConverter.SingleToInt32Bits(x), BitConverter.SingleToInt32Bits(wholeX[4095]));
        Assert.AreEqual(BitConverter.SingleToInt32Bits(y), BitConverter.SingleToInt32Bits(wholeY[4095]));
    }

    [TestMethod]
    public void ASecondCoordinateSpanThatIsTooShort_IsRefused()
    {
        PaintSpaceMapper mapper = Mapper(Matrix3x2.Identity);

        Assert.ThrowsExactly<ArgumentException>(() => mapper.MapRow(0, 0, new float[4], new float[3]));
    }

    [TestMethod]
    public void TheInverse_IsComputedInDoubleAndStoredAsFloat()
    {
        // 1 ÷ 3 and 1 ÷ 7 divided in double precision and rounded to float once.
        var m = new Matrix3x2(3f, 0f, 0f, 7f, 0f, 0f);
        PaintSpaceMapper mapper = Mapper(m);

        Assert.AreEqual((float)(1.0 / 3.0), mapper.DxX);
        Assert.AreEqual((float)(1.0 / 7.0), mapper.DyY);
        Assert.AreEqual(0f, mapper.DxY);
        Assert.AreEqual(0f, mapper.DyX);
        Assert.AreEqual(0f, mapper.OriginX);
        Assert.AreEqual(0f, mapper.OriginY);
    }

    [TestMethod]
    public void ASingularPaintSpace_HasNoMapperAndDrawsNothing()
    {
        var flatX = new Matrix3x2(0f, 0f, 0f, 1f, 5f, 5f);

        Assert.IsFalse(PaintSpaceMapper.TryCreate(flatX, out _));

        // Singular through the paint transform, through the current transform and through their product.
        LinearGradientPaint singularPaint = Gradient(flatX);
        Assert.IsFalse(PaintSpaceMapper.TryCreate(singularPaint, Matrix3x2.Identity, out _));
        Assert.IsFalse(ShaderFactory.TryCreate(singularPaint, Matrix3x2.Identity, out SpanSource source));
        Assert.IsTrue(source.IsConstant && source.IsTransparent);

        LinearGradientPaint plain = Gradient(null);
        Assert.IsFalse(PaintSpaceMapper.TryCreate(plain, flatX, out _));
        Assert.IsFalse(ShaderFactory.TryCreate(plain, flatX, out _));

        // Determinant below the threshold of 1e-12 of Affine.TryInvert.
        Assert.IsFalse(PaintSpaceMapper.TryCreate(Matrix3x2.CreateScale(1e-7f, 1e-7f), out _));
    }

    [TestMethod]
    public void APaintSpaceThatIsNotFinite_HasNoMapper()
    {
        Assert.IsFalse(PaintSpaceMapper.TryCreate(new Matrix3x2(float.NaN, 0f, 0f, 1f, 0f, 0f), out _));
        Assert.IsFalse(PaintSpaceMapper.TryCreate(new Matrix3x2(1f, 0f, 0f, 1f, float.PositiveInfinity, 0f), out _));

        // The product of two finite matrices overflows a float.
        LinearGradientPaint paint = Gradient(Matrix3x2.CreateScale(3e38f));
        Assert.IsFalse(PaintSpaceMapper.TryCreate(paint, Matrix3x2.CreateScale(3e38f), out _));
    }

    [TestMethod]
    public void AnInvertiblePaintSpace_ReachesTheFactoryWhichHasNoShaderForTheKindYet()
    {
        // The sweep gradient is a task of M3 (FR-RAS-141); until then a valid sweep gradient draws nothing, as the spec's task order says.
        var stops = GradientStops.Create([new GradientStop(0f, new ColorF(1f, 0f, 0f, 1f)), new GradientStop(1f, new ColorF(0f, 0f, 1f, 1f))]);
        var sweep = new SweepGradientPaint(new PointF(5f, 5f), 0f, 90f, stops);
        Assert.IsTrue(PaintSpaceMapper.TryCreate(sweep, Matrix3x2.Identity, out _));
        Assert.IsFalse(ShaderFactory.TryCreate(sweep, Matrix3x2.Identity, out _));

        // The linear gradient has its shader (T25.03.03).
        Assert.IsTrue(ShaderFactory.TryCreate(Gradient(null), Matrix3x2.Identity, out SpanSource linear));
        Assert.IsFalse(linear.IsConstant);
    }

    [TestMethod]
    public void ANullPaint_IsRefused()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => ShaderFactory.TryCreate(null!, Matrix3x2.Identity, out _));
        Assert.ThrowsExactly<ArgumentNullException>(() => PaintSpaceMapper.TryCreate(null!, Matrix3x2.Identity, out _));
    }
}
