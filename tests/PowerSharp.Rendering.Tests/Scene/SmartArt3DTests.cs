// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.AgentInterface;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paints;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Rendering.Tests.SmartArt;
using PowerSharp.SmartArt;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Scene;

/// <summary>The 3D quick styles of diagrams (T18.23.05).</summary>
[TestClass]
[Requirement("RR-SMA-014")]
[Requirement("FR-SMA-114")]
public sealed class SmartArt3DTests
{
    // The frame of the test deck is at (100, 100), 480 by 320 points.
    private static readonly SizeF s_frame = new(480, 320);

    private static SmartArtTestDeck New(SmartArtQuickStyle style, SmartArtLayout layout = SmartArtLayout.BasicProcess)
    {
        return new SmartArtTestDeck(layout, new SmartArtCreateOptions { Nodes = [new("Alpha"), new("Beta")], QuickStyle = style });
    }

    [TestMethod]
    [DataRow(SmartArtQuickStyle.Polished, "polished")]
    [DataRow(SmartArtQuickStyle.BirdsEyeScene, "birdsEyeScene")]
    public void Diagram_HasTheGoldenPage(SmartArtQuickStyle style, string name)
    {
        using SmartArtTestDeck deck = New(style);

        TestSceneEnvironment.AssertSnapshot(deck.Build(), name);
    }

    /// <summary>One camera looks at the middle of the frame, so shapes keep their places to each other.</summary>
    [TestMethod]
    public void AllShapes_AreSeenByOneCamera()
    {
        using SmartArtTestDeck flat = New(SmartArtQuickStyle.SimpleFill);
        using SmartArtTestDeck turned = New(SmartArtQuickStyle.FlatScene);
        Assert.IsTrue(SmartArtLibrary.BuiltIn.TryGetQuickStyle(SmartArtQuickStyle.FlatScene, out QuickStyleDefinition? definition));

        ScenePage before = flat.Build();
        ScenePage after = turned.Build();

        foreach (int node in new[] { 0, 1 })
        {
            RectangleF box = before.Metrics.Find(ElementRef.Of(flat.Diagram.Nodes[node].Point))!.GeometryBounds;
            RectangleF seen = after.Metrics.Find(ElementRef.Of(turned.Diagram.Nodes[node].Point))!.GeometryBounds;
            float z = (float)(turned.Draw().Shapes.First(shape => shape.Node == turned.Diagram.Nodes[node]).Properties.Format.Shape3D?.Z?.ToPoints() ?? 0);
            Matrix3x2 view = CameraTransform.Create(definition.Scene!.Camera).GetAffine(s_frame, z);
            RectangleF expected = AffineCameraProjector.Project(box, Matrix3x2.CreateTranslation(-100, -100) * view * Matrix3x2.CreateTranslation(100, 100));

            // The corners of the boxes are round, so what is seen is smaller than the projected box and has its middle.
            Assert.AreEqual(expected.X + (expected.Width / 2), seen.X + (seen.Width / 2), 0.5);
            Assert.AreEqual(expected.Y + (expected.Height / 2), seen.Y + (seen.Height / 2), 0.5);
        }
    }

    /// <summary>A turned shape stands under the same lights as the others: its upper side is the bright one, whatever side of the shape that is.</summary>
    [TestMethod]
    public void TheLights_DoNotTurnWithAShape()
    {
        var rig = new LightRig3D(LightRigType.LegacyFlat3, LightRigDirection.Top, null);
        var still = new MaterialShading(PresetMaterial.Matte, rig);
        var turned = new MaterialShading(PresetMaterial.Matte, rig, turn: Math.PI / 2);

        // A quarter turn clockwise brings the upper side to the right.
        Assert.AreEqual(still.Shade(1, 0, 0).Factor.X, turned.Shade(0, -1, 0).Factor.X, 1e-5);
        Assert.AreEqual(still.Shade(0, 1, 0).Factor.X, turned.Shade(1, 0, 0).Factor.X, 1e-5);
        Assert.AreEqual(still.Facing.Factor.X, turned.Facing.Factor.X, 1e-5);
    }

    [TestMethod]
    public void AShapeOutOfTheScene_IsNotTurned()
    {
        using SmartArtTestDeck deck = New(SmartArtQuickStyle.FlatScene);
        using SmartArtTestDeck flat = New(SmartArtQuickStyle.SimpleFill);
        deck.Diagram.RefreshDrawing(deck.Service);
        flat.Diagram.RefreshDrawing(flat.Service);
        SmartArtDrawingShape shape = deck.Diagram.Drawing!.Shapes.First(shape => shape.Node == deck.Diagram.Nodes[0]);
        SmartArtPoint point = deck.Diagram.Data.FindPoint(shape.ModelId)!;
        point.PropertySet!.Coherent3DOff = true;

        ScenePage page = deck.Build();

        // The label of the style has no scene of its own.
        var reference = ElementRef.Of(deck.Diagram.Nodes[0].Point);
        Assert.AreEqual(flat.Build().Metrics.Find(ElementRef.Of(flat.Diagram.Nodes[0].Point))!.GeometryBounds, page.Metrics.Find(reference)!.GeometryBounds);
    }

    [TestMethod]
    public void AStyleWithout3D_IsDrawnAsBefore()
    {
        using SmartArtTestDeck deck = New(SmartArtQuickStyle.SimpleFill);

        ScenePage page = deck.Build();

        Assert.IsEmpty(page.Paints<LinearGradientPaint>());
        Assert.IsEmpty(page.Commands(Opcode.PushLayer));
        deck.Sink.AssertNone();
    }
}
