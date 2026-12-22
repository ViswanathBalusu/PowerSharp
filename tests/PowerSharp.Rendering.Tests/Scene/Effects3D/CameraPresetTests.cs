// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Numerics;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Scene;
using PowerSharp.Tests.Diagnostics;

namespace PowerSharp.Rendering.Tests.Scene.Effects3D;

[TestClass]
public sealed class CameraPresetTests
{
    private static readonly SizeF s_box = new(200, 100);

    [TestMethod]
    public void EveryPreset_GivesAProjection()
    {
        foreach (PresetCamera preset in Enum.GetValues<PresetCamera>())
        {
            Matrix3x2 matrix = CameraTransform.Create(preset).GetAffine(s_box);

            Assert.IsTrue(float.IsFinite(matrix.GetDeterminant()) && matrix.GetDeterminant() != 0, preset.ToString());
        }
    }

    [TestMethod]
    public void Table_EqualsTheDocument()
    {
        string[][] rows = [.. File.ReadLines(RepositoryFiles.Path("docs/rendering/3d-presets.md"))
            .Select(line => line.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .Where(cells => cells.Length == 9 && PresetCameraTokens.GetPresetCamera(cells[0]) != PresetCamera.Unknown)];

        Assert.HasCount(CameraPresets.Count, rows);
        Assert.HasCount(62, rows.Select(cells => cells[0]).Distinct());
        foreach (string[] cells in rows)
        {
            CameraPresetDefinition definition = CameraPresets.Get(PresetCameraTokens.GetPresetCamera(cells[0]));
            Assert.AreEqual(Enum.Parse<CameraProjection>(cells[1], ignoreCase: true), definition.Projection, cells[0]);
            Assert.AreEqual(Angle.FromDegrees(Number(cells[2])), definition.Rotation.Latitude, cells[0]);
            Assert.AreEqual(Angle.FromDegrees(Number(cells[3])), definition.Rotation.Longitude, cells[0]);
            Assert.AreEqual(Angle.FromDegrees(Number(cells[4])), definition.Rotation.Revolution, cells[0]);
            Assert.AreEqual(Angle.FromDegrees(Number(cells[5])), definition.FieldOfView, cells[0]);
            Assert.AreEqual((int)Number(cells[6]), definition.SideX, cells[0]);
            Assert.AreEqual((int)Number(cells[7]), definition.SideY, cells[0]);
            Assert.AreEqual(Number(cells[8]), definition.DepthScale, cells[0]);
        }
    }

    [TestMethod]
    public void Project_MatchesCornersWorkedOutByHand()
    {
        // A turn of 60 degrees by the longitude halves the width; a flat front camera changes nothing.
        var turned = CameraTransform.Create(new Camera3D(PresetCamera.OrthographicFront, null, null, new Rotation3D(default, Angle.FromDegrees(60), default)));
        Near(new Vector2(50, 40), turned.Project(new Vector3(100, 40, 0), s_box));
        Near(new Vector2(150, 10), Vector2.Transform(new Vector2(200, 10), turned.GetAffine(s_box)));

        // Depth 10 of an oblique top-left camera shifts by 10 x 0.5 / sqrt 2 to the bottom right.
        Near(new Vector2(3.5355f, 3.5355f), CameraTransform.Create(PresetCamera.LegacyObliqueTopLeft).Project(new Vector3(0, 0, 10), s_box));

        // 45 degrees of view: the eye is 453.5433 / tan 22.5 = 1094.945 pt away, so depth 100 magnifies by 1.100503.
        Near(new Vector2(110.0503f, 0), CameraTransform.Create(PresetCamera.PerspectiveFront).Project(new Vector3(100, 0, 100), s_box));

        var zoomed = CameraTransform.Create(new Camera3D(PresetCamera.OrthographicFront, null, Ratio.FromPercent(200), null));
        Near(new Vector2(-100, -50), Vector2.Transform(Vector2.Zero, zoomed.GetAffine(s_box)));
    }

    private static double Number(string text)
    {
        return double.Parse(text, CultureInfo.InvariantCulture);
    }

    private static void Near(Vector2 expected, Vector2 actual)
    {
        Assert.AreEqual(expected.X, actual.X, 0.01f);
        Assert.AreEqual(expected.Y, actual.Y, 0.01f);
    }
}
