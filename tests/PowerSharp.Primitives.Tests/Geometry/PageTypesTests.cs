// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using System.Reflection;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests.Geometry;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CORE-087")]
public sealed class PageTypesTests
{
    [TestMethod]
    [DataRow(0f, 0f)]
    [DataRow(1.5f, -2.25f)]
    [DataRow(float.MaxValue, float.MinValue)]
    [DataRow(float.PositiveInfinity, float.NegativeInfinity)]
    public void PointF_VectorRoundTrip_KeepsBothComponents(float x, float y)
    {
        PointF point = new(x, y);

        Vector2 vector = point;
        PointF back = vector;

        Assert.AreEqual(new Vector2(x, y), vector);
        Assert.AreEqual(point, back);
        Assert.AreEqual(point, PointF.FromVector2(point.ToVector2()));
    }

    [TestMethod]
    public void PointF_VectorRoundTripOfNaN_StaysNaN()
    {
        PointF point = new(float.NaN, 1f);

        var back = PointF.FromVector2(point.ToVector2());

        Assert.IsTrue(float.IsNaN(back.X));
        Assert.AreEqual(1f, back.Y);
    }

    [TestMethod]
    [DataRow(0f, 0f)]
    [DataRow(720f, 540f)]
    [DataRow(-3f, 0.5f)]
    public void SizeF_VectorRoundTrip_MapsWidthToXAndHeightToY(float width, float height)
    {
        SizeF size = new(width, height);

        var vector = (Vector2)size;
        var back = (SizeF)vector;

        Assert.AreEqual(width, vector.X);
        Assert.AreEqual(height, vector.Y);
        Assert.AreEqual(size, back);
        Assert.AreEqual(size, SizeF.FromVector2(size.ToVector2()));
    }

    [TestMethod]
    public void RectangleF_LocationAndSize_RoundTripThroughVectors()
    {
        RectangleF rect = new(10f, 20f, 300f, 150f);

        Vector2 location = rect.Location;
        var size = (Vector2)rect.Size;
        RectangleF back = new(PointF.FromVector2(location), SizeF.FromVector2(size));

        Assert.AreEqual(new Vector2(10f, 20f), location);
        Assert.AreEqual(new Vector2(300f, 150f), size);
        Assert.AreEqual(rect, back);
    }

    [TestMethod]
    public void Default_AllThreeTypes_AreZero()
    {
        Assert.AreEqual(new PointF(0f, 0f), default(PointF));
        Assert.AreEqual(new SizeF(0f, 0f), default(SizeF));
        Assert.AreEqual(new RectangleF(0f, 0f, 0f, 0f), default(RectangleF));
        Assert.IsTrue(default(SizeF).IsEmpty);
    }

    [TestMethod]
    public void PointF_Offset_AddsEachDistanceToItsComponent()
    {
        PointF moved = new PointF(1f, 2f).Offset(0.5f, -4f);

        Assert.AreEqual(new PointF(1.5f, -2f), moved);
    }

    [TestMethod]
    public void Equals_SameComponents_AreEqualWithEqualHashCodes()
    {
        Assert.AreEqual(new PointF(1f, 2f), new PointF(1f, 2f));
        Assert.AreEqual(new PointF(1f, 2f).GetHashCode(), new PointF(1f, 2f).GetHashCode());
        Assert.AreEqual(new SizeF(3f, 4f).GetHashCode(), new SizeF(3f, 4f).GetHashCode());
        Assert.AreEqual(new RectangleF(1f, 2f, 3f, 4f).GetHashCode(), new RectangleF(1f, 2f, 3f, 4f).GetHashCode());
        Assert.AreNotEqual(new PointF(1f, 2f), new PointF(2f, 1f));
        Assert.AreNotEqual(new SizeF(3f, 4f), new SizeF(4f, 3f));
        Assert.AreNotEqual(new RectangleF(1f, 2f, 3f, 4f), new RectangleF(1f, 2f, 3f, 5f));
    }

    [TestMethod]
    public void Equals_PositiveAndNegativeZero_AreEqualWithEqualHashCodes()
    {
        PointF positive = new(0f, 0f);
        PointF negative = new(-0f, -0f);

        Assert.AreEqual(positive, negative);
        Assert.AreEqual(positive.GetHashCode(), negative.GetHashCode());
        Assert.IsTrue(positive == negative);
    }

    [TestMethod]
    public void Equals_NaNComponents_AreEqualToThemselvesWithEqualHashCodes()
    {
        RectangleF a = new(float.NaN, 0f, 1f, 1f);
        RectangleF b = new(float.NaN, 0f, 1f, 1f);

        Assert.AreEqual(a, b);
        Assert.AreEqual(a.GetHashCode(), b.GetHashCode());
    }

    [TestMethod]
    public void Operators_EqualityAndInequality_FollowValueEquality()
    {
        Assert.IsTrue(new SizeF(1f, 2f) == new SizeF(1f, 2f));
        Assert.IsTrue(new SizeF(1f, 2f) != new SizeF(1f, 3f));
        Assert.IsTrue(new RectangleF(1f, 2f, 3f, 4f) == new RectangleF(1f, 2f, 3f, 4f));
    }

    [TestMethod]
    public void IsFinite_NaNOrInfinity_IsFalse()
    {
        Assert.IsTrue(new PointF(1f, 2f).IsFinite);
        Assert.IsFalse(new PointF(float.NaN, 2f).IsFinite);
        Assert.IsFalse(new PointF(1f, float.NegativeInfinity).IsFinite);
        Assert.IsTrue(new SizeF(1f, 2f).IsFinite);
        Assert.IsFalse(new SizeF(float.PositiveInfinity, 2f).IsFinite);
        Assert.IsFalse(new SizeF(1f, float.NaN).IsFinite);
    }

    [TestMethod]
    [DataRow(1f, 1f, false)]
    [DataRow(0f, 1f, true)]
    [DataRow(1f, 0f, true)]
    [DataRow(-1f, 5f, true)]
    [DataRow(5f, -1f, true)]
    [DataRow(float.NaN, 5f, true)]
    [DataRow(5f, float.NaN, true)]
    [DataRow(float.PositiveInfinity, 1f, false)]
    public void SizeF_IsEmpty_IsTrueWhenAnExtentIsNotPositive(float width, float height, bool expected)
    {
        Assert.AreEqual(expected, new SizeF(width, height).IsEmpty);
    }

    [TestMethod]
    public void Deconstruct_AllThreeTypes_ReturnTheComponentsInOrder()
    {
        (float px, float py) = new PointF(1f, 2f);
        (float sw, float sh) = new SizeF(3f, 4f);
        (float rx, float ry, float rw, float rh) = new RectangleF(5f, 6f, 7f, 8f);

        Assert.AreEqual((1f, 2f, 3f, 4f, 5f, 6f, 7f, 8f), (px, py, sw, sh, rx, ry, rw, rh));
    }

    [TestMethod]
    public void PrimitivesAssembly_References_DoesNotIncludeSystemDrawing()
    {
        Assembly assembly = typeof(PointF).Assembly;

        string[] drawing = [.. assembly.GetReferencedAssemblies()
            .Select(static name => name.Name ?? string.Empty)
            .Where(static name => name.StartsWith("System.Drawing", StringComparison.Ordinal))];

        Assert.IsEmpty(drawing, "PowerSharp.Primitives must not reference System.Drawing: " + string.Join(", ", drawing));
    }

    [TestMethod]
    public void PageTypes_Members_DoNotExposeSystemDrawingTypes()
    {
        Type[] types = [typeof(PointF), typeof(SizeF), typeof(RectangleF), typeof(Tolerance)];

        foreach (Type type in types)
        {
            foreach (MethodBase member in type.GetMembers(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly).OfType<MethodBase>())
            {
                foreach (ParameterInfo parameter in member.GetParameters())
                {
                    Assert.IsFalse(IsSystemDrawing(parameter.ParameterType), $"{type.Name}.{member.Name} parameter {parameter.Name}");
                }

                if (member is MethodInfo method)
                {
                    Assert.IsFalse(IsSystemDrawing(method.ReturnType), $"{type.Name}.{method.Name} return type");
                }
            }
        }
    }

    private static bool IsSystemDrawing(Type type)
    {
        return type.Namespace is not null && type.Namespace.StartsWith("System.Drawing", StringComparison.Ordinal);
    }
}
