// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formatting.Effective;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-FMT-203")]
[Requirement("FR-FMT-204")]
public sealed class EffectChainTests
{
    [TestMethod]
    public void AnEmptyList_StopsTheChain()
    {
        var deck = new FormatDeck();
        deck.Slide.Style = FormatDeck.Style(0, 0, 2);
        EffectiveShapeFormat styled = deck.Slide.GetEffectiveFormat();
        Assert.AreEqual(new EffectList(Glow: new Glow(FormatDeck.Blue, new Length(100))), styled.Effects.Value);
        Assert.AreEqual(SourceLevel.ShapeStyle, styled.Effects.Source);

        deck.Slide.Format.Effects = EffectList.Empty;

        EffectiveShapeFormat cleared = deck.Slide.GetEffectiveFormat();
        Assert.AreEqual(EffectList.Empty, cleared.Effects.Value);
        Assert.AreEqual(SourceLevel.Declared, cleared.Effects.Source);
        Assert.AreEqual(SourceLevel.ShapeStyle, cleared.Scene3D.Source);
    }

    [TestMethod]
    public void SceneAndShape3D_ResolveSeparately()
    {
        var deck = new FormatDeck();
        deck.Slide.Style = FormatDeck.Style(0, 0, 2);
        var own = new Shape3D(null, new Length(7), null, null, null, null, null, null);
        deck.Layout.Format.Shape3D = own;

        EffectiveShapeFormat format = deck.Slide.GetEffectiveFormat();

        Assert.AreSame(own, format.Shape3D.Value);
        Assert.AreEqual(SourceLevel.Layout, format.Shape3D.Source);
        Assert.AreEqual(PresetCamera.PerspectiveFront, format.Scene3D.Value!.Camera.Preset);
        Assert.AreEqual(SourceLevel.ShapeStyle, format.Scene3D.Source);

        deck.Layout.Format.Shape3D = null;
        Assert.AreEqual(FormatDeck.Blue, deck.Slide.GetEffectiveFormat().Shape3D.Value!.ExtrusionColor);
        deck.Slide.Style = null;
        Assert.IsNull(deck.Slide.GetEffectiveFormat().Scene3D.Value);
    }
}
