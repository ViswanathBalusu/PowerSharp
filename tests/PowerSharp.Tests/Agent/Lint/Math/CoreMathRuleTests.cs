// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Lint.Equations;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Equations;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Diagnostics;
using PowerSharp.Equations;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Agent.Operations.Equations;
using PowerSharp.Tests.Agent.Operations.Pictures;
using PowerSharp.Tests.Agent.Operations.Text;
using PowerSharp.Tests.Diagnostics;

namespace PowerSharp.Tests.Agent.Lint.Equations;

/// <summary>PSL1902, PSL1903 and PSL1905, whose suggestions are applied to see the findings go (T19.19.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MTH-407")]
public sealed class CoreMathRuleTests
{
    [TestMethod]
    public void Psl1902_AnEquationInATextFont_GetsCambriaMath()
    {
        using Presentation deck = MathDecks.Deck();
        Assert.IsEmpty(Findings(deck, "PSL1902"));
        MathItem item = MathDecks.At(deck, 0, 1);
        item.ApplyFormat(static properties => properties.Latin = new TextFont("Calibri"));

        LintFinding finding = Findings(deck, "PSL1902").Single();

        Assert.AreEqual(ElementRef.Of(item), finding.Ref);
        Assert.AreEqual(DiagnosticSeverity.Info, finding.Severity);
        StringAssert.Contains(finding.Message, "Calibri");
        Assert.AreEqual("Cambria Math", ((SetMathFormatOperation)finding.SuggestedOps.Single()).Font);
        Apply(deck, finding);
        Assert.IsEmpty(Findings(deck, "PSL1902"));
        Assert.AreEqual("Cambria Math", MathViewBuilder.FirstRun(item.Content)!.DeclaredDrawingProperties!.Latin!.Typeface);
    }

    [TestMethod]
    [DataRow("STIX Two Math", 0)]
    [DataRow("Garamond-Math", 0)]
    [DataRow("latin modern math", 0)]
    [DataRow("+mn-lt", 0)]
    [DataRow("Mathilde", 1)]
    public void Psl1902_KnowsMathFontsByTheirNames(string font, int expected)
    {
        using Presentation deck = MathDecks.Deck();
        MathDecks.At(deck, 0, 0).ApplyFormat(properties => properties.Latin = new TextFont(font));

        Assert.HasCount(expected, Findings(deck, "PSL1902"));
    }

    [TestMethod]
    public void Psl1902_OrdinaryTextInAnEquation_MayHaveATextFont()
    {
        using Presentation deck = MathDecks.Deck();
        MathItem item = MathDecks.At(deck, 0, 0);
        item.ApplyFormat(static properties => properties.Latin = new TextFont("Calibri"));
        MathViewBuilder.FirstRun(item.Content)!.Properties.NormalText = true;

        Assert.IsEmpty(Findings(deck, "PSL1902"));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void Psl1903_APictureOfAnEquation_IsReplacedByIt(bool byAltText)
    {
        using Presentation deck = PictureOps.Deck();
        Assert.IsEmpty(Findings(deck, "PSL1903"));
        PictureFrame photo = PictureOps.Photo(deck);
        photo.AltText = byAltText ? @"$\frac{a}{b}$" : "Formula";
        photo.Name = byAltText ? "Picture 1" : @"\frac{a}{b}";
        Rect2D bounds = photo.GetSlideBounds(BoundsKind.Frame);

        LintFinding finding = Findings(deck, "PSL1903").Single();

        Assert.AreEqual(ElementRef.Of(photo), finding.Ref);
        StringAssert.Contains(finding.Message, @"\frac{a}{b}");
        Apply(deck, finding);
        Assert.IsEmpty(Findings(deck, "PSL1903"));
        Assert.IsNull(photo.Tree);
        AutoShape box = deck.Slides[0].Shapes.Shapes.OfType<AutoShape>().Last();
        Assert.AreEqual(bounds, box.GetSlideBounds(BoundsKind.Frame));
        var equation = (MathItem)box.TextBody!.Paragraphs.Single().Items.Single();
        Assert.IsTrue(equation.IsDisplay);
        Assert.AreEqual(@"\frac{a}{b}", equation.ToLatex());
    }

    [TestMethod]
    [DataRow("E = mc^2", "E = mc^2")]
    [DataRow(@"  \[ \int_0^1 x\,dx \]  ", @"\int_0^1 x\,dx")]
    [DataRow(@"\(\alpha\)", @"\alpha")]
    [DataRow("$$a+b$$", "a+b")]
    [DataRow("x_1 + x_2 = 0", "x_1 + x_2 = 0")]
    [DataRow(@"mgh = \frac{1}{2} mv^2", @"mgh = \frac{1}{2} mv^2")]
    [DataRow(@"x^2 \text{for every real number } x", @"x^2 \text{for every real number } x")]
    [DataRow(null, null)]
    [DataRow("", null)]
    [DataRow("$$", null)]
    [DataRow("Logo", null)]
    [DataRow("a + b = c", null)]
    [DataRow("Picture 3", null)]
    [DataRow("team_photo_2", null)]
    [DataRow("The curve of x^2", null)]
    [DataRow("Photo of x^2", null)]
    [DataRow(@"C:\Users\me\photo.png", null)]
    [DataRow(@"\farc{a}{b}", null)]
    [DataRow(@"\frac{a}{b", null)]
    public void Psl1903_TellsEquationsFromOtherTexts(string? text, string? expected)
    {
        Assert.AreEqual(expected, EquationText.Find(text));
    }

    [TestMethod]
    [DataRow("Energy $E=mc^2$ of mass", 1)]
    [DataRow("Before $$a+b$$ after", 1)]
    [DataRow("It costs $5 and $10", 0)]
    [DataRow(@"$\farc{a}{b}$", 0)]
    public void Psl1905_LatexInText_IsConverted(string text, int expected)
    {
        using Presentation deck = TextOps.Deck();
        Assert.IsEmpty(Findings(deck, "PSL1905"));
        TextBody body = TextOps.Body(deck);
        body.Paragraphs[0].Text = text;

        LintFinding[] findings = Findings(deck, "PSL1905");

        Assert.HasCount(expected, findings);
        if (expected > 0)
        {
            Assert.AreEqual(ElementRef.Of(body), findings[0].Ref);
            Apply(deck, findings[0]);
            Assert.IsEmpty(Findings(deck, "PSL1905"));
            Assert.HasCount(1, body.Paragraphs.SelectMany(static paragraph => paragraph.Items).OfType<MathItem>());
        }
    }

    // One finding for a text, because the refs of its later paragraphs move when display math splits one.
    [TestMethod]
    public void Psl1905_ParagraphsOfOneText_AreOneFinding()
    {
        using Presentation deck = TextOps.Deck();
        TextBody body = TextOps.Body(deck);
        body.Paragraphs[0].Text = "Before $$a$$ after";
        body.Paragraphs[1].Text = "$b$";

        LintFinding finding = Findings(deck, "PSL1905").Single();

        StringAssert.Contains(finding.Message, "2");
        Apply(deck, finding);
        Assert.IsEmpty(Findings(deck, "PSL1905"));
    }

    [TestMethod]
    public void EveryCode_HasASectionThatSaysTheSame()
    {
        string page = File.ReadAllText(RepositoryFiles.Path("docs/agents/codes/PSL19xx.md"));
        for (int number = 1901; number <= 1905; number++)
        {
            string code = FormattableString.Invariant($"PSL{number}");
            Assert.IsTrue(CodeCatalog.TryGet(DiagnosticCode.Parse(code, null), out CodeInfo? info), code);
            int start = page.IndexOf("## " + code, StringComparison.Ordinal);
            Assert.IsGreaterThan(0, start, code);
            int end = page.IndexOf("\n## ", start, StringComparison.Ordinal);
            string section = end < 0 ? page[start..] : page[start..end];
            Assert.Contains("- Name: `" + info.Name + "`", section, code);
            Assert.Contains("- Meaning: " + info.MessageTemplate, section, code);
            Assert.Contains("Remediation: " + info.Remediation, section, code);
        }
    }

    private static LintFinding[] Findings(Presentation deck, string rule)
    {
        return [.. new DeckLinter().Lint(deck).Findings.Where(finding => finding.RuleId == rule)];
    }

    private static void Apply(Presentation deck, LintFinding finding)
    {
        ApplyResult result = deck.Apply([.. finding.SuggestedOps], ApplyOptions.Default);
        Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join("; ", result.Errors));
    }
}
