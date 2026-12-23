// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.Operations.Formatting;

/// <summary><c>set3D</c> (T10.17.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-FMT-413")]
public sealed class Set3DOperationTests
{
    [TestMethod]
    public void SceneAndShape_AreSet_AndAGroupTakesAScene()
    {
        Presentation deck = FormatOps.Run("""{ "op": "set3D", "targets": [ "@S" ], "scene": { "camera": { "preset": "perspectiveFront", "fieldOfView": 45 } }, "shape": { "bevelTop": { "preset": "circle", "width": "6pt", "height": "4pt" }, "extrusionHeight": "8pt", "material": "metal" } }""");

        ShapeFormat format = ((AutoShape)FormatOps.ShapeOf(deck, "S")).Format;
        Assert.AreEqual(PresetCamera.PerspectiveFront, format.Scene3D!.Camera.Preset);
        Assert.AreEqual(Angle.FromDegrees(45), format.Scene3D.Camera.FieldOfView);
        Assert.AreEqual(LightRigType.ThreePoint, format.Scene3D.LightRig.Rig);
        Assert.AreEqual(Length.FromPoints(6), format.Shape3D!.Top!.Width);
        Assert.AreEqual(Length.FromPoints(8), format.Shape3D.ExtrusionHeight);
        Assert.AreEqual(PresetMaterial.Metal, format.Shape3D.Material);

        Presentation group = FormatOps.Run("""{ "op": "set3D", "targets": [ "@G" ], "scene": { "lightRig": { "rig": "balanced", "direction": "tl" } } }""");
        Assert.AreEqual(LightRigType.Balanced, ((GroupShape)FormatOps.ShapeOf(group, "G")).Format.Scene3D!.LightRig.Rig);
    }

    [TestMethod]
    public void Null_RemovesTheDeclaredValue()
    {
        Presentation deck = FormatOps.Deck();
        _ = FormatOps.Kit.Engine.ApplyJson(deck, FormatOps.Batch("""{ "op": "set3D", "targets": [ "@S" ], "scene": {}, "shape": { "z": "1pt" } }"""));
        _ = FormatOps.Kit.Engine.ApplyJson(deck, FormatOps.Batch("""{ "op": "set3D", "targets": [ "@S" ], "shape": null }"""));

        ShapeFormat format = ((AutoShape)FormatOps.ShapeOf(deck, "S")).Format;
        Assert.IsNull(format.Shape3D);
        Assert.IsNotNull(format.Scene3D);
    }

    [TestMethod]
    [DataRow("""{ "op": "set3D", "targets": [ "@S" ], "scene": { "camera": { "preset": "sideways" } } }""", "PSA1010", "/scene/camera/preset")]
    [DataRow("""{ "op": "set3D", "targets": [ "@S" ], "shape": { "extrusionHeight": "-2pt" } }""", "PSA1007", "/shape/extrusionHeight")]
    [DataRow("""{ "op": "set3D", "targets": [ "@G" ], "shape": { "z": "1pt" } }""", "PSA1008", "/targets/0")]
    public void AWrongRequest_IsRefused_WithItsCode(string operation, string code, string at)
    {
        _ = FormatOps.Error(operation, code, at);
    }
}
