// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Scene;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Scene.Effects3D;

/// <summary>The affine camera projection (T24.06.03, spec 24 section 6.8.1); <see cref="CameraTransform"/> does it. Every expected value is worked out here from the geometry.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SCN-185")]
public sealed class AffineCameraProjectorTests
{
    private const float Tolerance = 0.01f;

    private static readonly SizeF s_box = new(100, 60);

    private static void AssertMaps(Matrix3x2 map, float x, float y, double expectedX, double expectedY)
    {
        var actual = Vector2.Transform(new Vector2(x, y), map);
        Assert.AreEqual(expectedX, actual.X, Tolerance, $"x of ({x}, {y})");
        Assert.AreEqual(expectedY, actual.Y, Tolerance, $"y of ({x}, {y})");
    }

    [TestMethod]
    public void IsometricTopUp_TurnsTheCornersByTheRotationOfThePreset()
    {
        Matrix3x2 map = CameraTransform.Create(PresetCamera.IsometricTopUp).GetAffine(s_box);

        // The rotation of the preset, applied to a point of the plane z = 0 in the order longitude, latitude, revolution (spec 24 section 6.8.1); the view is parallel.
        double lat = 324.604 * Math.PI / 180;
        double lon = 314.719 * Math.PI / 180;
        double rev = 60.162 * Math.PI / 180;
        foreach ((float x, float y) in new[] { (0f, 0f), (100f, 0f), (0f, 60f), (100f, 60f) })
        {
            double dx = x - 50;
            double dy = y - 30;
            double x1 = dx * Math.Cos(lon);
            double z1 = dx * Math.Sin(lon);
            double y2 = (dy * Math.Cos(lat)) + (z1 * Math.Sin(lat));
            double x3 = (x1 * Math.Cos(rev)) + (y2 * Math.Sin(rev));
            double y3 = (y2 * Math.Cos(rev)) - (x1 * Math.Sin(rev));
            AssertMaps(map, x, y, 50 + x3, 30 + y3);
        }
    }

    [TestMethod]
    [DataRow(PresetCamera.ObliqueTopLeft)]
    [DataRow(PresetCamera.PerspectiveFront)]
    public void ACameraThatLooksStraightAtTheFace_LeavesItsCorners(PresetCamera preset)
    {
        // The front face lies in the plane z = 0: an oblique camera shifts by depth, and a perspective one scales by depth, so nothing moves.
        Matrix3x2 map = CameraTransform.Create(preset).GetAffine(s_box);

        AssertMaps(map, 0, 0, 0, 0);
        AssertMaps(map, 100, 0, 100, 0);
        AssertMaps(map, 0, 60, 0, 60);
        AssertMaps(map, 100, 60, 100, 60);
    }

    [TestMethod]
    public void ARotationOfTheCamera_ReplacesThatOfThePreset()
    {
        var turned = new Camera3D(PresetCamera.OrthographicFront, null, null, new Rotation3D(Angle.FromDegrees(0), Angle.FromDegrees(0), Angle.FromDegrees(90)));

        Matrix3x2 map = CameraTransform.Create(turned).GetAffine(s_box);

        // A quarter turn about the centre (50, 30): right goes up and down goes right.
        AssertMaps(map, 0, 0, 50 - 30, 30 + 50);
        AssertMaps(map, 100, 0, 50 - 30, 30 - 50);
        AssertMaps(map, 0, 60, 50 + 30, 30 + 50);
    }
}
