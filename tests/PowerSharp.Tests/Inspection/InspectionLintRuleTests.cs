// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.Agent.TestKit;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations.Package;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Reporting;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Objects;
using PowerSharp.Tests.SecurityScanning;

namespace PowerSharp.Tests.Inspection;

/// <summary>Tests of PSL4040 to PSL4044 (T40.36.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-913")]
[Requirement("TR-ENH-018")]
public sealed class InspectionLintRuleTests
{
    private const string Address = "someone@example.com";

    [TestMethod]
    public void PSL4040_AHiddenSlideWithContent()
    {
        Verify("PSL4040", "hiddenSlides", static () => Made(static deck => deck.Slides.Add(deck.Layouts[^1]).Hidden = true, static deck => Text(deck.Slides[1], "Backup")), static () => Made(static deck => deck.Slides.Add(deck.Layouts[^1]).Hidden = true));
    }

    [TestMethod]
    public void PSL4040_AHiddenShapeWithContent()
    {
        Verify("PSL4040", "hiddenShapes", static () => Made(static deck => Text(deck.Slides[0], "Old").IsHidden = true), static () => Made(static deck => Text(deck.Slides[0], " ").IsHidden = true, static deck => Text(deck.Slides[0], "Shown")));
    }

    [TestMethod]
    public void PSL4041_AShapeBesideTheSlide()
    {
        Verify(
            "PSL4041",
            "offSlideContent",
            static () => Made(static deck => deck.Slides[0].Shapes.Shapes.AddTextBox(new Rect2D(Length.FromInches(-5), Length.FromInches(1), Length.FromInches(2), Length.FromInches(1)), "Old")),
            static () => Made(static deck => Text(deck.Slides[0], "Shown")));
    }

    [TestMethod]
    public void PSL4042_ANameInTheProperties()
    {
        Verify("PSL4042", "personalDocumentProperties", static () => Made(static deck => deck.Properties.Core.Creator = "Somebody"), static () => Made(static deck => deck.Properties.Core.Title = "Plan"));
    }

    [TestMethod]
    public void PSL4043_Comments()
    {
        Verify("PSL4043", "comments", static () => Made(static deck => deck.Slides[0].Comments.Add(deck.CommentAuthors.Add("Reviewer", "R"), "Check")), static () => Made(static deck => Text(deck.Slides[0], "Shown")));
    }

    [TestMethod]
    [Requirement("FR-ENH-084")]
    public void PSL4044_PersonalData_WithoutItsValue()
    {
        Verify("PSL4044", "piiRedaction", static () => Made(static deck => Text(deck.Slides[0], "Write to " + Address)), static () => Made(static deck => Text(deck.Slides[0], "Write to us")));
        using Presentation deck = Made(static deck => Text(deck.Slides[0], "Write to " + Address));

        LintFinding finding = LintTestKit.For().Linter.Lint(deck).Findings.Single(static finding => finding.RuleId == "PSL4044");

        Assert.AreEqual("1", finding.Values.Single(static value => value.Name == "count").ToString());
        string json = JsonSerializer.Serialize(new { finding.Message, Values = finding.Values.Select(static value => value.ToString()), Ref = finding.Ref.ToString(), Common = finding.ToFinding().ToString() });
        Assert.DoesNotContain(Address, json);
        Assert.DoesNotContain("someone", json);
    }

    [TestMethod]
    public void TheRules_CreateNothingInTheModel()
    {
        using Presentation empty = ScanDecks.Create();
        using Presentation loaded = Sanitizing.SanitizeAssert.Seeded();
        var options = new LintOptions { OnlyEnabledRules = true };
        foreach (string rule in LintRuleRegistry.Core.Rules.Select(static rule => rule.Id).Where(static id => string.CompareOrdinal(id, "PSL4030") >= 0 && string.CompareOrdinal(id, "PSL4044") <= 0))
        {
            options = options.WithRule(rule, new LintRuleSettings { Enabled = true });
        }

        // The first run may read parts of the file that were not read yet.
        _ = LintTestKit.For().Linter.Lint(loaded, options);
        foreach (Presentation deck in new[] { empty, loaded })
        {
            string before = new DeckStateDump().Dump(deck);

            _ = LintTestKit.For().Linter.Lint(deck, options);

            DeckStateDump.AssertSame(before, new DeckStateDump().Dump(deck));
        }
    }

    [TestMethod]
    public void TheRules_DoNotChangeTheDeck()
    {
        using Presentation deck = global::PowerSharp.Tests.Sanitizing.SanitizeAssert.Seeded();
        byte[] before = ObjectDecks.Save(deck);
        long version = deck.Version;

        LintReport report = LintTestKit.For().Linter.Lint(deck);

        Assert.IsTrue(report.Findings.Any(static finding => finding.RuleId == "PSL4043"));
        Assert.AreEqual(version, deck.Version);
        CollectionAssert.AreEqual(before, ObjectDecks.Save(deck));
    }

    private static void Verify(string rule, string category, Func<Presentation> positive, Func<Presentation> negative)
    {
        var kit = LintTestKit.For();
        kit.Verify(new LintFixture { RuleId = rule, Positive = positive, Negative = negative, SuggestsFix = true });
        using Presentation deck = positive();
        Assert.AreEqual(category, ((SanitizeDocumentOperation)kit.Linter.Lint(deck).Findings.First(finding => finding.RuleId == rule).SuggestedOps.Single()).Categories.Single());
    }

    private static Presentation Made(params Action<Presentation>[] changes)
    {
        Presentation deck = ScanDecks.Create();
        foreach (Action<Presentation> change in changes)
        {
            change(deck);
        }

        return deck;
    }

    private static AutoShape Text(Slide slide, string text)
    {
        return slide.Shapes.Shapes.AddTextBox(ScanDecks.Box, text);
    }
}
