// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using PowerSharp.Import.Pdf.Conversion.Tables;
using PowerSharp.Import.Pdf.Tests.Conversion.Text;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Conversion.Tables;

[TestClass]
[Requirement("FR-IMP-330")]
public sealed class RuleCollectorTests
{
    [TestMethod]
    public void ADashedLine_IsOneRule()
    {
        using TextPage page = new TextPage().Raw("[3 2] 0 d").Line(100, 50, 300, 50);

        AssertRule(page.Rules().Single(), true, 50, 100, 300, 1);
    }

    [TestMethod]
    public void DashesThatAreFilledOnTheirOwn_AreOneRule()
    {
        using var page = new TextPage();
        for (int i = 0; i < 20; i++)
        {
            _ = page.Fill(100 + (4 * i), 50, 3, 1);
        }

        AssertRule(page.Rules().Single(), true, 50.5, 100, 179, 1);
    }

    [TestMethod]
    public void DashesThatAreFartherApart_AreRulesOfTheirOwn()
    {
        using TextPage page = new TextPage().Fill(100, 50, 20, 1).Fill(121.5, 50, 20, 1);

        Assert.HasCount(2, page.Rules());
    }

    [TestMethod]
    public void ADoubleLine_IsTwoRulesUnlessItIsAsThinAsThePlacesOfFiles()
    {
        using TextPage wide = new TextPage().Line(100, 50, 300, 50, 0.5).Line(100, 52, 300, 52, 0.5);
        using TextPage narrow = new TextPage().Line(100, 50, 300, 50, 0.5).Line(100, 50.8, 300, 50.8, 0.5);

        Assert.HasCount(2, wide.Rules());
        AssertRule(narrow.Rules().Single(), true, 50.4, 100, 300, 1.3);
    }

    [TestMethod]
    [DataRow(0.0, 1.7, 1)]
    [DataRow(0.0, 1.8, 0)]
    [DataRow(0.0, 200.0, 0)]
    public void LinesNearAnAxis_AreRules(double from, double to, int count)
    {
        // Half a degree over 200 points is 1.745 points.
        using TextPage page = new TextPage().Line(100, 50 + from, 300, 50 + to).Line(100 + from, 300, 100 + to, 500);

        Assert.HasCount(2 * count, page.Rules());
        Assert.HasCount(count, page.Rules().Where(static rule => rule.IsHorizontal));
    }

    [TestMethod]
    public void ThinRectangles_AreRulesAndOthersAreAreas()
    {
        using TextPage page = new TextPage().Fill(100, 50, 200, 2).Fill(100, 60, 2, 100).Fill(100, 200, 200, 2.1);

        IReadOnlyList<RuledPath> paths = RuleCollector.FindPaths(page.Marks, TextPage.ToSlide);

        Assert.HasCount(2, RuleCollector.Collect(paths));
        Assert.AreEqual(200, paths.SelectMany(static path => path.Areas).Single().Bounds.Y0, 1e-6);
    }

    [TestMethod]
    public void TheSidesOfAStrokedRectangle_AreRules()
    {
        using TextPage page = new TextPage().Raw("100 600 200 50 re S");

        Assert.AreEqual("150:100-300 200:100-300 | 100:150-200 300:150-200", string.Join(" | ", page.Rules().GroupBy(static rule => rule.IsHorizontal)
            .Select(static group => string.Join(' ', group.Select(static rule => TextPage.Invariant($"{rule.Position:0}:{rule.From:0}-{rule.To:0}"))))));
    }

    [TestMethod]
    [DataRow("100 600 m 150 650 200 650 300 600 c S", DisplayName = "Curve")]
    [DataRow("100 600 50 50 re W n 100 620 m 300 620 l S", DisplayName = "Cut by a clip")]
    [DataRow("/G gs 100 620 m 300 620 l S", DisplayName = "Blended")]
    public void OtherPaths_HaveNoRules(string content)
    {
        using TextPage page = new TextPage("/ExtGState << /G << /BM /Multiply >> >>").Raw(content);

        Assert.IsEmpty(page.Rules());
    }

    private static void AssertRule(Rule rule, bool isHorizontal, double position, double from, double to, double thickness)
    {
        Assert.AreEqual(isHorizontal, rule.IsHorizontal);
        Assert.AreEqual(position, rule.Position, 1e-3);
        Assert.AreEqual(from, rule.From, 1e-3);
        Assert.AreEqual(to, rule.To, 1e-3);
        Assert.AreEqual(thickness, rule.Thickness, 1e-3);
    }
}
