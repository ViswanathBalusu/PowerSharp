// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Brand.Fixtures;

namespace PowerSharp.Tests.Brand.Lint;

/// <summary>The brand rules PSL4003 to PSL4005 (T40.16.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-102")]
[Requirement("FR-ENH-910")]
public sealed class LogoGridTitleRuleTests
{
    private static BrandKit LogoKit(bool required = true)
    {
        return new BrandKit([], [], Length.Zero, Length.Zero, [BrandDeckBuilder.Logo(required)], []);
    }

    private static BrandKit GridKit()
    {
        return new BrandKit([], [], Length.Zero, Length.FromPoints(10), [], []);
    }

    private static object? Value(LintFinding finding, string name)
    {
        LintValue value = finding.Values.Single(v => v.Name == name);
        return value.Number is { } number ? number : value.Text;
    }

    [TestMethod]
    public void AMissingRequiredLogo_IsReportedOnTheSlide()
    {
        (Presentation presentation, Slide slide) = BrandDeckBuilder.NewDeck();

        LintFinding finding = BrandDeckBuilder.Lint(presentation, LogoKit()).Single();

        Assert.AreEqual("PSL4003", finding.RuleId);
        Assert.AreEqual(BrandDeckBuilder.Ref(slide), finding.Ref.ToString());
        Assert.AreEqual(BrandDeckBuilder.LogoHash[..12], Value(finding, "image"));
        Assert.IsEmpty(finding.SuggestedOps);
        Assert.IsEmpty(BrandDeckBuilder.Lint(presentation, LogoKit(required: false)));
    }

    [TestMethod]
    public void ALogoInItsPlace_IsFineAndOutsideItIsReportedOnThePicture()
    {
        (Presentation presentation, Slide slide) = BrandDeckBuilder.NewDeck();
        PictureFrame picture = BrandDeckBuilder.Picture(presentation, BrandDeckBuilder.Points(610, 10, 40, 20));
        slide.Shapes.Shapes.Add(picture);

        Assert.IsEmpty(BrandDeckBuilder.Lint(presentation, LogoKit()));

        BrandDeckBuilder.Place(picture, BrandDeckBuilder.Points(100, 10, 40, 20));
        LintFinding finding = BrandDeckBuilder.Lint(presentation, LogoKit()).Single();
        Assert.AreEqual(BrandDeckBuilder.Ref(picture), finding.Ref.ToString());

        BrandDeckBuilder.Place(picture, BrandDeckBuilder.Points(600, 0, 90, 45));
        Assert.AreEqual("PSL4003", BrandDeckBuilder.Lint(presentation, LogoKit()).Single().RuleId);
    }

    [TestMethod]
    public void AnInheritedLogo_CountsUnlessTheSlideHidesIt()
    {
        (Presentation presentation, Slide slide) = BrandDeckBuilder.NewDeck();
        presentation.Masters[0].Shapes.Shapes.Add(BrandDeckBuilder.Picture(presentation, BrandDeckBuilder.Points(610, 10, 40, 20)));

        Assert.IsEmpty(BrandDeckBuilder.Lint(presentation, LogoKit()));

        slide.ShowMasterShapes = false;
        Assert.AreEqual("PSL4003", BrandDeckBuilder.Lint(presentation, LogoKit()).Single().RuleId);
    }

    [TestMethod]
    public void EdgesOffTheGrid_AreReportedWithTheOffsetInPoints()
    {
        (Presentation presentation, Slide slide) = BrandDeckBuilder.NewDeck();
        BrandDeckBuilder.Place(BrandDeckBuilder.Title(slide), BrandDeckBuilder.Points(50, 40, 600, 80));
        AutoShape box = slide.Shapes.Shapes.AddTextBox(BrandDeckBuilder.Points(100, 200, 200, 50), "a");

        Assert.IsEmpty(BrandDeckBuilder.Lint(presentation, GridKit()));

        // One point off is within the snap tolerance of two points: a fix is suggested.
        BrandDeckBuilder.Place(box, BrandDeckBuilder.Points(101, 200, 200, 50));
        LintFinding near = BrandDeckBuilder.Lint(presentation, GridKit()).Single();
        Assert.AreEqual("PSL4004", near.RuleId);
        Assert.AreEqual(1.0, Value(near, "offset"));
        Assert.AreEqual("left", Value(near, "edge"));
        Assert.HasCount(1, near.SuggestedOps);

        // Five points off is not: reported without a fix.
        BrandDeckBuilder.Place(box, BrandDeckBuilder.Points(100, 205, 200, 50));
        LintFinding far = BrandDeckBuilder.Lint(presentation, GridKit()).Single();
        Assert.AreEqual(5.0, Value(far, "offset"));
        Assert.IsEmpty(far.SuggestedOps);
    }

    [TestMethod]
    public void ATitleOutOfItsPlace_IsReported()
    {
        (Presentation presentation, Slide slide) = BrandDeckBuilder.NewDeck();
        Shape title = BrandDeckBuilder.Title(slide);
        var kit = new BrandKit([], [], Length.Zero, Length.Zero, [], [new TitleRule(slide.Layout!.Name!, BrandDeckBuilder.Points(50, 40, 600, 80))]);
        BrandDeckBuilder.Place(title, BrandDeckBuilder.Points(51, 40, 600, 80));

        Assert.IsEmpty(BrandDeckBuilder.Lint(presentation, kit));

        BrandDeckBuilder.Place(title, BrandDeckBuilder.Points(50, 40, 610, 80));
        LintFinding finding = BrandDeckBuilder.Lint(presentation, kit).Single();
        Assert.AreEqual("PSL4005", finding.RuleId);
        Assert.AreEqual(BrandDeckBuilder.Ref(title), finding.Ref.ToString());
        Assert.AreEqual(10.0, Value(finding, "offset"));
    }
}
