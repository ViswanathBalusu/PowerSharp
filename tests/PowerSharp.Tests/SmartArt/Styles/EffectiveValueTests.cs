// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Colors;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using static PowerSharp.Tests.SmartArt.Styles.StyledDiagram;

namespace PowerSharp.Tests.SmartArt.Styles;

/// <summary>Source levels and the cache of the effective values (T18.17.06).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SMA-066")]
[Requirement("FR-SMA-118")]
[Requirement("FR-SMA-005")]
public sealed class EffectiveValueTests
{
    [TestMethod]
    public void Values_AreKeptUntilAnEdit()
    {
        ColorsDefinition colors = ColorStyle(
            "node1",
            Colors(ColorApplicationMethod.Repeat, Scheme(SchemeColor.Accent2)),
            line: Colors(ColorApplicationMethod.Repeat, Scheme(SchemeColor.Light1)));
        using var styled = new StyledDiagram(quickStyle: QuickStyle(new QuickStyleLabel("node1", Style: Reference())), colors: colors);

        SmartArtEffectiveFormat first = styled.Shape().GetEffective();
        Assert.AreSame(first, styled.Shape().GetEffective());
        Assert.AreEqual(SourceLevel.ColorsDefinition, first.Shape.Line.Fill.Source);
        Assert.AreEqual(SourceLevel.QuickStyle, first.Shape.Line.Width.Source);

        styled.Shape().Fill = new SolidFill(Scheme(SchemeColor.Accent6));
        SmartArtEffectiveFormat second = styled.Shape().GetEffective();

        Assert.AreNotSame(first, second);
        Assert.AreEqual(SourceLevel.PresentationPoint, second.Shape.Fill.Source);
    }

    [TestMethod]
    public void Background_ResolvesWhatItDeclares()
    {
        using var styled = new StyledDiagram();
        SmartArtBackground background = styled.Diagram.Background;
        background.Fill = new SolidFill(Scheme(SchemeColor.Accent1));
        background.Line = new LineProperties(fill: new SolidFill(Scheme(SchemeColor.Accent2)));

        EffectiveShapeFormat format = background.GetEffective();

        Assert.AreEqual(background.Fill, format.Fill.Value);
        Assert.AreEqual(SourceLevel.Declared, format.Fill.Source);
        Assert.AreEqual(background.Line.Fill, format.Line.Fill.Value);
        Assert.AreEqual(SourceLevel.BuiltInDefault, format.Effects.Source);
    }
}
