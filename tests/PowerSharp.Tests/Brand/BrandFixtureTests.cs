// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Brand.Fixtures;
using PowerSharp.Themes;

namespace PowerSharp.Tests.Brand;

/// <summary>Every brand rule on one generated deck, and its suggested operations (T40.16.06).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-ENH-009")]
public sealed class BrandFixtureTests
{
    private static BrandKit Kit(string layout)
    {
        return new BrandKit(
            [BrandDeckBuilder.Major, BrandDeckBuilder.Minor],
            [ColorSpec.FromScheme(SchemeColor.Accent1), ColorSpec.FromSrgb(0, 0, 0), ColorSpec.FromSrgb(255, 255, 255)],
            Length.Zero,
            Length.FromPoints(10),
            [BrandDeckBuilder.Logo()],
            [new TitleRule(layout, BrandDeckBuilder.Points(50, 40, 600, 80))]);
    }

    private static (Presentation Presentation, Slide Slide) Deck(bool offBrand)
    {
        (Presentation presentation, Slide slide) = BrandDeckBuilder.NewDeck();
        BrandDeckBuilder.Place(BrandDeckBuilder.Title(slide), BrandDeckBuilder.Points(offBrand ? 90 : 50, 40, 600, 80));
        AutoShape box = slide.Shapes.Shapes.AddTextBox(BrandDeckBuilder.Points(offBrand ? 101 : 100, 200, 200, 50), "text");
        if (offBrand)
        {
            ((Run)box.TextBody!.Paragraphs[0].Items[0]).Properties.Latin = new TextFont("Comic Sans MS");
            box.Format.Fill = new SolidFill(ColorSpec.FromSrgb(0, 255, 0));
        }
        else
        {
            slide.Shapes.Shapes.Add(BrandDeckBuilder.Picture(presentation, BrandDeckBuilder.Points(610, 10, 40, 20)));
        }

        return (presentation, slide);
    }

    private static List<string> Codes(IEnumerable<LintFinding> findings)
    {
        return [.. findings.Select(static f => f.RuleId).Distinct().Order(System.StringComparer.Ordinal)];
    }

    [TestMethod]
    public void TheDeckOnBrand_HasNoFindings()
    {
        (Presentation presentation, Slide slide) = Deck(offBrand: false);

        Assert.IsEmpty(BrandDeckBuilder.Lint(presentation, Kit(slide.Layout!.Name!)));
    }

    [TestMethod]
    public void TheDeckOffBrand_ViolatesEveryRule()
    {
        (Presentation presentation, Slide slide) = Deck(offBrand: true);

        List<LintFinding> findings = BrandDeckBuilder.Lint(presentation, Kit(slide.Layout!.Name!));

        CollectionAssert.AreEqual(new List<string> { "PSL4001", "PSL4002", "PSL4003", "PSL4004", "PSL4005" }, Codes(findings));
    }

    [TestMethod]
    public void EverySuggestedOperation_ClearsItsFinding()
    {
        (Presentation probe, Slide probeSlide) = Deck(offBrand: true);
        List<LintFinding> all = BrandDeckBuilder.Lint(probe, Kit(probeSlide.Layout!.Name!));
        Assert.IsTrue(all.Where(static f => f.RuleId != "PSL4003").All(static f => f.SuggestedOps.Count == 1));

        for (int i = 0; i < all.Count; i++)
        {
            (Presentation presentation, Slide slide) = Deck(offBrand: true);
            BrandKit kit = Kit(slide.Layout!.Name!);
            LintFinding finding = BrandDeckBuilder.Lint(presentation, kit)[i];
            if (finding.SuggestedOps.Count == 0)
            {
                continue;
            }

            _ = BrandDeckBuilder.ApplyAll(presentation, finding.SuggestedOps);

            Assert.IsFalse(
                BrandDeckBuilder.Lint(presentation, kit).Any(f => f.RuleId == finding.RuleId && f.Ref.Equals(finding.Ref) && f.Message == finding.Message),
                finding.RuleId + ": " + finding.Message);
        }
    }
}
