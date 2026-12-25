// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Agent.TestKit;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Localization;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Localization;

/// <summary>PSL4011 (T40.20.03). In the texts <c>\v</c> is a line break and <c>\n</c> starts a paragraph.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-911")]
public sealed class ManualBreakRuleTests
{
    [TestMethod]
    [DataRow("We deliver the report\von time.", 21, "We deliver the report on time.")]
    [DataRow("We deliver the report\non time.", 21, "We deliver the report on time.")]
    [DataRow("The report of the\vBoard", 17, "The report of the Board")]
    [DataRow("We deliver \vearly", 11, "We deliver early")]
    [DataRow("He said (twice)\vthat it works", 15, "He said (twice) that it works")]
    [DataRow("Wir liefern den Bericht\vrechtzeitig ab.", 23, "Wir liefern den Bericht rechtzeitig ab.")]
    [DataRow("Wir verbessern die\nQualität unserer Arbeit.", 18, "Wir verbessern die Qualität unserer Arbeit.")]
    [DataRow("Planung und\vÜbergabe", 11, "Planung und Übergabe")]
    [DataRow("Nous livrons le rapport\vdans les délais.", 23, "Nous livrons le rapport dans les délais.")]
    [DataRow("Le plan pour\nParis", 12, "Le plan pour Paris")]
    [DataRow("La fin de l’année\vété comme hiver", 17, "La fin de l’année été comme hiver")]
    public void ABreakInASentence_IsReportedAndJoined(string text, int offset, string joined)
    {
        using Presentation deck = Deck(text, out AutoShape shape);

        LintFinding finding = Findings(deck).Single();

        Assert.AreEqual(offset, finding.Values.Single(static value => value.Name == "offset").Number);
        Assert.Contains(FormattableString.Invariant($"@{offset}..{offset + 1}"), finding.Ref.ToString());
        Assert.IsTrue(LintTestKit.For().Engine.Apply(deck, finding.SuggestedOps, new ApplyOptions(Lint: false)).Succeeded);
        Assert.AreEqual(joined, AgentText.GetText(shape.TextBody!));
        Assert.IsEmpty(Findings(deck));
    }

    [TestMethod]
    [DataRow("We deliver the report.\vthen we rest")]
    [DataRow("Is it done?\nyes")]
    [DataRow("Agenda:\vopening")]
    [DataRow("Annual report\v2026")]
    [DataRow("Annual report\vFinance")]
    [DataRow("Jane Doe\vwww.example.com")]
    [DataRow("Jane Doe\ninfo@example.com")]
    [DataRow("Pick one\va) this")]
    [DataRow("Text\v\vmore")]
    [DataRow("One line only")]
    [DataRow("Das Ziel ist erreicht.\vwir feiern")]
    [DataRow("Jahresbericht\nFinanzen")]
    [DataRow("„Fertig!“\vsagte sie")]
    [DataRow("C’est fini !\vet après")]
    [DataRow("Rapport annuel\nFinances")]
    [DataRow("Il a dit « oui. »\vpuis rien")]
    public void OtherBreaks_AreLeftAlone(string text)
    {
        using Presentation deck = Deck(text, out _);

        Assert.IsEmpty(Findings(deck));
    }

    [TestMethod]
    public void TheEntriesOfAList_AreNoSentence()
    {
        using Presentation deck = Deck("apples\npears\nplums", out AutoShape shape);
        foreach (Paragraph paragraph in shape.TextBody!.Paragraphs)
        {
            paragraph.Properties.Bullet = new Bullet.Character("•");
        }

        Assert.IsEmpty(Findings(deck));

        // Typed with breaks it is the matter of PSL1106.
        shape.TextBody.SetText("apples\vpears\vplums");
        Assert.IsEmpty(Findings(deck));

        // One break in a bullet cuts its sentence.
        shape.TextBody.SetText("apples from\vthe garden");
        Assert.HasCount(1, Findings(deck));
    }

    [TestMethod]
    public void EveryBreakOfASentence_IsReportedAtItsPlace()
    {
        using Presentation deck = Deck("one\vtwo\nthree.\nfour\vfive", out AutoShape shape);

        LintFinding[] findings = Findings(deck);

        CollectionAssert.AreEquivalent((double[])[3.0, 7.0, 4.0], findings.Select(static finding => finding.Values[0].Number!.Value).ToArray());
        Assert.HasCount(1, findings.Where(static finding => finding.Message.Contains("paragraph", System.StringComparison.Ordinal)).ToArray());
        Assert.AreEqual(3, shape.TextBody!.Paragraphs.Count);
    }

    [TestMethod]
    public void AWordDividedByHand_KeepsItsHyphen()
    {
        using Presentation deck = Deck("Die Quali-\vtät steigt.", out AutoShape shape);

        Assert.IsTrue(LintTestKit.For().Engine.Apply(deck, Findings(deck).Single().SuggestedOps, new ApplyOptions(Lint: false)).Succeeded);

        Assert.AreEqual("Die Quali-tät steigt.", AgentText.GetText(shape.TextBody!));
    }

    private static LintFinding[] Findings(Presentation deck)
    {
        LintReport report = LintTestKit.For().Linter.Lint(deck);
        Assert.IsFalse(report.Notes.Any(static note => note.Kind == LintNoteKind.RuleFailed), string.Join("; ", report.Notes));
        return [.. report.Findings.Where(static finding => finding.RuleId == "PSL4011")];
    }

    private static Presentation Deck(string text, out AutoShape shape)
    {
        var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Layouts[^1]);
        shape = slide.Shapes.Shapes.AddTextBox(new Rect2D(Length.FromPoints(10), Length.FromPoints(100), Length.FromPoints(400), Length.FromPoints(100)), string.Empty);
        shape.TextBody!.SetText(text);
        return presentation;
    }
}
