// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Agent.TestKit;
using PowerSharp.Testing;
using static PowerSharp.Tests.Agent.Lint.DocumentLintDecks;

namespace PowerSharp.Tests.Agent.Lint;

/// <summary>PSL0701 to PSL0703 (T07.21.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-405")]
public sealed class StructureRulesTests
{
    [TestMethod]
    public void UnusedLayouts_AreCounted_AndTheFixClears()
    {
        LintTestKit.For().Verify(new LintFixture
        {
            RuleId = "PSL0701",
            Positive = () => Unpreserved(Deck()),
            Negative = () => Preserved(Deck()),
            SuggestsFix = true,
        });
    }

    [TestMethod]
    public void UnusedMasters_AreCounted_AndTheFixClears()
    {
        LintTestKit.For().Verify(new LintFixture
        {
            RuleId = "PSL0702",
            Positive = () =>
            {
                Presentation presentation = Deck();
                presentation.Masters.AddClone(presentation.Masters[0]).Preserve = false;
                return presentation;
            },
            Negative = () => Deck(),
            SuggestsFix = true,
        });
    }

    [TestMethod]
    public void EmptySections_AreReportedOneByOne_AndTheFixClears()
    {
        LintTestKit.For().Verify(new LintFixture
        {
            RuleId = "PSL0703",
            Positive = () =>
            {
                Presentation presentation = Deck();
                _ = presentation.Sections.Append("All");
                _ = presentation.Sections.AddEmpty("First", 0);
                _ = presentation.Sections.Append("Last");
                return presentation;
            },
            Negative = () =>
            {
                Presentation presentation = Deck();
                _ = presentation.Sections.Add("All", presentation.Slides[0]);
                return presentation;
            },
            SuggestsFix = true,
        });
    }

    private static Presentation Unpreserved(Presentation presentation)
    {
        foreach (SlideLayout layout in presentation.Layouts)
        {
            layout.Preserve = false;
        }

        return presentation;
    }

    private static Presentation Preserved(Presentation presentation)
    {
        foreach (SlideLayout layout in presentation.Layouts)
        {
            layout.Preserve = true;
        }

        return presentation;
    }
}
