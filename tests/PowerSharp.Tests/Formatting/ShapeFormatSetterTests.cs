// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Formatting.Effective;

namespace PowerSharp.Tests.Formatting;

/// <summary>The declared member setters (T10.06.01): one version step each, and <see langword="null"/> gives the value back to inheritance.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-FMT-220")]
[Requirement("FR-FMT-221")]
public sealed class ShapeFormatSetterTests
{
    [TestMethod]
    public void EverySetter_CountsOneVersion_AndAnEqualValueNone()
    {
        var deck = new FormatDeck();
        ShapeFormat format = deck.Slide.Format;
        Action[] setters =
        [
            () => format.Fill = Fill.Solid(FormatDeck.Red),
            () => format.Line = LineProperties.Solid(FormatDeck.Red, Length.FromPoints(1)),
            () => format.Effects = new EffectList(SoftEdge: new SoftEdge(Length.FromPoints(2))),
            () => format.Scene3D = new Scene3D(new Camera3D(PresetCamera.OrthographicFront, null, null, null), new LightRig3D(LightRigType.ThreePoint, LightRigDirection.Top, null), null),
            () => format.Shape3D = new Shape3D(null, Length.FromPoints(3), null, null, null, null, null, null),
        ];
        foreach (Action set in setters)
        {
            long version = deck.Pages.Slide.HomePresentation.Version;
            set();
            Assert.AreEqual(version + 1, deck.Pages.Slide.HomePresentation.Version);
            set();
            Assert.AreEqual(version + 1, deck.Pages.Slide.HomePresentation.Version);
        }
    }

    [TestMethod]
    public void Null_RemovesTheDeclaredValue_SoTheChainResolves()
    {
        var deck = new FormatDeck();
        deck.Layout.Format.Fill = Fill.Solid(FormatDeck.Green);
        deck.Slide.Format.Fill = Fill.Solid(FormatDeck.Red);

        deck.Slide.Format.Fill = null;

        Assert.IsNull(deck.Slide.Format.Fill);
        Assert.AreEqual(Fill.Solid(FormatDeck.Green), deck.Slide.GetEffectiveFormat().Fill.Value);
    }
}
