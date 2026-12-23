// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations.Fonts;
using PowerSharp.AgentInterface.Operations.Text;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.Tests.Agent.Lint.Fixtures;
using PowerSharp.RichText;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Agent.Lint;

/// <summary>PSL1206 and PSL1208 (T12.20.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-LYT-456")]
public sealed class TextLayoutRuleTests
{
    // The smallest font scale is 25 percent, so 80 pt becomes 20 pt, whose line is 24 pt high (19.2 pt with the spacing reduced by a fifth).
    [TestMethod]
    [DataRow(80, 14, 1)]
    [DataRow(80, 100, 0)]
    [DataRow(20, 14, 0)]
    public void NormalAutofit_ThatCannotFit_IsReported(double size, double height, int expected)
    {
        using var deck = new FontLintDeck();
        TextBody body = deck.Box("aaaa", height: height, size: size, autofit: new Autofit.Normal());

        LintFinding[] findings = deck.Findings("PSL1206");

        Assert.HasCount(expected, findings);
        if (expected > 0)
        {
            Assert.AreEqual(ElementRef.Of(body), findings[0].Ref);
            Assert.AreEqual(DiagnosticSeverity.Warning, findings[0].Severity);
            StringAssert.Contains(findings[0].Message, "25 percent");
            var fix = (FitTextOperation)findings[0].SuggestedOps.Single();
            Assert.AreEqual(FitTextMode.ShrinkFont, fix.Mode);
        }
    }

    [TestMethod]
    public void TextWithoutNormalAutofit_IsNotReported()
    {
        using var deck = new FontLintDeck();
        _ = deck.Box("aaaa", height: 14, size: 80);

        Assert.IsEmpty(deck.Findings("PSL1206"));
    }

    // 30 characters are 300 pt wide at 20 pt and 195 pt at 13 pt, the largest half point size that fits 200 pt.
    [TestMethod]
    public void BrokenWord_IsShrunkToItsLine()
    {
        using var deck = new FontLintDeck();
        TextBody body = deck.Box("Short\n" + new string('w', 30));

        LintFinding finding = deck.Findings("PSL1208").Single();

        Assert.AreEqual(DiagnosticSeverity.Info, finding.Severity);
        Assert.AreEqual(ElementRef.Of(body.Paragraphs[1]), finding.Ref);
        StringAssert.Contains(finding.Message, "1 lines of the text end inside a word.");
        Assert.AreEqual(13, ((FitTextOperation)finding.SuggestedOps.Single()).MaxSize!.AbsoluteLength!.Value.ToPoints());
    }

    // 60 characters fit 200 pt at 6.5 pt only.
    [TestMethod]
    public void WordThatIsTooLongForEverySize_IsNotWrapped()
    {
        using var deck = new FontLintDeck();
        _ = deck.Box(new string('w', 60));

        LintFinding finding = deck.Findings("PSL1208").Single();

        Assert.AreEqual(TextWrapping.None, ((SetTextBodyFormatOperation)finding.SuggestedOps.Single()).Wrap);
    }

    [TestMethod]
    public void WrappedWords_AreNotReported()
    {
        using var deck = new FontLintDeck();
        _ = deck.Box("several words that take more than one line");

        Assert.IsEmpty(deck.Findings("PSL1208"));
    }
}
