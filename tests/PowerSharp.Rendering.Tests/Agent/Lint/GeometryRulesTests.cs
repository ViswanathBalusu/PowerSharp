// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.AgentInterface.Operations.Slides;
using PowerSharp.AgentInterface.Operations.Text;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Agent.Lint;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-052")]
public sealed class GeometryRulesTests
{
    [TestMethod]
    public void ShapesOnTheSlide_ThatDoNotMeet_AreNoFinding()
    {
        using var deck = new LayoutLintDeck();
        _ = deck.Box("aaaa", y: 100);
        _ = deck.Box("bbbb", y: 200);

        Assert.IsEmpty(deck.Findings("PSL3821"));
        Assert.IsEmpty(deck.Findings("PSL3822"));
    }

    [TestMethod]
    [DataRow(-50.0, 100.0, 200.0)]
    [DataRow(900.0, 100.0, 200.0)]
    [DataRow(100.0, -10.0, 200.0)]
    [DataRow(-100.0, 100.0, 2000.0)]
    public void AShapeBeyondTheSlide_IsMovedOntoIt(double x, double y, double width)
    {
        using var deck = new LayoutLintDeck();
        _ = deck.Box("aaaa", x, y, width);

        _ = deck.FixAndRecheck("PSL3821");
    }

    [TestMethod]
    public void ABackgroundThatBleeds_IsNoFinding()
    {
        using var deck = new LayoutLintDeck();
        double width = deck.Presentation.SlideSize.Width.ToPoints();
        double height = deck.Presentation.SlideSize.Height.ToPoints();
        _ = deck.Box("", -10, -10, width + 20, height + 20);

        Assert.IsEmpty(deck.Findings("PSL3821"));
    }

    [TestMethod]
    public void TextOnText_IsMovedAway()
    {
        using var deck = new LayoutLintDeck();
        _ = deck.Box("aaaa aaaa", y: 100);
        AutoShape upper = deck.Box("bbbb bbbb", y: 110);

        LintFinding finding = deck.FixAndRecheck("PSL3822");

        Assert.AreEqual(ElementRef.Of(upper), finding.Ref);
    }
}
