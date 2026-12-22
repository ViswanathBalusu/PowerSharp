// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using static PowerSharp.Tests.SmartArt.Styles.StyledDiagram;

namespace PowerSharp.Tests.SmartArt.Styles;

/// <summary>The 3D of a quick style, with one scene for the diagram (T18.17.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SMA-114")]
public sealed class SceneResolverTests
{
    private static readonly Scene3D s_shared = new(new Camera3D(PresetCamera.OrthographicFront, null, null, null), new LightRig3D(LightRigType.ThreePoint, LightRigDirection.Top, null), null);
    private static readonly Scene3D s_own = new(new Camera3D(PresetCamera.IsometricTopUp, null, null, null), new LightRig3D(LightRigType.Flat, LightRigDirection.Top, null), null);

    [TestMethod]
    public void Scene_IsThatOfTheDiagram_UnlessTheShapeIsNotCoherent()
    {
        var shape = new Shape3D(null, Length.FromPoints(3), null, null, null, null, null, null);
        var quick = new QuickStyleDefinition { UniqueId = "urn:test:quick", Scene = s_shared, Labels = [new QuickStyleLabel("node1", s_own, shape, Style: Reference())] };
        using var styled = new StyledDiagram(quickStyle: quick);

        EffectiveShapeFormat format = styled.Shape().GetEffective().Shape;
        Assert.AreEqual(s_shared, format.Scene3D.Value);
        Assert.AreEqual(SourceLevel.QuickStyle, format.Scene3D.Source);
        Assert.AreEqual(shape, format.Shape3D.Value);

        styled.Shape().Point.PropertySet!.Coherent3DOff = true;
        styled.Diagram.MarkStale(SmartArtStaleReason.DiagramFormatting);
        styled.Shape(1).Fill = Fill.None;

        Assert.AreEqual(s_own, styled.Shape().GetEffective().Shape.Scene3D.Value);
        Assert.AreEqual(s_shared, styled.Shape(1).GetEffective().Shape.Scene3D.Value);
    }
}
