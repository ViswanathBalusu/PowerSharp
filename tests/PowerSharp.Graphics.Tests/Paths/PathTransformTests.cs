// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Numerics;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Graphics.Tests.Paths;

/// <summary>Tests of <see cref="PathTransform"/> (FR-DLS-021, FR-DLS-025).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DLS-021")]
[Requirement("FR-DLS-025")]
[Requirement("TR-DLS-003")]
public sealed class PathTransformTests
{
    private static Path Sample()
    {
        return new PathBuilder()
            .MoveTo(new Vector2(1f, 2f)).LineTo(new Vector2(10f, 2f)).QuadTo(new Vector2(12f, 5f), new Vector2(10f, 8f))
            .CubicTo(new Vector2(8f, 9f), new Vector2(3f, 9f), new Vector2(1f, 8f)).Close()
            .MoveTo(new Vector2(-4f, -4f)).LineTo(new Vector2(-4f, -4f)).MoveTo(new Vector2(20f, 20f)).Close()
            .ToPath();
    }

    [TestMethod]
    public void IdentityAndEmpty_ReturnTheSameInstance()
    {
        Path path = Sample();
        Assert.AreSame(path, PathTransform.Transform(path, Matrix3x2.Identity));
        Assert.AreSame(Path.Empty, PathTransform.Transform(Path.Empty, Matrix3x2.CreateRotation(1f)));
    }

    [TestMethod]
    public void EveryPoint_IsMappedWithTheRowVectorConvention()
    {
        Path path = Sample();
        Matrix3x2 matrix = Matrix3x2.CreateScale(2f, -0.5f) * Matrix3x2.CreateSkew(0.3f, 0.1f) * Matrix3x2.CreateRotation(0.7f) * Matrix3x2.CreateTranslation(15f, -9f);

        Path result = PathTransform.Transform(path, matrix);
        Assert.AreEqual(path.PointCount, result.PointCount);
        for (int i = 0; i < path.PointCount; i++)
        {
            var expected = Vector2.Transform(path.Points[i], matrix);
            Assert.IsTrue(Vector2.Distance(expected, result.Points[i]) < 1e-5f, $"Point {i}: expected {expected}, got {result.Points[i]}.");
        }
    }

    [TestMethod]
    public void AffineMaps_KeepVerbsSubpathsAndZeroLengthSubpaths()
    {
        Path path = Sample();
        foreach (Matrix3x2 matrix in new[]
        {
            Matrix3x2.CreateTranslation(5f, 5f),
            Matrix3x2.CreateRotation(2f),
            Matrix3x2.CreateScale(-1f, 1f),
            Matrix3x2.CreateSkew(1f, 0.5f),
            new Matrix3x2(0f, 0f, 0f, 0f, 3f, 4f),
        })
        {
            Path result = PathTransform.Transform(path, matrix);
            CollectionAssert.AreEqual(path.Verbs.ToArray(), result.Verbs.ToArray());
            Assert.AreEqual(path.SubpathCount, result.SubpathCount);
            Assert.AreEqual(path.PointCount, result.PointCount);
        }

        // A singular matrix collapses every point but keeps the structure.
        Path collapsed = PathTransform.Transform(path, new Matrix3x2(0f, 0f, 0f, 0f, 3f, 4f));
        Assert.IsTrue(collapsed.Points.ToArray().All(static p => p == new Vector2(3f, 4f)));
        Assert.AreEqual(new RectangleF(3f, 4f, 0f, 0f), collapsed.Bounds);
    }

    [TestMethod]
    public void SourcePath_IsNotChanged()
    {
        Path path = Sample();
        Vector2[] before = path.Points.ToArray();
        RectangleF boundsBefore = path.Bounds;
        _ = PathTransform.Transform(path, Matrix3x2.CreateRotation(1f) * Matrix3x2.CreateTranslation(3f, 4f));
        CollectionAssert.AreEqual(before, path.Points.ToArray());
        Assert.AreEqual(boundsBefore, path.Bounds);
    }

    [TestMethod]
    public void TransformedPath_HasBoundsOfItsOwnGeometry()
    {
        var ellipse = new PathBuilder().ArcTo(Vector2.Zero, new Vector2(40f, 10f), 0f, 0f, (float)(2 * Math.PI)).ToPath();
        Path rotated = PathTransform.Transform(ellipse, Matrix3x2.CreateRotation((float)(Math.PI / 4)));

        // Half extent of a 40 x 10 ellipse turned by 45 degrees: sqrt((40^2 + 10^2) / 2).
        double expected = Math.Sqrt((1600.0 + 100.0) / 2.0);
        Assert.AreEqual(expected, rotated.Bounds.Right, 0.02);
        Assert.AreEqual(-expected, rotated.Bounds.Left, 0.02);
        Assert.AreEqual(expected, rotated.Bounds.Bottom, 0.02);
        Assert.AreEqual(PathBounds.Compute(rotated), rotated.Bounds);
    }

    [TestMethod]
    public void TransformThenInverse_RestoresThePoints()
    {
        Random random = TestRandom.Create();
        for (int n = 0; n < 100; n++)
        {
            Path path = PathSampling.RandomPath(random, 100);
            Matrix3x2 matrix = PathSampling.RandomMatrix(random);
            Assert.IsTrue(Matrix3x2.Invert(matrix, out Matrix3x2 inverse));

            Path back = PathTransform.Transform(PathTransform.Transform(path, matrix), inverse);
            for (int i = 0; i < path.PointCount; i++)
            {
                Assert.IsTrue(Vector2.Distance(path.Points[i], back.Points[i]) < 5e-3f, $"path {n} point {i}");
            }
        }
    }

    [TestMethod]
    public void Transform_IsDeterministic()
    {
        Path path = Sample();
        Matrix3x2 matrix = Matrix3x2.CreateRotation(0.3f) * Matrix3x2.CreateTranslation(1f, 2f);
        Assert.AreEqual(PathTransform.Transform(path, matrix), PathTransform.Transform(path, matrix));
    }

    [TestMethod]
    public void InvalidArguments_Throw()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => PathTransform.Transform(null!, Matrix3x2.Identity));
        Assert.AreEqual("matrix", Assert.ThrowsExactly<ArgumentException>(() => PathTransform.Transform(Sample(), new Matrix3x2(float.PositiveInfinity, 0f, 0f, 1f, 0f, 0f))).ParamName);
        Assert.AreEqual("matrix", Assert.ThrowsExactly<ArgumentException>(() => PathTransform.Transform(Sample(), new Matrix3x2(1f, 0f, 0f, 1f, float.NaN, 0f))).ParamName);

        // A finite matrix that pushes a point beyond the float range.
        var big = new PathBuilder().MoveTo(new Vector2(3e38f, 0f)).LineTo(new Vector2(0f, 0f)).ToPath();
        Assert.AreEqual("matrix", Assert.ThrowsExactly<ArgumentException>(() => PathTransform.Transform(big, Matrix3x2.CreateScale(10f))).ParamName);
    }
}
