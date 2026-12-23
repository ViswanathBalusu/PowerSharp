// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Odf.Geometry;

/// <summary>Extrusion (T23.06.05, FR-ODP-149): depth, rotation, camera, light and material.</summary>
[TestClass]
public sealed class ExtrusionMapperTests
{
    private const string Style = "<style:style style:name=\"g\" style:family=\"graphic\"><style:graphic-properties draw:fill=\"solid\" draw:fill-color=\"#ff0000\"/></style:style>";

    private static AutoShape Read(string attributes)
    {
        using var run = new OdfReadRun();
        return EnhancedGeometryRun.Read(
            run,
            EnhancedGeometryRun.Shape("draw:type=\"rectangle\" " + attributes).Replace("<draw:custom-shape ", "<draw:custom-shape draw:style-name=\"g\" ", StringComparison.Ordinal),
            Style);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-149")]
    [DataRow("", 1.27, 0.0, DisplayName = "the default")]
    [DataRow("draw:extrusion-depth=\"2cm 0\"", 2.0, 0.0)]
    [DataRow("draw:extrusion-depth=\"2cm 0.5\"", 2.0, 1.0, DisplayName = "half of it in front")]
    [DataRow("draw:extrusion-depth=\"-2cm 0\"", 1.27, 0.0, DisplayName = "an invalid one is the default")]
    public void Depth_IsTheHeight(string attributes, double depth, double front)
    {
        AutoShape shape = Read("draw:extrusion=\"true\" " + attributes);
        Assert.AreEqual(OdfReadRun.Cm(depth), shape.Format.Shape3D!.ExtrusionHeight!.Value.Emu);
        Assert.AreEqual(OdfReadRun.Cm(front), shape.Format.Shape3D.Z?.Emu ?? 0);
        Assert.IsInstanceOfType<SolidFill>(shape.Format.Fill);
        Assert.IsNotNull(shape.Format.Shape3D.ExtrusionColor);
        Assert.Contains("extrusion", EnhancedGeometryRun.Preserved(shape));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-149")]
    public void Rotation_TurnsTheCamera()
    {
        Rotation3D rotation = Read("draw:extrusion=\"true\" draw:extrusion-rotation-angle=\"20 30\"").Format.Scene3D!.Camera.Rotation!.Value;
        Assert.AreEqual(340, rotation.Latitude.Degrees, 1e-6);
        Assert.AreEqual(30, rotation.Longitude.Degrees, 1e-6);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-149")]
    [DataRow("", PresetCamera.LegacyObliqueTopRight)]
    [DataRow("dr3d:projection=\"perspective\"", PresetCamera.LegacyPerspectiveTopRight)]
    [DataRow("draw:extrusion-viewpoint=\"(-3.472cm -3.472cm 25cm)\"", PresetCamera.LegacyObliqueTopLeft)]
    [DataRow("draw:extrusion-viewpoint=\"(0cm 0cm 25cm)\"", PresetCamera.LegacyObliqueFront)]
    [DataRow("draw:extrusion-viewpoint=\"(3.472cm 3.472cm 25cm)\"", PresetCamera.LegacyObliqueBottomRight)]
    public void Viewpoint_ChoosesTheCamera(string attributes, PresetCamera expected)
    {
        Assert.AreEqual(expected, Read("draw:extrusion=\"true\" " + attributes).Format.Scene3D!.Camera.Preset);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-149")]
    [DataRow("", LightRigType.LegacyFlat3, LightRigDirection.Bottom)]
    [DataRow("draw:extrusion-first-light-direction=\"(-50000 0 10000)\"", LightRigType.LegacyFlat3, LightRigDirection.Top)]
    [DataRow("draw:extrusion-first-light-direction=\"(0 0 10000)\"", LightRigType.LegacyFlat1, LightRigDirection.Top)]
    public void FirstLight_ChoosesTheRig(string attributes, LightRigType rig, LightRigDirection direction)
    {
        LightRig3D light = Read("draw:extrusion=\"true\" " + attributes).Format.Scene3D!.LightRig;
        Assert.AreEqual((rig, direction), (light.Rig, light.Direction));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-149")]
    [DataRow("", PresetMaterial.LegacyMatte)]
    [DataRow("draw:extrusion-metal=\"true\"", PresetMaterial.LegacyMetal)]
    [DataRow("draw:extrusion-specularity=\"80%\"", PresetMaterial.LegacyPlastic)]
    [DataRow("dr3d:shade-mode=\"draft\"", PresetMaterial.LegacyWireframe)]
    public void Surface_ChoosesTheMaterial(string attributes, PresetMaterial expected)
    {
        Assert.AreEqual(expected, Read("draw:extrusion=\"true\" " + attributes).Format.Shape3D!.Material);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-149")]
    public void NoExtrusion_HasNo3D()
    {
        AutoShape shape = Read("draw:extrusion=\"false\" draw:extrusion-depth=\"2cm 0\"");
        Assert.IsNull(shape.Format.Scene3D);
        Assert.IsNull(shape.Format.Shape3D);
        Assert.IsFalse(shape.Preserved.Any(static p => p.LocalName == "enhanced-geometry"));
    }
}
