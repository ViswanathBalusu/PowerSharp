// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface.Lint;
using PowerSharp.RichText;
using PowerSharp.Agent.TestKit;
using PowerSharp.Testing;
using static PowerSharp.Tests.Agent.Lint.DocumentLintDecks;

namespace PowerSharp.Tests.Agent.Lint;

/// <summary>PSL0705, PSL0706, PSL0710 and PSL0712 (T07.21.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-405")]
public sealed class LinkCommentRulesTests
{
    [TestMethod]
    public void OpenModernThreads_AreCountedPerSlide_AndHaveNoFix()
    {
        LintTestKit.For().Verify(new LintFixture
        {
            RuleId = "PSL0705",
            Positive = () => Commented(CommentStorage.Modern, CommentStatus.Active),
            Negative = () => Commented(CommentStorage.Modern, CommentStatus.Resolved),
        });
    }

    [TestMethod]
    public void UnsafeLinks_OfShapesAndRuns_AreRemovedByTheFix()
    {
        LintTestKit.For().Verify(new LintFixture
        {
            RuleId = "PSL0710",
            Positive = () =>
            {
                Presentation presentation = Deck();
                Box(presentation.Slides[0], "Run").ClickAction = Hyperlink.ToUrl("javascript:alert(1)", allowUnsafeScheme: true);
                Box(presentation.Slides[0], "program").HoverAction = Hyperlink.RunProgram("tool.exe");
                var run = (Run)Box(presentation.Slides[0], "local").EnsureTextBody().Paragraphs[0].Items[0];
                run.Properties.ClickHyperlink = Hyperlink.OpenFile("notes.docx");
                return presentation;
            },
            Negative = () =>
            {
                Presentation presentation = Deck(2);
                Box(presentation.Slides[0], "web").ClickAction = Hyperlink.ToUrl("https://example.com/");
                Box(presentation.Slides[0], "jump").ClickAction = Hyperlink.ToSlide(presentation.Slides[1]);
                return presentation;
            },
            SuggestsFix = true,
        });
    }

    [TestMethod]
    public void ALinkToAShowThatWasNeverAdded_IsNotReported_AndSoundLinksAreNot()
    {
        using Presentation presentation = Deck(2);
        Box(presentation.Slides[0], "jump").ClickAction = Hyperlink.ToSlide(presentation.Slides[1]);
        presentation.Slides.RemoveAt(1);

        Assert.IsEmpty(Findings(presentation, "PSL0706"));
    }

    [TestMethod]
    public void HiddenSlides_AreCounted()
    {
        using Presentation presentation = Deck(3);
        presentation.Slides[1].Hidden = true;

        LintFinding finding = Findings(presentation, "PSL0712").Single();

        Assert.AreEqual("deck", finding.Ref.ToString());
        Assert.AreEqual(1, finding.Values.Single(static value => value.Name == "count").Number);
        Assert.IsEmpty(finding.SuggestedOps);
        presentation.Slides[1].Hidden = false;
        Assert.IsEmpty(Findings(presentation, "PSL0712"));
    }

    private static LintFinding[] Findings(Presentation presentation, string rule)
    {
        LintOptions options = new LintOptions { OnlyEnabledRules = true }.WithRule(rule, new LintRuleSettings { Enabled = true });
        return [.. new DeckLinter().Lint(presentation, options).Findings];
    }

    private static Presentation Commented(CommentStorage storage, CommentStatus status)
    {
        Presentation presentation = Deck();
        CommentAuthor author = presentation.CommentAuthors.Add("Ada", "A");
        Comment comment = presentation.Slides[0].Comments.Add(author, "Check this", new CommentOptions { Storage = storage });
        comment.Status = status;
        return presentation;
    }
}
