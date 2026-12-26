// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Linq;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formatting.ThreeD;

/// <summary>The named quick 3D presets (T10.15.05).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-FMT-189")]
public sealed class QuickThreeDPresetTests
{
    [TestMethod]
    public void EveryName_HasASceneOfItsOwn_WithinTheRangesOfTheSchema()
    {
        Assert.HasCount(15, QuickThreeDPresets.Names);
        Assert.HasCount(15, QuickThreeDPresets.Names.Distinct(StringComparer.Ordinal));
        Assert.HasCount(15, QuickThreeDPresets.Names.Select(Get).Distinct());
        foreach (string name in QuickThreeDPresets.Names)
        {
            (Scene3D scene, Shape3D? shape) = Get(name);
            Assert.AreNotEqual(PresetCamera.Unknown, scene.Camera.Preset, name);
            Assert.IsNull(scene.Camera.RawPresetToken, name);
            if (scene.Camera.FieldOfView is { } field)
            {
                Assert.IsTrue(field.Degrees is > 0 and <= 180, name);
            }

            if (scene.Camera.Rotation is { } turn)
            {
                Assert.IsTrue(new[] { turn.Latitude, turn.Longitude, turn.Revolution }.All(static angle => angle.Degrees is >= 0 and < 360), name);
            }

            Assert.IsTrue(shape is null || shape.Material is not null, name);
        }
    }

    [TestMethod]
    public void AnUnknownName_IsNotFound()
    {
        Assert.IsFalse(QuickThreeDPresets.TryGet("SoftBevel", out Scene3D? scene, out Shape3D? shape));
        Assert.IsNull(scene);
        Assert.IsNull(shape);
        _ = Assert.ThrowsExactly<ArgumentNullException>(static () => QuickThreeDPresets.TryGet(null!, out _, out _));
    }

    [TestMethod]
    public void TheFamilies_ChangeTheSurface_TheView_OrBoth()
    {
        foreach (string name in new[] { "softBevel", "crispBevel", "pillow", "pressedInset", "metalPlate", "glassTile" })
        {
            (Scene3D scene, Shape3D? shape) = Get(name);
            Assert.AreEqual(PresetCamera.OrthographicFront, scene.Camera.Preset, name);
            Assert.IsNotNull(shape!.Top, name);
        }

        foreach (string name in new[] { "isometricLeft", "isometricRight", "isometricFloor", "perspectiveTilt", "perspectiveLeft", "perspectiveRight" })
        {
            Assert.IsNull(Get(name).Shape, name);
        }

        foreach (string name in new[] { "isometricBlock", "obliqueBlock", "raisedCard" })
        {
            Assert.IsTrue(Get(name).Shape!.ExtrusionHeight > Length.Zero, name);
        }
    }

    [TestMethod]
    public void EveryPreset_SurvivesAFile()
    {
        using var deck = Presentation.Create();
        Slide slide = deck.Slides.Add(deck.Masters[0].Layouts[0]);
        slide.Shapes.Shapes.Clear();
        foreach (string name in QuickThreeDPresets.Names)
        {
            AutoShape shape = slide.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, new Rect2D(Length.FromInches(1), Length.FromInches(1), Length.FromInches(1), Length.FromInches(1)));
            shape.Name = name;
            (shape.Format.Scene3D, shape.Format.Shape3D) = Get(name);
        }

        using var file = new MemoryStream();
        deck.Save(file, DocumentFormat.Pptx);
        file.Position = 0;
        using var loaded = Presentation.Load(file);

        foreach (AutoShape shape in loaded.Slides[0].Shapes.Shapes.OfType<AutoShape>())
        {
            (Scene3D scene, Shape3D? solid) = Get(shape.Name);
            Assert.AreEqual(scene, shape.Format.Scene3D, shape.Name);
            Assert.AreEqual(solid, shape.Format.Shape3D, shape.Name);
        }

        Assert.AreEqual(QuickThreeDPresets.Names.Count, loaded.Slides[0].Shapes.Shapes.OfType<AutoShape>().Count());
    }

    private static (Scene3D Scene, Shape3D? Shape) Get(string name)
    {
        Assert.IsTrue(QuickThreeDPresets.TryGet(name, out Scene3D? scene, out Shape3D? shape), name);
        return (scene, shape);
    }
}
