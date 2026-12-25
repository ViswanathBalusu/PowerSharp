// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Agent.TestKit;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.Testing;
using static PowerSharp.Tests.Agent.Lint.DocumentLintDecks;

namespace PowerSharp.Tests.Agent.Lint;

/// <summary>PSL0704 and PSL0707 to PSL0709 (T07.21.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-405")]
public sealed class DeckHygieneRulesTests
{
    [TestMethod]
    public void EmptyCoreTitle_TakesTheTitleOfTheFirstTitledSlide()
    {
        LintTestKit.For().Verify(new LintFixture
        {
            RuleId = "PSL0704",
            Positive = () =>
            {
                Presentation presentation = Deck(2);
                presentation.Properties.Core.Title = null;
                Title(presentation.Slides[1], "Quarterly review");
                return presentation;
            },
            Negative = () =>
            {
                Presentation presentation = Deck();
                presentation.Properties.Core.Title = "Named";
                return presentation;
            },
            SuggestsFix = true,
        });
    }

    [TestMethod]
    public void MissingSections_StartsOneAtEachSectionHeaderAndTitleSlide()
    {
        var kit = LintTestKit.For();
        kit.Verify(new LintFixture
        {
            RuleId = "PSL0707",
            Positive = () => Long(withSections: false),
            Negative = () => Long(withSections: true),
            SuggestsFix = true,
        });
        kit.Verify(new LintFixture
        {
            RuleId = "PSL0707",
            Positive = () => Deck(3, layout: 0),
            Negative = () => Long(withSections: true),
            Options = new LintOptions().WithRule("PSL0707", new LintRuleSettings { Thresholds = new Dictionary<string, double> { ["maxSlides"] = 2 } }),
            SuggestsFix = true,
        });
    }

    [TestMethod]
    public void InconsistentFooters_AreCompletedForTheOtherSlidesOfTheLayout()
    {
        LintTestKit.For().Verify(new LintFixture
        {
            RuleId = "PSL0708",
            Positive = () => WithFooters(3, 2),
            Negative = () => WithFooters(3, 1),
            SuggestsFix = true,
        });
        LintTestKit.For().Verify(new LintFixture
        {
            RuleId = "PSL0708",
            Positive = () => WithFooters(2, 1),
            Negative = () => WithFooters(2, 2),
            SuggestsFix = true,
        });
    }

    [TestMethod]
    public void DuplicateLayoutNames_AreRenamedWithASuffix()
    {
        LintTestKit.For().Verify(new LintFixture
        {
            RuleId = "PSL0709",
            Positive = () =>
            {
                Presentation presentation = Deck();
                LayoutCollection layouts = presentation.Masters[0].Layouts;
                layouts[2].Name = "Same";
                layouts[3].Name = "same";
                layouts[4].Name = "Same 2";
                return presentation;
            },
            Negative = () => Deck(),
            SuggestsFix = true,
        });
    }

    private static Presentation Long(bool withSections)
    {
        Presentation presentation = Deck(21);
        SlideLayout header = presentation.Masters[0].Layouts.FindByType(SlideLayoutType.SectionHeader)!;
        presentation.Slides[0].ApplyLayout(header);
        presentation.Slides[10].ApplyLayout(header);
        Title(presentation.Slides[10], "Second part");
        if (withSections)
        {
            _ = presentation.Sections.Append("All");
        }

        return presentation;
    }

    private static Presentation WithFooters(int slides, int withFooter)
    {
        Presentation presentation = Deck(slides);
        for (int i = 0; i < withFooter; i++)
        {
            presentation.Slides[i].HeaderFooter.FooterText = "Confidential";
            presentation.Slides[i].HeaderFooter.SetFooterVisible(true);
        }

        return presentation;
    }
}
