// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PowerSharp.CorpusDecks;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Testing;
using PowerSharp.Tests.Diagnostics;

namespace PowerSharp.Tests.Formatting.ThreeD;

/// <summary>
/// Tests of the camera preset definitions of T10.04.04 (<see cref="CameraPresets"/>, FR-FMT-185): completeness, normalized rotations and
/// agreement with marker positions measured in a PowerPoint render of the deck of <c>tools/corpus-decks/GenerateCameraPresetDeck.cs</c>.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-FMT-185")]
public sealed class CameraPresetTests
{
    private static IEnumerable<PresetCamera> Presets => Enum.GetValues<PresetCamera>().Where(static p => p != PresetCamera.Unknown);

    [TestMethod]
    public void Table_HasEveryPreset()
    {
        Assert.AreEqual(62, CameraPresets.Count);
        Assert.AreEqual(62, Presets.Count());
        Assert.AreEqual(62, Presets.Select(CameraPresets.Get).Distinct().Count());
    }

    [TestMethod]
    public void Rotations_AreNormalized()
    {
        foreach (PresetCamera preset in Presets)
        {
            Rotation3D rotation = CameraPresets.Get(preset).Rotation;
            foreach (Angle angle in new[] { rotation.Latitude, rotation.Longitude, rotation.Revolution })
            {
                Assert.IsTrue(angle.Units is >= 0 and < Angle.FullCircleUnits, $"{preset}: {angle.Units}");
            }
        }
    }

    [TestMethod]
    public void FieldsOfView_AreBetweenZeroAndAHalfTurn()
    {
        foreach (PresetCamera preset in Presets)
        {
            Assert.IsTrue(CameraPresets.Get(preset).FieldOfView.Degrees is > 0 and < 180, preset.ToString());
        }
    }

    // The names of ST_PresetCameraType say which family a preset belongs to; legacyObliqueFront shows no depth.
    [TestMethod]
    public void Projection_MatchesTheFamilyOfThePreset()
    {
        foreach (PresetCamera preset in Presets)
        {
            string name = preset.ToString();
            CameraProjection expected = name.Contains("Perspective", StringComparison.Ordinal) ? CameraProjection.Perspective
                : name.Contains("Oblique", StringComparison.Ordinal) && preset != PresetCamera.LegacyObliqueFront ? CameraProjection.Oblique
                : CameraProjection.Orthographic;
            Assert.AreEqual(expected, CameraPresets.Get(preset).Projection, name);
        }
    }

    [TestMethod]
    public void Sides_MatchTheNameOfObliqueAndLegacyPresets()
    {
        foreach (PresetCamera preset in Presets)
        {
            string name = preset.ToString();
            bool sided = name.Contains("Oblique", StringComparison.Ordinal) || name.StartsWith("Legacy", StringComparison.Ordinal);
            int x = !sided ? 0 : name.EndsWith("Left", StringComparison.Ordinal) ? -1 : name.EndsWith("Right", StringComparison.Ordinal) ? 1 : 0;
            int y = !sided ? 0 : name.Contains("Top", StringComparison.Ordinal) ? -1 : name.Contains("Bottom", StringComparison.Ordinal) ? 1 : 0;
            CameraPresetDefinition definition = CameraPresets.Get(preset);
            Assert.AreEqual((x, y), (definition.SideX, definition.SideY), name);
            Assert.AreEqual(definition.Projection == CameraProjection.Oblique, definition.DepthScale > 0, name);
        }
    }

    // A left preset and its right counterpart are mirror images: the latitude stays, longitude and revolution change sign.
    [TestMethod]
    [DataRow(PresetCamera.IsometricLeftUp, PresetCamera.IsometricRightDown)]
    [DataRow(PresetCamera.IsometricLeftDown, PresetCamera.IsometricRightUp)]
    [DataRow(PresetCamera.IsometricTopUp, PresetCamera.IsometricTopDown)]
    [DataRow(PresetCamera.IsometricBottomUp, PresetCamera.IsometricBottomDown)]
    [DataRow(PresetCamera.IsometricOffAxis1Left, PresetCamera.IsometricOffAxis2Right)]
    [DataRow(PresetCamera.IsometricOffAxis1Right, PresetCamera.IsometricOffAxis2Left)]
    [DataRow(PresetCamera.IsometricOffAxis1Top, PresetCamera.IsometricOffAxis2Top)]
    [DataRow(PresetCamera.IsometricOffAxis3Left, PresetCamera.IsometricOffAxis4Right)]
    [DataRow(PresetCamera.IsometricOffAxis3Right, PresetCamera.IsometricOffAxis4Left)]
    [DataRow(PresetCamera.IsometricOffAxis3Bottom, PresetCamera.IsometricOffAxis4Bottom)]
    [DataRow(PresetCamera.PerspectiveLeft, PresetCamera.PerspectiveRight)]
    [DataRow(PresetCamera.PerspectiveAboveLeftFacing, PresetCamera.PerspectiveAboveRightFacing)]
    [DataRow(PresetCamera.PerspectiveContrastingLeftFacing, PresetCamera.PerspectiveContrastingRightFacing)]
    [DataRow(PresetCamera.PerspectiveHeroicLeftFacing, PresetCamera.PerspectiveHeroicRightFacing)]
    [DataRow(PresetCamera.PerspectiveHeroicExtremeLeftFacing, PresetCamera.PerspectiveHeroicExtremeRightFacing)]
    public void CounterpartPresets_AreMirrorImages(PresetCamera left, PresetCamera right)
    {
        CameraPresetDefinition a = CameraPresets.Get(left);
        CameraPresetDefinition b = CameraPresets.Get(right);
        Assert.AreEqual(a.Rotation.Latitude, b.Rotation.Latitude);
        Assert.AreEqual((-a.Rotation.Longitude).Normalize(), b.Rotation.Longitude);
        Assert.AreEqual((-a.Rotation.Revolution).Normalize(), b.Rotation.Revolution);
        Assert.AreEqual(a.FieldOfView, b.FieldOfView);
    }

    // Disc centres measured in the render (PowerPoint 16.0 build 20625, 1920 x 1080 pixels): the disc at (x, y) pt from the centre of the
    // 280 x 200 pt rectangle, in the plane z = 60 pt, is drawn at (drawnX, drawnY) pt. The tolerance is one pixel, 0.5 pt.
    [TestMethod]
    [DataRow(PresetCamera.LegacyObliqueTopLeft, -120, -80, -98.74, -59.14)]
    [DataRow(PresetCamera.LegacyObliqueTopLeft, 120, 80, 141.48, 101.42)]
    [DataRow(PresetCamera.LegacyObliqueBottom, -120, -80, -120.00, -110.41)]
    [DataRow(PresetCamera.LegacyObliqueBottom, 120, 80, 120.00, 50.28)]
    [DataRow(PresetCamera.LegacyPerspectiveTopRight, -120, -80, -153.33, -69.18)]
    [DataRow(PresetCamera.LegacyPerspectiveTopRight, 120, 80, 109.18, 105.83)]
    [DataRow(PresetCamera.LegacyPerspectiveLeft, -120, -80, -109.17, -87.75)]
    [DataRow(PresetCamera.LegacyPerspectiveLeft, 120, 80, 153.33, 87.75)]
    [DataRow(PresetCamera.IsometricTopUp, -120, -80, -141.66, -32.85)]
    [DataRow(PresetCamera.IsometricTopUp, 120, 80, 141.66, -65.33)]
    [DataRow(PresetCamera.IsometricLeftDown, -120, -80, -127.35, -90.04)]
    [DataRow(PresetCamera.IsometricLeftDown, 120, 80, 42.41, 138.94)]
    [DataRow(PresetCamera.IsometricOffAxis3Bottom, -120, -80, -72.92, 18.53)]
    [DataRow(PresetCamera.IsometricOffAxis3Bottom, 120, 80, 72.93, 95.71)]
    [DataRow(PresetCamera.ObliqueRight, -120, -80, -138.42, -80.40)]
    [DataRow(PresetCamera.ObliqueRight, 120, 80, 102.37, 80.40)]
    [DataRow(PresetCamera.ObliqueBottomLeft, -120, -80, -107.68, -92.92)]
    [DataRow(PresetCamera.ObliqueBottomLeft, 120, 80, 132.94, 67.65)]
    [DataRow(PresetCamera.PerspectiveLeft, -120, -80, -135.57, -81.25)]
    [DataRow(PresetCamera.PerspectiveLeft, 120, 80, 101.34, 87.96)]
    [DataRow(PresetCamera.PerspectiveAboveLeftFacing, -120, -80, -117.91, -89.94)]
    [DataRow(PresetCamera.PerspectiveAboveLeftFacing, 120, 80, 58.96, 146.78)]
    [DataRow(PresetCamera.PerspectiveHeroicExtremeRightFacing, -120, -80, -89.33, -77.69)]
    [DataRow(PresetCamera.PerspectiveHeroicExtremeRightFacing, 120, 80, 129.69, 66.28)]
    [DataRow(PresetCamera.PerspectiveRelaxed, -120, -80, -117.61, -95.17)]
    [DataRow(PresetCamera.PerspectiveRelaxed, 120, 80, 132.24, 5.30)]
    public void Definition_ReproducesMeasuredMarker(PresetCamera preset, double x, double y, double drawnX, double drawnY)
    {
        (double X, double Y) drawn = Project(CameraPresets.Get(preset), x, y, 60, 280, 200);
        Assert.AreEqual(drawnX, drawn.X, 0.5);
        Assert.AreEqual(drawnY, drawn.Y, 0.5);
    }

    [TestMethod]
    public void Unknown_ResolvesToOrthographicFront()
    {
        Assert.AreSame(CameraPresets.Get(PresetCamera.OrthographicFront), CameraPresets.Get(PresetCamera.Unknown));
    }

    [TestMethod]
    public void UndefinedPreset_Throws()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(static () => CameraPresets.Get((PresetCamera)(-1)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(static () => CameraPresets.Get((PresetCamera)63));
    }

    // The deck is not committed (FR-TST-040): it is regenerated here, and the manifest holds its hash.
    [TestMethod]
    public void Deck_Manifest_IsCurrent()
    {
        string committed = File.ReadAllText(RepositoryFiles.Path(DeckManifest.ManifestPath)).Replace("\r\n", "\n", StringComparison.Ordinal);

        Assert.AreEqual(committed, CameraPresetDeck.UpdateManifest(committed, CameraPresetDeck.Generate()), "Run tools/corpus-decks/GenerateCameraPresetDeck.cs and commit the manifest.");
    }

    [TestMethod]
    public void Deck_HasASlideForEveryPresetInOrder()
    {
        CollectionAssert.AreEqual(Presets.Select(PresetCameraTokens.GetToken).ToArray(), CameraPresetDeck.Presets.ToArray());
    }

    // The projection that the remarks of CameraPresets describe.
    private static (double X, double Y) Project(CameraPresetDefinition camera, double x, double y, double z, double width, double height)
    {
        (double sin, double cos) = Math.SinCos(camera.Rotation.Longitude.Radians);
        (x, z) = ((x * cos) - (z * sin), (x * sin) + (z * cos));
        (sin, cos) = Math.SinCos(camera.Rotation.Latitude.Radians);
        (y, z) = ((y * cos) + (z * sin), (z * cos) - (y * sin));
        (sin, cos) = Math.SinCos(camera.Rotation.Revolution.Radians);
        (x, y) = ((x * cos) + (y * sin), (y * cos) - (x * sin));
        if (camera.Projection == CameraProjection.Oblique)
        {
            double shift = z * camera.DepthScale / Math.Sqrt((camera.SideX * camera.SideX) + (camera.SideY * camera.SideY));
            return (x - (shift * camera.SideX), y - (shift * camera.SideY));
        }

        if (camera.Projection == CameraProjection.Orthographic)
        {
            return (x, y);
        }

        double distance = CameraPresets.EyeDistanceScale.Emu / (double)Length.EmuPerPoint / Math.Tan(camera.FieldOfView.Radians / 2);
        double margin = CameraPresets.LegacyEyeMargin.Emu / (double)Length.EmuPerPoint;
        double eyeX = camera.SideX * ((width / 2) + margin);
        double eyeY = camera.SideY * ((height / 2) + margin);
        double scale = distance / (distance - z);
        return (eyeX + ((x - eyeX) * scale), eyeY + ((y - eyeY) * scale));
    }
}
