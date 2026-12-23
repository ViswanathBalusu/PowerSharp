// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Ppt.Drawing;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using F = PowerSharp.Tests.Formats.Ppt.Drawing.DrawingFixture;

namespace PowerSharp.Tests.Formats.Ppt.Drawing;

/// <summary>The 3D settings of Office 97 to 2003 (T22.09.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class Legacy3DMapperTests
{
    [TestMethod]
    [Requirement("FR-PPT-144")]
    public void ExtrusionDepth_LeavesTheEdgesOut()
    {
        // PowerPoint gives the two bevels of 13,500 EMU from the depth.
        (_, Shape3D shape) = Map((0x0285, 457200))!.Value;
        Assert.AreEqual(430200, shape.ExtrusionHeight!.Value.Emu);
        Assert.IsNull(shape.Z);
        Assert.AreEqual(new Bevel3D(new Length(13500), new Length(13500), BevelPreset.Angle), shape.Top);

        (_, shape) = Map((0x0284, 100000), (0x0285, 200000))!.Value;
        Assert.AreEqual(273000, shape.ExtrusionHeight!.Value.Emu);
        Assert.AreEqual(100000, shape.Z!.Value.Emu);
        Assert.AreEqual(0, Map((0x0285, -5))!.Value.Shape.ExtrusionHeight!.Value.Emu);
    }

    [TestMethod]
    [Requirement("FR-PPT-144")]
    public void Rotation_TurnsTheCamera()
    {
        (Scene3D scene, _) = Map((0x02C0, F.Fixed(30)), (0x02C1, F.Fixed(20)))!.Value;

        Assert.AreEqual(new Rotation3D(new Angle(340 * 60000), new Angle(30 * 60000), Angle.Zero), scene.Camera.Rotation);
    }

    [TestMethod]
    [Requirement("FR-PPT-144")]
    [DataRow(1250000, -1250000, 4, PresetCamera.LegacyObliqueTopRight)]
    [DataRow(-1250000, 1250000, 4, PresetCamera.LegacyObliqueBottomLeft)]
    [DataRow(0, 0, 4, PresetCamera.LegacyObliqueFront)]
    [DataRow(1250000, 0, 0, PresetCamera.LegacyPerspectiveRight)]
    [DataRow(7, 0, 0, PresetCamera.LegacyObliqueTopLeft)]
    public void Viewpoint_IsACamera(int x, int y, int parallel, PresetCamera camera)
    {
        Assert.AreEqual(camera, Map((0x02CB, x), (0x02CC, y), (0x02FF, 0x00040000 | parallel))!.Value.Scene.Camera.Preset);
    }

    [TestMethod]
    [Requirement("FR-PPT-144")]
    [DataRow(50000, 0, 38000, LightRigType.LegacyFlat3, LightRigDirection.Bottom)]
    [DataRow(0, -50000, 38000, LightRigType.LegacyFlat3, LightRigDirection.Right)]
    [DataRow(-50000, 50000, 38000, LightRigType.LegacyFlat4, LightRigDirection.Top)]
    [DataRow(50000, 0, 30000, LightRigType.LegacyFlat1, LightRigDirection.Right)]
    [DataRow(-65536, 0, 38000, LightRigType.LegacyFlat1, LightRigDirection.Right)]
    [DataRow(0, 50001, 38000, LightRigType.LegacyFlat1, LightRigDirection.Right)]
    [DataRow(0, 0, 38000, LightRigType.LegacyFlat1, LightRigDirection.Top)]
    public void KeyLight_IsARig(int x, int y, int intensity, LightRigType type, LightRigDirection direction)
    {
        LightRig3D rig = Map((0x02D3, x), (0x02D4, y), (0x02D6, intensity))!.Value.Scene.LightRig;

        Assert.AreEqual(new LightRig3D(type, direction, null), rig);
    }

    [TestMethod]
    [Requirement("FR-PPT-144")]
    public void Material_FollowsTheSurface()
    {
        Assert.AreEqual(PresetMaterial.LegacyMatte, Map()!.Value.Shape.Material);
        Assert.AreEqual(PresetMaterial.LegacyWireframe, Map((0x02C9, 1))!.Value.Shape.Material);
        Assert.AreEqual(PresetMaterial.LegacyPlastic, Map((0x0280, 80000))!.Value.Shape.Material);
        Assert.AreEqual(PresetMaterial.LegacyMetal, Legacy3DMapper.Map(F.Format(1, false, (0x0280, 80000), (0x0281, 43712), (0x02BF, 0x000C000C)))!.Value.Shape.Material);
    }

    [TestMethod]
    [Requirement("FR-PPT-144")]
    public void Colors_ComeFromTheExtrusionTheFillAndTheLine()
    {
        var red = ColorSpec.FromSrgb(255, 0, 0);
        var green = ColorSpec.FromSrgb(0, 255, 0);
        Shape3D shape = Map((0x0181, 0xFF), (0x0287, 0xFF00))!.Value.Shape;
        Assert.AreEqual((green, red), (shape.ExtrusionColor, shape.ContourColor));
        shape = Map((0x01C0, 0xFF), (0x01BF, 0x00100000))!.Value.Shape;
        Assert.AreEqual((red, red), (shape.ExtrusionColor, shape.ContourColor));
    }

    [TestMethod]
    [Requirement("FR-PPT-144")]
    public void Settings_AreReportedAndPreserved()
    {
        var fixture = F.Load(F.Shape(1, (0x0285, 300000), (0x02BF, 0x00080008)));

        Assert.AreEqual("effect.legacy3d", fixture.Report.Losses.Single().Feature);
        CollectionAssert.AreEqual(
            F.Table(0xF00B, (0x0285, 300000), (0x02BF, 0x00080008)),
            fixture.Shapes[0].Preserved.Single(static p => p.LocalName == PreservedRecords.UnmappedPropertiesName).Data.ToArray());
        Assert.IsNotNull(((AutoShape)fixture.Shapes[0]).Format.Scene3D);
        Assert.IsNull(Legacy3DMapper.Map(F.Format(1, false, (0x0285, 300000))));
    }

    private static (Scene3D Scene, Shape3D Shape)? Map(params (ushort Id, object Value)[] properties)
    {
        return Legacy3DMapper.Map(F.Format(1, false, [.. properties, (0x02BF, 0x00080008)]));
    }
}
